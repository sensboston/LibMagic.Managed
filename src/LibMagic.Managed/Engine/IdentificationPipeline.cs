// Upstream: src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_buffer(), trim_separator(), checkdone(), and simple fallback output.

using LibMagic.Managed.Builtins;
using LibMagic.Managed.Builtins.Cdf;
using LibMagic.Managed.Builtins.Elf;
using LibMagic.Managed.Compression;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Orchestrates upstream <c>file_buffer()</c> (<c>src/funcs.c:344-509</c>): short-file
/// bypasses, top-level encoding detection, built-in format analyzers, <c>BINTEST</c>
/// soft magic, <c>ascmagic</c> (<c>TEXTTEST</c> + text property formatting), fallback
/// formatting, and MIME charset attachment.
/// </summary>
internal sealed class IdentificationPipeline
{
    private readonly SoftMagicEngine _softMagic;

    public IdentificationPipeline(MagicDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _softMagic = new SoftMagicEngine(database);
    }

    public MagicResult Identify(
        ReadOnlySpan<byte> input,
        MagicFlags flags,
        bool executable,
        MagicOptions options,
        Stream? stream = null,
        ReadOnlySpan<byte> fullSpan = default) =>
        IdentifyCore(input, flags, executable, options, stream, fullSpan, ownedPrefix: null);

    // The used slice is the sole source of both the span and the owning memory.
    // Keep the file available independently for absolute reads beyond that slice.
    internal MagicResult IdentifyFilePrefix(ReadOnlyMemory<byte> prefix, MagicFlags flags, bool executable,
        MagicOptions options, Stream file) =>
        IdentifyCore(prefix.Span, flags, executable, options, file, fullSpan: default, ownedPrefix: prefix);

    private MagicResult IdentifyCore(ReadOnlySpan<byte> input, MagicFlags flags, bool executable,
        MagicOptions options, Stream? stream, ReadOnlySpan<byte> fullSpan, ReadOnlyMemory<byte>? ownedPrefix)
    {
        TimeZoneInfo effectiveTimeZone = options.TimeZone ?? ValueFormatter.ResolveDefaultTimeZone();
        var output = new OutputBuffer();
        var metadata = new SoftMagicEngine.ResultMetadata();
        var matchedRules = new List<string>();
        int m = 0;
        string defaultDescription = "data";
        string? encodingCode = null;
        string codeMime = "binary";
        bool looksText = false;

        // Short-file bypasses (src/funcs.c:360-365).
        if (input.Length == 0)
        {
            defaultDescription = "empty";
            goto SimpleFallback;
        }

        if (input.Length == 1)
        {
            defaultDescription = "very short file (no magic)";
            goto SimpleFallback;
        }

        // Top-level encoding check (src/funcs.c:368-371).
        if ((flags & MagicFlags.NoCheckEncoding) == 0)
        {
            EncodingResult encoding = EncodingDetector.Detect(input, options.EncodingMax, decodeUnicode: false);
            looksText = encoding.LooksText;
            encodingCode = encoding.Code;
            codeMime = encoding.MimeEncoding;
        }

        // file_zmagic() returns via done_encoding, bypassing the outer charset append.
        if ((flags & (MagicFlags.Compress | MagicFlags.NoCheckCompress)) == MagicFlags.Compress &&
            CompressionHandler.Identify(this, input, flags, options) is { } compressed)
        {
            return compressed;
        }

        Stream? seekableStream = stream is { CanSeek: true } ? stream : null;
        var state = new SoftMagicEngine.MatchState(
            output,
            metadata,
            matchedRules,
            flags,
            executable,
            options.RegexMax,
            options.IndirMax,
            options.NameMax,
            effectiveTimeZone);

        // Built-in detector pipeline order (src/funcs.c:373-465):
        // Apptype -> Compress -> Tar -> Json -> Csv ->
        // Simh -> Cdf -> Elf.
        // Each enabled stage assigns `m` directly (matching C `m = file_is_*(...)`), so under
        // MAGIC_CONTINUE a later non-matching pass resets `m = 0` and triggers simple fallback.

        // Check if we have a tar file (src/funcs.c:395-404).
        if ((flags & MagicFlags.NoCheckTar) == 0)
        {
            m = TarDetector.Detect(input, state);
            if (m == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "TAR detection failed.");
            }

            if (m != 0 && CheckDone(output, flags))
            {
                goto Done;
            }
        }

        // Check if we have a JSON file (src/funcs.c:406-414).
        if ((flags & MagicFlags.NoCheckJson) == 0)
        {
            m = JsonDetector.Detect(input, state);
            if (m == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "JSON detection failed.");
            }

            if (m != 0 && CheckDone(output, flags))
            {
                goto Done;
            }
        }

        // Check if we have a CSV file (src/funcs.c:416-424).
        if ((flags & MagicFlags.NoCheckCsv) == 0)
        {
            m = CsvDetector.Detect(input, looksText, encodingCode, state);
            if (m == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "CSV detection failed.");
            }

            if (m != 0 && CheckDone(output, flags))
            {
                goto Done;
            }
        }

        // Check if we have a SIMH tape file (src/funcs.c:426-434).
        if ((flags & MagicFlags.NoCheckSimh) == 0)
        {
            m = SimhDetector.Detect(input, state);
            if (m == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "SIMH detection failed.");
            }

            if (m != 0 && CheckDone(output, flags))
            {
                goto Done;
            }
        }

        // Check if we have a CDF / OLE2 compound document (src/funcs.c:436-442).
        if ((flags & MagicFlags.NoCheckCdf) == 0)
        {
            ReadOnlySpan<byte> cdfSpan = fullSpan.Length >= input.Length ? fullSpan : input;
            m = CdfAnalyzer.TryCdf(cdfSpan, seekableStream, state);
            if (m == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "CDF detection failed.");
            }

            if (m != 0 && CheckDone(output, flags))
            {
                goto Done;
            }
        }

        // Built-in ELF inspector (src/funcs.c:444-478): stash output before BINTEST and
        // append only when softmagic returns 1. magic_buffer has fd == -1 and
        // must not run readelf; streams and files retain descriptor semantics.
        string? elfOutput = null;
        if ((flags & MagicFlags.NoCheckElf) == 0 && input.Length > 5 && stream is not null)
        {
            output.PushBuffer();
            ReadOnlySpan<byte> elfSpan = fullSpan.Length >= input.Length ? fullSpan : input;
            var elfReader = new ElfDataReader(elfSpan, seekableStream);
            int elfRv = ElfAnalyzer.TryElf(
                input,
                elfReader,
                state,
                options.ElfPhNumMax,
                options.ElfShNumMax,
                options.ElfNotesMax,
                options.ElfShSizeMax);
            string captured = output.PopBuffer();
            if (elfRv == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "ELF inspection failed.");
            }

            elfOutput = captured;
        }

        // Try soft magic BINTEST (src/funcs.c:468-480).
        if ((flags & MagicFlags.NoCheckSoft) == 0)
        {
            // A file prefix is already owned for the duration of this call. Only a
            // borrowed span needs a copy, and only after reaching BINTEST.
            var rootBuffer = new InputBuffer(ownedPrefix ?? input.ToArray(), seekableStream);
            m = _softMagic.FileSoftMagic(rootBuffer, RuleFlags.BinTest, looksText, state);
            if (m == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "Soft magic evaluation failed.");
            }

            if (m == 1 && !string.IsNullOrEmpty(elfOutput))
            {
                output.Append(elfOutput);
            }

            if (m != 0 && CheckDone(output, flags))
            {
                goto Done;
            }
        }

        // Try ASCII / Unicode text and TEXTTEST soft magic (src/funcs.c:483-491).
        if ((flags & MagicFlags.NoCheckText) == 0)
        {
            m = AscMagicAnalyzer.Analyze(_softMagic, input, options.EncodingMax, looksText, state);
            if (m == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "ASCII magic evaluation failed.");
            }

            if (m != 0)
            {
                goto Done;
            }
        }

    SimpleFallback:
        if (m == 0)
        {
            EmitFallback(output, defaultDescription, input.Length, flags, metadata);
        }

    Done:
        output.TrimTrailingSeparator();

        if ((flags & MagicFlags.MimeEncoding) != 0)
        {
            if ((flags & MagicFlags.MimeType) != 0)
            {
                output.Append("; charset=");
            }

            output.Append(codeMime);
        }

        return new MagicResult(
            output.Contents,
            metadata.MimeType,
            codeMime,
            ParseExtensions(metadata.Extensions),
            metadata.AppleType,
            matchedRules);
    }

    // Evaluates only BINTEST + TEXTTEST soft-magic passes without file_ascmagic(),
    // used by SearchRegexOracleTests (which records file_softmagic() outputs directly).
    internal MagicResult IdentifySoftMagicOnly(ReadOnlySpan<byte> input)
    {
        TimeZoneInfo effectiveTimeZone = ValueFormatter.ResolveDefaultTimeZone();
        var output = new OutputBuffer();
        var metadata = new SoftMagicEngine.ResultMetadata();
        var matchedRules = new List<string>();
        bool matched = false;
        string codeMime = "binary";
        bool looksText = false;

        if (input.Length > 1)
        {
            EncodingResult encoding = EncodingDetector.Detect(input, encodingMax: 64 * 1024, decodeUnicode: false);
            looksText = encoding.LooksText;
            codeMime = encoding.MimeEncoding;

            var rootBuffer = new InputBuffer(input.ToArray());
            var state = new SoftMagicEngine.MatchState(
                output,
                metadata,
                matchedRules,
                MagicFlags.None,
                executable: false,
                regexMax: 8192,
                indirMax: 50,
                nameMax: 150,
                effectiveTimeZone);

            int binResult = _softMagic.FileSoftMagic(rootBuffer, RuleFlags.BinTest, looksText, state);
            if (binResult == -1)
            {
                throw new InvalidOperationException(state.ErrorMessage ?? "Soft magic evaluation failed.");
            }

            matched = binResult != 0;

            if (looksText && !matched)
            {
                int textResult = _softMagic.FileSoftMagic(rootBuffer, RuleFlags.TextTest, looksText, state);
                if (textResult == -1)
                {
                    throw new InvalidOperationException(state.ErrorMessage ?? "Soft magic evaluation failed.");
                }

                matched = textResult != 0;
            }
        }

        if (!matched)
        {
            string fallback = input.Length switch
            {
                0 => "empty",
                1 => "very short file (no magic)",
                _ => "data",
            };
            output.Append(fallback);
        }

        return new MagicResult(
            output.Contents,
            metadata.MimeType,
            codeMime,
            ParseExtensions(metadata.Extensions),
            metadata.AppleType,
            matchedRules);
    }

    // Port of checkdone() (src/funcs.c:320-327).
    private static bool CheckDone(OutputBuffer output, MagicFlags flags)
    {
        if ((flags & MagicFlags.Continue) == 0)
        {
            return true;
        }

        output.Append("\n- ");
        return false;
    }

    // Port of simple fallback block in file_buffer() (src/funcs.c:493-500).
    private static void EmitFallback(
        OutputBuffer output,
        string defaultDescription,
        int byteCount,
        MagicFlags flags,
        SoftMagicEngine.ResultMetadata metadata)
    {
        if ((flags & MagicFlags.Mime) != 0)
        {
            if ((flags & MagicFlags.MimeType) != 0)
            {
                string fallbackMime = byteCount == 0 ? "application/x-empty" : "application/octet-stream";
                metadata.MimeType ??= fallbackMime;
                output.Append(fallbackMime);
            }

            return;
        }

        if ((flags & MagicFlags.Apple) != 0)
        {
            const string fallbackApple = "UNKNUNKN";
            metadata.AppleType ??= fallbackApple;
            output.Append(fallbackApple);
            return;
        }

        if ((flags & MagicFlags.Extension) != 0)
        {
            output.Append("???");
            return;
        }

        output.Append(defaultDescription);
    }

    private static string[] ParseExtensions(string? extensions)
    {
        if (string.IsNullOrEmpty(extensions))
        {
            return Array.Empty<string>();
        }

        return extensions.Split(
            ['/', ','],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
