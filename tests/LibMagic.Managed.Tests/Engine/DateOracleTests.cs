// Upstream: src/softmagic.c, src/print.c, src/cdf_time.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Native FILE5_48 oracle and unit tests for date types:
// all 17 date types (date/ldate/qdate/qldate/qwdate + endian variants), all 77 Magdir date rules,
// ^use endian-flipped subroutines, moffset parity, boundary/overflow values, DST transitions,
// and culture/timezone invariance.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Engine;

public sealed class DateOracleTests
{
    private const string OracleRelativePath = "Engine/TestData/DateOracle.tsv.gz";

    private static readonly Lazy<MagicDatabase> MagdirDatabase = new(LoadMagdirDatabase);

    private static readonly TimeZoneInfo NewYorkTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Fact]
    public void AllDateOracleCasesMatchUpstreamFile548()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        MagicDatabase? cachedDatabase = null;
        string? cachedMagicHex = null;

        int totalCases = 0;
        var seenMagdirDateRules = new HashSet<string>(StringComparer.Ordinal);
        var seenTimeZones = new HashSet<string>(StringComparer.Ordinal);
        var failures = new List<string>();

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split('\t');
            Assert.Equal(8, parts.Length);

            string category = parts[0];
            string ruleId = parts[1];
            string caseLabel = parts[2];
            string tzName = parts[3];
            MagicFlags flags = ParseFlags(parts[4]);
            string magicHex = parts[5];
            byte[] inputBytes = Convert.FromHexString(parts[6]);
            string expectedOutput = Encoding.Latin1.GetString(Convert.FromHexString(parts[7]));

            if (string.Equals(category, "magdir_date_rule", StringComparison.Ordinal))
            {
                seenMagdirDateRules.Add(ruleId);
            }

            seenTimeZones.Add(tzName);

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

            TimeZoneInfo tz = ResolveOracleTimeZone(tzName);
            var magic = new Magic(database, flags, new MagicOptions { TimeZone = tz });
            string actualOutput = magic.Identify(inputBytes).Description;
            totalCases++;

            if (!string.Equals(actualOutput, expectedOutput, StringComparison.Ordinal) && failures.Count < 25)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{category}/{ruleId} ({caseLabel}, tz={tzName}, flags={flags}): " +
                    $"expected '{EscapeForMessage(expectedOutput)}' " +
                    $"actual '{EscapeForMessage(actualOutput)}'"));
            }
        }

        Assert.Equal(77, seenMagdirDateRules.Count);
        Assert.Contains("UTC", seenTimeZones);
        Assert.Contains("America/New_York", seenTimeZones);
        Assert.True(totalCases >= 540, $"Expected at least 540 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ru-RU")]
    [InlineData("ar-SA")]
    public void DateFormattingIsCultureInvariantAcrossNonEnglishCultures(string cultureName)
    {
        const string magicText =
            "0\tledate\tx\td=%s\n" +
            ">4\tleldate\tx\tld=%s\n" +
            ">8\tleqdate\tx\tqd=%s\n" +
            ">16\tleqldate\tx\tqld=%s\n" +
            ">24\tleqwdate\tx\tqwd=%s\n";
        MagicDatabase db = LoadFromText(magicText);

        byte[] input = new byte[32];
        BitConverter.GetBytes(1782909296u).CopyTo(input, 0);
        BitConverter.GetBytes(1782909296u).CopyTo(input, 4);
        BitConverter.GetBytes(-62167219201L).CopyTo(input, 8); // Fri Dec 31 23:59:59 -1
        BitConverter.GetBytes(1782909296L).CopyTo(input, 16);
        BitConverter.GetBytes((11644473600L + 1782909296L) * 10_000_000L).CopyTo(input, 24);

        CultureInfo savedCulture = CultureInfo.CurrentCulture;
        CultureInfo savedUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = new CultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            var magic = new Magic(db, MagicFlags.None, new MagicOptions { TimeZone = NewYorkTimeZone });
            string actual = magic.Identify(input).Description;
            Assert.Equal(
                "d=Wed Jul  1 12:34:56 2026 " +
                "ld=Wed Jul  1 08:34:56 2026 " +
                "qd=Fri Dec 31 23:59:59 -1 " +
                "qld=Wed Jul  1 08:34:56 2026 " +
                "qwd=Wed Jul  1 17:34:56 2026",
                actual);
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUiCulture;
        }
    }

    [Fact]
    public void ResolveTimeZoneHandlesUtcIanaColonPrefixAndInvalidFallback()
    {
        Assert.Same(TimeZoneInfo.Local, ValueFormatter.ResolveTimeZone(null));
        Assert.Same(TimeZoneInfo.Utc, ValueFormatter.ResolveTimeZone(string.Empty));
        Assert.Same(TimeZoneInfo.Utc, ValueFormatter.ResolveTimeZone(":"));
        Assert.Same(TimeZoneInfo.Utc, ValueFormatter.ResolveTimeZone("UTC"));
        Assert.Same(TimeZoneInfo.Utc, ValueFormatter.ResolveTimeZone(":UTC"));
        Assert.Same(TimeZoneInfo.Utc, ValueFormatter.ResolveTimeZone("GMT"));
        Assert.Same(TimeZoneInfo.Utc, ValueFormatter.ResolveTimeZone("Etc/UTC"));

        TimeZoneInfo ny = ValueFormatter.ResolveTimeZone(":America/New_York");
        Assert.Equal(TimeSpan.FromHours(-5), ny.GetUtcOffset(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero)));
        Assert.Equal(TimeSpan.FromHours(-4), ny.GetUtcOffset(new DateTimeOffset(2026, 7, 1, 12, 0, 0, TimeSpan.Zero)));

        Assert.Same(TimeZoneInfo.Local, ValueFormatter.ResolveTimeZone("Invalid/NoSuchTimeZoneId"));
    }

    [Fact]
    public void WindowsFileTimeOverflowAndMOffsetParityMatchUpstream()
    {
        ReadOnlySpan<MagicFileType> qwTypes =
        [
            MagicFileType.QWDDate,
            MagicFileType.BeQWDDate,
            MagicFileType.LeQWDDate,
        ];
        foreach (MagicFileType qwType in qwTypes)
        {
            var rule = new MagicRule { Type = qwType };
            Assert.True(OffsetCalculator.ComputeNextOffset(rule, 24u, 0, 0, 0, 0, out int nextOffset));
            Assert.Equal(0, nextOffset);
        }

        // First tick where `1601 + (t / 365)` reaches 10000 in cdf_timestamp_to_timespec()
        // (src/cdf_time.c:121-122).
        const ulong firstOverflowTick = 3065635UL * 86400UL * 10_000_000UL;
        Assert.Equal("Sat Jun  4 23:59:59 9994",
            ValueFormatter.FormatDateTime(firstOverflowTick - 10_000_000UL, DateTimeFormatFlags.Windows, TimeZoneInfo.Utc));
        Assert.Equal("*Invalid datetime*",
            ValueFormatter.FormatDateTime(firstOverflowTick, DateTimeFormatFlags.Windows, TimeZoneInfo.Utc));
        Assert.Equal("*Invalid datetime*",
            ValueFormatter.FormatDateTime(0x7FFFFFFFFFFFFFFFUL, DateTimeFormatFlags.Windows, TimeZoneInfo.Utc));
        Assert.Equal("*Invalid datetime*",
            ValueFormatter.FormatDateTime(0x8000000000000000UL, DateTimeFormatFlags.Windows, TimeZoneInfo.Utc));
        Assert.Equal("Mon Jan  1 00:00:00 1601",
            ValueFormatter.FormatDateTime(0xFFFFFFFFFFFFFFFFUL, DateTimeFormatFlags.Windows, TimeZoneInfo.Utc));
    }

    private static TimeZoneInfo ResolveOracleTimeZone(string tzName) => tzName switch
    {
        "UTC" => TimeZoneInfo.Utc,
        "America/New_York" => NewYorkTimeZone,
        _ => TimeZoneInfo.FindSystemTimeZoneById(tzName),
    };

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
