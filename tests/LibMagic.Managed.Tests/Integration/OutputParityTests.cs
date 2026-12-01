// Upstream: src/softmagic.c:handle_annotation, src/funcs.c:file_getbuffer (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;
using LibMagic.Managed.OutputOracle;
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Integration;

public sealed class OutputParityTests
{
    private const string VhdSizeRule = "virtual:51 ";

    private static string DataDir => Path.Combine(AppContext.BaseDirectory, "Integration", "TestData");

    [Fact]
    public void EachStoredAnnotationRendersAsInNativeHandleAnnotation()
    {
        var rules = MagicDatabase.Default.Rules.Where(r => r.MimeType.Length + r.Extensions.Length + r.AppleType.Length != 0)
            .ToDictionary(r => string.Create(CultureInfo.InvariantCulture, $"{r.SourceFile}:{r.LineNumber}"), StringComparer.Ordinal);
        var checkedFields = new HashSet<(string Id, string Kind)>();
        foreach (string[] row in Rows("annotations"))
        {
            Assert.Equal(5, row.Length);
            MagicRule rule = rules[row[0]];
            Assert.Equal(rule.ContinuationLevel, byte.Parse(row[2], CultureInfo.InvariantCulture));
            var buffer = new OutputBuffer();
            Assert.True(SoftMagicFormatter.HandleAnnotation(buffer, rule, firstLine: true, row[1] == "apple",
                row[1] == "ext", row[1] == "mime", executable: false, wantContinue: false), row[0] + "/" + row[1]);
            Assert.Equal(Decode(row[3]), buffer.Contents);
            Assert.True(checkedFields.Add((row[0], row[1])), "Repeated field: " + row[0] + "/" + row[1]);
        }
        Assert.Equal(2095, rules.Count);
        Assert.Equal(2986, checkedFields.Count);
        foreach (var (id, rule) in rules)
        {
            Assert.Equal(rule.MimeType.Length != 0, checkedFields.Contains((id, "mime")));
            Assert.Equal(rule.AppleType.Length != 0, checkedFields.Contains((id, "apple")));
            Assert.Equal(rule.Extensions.Length != 0, checkedFields.Contains((id, "ext")));
        }
    }

    [Fact]
    public void PublicOutputMatchesOracleIncludingTruncatedInputs()
    {
        string upstream = Path.GetFullPath(Path.Combine(MagdirFiles.FindMagdir()!, "..", "..", "tests"));
        var databases = new Dictionary<string, MagicDatabase>(StringComparer.Ordinal)
        {
            ["Magdir"] = MagicDatabase.Default,
            ["trees"] = MagicDatabase.Load(Path.Combine(DataDir, "trees.magic")),
            ["multiple"] = MagicDatabase.Load([Path.Combine(upstream, "multiple-A.magic"), Path.Combine(upstream, "multiple-B.magic")]),
            ["searchbug"] = MagicDatabase.Load(Path.Combine(upstream, "searchbug.magic")),
            ["regex-eol"] = MagicDatabase.Load(Path.Combine(upstream, "regex-eol.magic")),
        };
        var options = new MagicOptions { TimeZone = TimeZoneInfo.Utc };
        var inputs = Rows("cases").ToDictionary(r => r[0], r => (
            Magic: new Magic(databases[r[1]], options: options),
            Bytes: r[2][0] == '@' ? File.ReadAllBytes(Path.Combine(upstream, r[2][1..])) : Convert.FromHexString(r[2].AsSpan(1))), StringComparer.Ordinal);
        var checkedModes = new HashSet<(string Id, MagicFlags Flags)>();
        var failures = new List<string>();
        foreach (string[] row in Rows("outputs"))
        {
            Assert.Equal(4, row.Length);
            var flags = (MagicFlags)int.Parse(row[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            Assert.True(checkedModes.Add((row[0], flags)), "Repeated case: " + row[0] + "/" + row[1]);
            var (magic, bytes) = inputs[row[0]];
            MagicResult result;
            try
            {
                result = magic.WithFlags(flags).Identify(bytes);
            }
            catch (InvalidOperationException ex)
            {
                failures.Add($"{row[0]} 0x{row[1]} native={row[3]}: {ex.Message}");
                continue;
            }
            string expected = Decode(row[2]);
            if (row[0] == "sample/vhd-footer" && flags == MagicFlags.None)
            {
                Assert.Equal(512, bytes.Length);
                Assert.Equal(5368709120UL, BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(48)));
                Assert.Contains(", 5368709120 bytes", expected, StringComparison.Ordinal);
                Assert.Contains(result.MatchedRules, static r => r.StartsWith(VhdSizeRule, StringComparison.Ordinal));
            }
            foreach (var (kind, native, managed) in PublicResultChecks.Differences(expected, result, flags, row[3]))
            {
                string lastRule = result.MatchedRules.Count == 0 ? "-" : result.MatchedRules[^1];
                failures.Add($"{row[0]} 0x{row[1]} native={row[3]} managed-last={lastRule}: {kind} expected [{Visible(native)}], got [{Visible(managed ?? "(null)")}]");
                break;
            }
        }
        Assert.Equal(218, inputs.Count);
        Assert.Equal(4378, checkedModes.Count);
        Assert.Contains(("sample/vhd-footer", MagicFlags.None), checkedModes);
        Assert.True(failures.Count == 0, $"{failures.Count} output mismatches:\n" + string.Join('\n', failures));
    }

    private static string Visible(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);

    private static string Decode(string hex) => Encoding.Latin1.GetString(Convert.FromHexString(hex));

    private static IEnumerable<string[]> Rows(string table)
    {
        using var file = File.OpenRead(Path.Combine(DataDir, table + ".tsv.gz"));
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.ASCII);
        while (reader.ReadLine() is string line) { yield return line.Split('\t'); }
    }
}
