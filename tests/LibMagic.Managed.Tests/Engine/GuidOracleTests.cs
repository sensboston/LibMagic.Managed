// Upstream: src/softmagic.c, src/funcs.c, src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Native FILE5_48 oracle, unit, and bounds tests for GUID types:
// FILE_GUID, FILE_LEGUID, FILE_BEGUID, cvt_flip non-flip under ^use, and all 83 Magdir GUID rules.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Engine;
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Engine;

public sealed class GuidOracleTests
{
    private const string OracleRelativePath = "Engine/TestData/GuidOracle.tsv.gz";

    private static readonly Lazy<MagicDatabase> MagdirDatabase = new(LoadMagdirDatabase);

    private static readonly byte[] Sequential16 =
    [
        0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08,
        0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10,
    ];

    [Fact]
    public void AllGuidCasesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        MagicDatabase? cachedDatabase = null;
        string? cachedMagicHex = null;

        int totalCases = 0;
        var seenMagdirGuidRules = new HashSet<string>(StringComparer.Ordinal);
        var failures = new List<string>();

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
            string expectedOutput = Encoding.Latin1.GetString(Convert.FromHexString(parts[6]));

            if (string.Equals(category, "magdir_guid_rule", StringComparison.Ordinal))
            {
                seenMagdirGuidRules.Add(ruleId);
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

            var magic = new Magic(database, flags | MagicFlags.NoCheckText, new MagicOptions { TimeZone = TimeZoneInfo.Utc });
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

        Assert.Equal(83, seenMagdirGuidRules.Count);
        Assert.True(totalCases >= 570, $"Expected at least 570 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ru-RU")]
    [InlineData("ar-SA")]
    public void GuidFormattingIsUppercaseAndCultureInvariant(string cultureName)
    {
        const string magicText =
            "0\tguid\tx\tg=%s\n" +
            ">0\tleguid\tx\tle=%s\n" +
            ">0\tbeguid\tx\tbe=%s\n";
        MagicDatabase db = LoadFromText(magicText);

        CultureInfo savedCulture = CultureInfo.CurrentCulture;
        CultureInfo savedUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = new CultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            string actual = new Magic(db).Identify(Sequential16).Description;
            Assert.Equal(
                "g=04030201-0605-0807-090A-0B0C0D0E0F10 " +
                "le=04030201-0605-0807-090A-0B0C0D0E0F10 " +
                "be=01020304-0506-0708-090A-0B0C0D0E0F10",
                actual);
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUiCulture;
        }
    }

    [Fact]
    public void GuidInsideUseChecksRelativeOffsetAndZeroPads()
    {
        const string magicText =
            "0\tname\tguid_sub\n" +
            ">2\tguid\tx\tg=%s\n\n" +
            "0\tbyte\t0xAA\tROOT\n" +
            ">6\tuse\tguid_sub\n";
        MagicDatabase db = LoadFromText(magicText);
        var magic = new Magic(db);

        // Native checks offset (2) + width (16) against the whole input,
        // but copies at base (6) + offset (2), padding the last byte.
        byte[] short23 = new byte[23];
        short23[0] = 0xAA;
        Assert.Equal("ROOT g=00000000-0000-0000-0000-000000000000", magic.Identify(short23).Description);

        byte[] exact24 = new byte[24];
        exact24[0] = 0xAA;
        Sequential16.CopyTo(exact24, 8);
        Assert.Equal("ROOT g=04030201-0605-0807-090A-0B0C0D0E0F10", magic.Identify(exact24).Description);
    }

    [Fact]
    public void ValueFormatterRejectsBufferShorterThan16Bytes()
    {
        Assert.Throws<ArgumentException>(() => ValueFormatter.FormatLeGuid([0x01, 0x02, 0x03]));
        Assert.Throws<ArgumentException>(() => ValueFormatter.FormatBeGuid(new byte[15]));
    }

    private static MagicDatabase LoadFromText(string text)
    {
        using var ms = new MemoryStream(Encoding.Latin1.GetBytes(text), writable: false);
        return MagicDatabase.Load(ms);
    }

    private static MagicDatabase LoadMagdirDatabase()
    {
        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        return MagicDatabase.Load(magdir!);
    }

    private static MagicFlags ParseFlags(string text)
    {
        if (string.IsNullOrEmpty(text) || string.Equals(text, "None", StringComparison.Ordinal))
        {
            return MagicFlags.None;
        }

        MagicFlags flags = MagicFlags.None;
        foreach (string token in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            flags |= Enum.Parse<MagicFlags>(token, ignoreCase: false);
        }

        return flags;
    }

    private static string EscapeForMessage(string s) =>
        s.Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);
}
