// Upstream: src/compress.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// file_zmagic(), uncompressgzipped(), uncompresszlib(), format_decompression_error().
using System.Buffers.Binary;
using System.IO.Compression;

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Compression;

internal static class CompressionHandler
{
    // The caller has already checked the two flags and the short-file fast paths.
    internal static MagicResult? Identify(IdentificationPipeline pipeline, ReadOnlySpan<byte> input,
        MagicFlags flags, MagicOptions options)
    {
        MagicCompressionFormat format = options.CompressionFormat == MagicCompressionFormat.Auto
            ? Detect(input) : options.CompressionFormat;
        if (format == MagicCompressionFormat.Auto) { return null; }

        IDecompressor? adapter = options.GetDecompressor(format);
        if (adapter is null && MagicOptions.IsOptionalFormat(format)) { return null; }

        byte[] payload = [];
        string? error = (flags & MagicFlags.NoCompressFork) != 0
            ? "Fork is required to uncompress, but disabled"
            : Decode(format, adapter, input, options.BytesMax, out payload);

        // Both file_buffer calls use fd=-1, st=NULL and clear MAGIC_COMPRESS. No
        // outer stream, execute bits, or trailing bytes of the original file may leak
        // into either recursive pass. Native only calls file_tryelf when fd != -1.
        MagicFlags inspect = (flags & ~MagicFlags.Compress) | MagicFlags.NoCheckElf;
        MagicResult inner = error is null
            ? pipeline.Identify(payload, inspect, executable: false, options)
            : ErrorResult(format, error, flags);
        MagicFlags mime = flags & MagicFlags.Mime;
        if ((flags & MagicFlags.CompressTransp) != 0 || mime is MagicFlags.MimeType or MagicFlags.MimeEncoding)
        {
            return inner;
        }

        MagicResult outer = pipeline.Identify(input, inspect, executable: false, options);
        string description = mime == MagicFlags.Mime
            ? inner.Description + " compressed-encoding=" + outer.Description
            : inner.Description + " (" + outer.Description + ")";
        return inner.WithDescription(description);
    }

    private static MagicCompressionFormat Detect(ReadOnlySpan<byte> input)
    {
        if (input[0] == 0x1f && input[1] == 0x8b) { return MagicCompressionFormat.Gzip; }
        // Supported subset of compr[], in upstream order. No speculative decodes.
        if (input.StartsWith("BZh"u8)) { return MagicCompressionFormat.Bzip2; }
        if (input.StartsWith("LZIP"u8)) { return MagicCompressionFormat.Lzip; }
        ReadOnlySpan<byte> xz = [0xfd, 0x37, 0x7a, 0x58, 0x5a, 0x00];
        if (input.StartsWith(xz)) { return MagicCompressionFormat.Xz; }
        ReadOnlySpan<byte> zstd = [0x28, 0xb5, 0x2f, 0xfd];
        if (input.StartsWith(zstd)) { return MagicCompressionFormat.Zstd; }
        if (input.Length >= 13 && input[0] == 0x5d && input[1] == 0 && input[2] == 0 && input[12] is 0 or 0xff)
        {
            return MagicCompressionFormat.Lzma;
        }
        return IsZlib(input) ? MagicCompressionFormat.Zlib : MagicCompressionFormat.Auto;
    }

    // zlibcmp(): DEFLATE, CINFO <= 7, two-byte RFC 1950 header divisible by 31.
    private static bool IsZlib(ReadOnlySpan<byte> input) =>
        (input[0] & 0x8f) == 8 && BinaryPrimitives.ReadUInt16BigEndian(input) % 31 == 0;

    private static string? Decode(MagicCompressionFormat format, IDecompressor? adapter, ReadOnlySpan<byte> input,
        int limit, out byte[] payload)
    {
        payload = [];
        if (format == MagicCompressionFormat.Gzip)
        {
            if (input[0] != 0x1f || input[1] != 0x8b) { return "incorrect header check"; }
            int start = GzipDataStart(input);
            if (start < 0) { return "File too short"; }
            input = input[start..];
        }
        else if (format == MagicCompressionFormat.Zlib)
        {
            if (!IsZlib(input)) { return "incorrect header check"; }
            if ((input[1] & 0x20) != 0 && input.Length >= 6) { return "need dictionary"; }
        }

        // The caller supplied a bounded input prefix. Read decoded bytes on demand;
        // never trust a size from a header/trailer and never CopyTo an unbounded sink.
        using var source = new MemoryStream(input.ToArray(), writable: false);
        try
        {
            using Stream decoder = format switch
            {
                MagicCompressionFormat.Zlib => new ZLibStream(source, CompressionMode.Decompress),
                MagicCompressionFormat.Brotli => new BrotliStream(source, CompressionMode.Decompress),
                // FILE5_48 inflates raw data after the gzip header. GZipStream would
                // check the trailer and concatenate members, unlike uncompressgzipped.
                MagicCompressionFormat.RawDeflate or MagicCompressionFormat.Gzip => new DeflateStream(source, CompressionMode.Decompress),
                _ => adapter!.OpenRead(source, limit),
            };
            if (decoder is null || !decoder.CanRead)
            {
                throw new InvalidOperationException("The decompressor must return a readable stream.");
            }
            payload = InputBuffer.ReadPrefix(decoder, limit);
            return null;
        }
        catch (InvalidDataException)
        {
            // System.IO.Compression does not expose z_stream.msg. Preserve the
            // unambiguous first-block diagnostic; never use a localized BCL message.
            int block = format == MagicCompressionFormat.Zlib ? 2 : 0;
            return adapter is null && format != MagicCompressionFormat.Brotli && input.Length > block && (input[block] & 6) == 6
                ? "invalid block type" : "data error";
        }
        catch (InvalidOperationException) when (format == MagicCompressionFormat.Brotli)
        {
            // BrotliStream also reports invalid compressed data with this exception on .NET 8.
            return "data error";
        }
    }

    private static int GzipDataStart(ReadOnlySpan<byte> input)
    {
        if (input.Length <= 10) { return -1; }
        byte flags = input[3];
        ReadOnlySpan<byte> tail = input[10..];
        if ((flags & 4) != 0) // FEXTRA
        {
            if (tail.Length < 2) { return -1; }
            int skip = 2 + BinaryPrimitives.ReadUInt16LittleEndian(tail);
            if (skip > tail.Length) { return -1; }
            tail = tail[skip..];
        }

        if ((flags & 8) != 0 && !SkipCString(ref tail)) { return -1; } // FNAME
        if ((flags & 16) != 0 && !SkipCString(ref tail)) { return -1; } // FCOMMENT
        int crcSize = (flags & 2) != 0 ? 2 : 0; // FHCRC
        return tail.Length <= crcSize ? -1 : input.Length - tail.Length + crcSize;
    }

    private static bool SkipCString(ref ReadOnlySpan<byte> bytes)
    {
        int nul = bytes.IndexOf((byte)0);
        if (nul < 0) { return false; }
        bytes = bytes[(nul + 1)..];
        return true;
    }

    private static MagicResult ErrorResult(MagicCompressionFormat format, string reason, MagicFlags flags)
    {
        // methodname() uses the built-in decoder names, not external program names.
        string method = format switch
        {
            MagicCompressionFormat.Brotli => "brotli",
            MagicCompressionFormat.Bzip2 => "bzlib",
            MagicCompressionFormat.Xz or MagicCompressionFormat.Lzma => "xzlib",
            MagicCompressionFormat.Lzip => "lzlib",
            MagicCompressionFormat.Zstd => "zstd",
            _ => "zlib",
        };
        string slug = string.Create(reason.Length, reason, static (dest, text) =>
        {
            for (int i = 0; i < text.Length; i++) { dest[i] = char.IsAsciiLetterOrDigit(text[i]) ? text[i] : '-'; }
        });
        string mime = "application/x-decompression-error-" + method + "-" + slug;
        string message = (flags & MagicFlags.Mime) != 0 ? mime : "ERROR:[" + method + ": " + reason + "]";
        return new MagicResult(message, mime, null, [], null, []);
    }
}
