// Upstream: src/softmagic.c, src/print.c, src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Native FILE5_48 oracle and unit tests for MS-DOS date/time types:
// all 6 MS-DOS date/time types (msdosdate/lemsdosdate/bemsdosdate/msdostime/lemsdostime/bemsdostime),
// all 12 Magdir MS-DOS rules, ^use endian-flipped subroutines, missing offset_oob in mget(),
// file_signextend (int32_t)v behavior, field boundary values, and culture invariance.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Engine;
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Engine;

public sealed class MsDosDateTimeOracleTests
{
    private const string OracleRelativePath = "Engine/TestData/MsDosDateTimeOracle.tsv.gz";

    private static readonly Lazy<MagicDatabase> MagdirDatabase = new(LoadMagdirDatabase);

    private static readonly TimeZoneInfo NewYorkTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Fact]
    public void AllMsDosDateTimeOracleCasesMatchUpstreamFile548()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        MagicDatabase? cachedDatabase = null;
        string? cachedMagicHex = null;

        int totalCases = 0;
        var seenMagdirMsDosRules = new HashSet<string>(StringComparer.Ordinal);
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
            string tzName = parts[3];
            string magicHex = parts[4];
            byte[] inputBytes = Convert.FromHexString(parts[5]);
            string expectedOutput = Encoding.Latin1.GetString(Convert.FromHexString(parts[6]));

            if (string.Equals(category, "magdir_msdos_rule", StringComparison.Ordinal))
            {
                seenMagdirMsDosRules.Add(ruleId);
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

            TimeZoneInfo tz = string.Equals(tzName, "UTC", StringComparison.Ordinal)
                ? TimeZoneInfo.Utc
                : NewYorkTimeZone;

            var magic = new Magic(database, MagicFlags.None, new MagicOptions { TimeZone = tz });
            string actualOutput = magic.Identify(inputBytes).Description;
            totalCases++;

            if (!string.Equals(actualOutput, expectedOutput, StringComparison.Ordinal) && failures.Count < 25)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{category}/{ruleId} ({caseLabel}, tz={tzName}): " +
                    $"expected '{EscapeForMessage(expectedOutput)}' " +
                    $"actual '{EscapeForMessage(actualOutput)}'"));
            }
        }

        Assert.Equal(12, seenMagdirMsDosRules.Count);
        Assert.True(totalCases >= 140, $"Expected at least 140 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ru-RU")]
    [InlineData("ar-SA")]
    public void MsDosFormattingIsCultureInvariantAcrossNonEnglishCultures(string cultureName)
    {
        const string magicText =
            "0\tlemsdosdate\tx\tdate=%s\n" +
            ">2\tlemsdostime\tx\ttime=%s\n";
        MagicDatabase db = LoadFromText(magicText);

        ushort packedDate = (ushort)(((2026 - 1980) << 9) | (5 << 5) | 9); // May 09 2026
        ushort packedTime = (ushort)((7 << 11) | (8 << 5) | 9);            // 07:08:18
        byte[] input = new byte[4];
        BitConverter.GetBytes(packedDate).CopyTo(input, 0);
        BitConverter.GetBytes(packedTime).CopyTo(input, 2);

        CultureInfo savedCulture = CultureInfo.CurrentCulture;
        CultureInfo savedUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = new CultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            string actual = new Magic(db, MagicFlags.None, new MagicOptions { TimeZone = TimeZoneInfo.Utc })
                .Identify(input)
                .Description;
            Assert.Equal("date=May 09 2026 time=07:08:18", actual);
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUiCulture;
        }
    }

    [Fact]
    public void ValueFormatterMsDosClampingAndOutOfRangeFieldsMatchPosixStrftime()
    {
        Assert.Equal("Jan 00 1980", ValueFormatter.FormatMsDosDate(0x0000));
        Assert.Equal("Jan 31 2107", ValueFormatter.FormatMsDosDate(0xFFFF));
        Assert.Equal("Feb 31 1980", ValueFormatter.FormatMsDosDate((2 << 5) | 31));
        Assert.Equal("Jan 15 1990", ValueFormatter.FormatMsDosDate((10 << 9) | (0 << 5) | 15));
        Assert.Equal("Dec 31 1990", ValueFormatter.FormatMsDosDate((10 << 9) | (12 << 5) | 31));
        Assert.Equal("Jan 15 1990", ValueFormatter.FormatMsDosDate((10 << 9) | (13 << 5) | 15));

        Assert.Equal("00:00:00", ValueFormatter.FormatMsDosTime(0x0000));
        Assert.Equal("31:63:62", ValueFormatter.FormatMsDosTime(0xFFFF));
        Assert.Equal("23:59:58", ValueFormatter.FormatMsDosTime((23 << 11) | (59 << 5) | 29));
        Assert.Equal("24:60:60", ValueFormatter.FormatMsDosTime((24 << 11) | (60 << 5) | 30));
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

    private static string EscapeForMessage(string s) =>
        s.Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);
}
