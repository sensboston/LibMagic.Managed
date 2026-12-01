// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Shared by runtime text loading and the build-time compiler.

namespace LibMagic.Managed.Compiler;

internal static class MagicTextLoader
{
    private static readonly byte[] Utf8Preamble = [0xEF, 0xBB, 0xBF];

    internal static MagicTextParser Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The magic database stream must be readable.", nameof(stream));
        }

        using var contents = new MemoryStream();
        stream.CopyTo(contents);
        byte[] bytes = contents.ToArray();
        var parser = new MagicTextParser();
        ParseTextFile(parser, "<stream>", bytes);
        return Prepare(parser);
    }

    internal static MagicTextParser Load(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        string[] pathList = paths.ToArray();
        if (pathList.Length == 0)
        {
            throw new ArgumentException("At least one magic database path is required.", nameof(paths));
        }

        var parser = new MagicTextParser();
        foreach (string? path in pathList)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Magic database paths cannot be empty.", nameof(paths));
            }

            if (Directory.Exists(path))
            {
                IEnumerable<string> files = Directory.EnumerateFiles(path, "*", SearchOption.TopDirectoryOnly)
                    .Where(file => !Path.GetFileName(file).StartsWith('.'))
                    .OrderBy(static file => Path.GetFileName(file), StringComparer.Ordinal);

                foreach (string file in files)
                {
                    if (IsCompiledMagicFile(file) || IsLmdbFile(file))
                    {
                        continue;
                    }

                    // The filename is part of the rule (including the hidden suffix of an
                    // empty description) and even breaks strength ties. Never bake in a checkout path.
                    ParseTextFile(parser, Path.GetFileName(file), File.ReadAllBytes(file));
                }

                continue;
            }

            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Magic database path was not found.", path);
            }

            if (IsCompiledMagicFile(path))
            {
                throw new NotSupportedException(
                    "Compiled upstream .mgc databases are not supported yet. Load a text magic file or Magdir directory instead.");
            }

            if (IsLmdbFile(path))
            {
                throw new NotSupportedException("Pass a single LMDB path to MagicDatabase.Load or use LoadCompiled(Stream).");
            }

            ParseTextFile(parser, Path.GetFileName(path), File.ReadAllBytes(path));
        }

        return Prepare(parser);
    }

    internal static bool IsLmdbFile(string path) =>
        string.Equals(Path.GetExtension(path), ".lmdb", StringComparison.OrdinalIgnoreCase);

    private static bool IsCompiledMagicFile(string path) =>
        string.Equals(Path.GetExtension(path), ".mgc", StringComparison.OrdinalIgnoreCase);

    private static void ParseTextFile(MagicTextParser parser, string fileName, byte[] bytes)
    {
        ReadOnlySpan<byte> contents = bytes;
        if (contents.StartsWith(Utf8Preamble))
        {
            contents = contents[Utf8Preamble.Length..];
        }

        // Upstream's compiled database starts with a native version word rather than a
        // printable magic(5) line. Reject a binary stream explicitly instead of
        // returning a confusing parser error for its embedded NUL bytes.
        if (contents.Length >= 4 && contents[0] is >= 1 and <= 0x7F &&
            contents[1] == 0 && contents[2] == 0 && contents[3] == 0)
        {
            throw new NotSupportedException(
                "Only text magic databases are supported. Compiled upstream .mgc databases are not supported yet.");
        }

        parser.ParseFile(fileName, contents);
    }

    private static MagicTextParser Prepare(MagicTextParser parser)
    {
        if (parser.ErrorCount != 0)
        {
            string diagnostics = string.Join(
                Environment.NewLine,
                parser.Diagnostics
                    .Where(diagnostic => diagnostic.Severity == MagicDiagnosticSeverity.Error)
                    .Select(diagnostic => string.Create(
                        System.Globalization.CultureInfo.InvariantCulture,
                        $"{diagnostic.FileName}: {diagnostic}")));

            throw new InvalidDataException("The magic database contains parse errors:" + Environment.NewLine + diagnostics);
        }

        parser.PrepareEntries();
        return parser;
    }
}
