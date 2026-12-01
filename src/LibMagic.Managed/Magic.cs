// Upstream: src/magic.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)

using LibMagic.Managed.Engine;

namespace LibMagic.Managed;

/// <summary>
/// Lightweight file type identifier bound to a <see cref="MagicDatabase"/> and <see cref="MagicFlags"/>.
/// </summary>
/// <remarks>Flags, limits and decoder registrations are fixed at construction. Concurrent
/// calls can share this identifier; each needs its own stream. Caller-supplied decoder
/// factories used concurrently must themselves be thread-safe.</remarks>
public sealed class Magic
{
    /// <summary>Uses the shared embedded database, default limits and description mode.</summary>
    public Magic() : this(MagicDatabase.Default) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="Magic"/> class.
    /// </summary>
    /// <param name="database">Compiled magic database to query.</param>
    /// <param name="flags">Identification flags.</param>
    /// <param name="options">Optional identification settings and parameter limits.</param>
    public Magic(MagicDatabase database, MagicFlags flags = MagicFlags.None, MagicOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        Database = database;
        Flags = flags;
        Options = options ?? MagicOptions.Default;
    }

    /// <summary>Gets the database used by this identifier.</summary>
    public MagicDatabase Database { get; }

    /// <summary>Gets the active identification flags.</summary>
    public MagicFlags Flags { get; }

    /// <summary>Gets the settings and parameter limits configured for this identifier.</summary>
    public MagicOptions Options { get; }

    /// <summary>Uses the same database and options with the specified flags, without changing this identifier.</summary>
    public Magic WithFlags(MagicFlags flags) => flags == Flags ? this : new Magic(Database, flags, Options);

    /// <summary>
    /// Identifies the content of an in-memory byte span, like native magic_buffer.
    /// ELF details requiring a descriptor are available through the stream and file APIs.
    /// </summary>
    /// <param name="buffer">Bytes to inspect.</param>
    /// <returns>The identification result.</returns>
    public MagicResult Identify(ReadOnlySpan<byte> buffer)
    {
        int bytesToUse = Math.Min(buffer.Length, Options.BytesMax);
        return IdentifyBuffer(buffer[..bytesToUse], fullSpan: buffer);
    }

    /// <summary>
    /// Identifies the content of a stream. A seekable stream is restored to its original
    /// position; a non-seekable stream is consumed up to <see cref="MagicOptions.BytesMax"/> bytes.
    /// </summary>
    /// <param name="stream">Readable stream to inspect.</param>
    /// <returns>The identification result.</returns>
    public MagicResult Identify(Stream stream)
    {
        ValidateReadable(stream);
        byte[] bytes = ReadLimited(stream, Options.BytesMax);
        return IdentifyBuffer(bytes, stream: stream);
    }

    /// <summary>Asynchronously reads a bounded prefix from the current position, then identifies it.</summary>
    /// <remarks>Leaves the stream open and restores a seekable stream's position. On a non-seekable
    /// stream all caller I/O is asynchronous. On seekable input the matcher can additionally use
    /// synchronous absolute reads for EOF rules and ELF/CDF details, as in <see cref="Identify(Stream)"/>.
    /// Cancellation applies to prefix acquisition; rule evaluation is synchronous.</remarks>
    /// <param name="stream">The caller's readable stream, not used concurrently.</param>
    /// <param name="cancellationToken">Cancellation for the asynchronous input reads.</param>
    public Task<MagicResult> IdentifyAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ValidateReadable(stream);
        return IdentifyStreamAsync(stream, cancellationToken);
    }

    private async Task<MagicResult> IdentifyStreamAsync(Stream stream, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Options.BytesMax == 0) { return IdentifyBuffer(ReadOnlySpan<byte>.Empty); }
        long? position = stream.CanSeek ? stream.Position : null;
        ArraySegment<byte> prefix;
        try
        {
            prefix = await InputBuffer.ReadPrefixAsync(stream, Options.BytesMax, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (position is long start) { stream.Position = start; }
        }
        cancellationToken.ThrowIfCancellationRequested();

        // Starting at zero and observing EOF means the entire seekable source is already
        // here. Use a seekable view (not Identify(span)) for the file-backed rule semantics.
        if (position == 0 && prefix.Count < Options.BytesMax)
        {
            using var buffered = new MemoryStream(prefix.Array!, prefix.Offset, prefix.Count, writable: false);
            return IdentifyBuffer(prefix.AsSpan(), stream: buffered);
        }
        return IdentifyBuffer(prefix.AsSpan(), stream: stream);
    }

    private static void ValidateReadable(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead) { throw new ArgumentException("The input stream must be readable.", nameof(stream)); }
    }

    /// <summary>
    /// Identifies a file on disk by path.
    /// </summary>
    /// <param name="filePath">Path to the file.</param>
    /// <returns>The identification result.</returns>
    public MagicResult IdentifyFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A file path is required.", nameof(filePath));
        }

        using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1, // bulk reads go straight into the owned prefix
            FileOptions.SequentialScan);

        ReadOnlyMemory<byte> prefix = InputBuffer.ReadFilePrefix(stream, Options.BytesMax);
        if (stream.CanSeek) { stream.Position = 0; }
        var pipeline = new IdentificationPipeline(Database);
        return FormatResult(pipeline.IdentifyFilePrefix(prefix, Flags, IsExecutable(filePath), Options, stream));
    }

    private MagicResult IdentifyBuffer(
        ReadOnlySpan<byte> bytes,
        Stream? stream = null,
        ReadOnlySpan<byte> fullSpan = default)
    {
        var pipeline = new IdentificationPipeline(Database);
        return FormatResult(pipeline.Identify(bytes, Flags, executable: false, Options, stream, fullSpan));
    }

    // file_getbuffer is applied only on public return, not during recursive evaluation.
    private MagicResult FormatResult(MagicResult result) =>
        result.WithDescription(OutputBuffer.GetBuffer(result.Description, (Flags & MagicFlags.Raw) != 0));

    private static byte[] ReadLimited(Stream stream, int maximumBytes)
    {
        if (maximumBytes == 0) { return []; }
        long? originalPosition = stream.CanSeek ? stream.Position : null;
        try
        {
            return InputBuffer.ReadPrefix(stream, maximumBytes);
        }
        finally
        {
            if (originalPosition is long position)
            {
                stream.Position = position;
            }
        }
    }

    private static bool IsExecutable(string filePath)
    {
        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            UnixFileMode mode = File.GetUnixFileMode(filePath);
            const UnixFileMode executeMask = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            return (mode & executeMask) != 0;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (PlatformNotSupportedException)
        {
            return false;
        }
    }
}
