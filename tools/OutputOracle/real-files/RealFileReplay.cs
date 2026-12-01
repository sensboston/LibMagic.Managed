// Compare Magic.Identify(span) to FILE5_48 magic_buffer, never to a filename or a managed baseline.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LibMagic.Managed.OutputOracle;

internal static class RealFileReplay
{
    internal readonly record struct Summary(int Files, int Comparisons, int OutputDifferences, int MissingEmitters, int MetadataDifferences)
    {
        public bool Matches => OutputDifferences == 0 && MissingEmitters == 0 && MetadataDifferences == 0;
    }

    public static Summary Run(string tables, string inputDirectory, TextWriter deltas)
    {
        var inputs = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var onDisk = Directory.EnumerateFileSystemEntries(inputDirectory).Select(path => Path.GetFileName(path)).ToHashSet(StringComparer.Ordinal);
        foreach (string[] row in Rows(tables, "manifest.tsv", "id\trepo\tcommit\tpath\tbytes\tsha256\tcredit\tterms"))
        {
            string id = row[0];
            if (!onDisk.Remove(id)) { throw new InvalidDataException("Missing or duplicate fixture: " + id); }
            byte[] bytes = File.ReadAllBytes(Path.Combine(inputDirectory, id));
            if (bytes.Length != int.Parse(row[4], CultureInfo.InvariantCulture) ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), row[5], StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("Size or SHA-256 mismatch: " + id);
            }
            inputs.Add(id, bytes);
        }
        if (inputs.Count == 0) { throw new InvalidDataException("Empty real-file manifest"); }
        if (onDisk.Count != 0) { throw new InvalidDataException("Unlisted fixtures: " + string.Join(", ", onDisk)); }

        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            return Compare(tables, inputs, deltas);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    private static Summary Compare(string tables, Dictionary<string, byte[]> inputs, TextWriter deltas)
    {
        MagicFlags[] basic = [MagicFlags.None, MagicFlags.MimeType, MagicFlags.MimeEncoding, MagicFlags.Mime, MagicFlags.Extension, MagicFlags.Apple];
        MagicFlags[] extras = [MagicFlags.None, MagicFlags.Continue, MagicFlags.Continue | MagicFlags.Raw];
        var modes = (from mode in basic from extra in extras select mode | extra).ToHashSet();
        modes.Add(MagicFlags.Mime | MagicFlags.NoCheckEncoding);
        modes.Add(MagicFlags.MimeEncoding | MagicFlags.NoCheckEncoding);
        var pending = (from id in inputs.Keys from mode in modes select (id, mode)).ToHashSet();
        int total = pending.Count, different = 0, missingEmitters = 0, metadataDifferences = 0;
        var magic = new Magic(MagicDatabase.Default, options: new MagicOptions { TimeZone = TimeZoneInfo.Utc });
        deltas.WriteLine("id\tflags\tdifference\tnative\tmanaged");
        foreach (string[] row in Rows(tables, "native.tsv", "id\tflags\tnativeHex\temitters"))
        {
            var flags = (MagicFlags)int.Parse(row[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (!pending.Remove((row[0], flags))) { throw new InvalidDataException("Unexpected or duplicate oracle row: " + row[0] + "/" + row[1]); }
            MagicResult result = magic.WithFlags(flags).Identify(inputs[row[0]]);
            string expected = Encoding.Latin1.GetString(Convert.FromHexString(row[2]));
            foreach (var (kind, native, managed) in PublicResultChecks.Differences(expected, result, flags, row[3]))
            {
                switch (kind)
                {
                    case "output": different++; break;
                    case "emitter": missingEmitters++; break;
                    case "metadata": metadataDifferences++; break;
                    default: throw new InvalidOperationException("Unknown difference: " + kind);
                }
                deltas.WriteLine($"{row[0]}\t{row[1]}\t{kind}\t{JsonSerializer.Serialize(native)}\t{JsonSerializer.Serialize(managed)}");
            }
        }
        if (pending.Count != 0)
        {
            var (id, flags) = pending.First();
            throw new InvalidDataException($"Missing {pending.Count} oracle row(s), including {id}/0x{(int)flags:x}");
        }
        return new(inputs.Count, total, different, missingEmitters, metadataDifferences);
    }

    private static IEnumerable<string[]> Rows(string directory, string name, string header)
    {
        using var reader = File.OpenText(Path.Combine(directory, name));
        if (reader.ReadLine() != header) { throw new InvalidDataException("Unexpected header: " + name); }
        int columns = header.Split('\t').Length;
        while (reader.ReadLine() is string line)
        {
            string[] row = line.Split('\t');
            if (row.Length != columns) { throw new InvalidDataException("Wrong number of columns in " + name + ": " + line); }
            yield return row;
        }
    }
}
