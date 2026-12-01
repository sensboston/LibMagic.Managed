// Upstream: src/buffer.c, src/file.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of struct buffer and buffer_init / buffer_fill / buffer_fini, plus offset_oob (src/softmagic.c:113-121).

namespace LibMagic.Managed.Engine;

/// <summary>
/// Manages the input byte span (<c>fbuf</c>/<c>flen</c>) and lazy end-of-stream buffer
/// (<c>ebuf</c>/<c>elen</c>) for negative offsets (<c>OFFNEGATIVE</c>).
/// Port of upstream <c>struct buffer</c> (src/buffer.c).
/// </summary>
internal sealed class InputBuffer
{
    private const int ReadChunkSize = 81920;
    private readonly Stream? _stream;
    private byte[]? _endBuffer;
    private int _endState; // 0 = not filled, 1 = filled, -1 = failed (FILE_BADSIZE)

    /// <summary>
    /// Initializes an <see cref="InputBuffer"/> backed by an in-memory buffer
    /// (equivalent to <c>buffer_init</c> with <c>fd = -1</c>).
    /// </summary>
    public InputBuffer(ReadOnlyMemory<byte> frontBuffer)
    {
        FrontBuffer = frontBuffer;
        _stream = null;
        EndOffset = 0;
        _endBuffer = null;
        _endState = 0;
    }

    /// <summary>
    /// Initializes an <see cref="InputBuffer"/> backed by a front buffer and an optional
    /// seekable stream for lazy end-of-stream reads (equivalent to <c>buffer_init</c> with <c>fd != -1</c>).
    /// </summary>
    public InputBuffer(ReadOnlyMemory<byte> frontBuffer, Stream? stream)
    {
        FrontBuffer = frontBuffer;
        _stream = stream;
        EndOffset = 0;
        _endBuffer = null;
        _endState = 0;
    }

    // Read at most the requested prefix, including on short-reading / non-seekable
    // decoder streams. Never ask for a byte beyond the limit just to test for EOF.
    internal static byte[] ReadPrefix(Stream stream, int maximumBytes)
    {
        if (maximumBytes == 0) { return []; }
        using var result = new MemoryStream();
        byte[] buffer = new byte[Math.Min(ReadChunkSize, maximumBytes)];
        while (result.Length < maximumBytes)
        {
            int requested = Math.Min(buffer.Length, maximumBytes - (int)result.Length);
            int read = stream.Read(buffer, 0, requested);
            ValidateReadCount(read, requested);
            if (read == 0)
            {
                break;
            }

            result.Write(buffer, 0, read);
        }

        return result.ToArray();
    }

    // Only IdentifyFile uses this reader, with a newly opened stream at offset zero.
    // Do not query Length on caller streams or decoders. A file length is a sizing
    // hint, not a promised read count: procfs files can report zero and files can change.
    internal static ReadOnlyMemory<byte> ReadFilePrefix(Stream file, int maximumBytes)
    {
        if (maximumBytes == 0) { return ReadOnlyMemory<byte>.Empty; }
        int capacity = Math.Min(4096, maximumBytes);
        if (file.CanSeek)
        {
            long length;
            try { length = file.Length; }
            catch (IOException) { length = 0; }
            catch (NotSupportedException) { length = 0; }
            if (length > 0)
            {
                // Bound speculative allocation even when a caller raises BytesMax.
                // One spare byte lets a stable short file report EOF without a resize.
                int hintLimit = Math.Min(maximumBytes, MagicOptions.Default.BytesMax);
                capacity = length >= hintLimit ? hintLimit : (int)length + 1;
            }
        }

        byte[] bytes = new byte[capacity];
        int used = 0;
        while (used < maximumBytes)
        {
            if (used == bytes.Length)
            {
                Array.Resize(ref bytes, (int)Math.Min(maximumBytes, 2L * used));
            }
            int requested = bytes.Length - used;
            int read = file.Read(bytes, used, requested);
            ValidateReadCount(read, requested);
            if (read == 0) { break; }
            used += read;
        }
        return bytes.AsMemory(0, used);
    }

    internal static async ValueTask<ArraySegment<byte>> ReadPrefixAsync(Stream stream, int maximumBytes, CancellationToken cancellationToken)
    {
        if (maximumBytes == 0) { return ArraySegment<byte>.Empty; }
        // Grow only as data arrives. Keep the owned array and used length so that a
        // fully buffered file can also be used as a seekable view without another copy.
        byte[] bytes = new byte[Math.Min(4096, maximumBytes)];
        int count = 0;
        while (count < maximumBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (count == bytes.Length)
            {
                Array.Resize(ref bytes, (int)Math.Min(maximumBytes, 2L * count));
            }
            int requested = Math.Min(bytes.Length - count, ReadChunkSize);
            int read = await stream.ReadAsync(bytes.AsMemory(count, requested), cancellationToken).ConfigureAwait(false);
            ValidateReadCount(read, requested);
            if (read == 0) { break; }
            count += read;
        }
        return new ArraySegment<byte>(bytes, 0, count);
    }

    private static void ValidateReadCount(int read, int requested)
    {
        if ((uint)read > (uint)requested) { throw new IOException("The stream returned an invalid read count."); }
    }

    /// <summary>Gets the front buffer (<c>fbuf</c>/<c>flen</c>).</summary>
    public ReadOnlyMemory<byte> FrontBuffer { get; }

    /// <summary>Gets whether this buffer is backed by a stream (<c>fd != -1</c>).</summary>
    public bool HasStream => _stream is not null;

    /// <summary>Gets the end-of-stream buffer (<c>ebuf</c>/<c>elen</c>) after <see cref="FillEndBuffer"/>.</summary>
    public ReadOnlyMemory<byte> EndBuffer => _endBuffer is null ? ReadOnlyMemory<byte>.Empty : _endBuffer;

    /// <summary>Gets the starting offset in the stream of <see cref="EndBuffer"/> (<c>eoff</c>).</summary>
    public long EndOffset { get; private set; }

    /// <summary>
    /// Lazily fills <see cref="EndBuffer"/> from the end of the stream if backed by a seekable stream.
    /// Port of <c>buffer_fill</c> (src/buffer.c:62-99).
    /// </summary>
    /// <returns><see langword="true"/> on success (or when in-memory); <see langword="false"/> on error.</returns>
    public bool FillEndBuffer()
    {
        if (_endState != 0)
        {
            return _endState > 0;
        }

        // Nothing to refill, everything is in memory (b->fd == -1)
        if (_stream is null)
        {
            _endState = 1;
            return true;
        }

        if (!_stream.CanSeek)
        {
            _endState = -1;
            return false;
        }

        long streamLength = _stream.Length;
        int elen = (int)Math.Min(streamLength, FrontBuffer.Length);
        if (elen == 0)
        {
            _endBuffer = null;
            _endState = 1;
            return true;
        }

        byte[] buf = new byte[elen];
        long eoff = streamLength - elen;
        long savedPos = _stream.Position;
        try
        {
            _stream.Position = eoff;
            int totalRead = 0;
            while (totalRead < elen)
            {
                int read = _stream.Read(buf, totalRead, elen - totalRead);
                if (read == 0)
                {
                    _endState = -1;
                    return false;
                }
                totalRead += read;
            }
        }
        catch (IOException)
        {
            _endState = -1;
            return false;
        }
        finally
        {
            if (_stream.CanSeek)
            {
                _stream.Position = savedPos;
            }
        }

        EndOffset = eoff;
        _endBuffer = buf;
        _endState = 1;
        return true;
    }

    /// <summary>
    /// Checks whether reading <paramref name="length"/> bytes at <paramref name="offset"/>
    /// in a buffer of <paramref name="bufferLength"/> bytes is out of bounds.
    /// Port of <c>offset_oob</c> (src/softmagic.c:113-121).
    /// </summary>
    public static bool OffsetOutOfBounds(long bufferLength, long offset, long length)
    {
        if (offset < 0 || bufferLength < 0 || length < 0)
        {
            return true;
        }

        if ((ulong)offset > (ulong)bufferLength)
        {
            return true;
        }

        return (ulong)length > (ulong)bufferLength - (ulong)offset;
    }
}
