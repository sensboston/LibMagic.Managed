// Upstream: src/is_csv.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Oracle and metadata tests for RFC 4180/7111 CSV detection.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace LibMagic.Managed.Tests.Builtins;

public sealed class CsvOracleTests
{
    private const string OracleRelativePath = "Builtins/TestData/CsvOracle.tsv.gz";

    [Fact]
    public void AllCsvCasesMatchUpstreamOracle()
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

        Assert.True(totalCases >= 40, $"Expected at least 40 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void CsvPopulatesStructuredMimeTypeAndCharset()
    {
        using var emptyMagic = new MemoryStream(Array.Empty<byte>(), writable: false);
        MagicDatabase db = MagicDatabase.Load(emptyMagic);
        var magic = new Magic(db);

        MagicResult ascii = magic.Identify("a,b\n1,2\n3,4\n"u8);
        Assert.Equal("CSV ASCII text", ascii.Description);
        Assert.Equal("text/csv", ascii.MimeType);
        Assert.Equal("us-ascii", ascii.MimeEncoding);

        byte[] utf8Bytes = Encoding.UTF8.GetBytes("a,b\n1,café\n3,naïve\n");
        MagicResult utf8 = magic.Identify(utf8Bytes);
        Assert.Equal("CSV Unicode text, UTF-8 text", utf8.Description);
        Assert.Equal("text/csv", utf8.MimeType);
        Assert.Equal("utf-8", utf8.MimeEncoding);
    }
}
