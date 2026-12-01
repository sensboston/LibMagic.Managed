// Upstream: src/encoding.c, src/ascmagic.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Oracle and unit tests for EncodingDetector, AscMagicAnalyzer, and file_buffer() pipeline behavior.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace LibMagic.Managed.Tests.Builtins;

public sealed class EncodingAscMagicOracleTests
{
    private const string OracleRelativePath = "Builtins/TestData/EncodingAscMagicOracle.tsv.gz";

    [Fact]
    public void AllEncodingAndAscMagicCasesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        MagicDatabase? cachedDatabase = null;
        string? cachedMagicHex = null;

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
            Assert.Equal(6, parts.Length);

            string label = parts[0];
            var flags = (MagicFlags)int.Parse(parts[1], CultureInfo.InvariantCulture);
            int encodingMax = int.Parse(parts[2], CultureInfo.InvariantCulture);
            string magicHex = parts[3];
            byte[] inputBytes = Convert.FromHexString(parts[4]);
            string expected = Encoding.Latin1.GetString(Convert.FromHexString(parts[5]));

            if (!string.Equals(magicHex, cachedMagicHex, StringComparison.Ordinal))
            {
                byte[] magicBytes = Convert.FromHexString(magicHex);
                using var ms = new MemoryStream(magicBytes, writable: false);
                cachedDatabase = MagicDatabase.Load(ms);
                cachedMagicHex = magicHex;
            }

            var options = new MagicOptions { EncodingMax = encodingMax };
            MagicResult result = new Magic(cachedDatabase!, flags, options).IdentifyStageOutput(inputBytes);
            string actual = result.Description;

            totalCases++;

            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                if (failures.Count < 25)
                {
                    failures.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{label} (flags=0x{(uint)flags:X}, encMax={encodingMax}): expected '{expected}', actual '{actual}'"));
                }
            }
        }

        Assert.True(totalCases >= 220, $"Expected at least 220 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void AscMagicPopulatesDefaultTextPlainMimeTypeWhenTextMatchesWithoutAnnotation()
    {
        const string magicText = "0 string/t SHEBANG #!/bin/sh script text executable\n";
        using var ms = new MemoryStream(Encoding.ASCII.GetBytes(magicText), writable: false);
        MagicDatabase db = MagicDatabase.Load(ms);

        MagicResult plain = new Magic(db).Identify("hello\n"u8);
        Assert.Equal("ASCII text", plain.Description);
        Assert.Equal("text/plain", plain.MimeType);
        Assert.Equal("us-ascii", plain.MimeEncoding);

        MagicResult textRule = new Magic(db).Identify("SHEBANG\n"u8);
        Assert.Equal("#!/bin/sh script, ASCII text executable", textRule.Description);
        Assert.Equal("text/plain", textRule.MimeType);
        Assert.Equal("us-ascii", textRule.MimeEncoding);
    }

    [Fact]
    public void MultipleSequentialSoftMagicPassesResetFirstLineAndNeedSeparator()
    {
        const string magicText =
            "0 string BIN Binary prefix\n" +
            "0 string/t BIN Text prefix text\n";
        using var ms = new MemoryStream(Encoding.ASCII.GetBytes(magicText), writable: false);
        MagicDatabase db = MagicDatabase.Load(ms);

        // Verify FileSoftMagic(TEXTTEST) does not leak needSeparator/firstLine from BINTEST.
        MagicResult result = new Magic(db, MagicFlags.Continue).Identify("BIN\n"u8);
        Assert.Equal("Binary prefix\\012- Text prefix, ASCII text", result.Description);
    }
}
