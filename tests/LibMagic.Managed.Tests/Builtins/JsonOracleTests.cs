// Upstream: src/is_json.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Oracle and metadata tests for RFC 7159/8259 JSON and NDJSON detection.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace LibMagic.Managed.Tests.Builtins;

public sealed class JsonOracleTests
{
    private const string OracleRelativePath = "Builtins/TestData/JsonOracle.tsv.gz";

    [Fact]
    public void AllJsonAndNdjsonCasesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        using var emptyMagic = new MemoryStream(Array.Empty<byte>(), writable: false);
        MagicDatabase db = MagicDatabase.Load(emptyMagic);

        int totalCases = 0;
        var failures = new List<string>();

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split('\t');
            Assert.Equal(4, parts.Length);

            string label = parts[0];
            var flags = (MagicFlags)int.Parse(parts[1], CultureInfo.InvariantCulture);
            byte[] inputBytes = Convert.FromHexString(parts[2]);
            string expected = Encoding.Latin1.GetString(Convert.FromHexString(parts[3]));

            MagicResult result = new Magic(db, flags).IdentifyStageOutput(inputBytes);
            string actual = result.Description;
            totalCases++;

            if (!string.Equals(actual, expected, StringComparison.Ordinal) && failures.Count < 25)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{label} (flags=0x{(uint)flags:X}): expected '{expected}', actual '{actual}'"));
            }
        }

        Assert.True(totalCases >= 70, $"Expected at least 70 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void JsonPopulatesStructuredMimeTypeForJsonAndNdjson()
    {
        using var emptyMagic = new MemoryStream(Array.Empty<byte>(), writable: false);
        MagicDatabase db = MagicDatabase.Load(emptyMagic);
        var magic = new Magic(db);

        MagicResult json = magic.Identify("{\"ok\":true}\n"u8);
        Assert.Equal("JSON text data", json.Description);
        Assert.Equal("application/json", json.MimeType);
        Assert.Equal("us-ascii", json.MimeEncoding);

        MagicResult ndjson = magic.Identify("{\"a\":1}\n{\"b\":2}\n"u8);
        Assert.Equal("New Line Delimited JSON text data", ndjson.Description);
        Assert.Equal("application/x-ndjson", ndjson.MimeType);
        Assert.Equal("us-ascii", ndjson.MimeEncoding);
    }
}
