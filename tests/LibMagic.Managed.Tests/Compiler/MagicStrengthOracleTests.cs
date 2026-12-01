using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

/// <summary>
/// Full-corpus oracle test: native <c>file -l -m magic/Magdir</c> (FILE5_48) prints
/// one <c>Strength = ...</c> record per top-level entry it lists, and this port must
/// reproduce all 3,867 records in the same order with the same strength, description and
/// MIME type. The oracle and the way to regenerate it are documented in
/// <c>TestData/README.md</c>.
/// </summary>
public sealed class MagicStrengthOracleTests
{
    /// <summary>Number of <c>Strength = ...</c> lines native FILE5_48 emits for the corpus.</summary>
    private const int NativeRecordCount = 3867;

    [Fact]
    public void AllTopLevelStrengthsAndSortOrderMatchFileListOutput()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, "Compiler", "TestData", "oracle-file-strength.txt.gz");
        Assert.True(File.Exists(oraclePath), $"Missing committed native oracle: {oraclePath}");

        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        if (magdir is null)
        {
            throw new InvalidOperationException("Magdir corpus not found.");
        }

        var parser = new MagicTextParser();
        var sourceFiles = new Dictionary<MagicRule, string>();
        foreach (string file in Directory.GetFiles(magdir, "*")
            .OrderBy(static file => Path.GetFileName(file), StringComparer.Ordinal))
        {
            int firstNewRule = parser.Rules.Count;
            parser.ParseFile(Path.GetFileName(file), File.ReadAllBytes(file));
            for (int i = firstNewRule; i < parser.Rules.Count; i++)
            {
                sourceFiles.Add(parser.Rules[i], Path.GetFileName(file));
            }
        }

        Assert.Equal(0, parser.ErrorCount);
        parser.PrepareEntries();

        // apprentice_list() (src/apprentice.c:1157-1196) is called once for MAGIC_BINTEST
        // and once for MAGIC_TEXTTEST, in that order, and lists every entry whose flag has
        // the mode bit set (an entry with both bits is listed twice, as upstream does).
        var display = new Dictionary<MagicRule, StrengthRecord>();
        foreach ((int start, int count) in parser.Entries)
        {
            MagicRule root = parser.Rules[start];
            (string description, string mimeType) = GetDisplayFields(parser.Rules, start, count);
            display.Add(root, new StrengthRecord(
                sourceFiles[root],
                MagicStrengthCalculator.FileMagicStrength(root),
                root.LineNumber,
                description,
                mimeType));
        }

        var actual = new List<StrengthRecord>();
        foreach (RuleFlags mode in new[] { RuleFlags.BinTest, RuleFlags.TextTest })
        {
            foreach ((int start, _) in parser.Entries)
            {
                MagicRule root = parser.Rules[start];
                if ((root.Flags & mode) == mode)
                {
                    actual.Add(display[root]);
                }
            }
        }

        var expected = ReadOracle(oraclePath);
        Assert.Equal(NativeRecordCount, expected.Count);

        if (!expected.Select(static record => record.Key)
            .SequenceEqual(actual.Select(static record => record.Key), StringComparer.Ordinal))
        {
            Assert.Fail(FormatDifferences(expected, actual, parser.Rules, display));
        }
    }

    private static List<StrengthRecord> ReadOracle(string oraclePath)
    {
        using FileStream fileStream = File.OpenRead(oraclePath);
        using var gzip = new GZipStream(fileStream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        var expected = new List<StrengthRecord>();
        while (reader.ReadLine() is { } line)
        {
            const string prefix = "Strength = ";
            Assert.StartsWith(prefix, line, StringComparison.Ordinal);
            expected.Add(ParseNativeRecord(line[prefix.Length..]));
        }

        return expected;
    }

    // apprentice_list() picks the first non-empty description and MIME type inside the
    // continuation tree, exactly like GetDisplayFields() below.
    private static (string Description, string MimeType) GetDisplayFields(
        IReadOnlyList<MagicRule> rules,
        int start,
        int count)
    {
        string description = string.Empty;
        string mimeType = string.Empty;
        for (int i = start; i < start + count; i++)
        {
            MagicRule rule = rules[i];
            if (MagicStrengthCalculator.IsEmptyDescription(description) &&
                !MagicStrengthCalculator.IsEmptyDescription(rule.Description))
            {
                description = rule.Description;
            }

            if (mimeType.Length == 0 && rule.MimeType.Length != 0)
            {
                mimeType = rule.MimeType;
            }
        }

        return (description, mimeType);
    }

    // printf("Strength = %3zu@%u: %s [%s]\n", ...) (src/apprentice.c:1190-1194).
    private static StrengthRecord ParseNativeRecord(string line)
    {
        int at = line.IndexOf('@');
        int colon = at < 0 ? -1 : line.IndexOf(": ", at, StringComparison.Ordinal);
        int mimeStart = line.LastIndexOf(" [", StringComparison.Ordinal);
        if (at <= 0 || colon <= at || mimeStart < colon)
        {
            throw new InvalidDataException("Malformed FILE5_48 file -l record: " + line);
        }

        int strength = int.Parse(line.AsSpan(0, at).Trim(), NumberStyles.None, CultureInfo.InvariantCulture);
        uint lineNumber = uint.Parse(line.AsSpan(at + 1, colon - at - 1), NumberStyles.None, CultureInfo.InvariantCulture);
        string description = line[(colon + 2)..mimeStart];
        string mimeType = line[(mimeStart + 2)..^1];
        return new StrengthRecord(string.Empty, strength, lineNumber, description, mimeType);
    }

    private static string FormatDifferences(
        IReadOnlyList<StrengthRecord> expected,
        IReadOnlyList<StrengthRecord> actual,
        IReadOnlyList<MagicRule> rules,
        IReadOnlyDictionary<MagicRule, StrengthRecord> display)
    {
        var differences = new List<string>();
        const int MaxDifferences = 40;

        // Count differences first: they explain a shifted order far better than the
        // position-by-position report.
        var expectedCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (StrengthRecord record in expected)
        {
            expectedCounts.TryGetValue(record.Key, out int count);
            expectedCounts[record.Key] = count + 1;
        }

        var unmatched = new List<StrengthRecord>();
        foreach (StrengthRecord record in actual)
        {
            if (expectedCounts.TryGetValue(record.Key, out int count) && count > 0)
            {
                expectedCounts[record.Key] = count - 1;
            }
            else
            {
                unmatched.Add(record);
            }
        }

        foreach (StrengthRecord record in unmatched.Take(MaxDifferences))
        {
            differences.Add("listed but not in native output: " + record.ToDiagnostic());
        }

        foreach ((string key, int count) in expectedCounts)
        {
            if (count <= 0)
            {
                continue;
            }

            StrengthRecord missing = expected.First(record => string.Equals(record.Key, key, StringComparison.Ordinal));
            MagicRule? candidate = rules.FirstOrDefault(rule =>
                display.TryGetValue(rule, out StrengthRecord? record) &&
                record.Line == missing.Line &&
                record.Description == missing.Description &&
                record.MimeType == missing.MimeType);
            differences.Add(candidate is null
                ? "missing from this port: " + missing.ToDiagnostic()
                : string.Create(CultureInfo.InvariantCulture,
                    $"strength mismatch: native {missing.Key}, this port {display[candidate].Key} (file={display[candidate].File})"));
        }

        int commonLength = Math.Min(expected.Count, actual.Count);
        for (int i = 0; i < commonLength && differences.Count < MaxDifferences; i++)
        {
            if (!string.Equals(expected[i].Key, actual[i].Key, StringComparison.Ordinal))
            {
                differences.Add(string.Create(CultureInfo.InvariantCulture,
                    $"order mismatch #{i + 1}: native {expected[i].ToDiagnostic()}; this port {actual[i].ToDiagnostic()}"));
            }
        }

        var message = new StringBuilder();
        message.Append(CultureInfo.InvariantCulture,
                $"FILE5_48 file -l differs: native={expected.Count}, this port={actual.Count}. Differences (up to {MaxDifferences}):")
            .AppendLine();
        foreach (string difference in differences)
        {
            message.AppendLine(difference);
        }

        return message.ToString();
    }

    private sealed record StrengthRecord(string File, int Strength, uint Line, string Description, string MimeType)
    {
        // Same text as the native record minus the "Strength = " prefix.
        public string Key => string.Create(CultureInfo.InvariantCulture,
            $"{Strength}@{Line}: {Description} [{MimeType}]");

        public string ToDiagnostic() => string.Create(CultureInfo.InvariantCulture,
            $"file={File}, line={Line}, strength={Strength}, desc=[{Description}], mime=[{MimeType}]");
    }
}
