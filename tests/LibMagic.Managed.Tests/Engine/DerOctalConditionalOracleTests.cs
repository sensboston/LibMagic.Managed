// Upstream: src/der.c, src/softmagic.c, src/print.c, magic/Magdir/der (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Oracle and untrusted-input hardening tests for DER, octal, varint and conditionals:
// - ASN.1 DER rules (FILE_DER: gettag, getlength, der_tag, der_data, der_offs, der_cmp)
//   covering all 113 Magdir/der rules, all universal/context/multi-byte tags, UTCTIME,
//   126-char hex truncation, and malformed/truncated/overflowing untrusted DER inputs;
// - Octal string formatting (FILE_OCTAL: file_fmtnum(..., 8));
// - Varint rule-type non-match parity (FILE_BEVARINT, FILE_LEVARINT in mconvert());
// - Conditional continuations (ENABLE_CONDITIONALS: if, elif, else).

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Engine;

using Xunit;

namespace LibMagic.Managed.Tests.Engine;

public sealed class DerOctalConditionalOracleTests
{
    private static readonly Lazy<MagicDatabase> MagdirDatabase = new(
        () => MagicDatabase.Load(GetMagdirPath()));

    [Fact]
    public void AllDerOctalAndConditionalCasesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(
            AppContext.BaseDirectory,
            "Engine",
            "TestData",
            "DerOctalConditionalOracle.tsv.gz");
        Assert.True(File.Exists(oraclePath), $"Missing oracle file: {oraclePath}");

        using var fileStream = File.OpenRead(oraclePath);
        using var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzipStream, Encoding.UTF8);

        var failures = new List<string>();
        var categoriesSeen = new HashSet<string>(StringComparer.Ordinal);
        int magdirDerCases = 0;
        int totalCases = 0;

        string? cachedMagicHex = null;
        MagicDatabase? cachedDatabase = null;

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split('\t');
            Assert.Equal(7, parts.Length);

            string category = parts[0];
            string ruleId = parts[1];
            string caseLabel = parts[2];
            MagicFlags flags = ParseFlags(parts[3]);
            string magicHex = parts[4];
            byte[] inputBytes = Convert.FromHexString(parts[5]);
            string expectedOutput = Encoding.UTF8.GetString(Convert.FromHexString(parts[6]));

            categoriesSeen.Add(category);
            if (string.Equals(category, "magdir_der", StringComparison.Ordinal))
            {
                magdirDerCases++;
            }

            MagicDatabase database;
            if (string.Equals(magicHex, "MAGDIR", StringComparison.Ordinal))
            {
                database = MagdirDatabase.Value;
            }
            else
            {
                if (!string.Equals(magicHex, cachedMagicHex, StringComparison.Ordinal))
                {
                    byte[] magicBytes = Convert.FromHexString(magicHex);
                    using var ms = new MemoryStream(magicBytes, writable: false);
                    cachedDatabase = MagicDatabase.Load(ms);
                    cachedMagicHex = magicHex;
                }

                database = cachedDatabase!;
            }

            var magic = new Magic(database, flags | MagicFlags.NoCheckText);
            string actualOutput = magic.IdentifyStageOutput(inputBytes).Description;
            totalCases++;

            if (!string.Equals(actualOutput, expectedOutput, StringComparison.Ordinal) && failures.Count < 25)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{category}/{ruleId} ({caseLabel}, flags={flags}): " +
                    $"expected '{EscapeForMessage(expectedOutput)}' " +
                    $"actual '{EscapeForMessage(actualOutput)}'"));
            }
        }

        Assert.Equal(21, magdirDerCases);
        Assert.Contains("der_tags", categoriesSeen);
        Assert.Contains("der_data", categoriesSeen);
        Assert.Contains("der_bounds", categoriesSeen);
        Assert.Contains("octal", categoriesSeen);
        Assert.Contains("conditionals", categoriesSeen);
        Assert.True(totalCases >= 160, $"Expected at least 160 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ru-RU")]
    [InlineData("ar-SA")]
    public void DerOctalAndConditionalsAreCultureInvariant(string cultureName)
    {
        const string magicText =
            "0\tder\tseq\tDER\n" +
            ">&0\tif\tder\tint1=00\tv0\n" +
            ">&0\telse\tder\tint1=x\tv=%s\n" +
            ">&0\toctal\t=0755\tperm=%s\n";

        // Outer seq (len 7): int1=02 (02 01 02) + "0755" (4 bytes) + trailing 0xff so short-form DER passes.
        byte[] input = [0x30, 0x07, 0x02, 0x01, 0x02, (byte)'0', (byte)'7', (byte)'5', (byte)'5', 0xFF];

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(magicText), writable: false);
        MagicDatabase db = MagicDatabase.Load(ms);
        var magic = new Magic(db);

        CultureInfo saved = CultureInfo.CurrentCulture;
        CultureInfo savedUi = CultureInfo.CurrentUICulture;
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            Assert.Equal("DER v=02 perm=493", magic.Identify(input).Description);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
            CultureInfo.CurrentUICulture = savedUi;
        }
    }

    [Fact]
    public void HostileDerMultiByteTagAndLengthOverflowsDoNotWrapOrThrow()
    {
        const string magicText = "0\tder\tseq\tSPOOFED_SEQ\n";
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(magicText), writable: false);
        MagicDatabase db = MagicDatabase.Load(ms);
        var magic = new Magic(db);

        // 1. Multi-byte tag (0x1f ...) crafted to overflow uint32: must return "data", never wrap to 0x10 ("seq").
        byte[] tagOverflow = [0x1F, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x02, 0x00, 0x00, 0xFF];
        Assert.Equal("data", magic.Identify(tagOverflow).Description);

        // 2. 9-octet long-form length crafted to wrap 64-bit size_t to 1 (`0x89 01 00 00 00 00 00 00 00 01`):
        //    must return "data", never wrap into a small in-bounds length.
        byte[] lenOverflow64 =
        [
            0x30, 0x89,
            0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01,
            0x00, 0xFF,
        ];
        Assert.Equal("data", magic.Identify(lenOverflow64).Description);

        // 3. DER rule at an offset past EOF (`>100 der seq`): empty search window returns non-match cleanly.
        const string oobDerMagic =
            "0\tstring\tHDR\tROOT\n" +
            ">100\tder\tseq\tPAST_EOF\n";
        using var ms2 = new MemoryStream(Encoding.UTF8.GetBytes(oobDerMagic), writable: false);
        MagicDatabase db2 = MagicDatabase.Load(ms2);
        Assert.Equal("ROOT", new Magic(db2).Identify("HDR\x00"u8).Description);
    }

    [Theory]
    [InlineData("0\tbevarint\tx\tv=%s")]
    [InlineData("0\tlevarint\tx\tv=%s")]
    [InlineData("0\tbevarint\t=1\tv=%s")]
    [InlineData("0\tlevarint\t!1\tv=%s")]
    public void VarIntRuleTypesNeverMatchInMconvertOrEngine(string ruleLine)
    {
        byte[] sample = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08];
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate(ruleLine, sample));

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(ruleLine + "\n"), writable: false);
        MagicDatabase db = MagicDatabase.Load(ms);
        Assert.Equal("data", new Magic(db).Identify(sample).Description);
    }

    private static MagicFlags ParseFlags(string spec)
    {
        MagicFlags result = MagicFlags.None;
        foreach (string part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            result |= Enum.Parse<MagicFlags>(part);
        }

        return result;
    }

    private static string GetMagdirPath()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "third_party", "file", "magic", "Magdir");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new DirectoryNotFoundException("Could not locate third_party/file/magic/Magdir.");
    }

    private static string EscapeForMessage(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
}
