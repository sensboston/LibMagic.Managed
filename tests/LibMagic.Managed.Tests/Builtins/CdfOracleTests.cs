// Upstream: src/readcdf.c, src/cdf.c, src/cdf_time.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Oracle and API tests for CDF / OLE2 container detection, HWP5, SummaryInformation,
// DocumentSummaryInformation, directory classification, timestamps, and Stream/File reading.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Builtins.Cdf;
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Builtins;

public sealed class CdfOracleTests
{
    private const string OracleRelativePath = "Builtins/TestData/CdfOracle.tsv.gz";

    [Fact]
    public void AllCdfCasesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        MagicDatabase db = MagicDatabase.Load(magdir!);

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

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
            int rawFlags = parts[1].StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? int.Parse(parts[1].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                : int.Parse(parts[1], CultureInfo.InvariantCulture);
            var flags = (MagicFlags)rawFlags;
            int bytesMax = int.Parse(parts[2], CultureInfo.InvariantCulture);
            byte[] inputBytes = Convert.FromHexString(parts[3]);
            string status = parts[4];
            Assert.Equal("OK", status);

            string expected = Encoding.Latin1.GetString(Convert.FromHexString(parts[5]));

            var options = new MagicOptions
            {
                TimeZone = TimeZoneInfo.Utc,
                BytesMax = bytesMax >= 0 ? bytesMax : MagicOptions.Default.BytesMax,
            };

            var magic = new Magic(db, flags, options);
            totalCases++;

            MagicResult result = magic.Identify(inputBytes);
            string actual = result.Description;

            if (!string.Equals(actual, expected, StringComparison.Ordinal) && failures.Count < 25)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{label} (flags=0x{(uint)flags:X}, bytesMax={bytesMax}): expected '{expected}', actual '{actual}'"));
            }
        }

        Assert.True(totalCases >= 200, $"Expected at least 200 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public async Task DeepCdfBeyondBytesMaxMatchesViaSpanSyncAndAsyncStreamAndFile()
    {
        (byte[] deepCdf, string expected) = LoadOracleCase("past_bytesmax_4096", 0x0);

        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        MagicDatabase db = MagicDatabase.Load(magdir!);

        var options = new MagicOptions
        {
            BytesMax = 4096,
            TimeZone = TimeZoneInfo.Utc,
        };
        var magic = new Magic(db, MagicFlags.None, options);
        Assert.True(deepCdf.Length > options.BytesMax);

        MagicResult fromSpan = magic.Identify(deepCdf);
        Assert.Equal(expected, fromSpan.Description);

        using var ms = new MemoryStream(deepCdf, writable: false);
        MagicResult fromStream = magic.Identify(ms);
        Assert.Equal(expected, fromStream.Description);
        Assert.Equal(0, ms.Position);
        Assert.Equal(expected, (await magic.IdentifyAsync(ms)).Description);
        Assert.Equal(0, ms.Position);

        string tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(tempFile, deepCdf);
            MagicResult fromFile = magic.IdentifyFile(tempFile);
            Assert.Equal(expected, fromFile.Description);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void NoCheckCdfFlagFallsThroughToSoftMagic()
    {
        (byte[] hwpBytes, string expected) = LoadOracleCase("hwp2016_real", (int)MagicFlags.NoCheckCdf);

        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        MagicDatabase db = MagicDatabase.Load(magdir!);

        var magic = new Magic(db, MagicFlags.NoCheckCdf, new MagicOptions { TimeZone = TimeZoneInfo.Utc });
        MagicResult result = magic.Identify(hwpBytes);
        Assert.Equal(expected, result.Description);
    }

    [Fact]
    public void CdfTimeFormatsOutOfRangeAndElapsedTimestamps()
    {
        // Overflow timestamps safely fall back to Unix epoch -1 ("Wed Dec 31 23:59:59 1969")
        // without upstream's uninitialized stack read.
        string formatted = CdfTime.FormatTimestamp(long.MaxValue, TimeZoneInfo.Utc);
        Assert.Equal("Wed Dec 31 23:59:59 1969", formatted);
        Assert.Equal("1d+01:01:01", CdfTime.FormatElapsedTime(90_061L * 10_000_000L));
        Assert.Equal("01:02:05", CdfTime.FormatElapsedTime(3_725L * 10_000_000L));
        Assert.Equal("00:45", CdfTime.FormatElapsedTime(45L * 10_000_000L));
    }

    private static (byte[] Input, string Expected) LoadOracleCase(string targetName, int targetFlags)
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            string[] parts = line.Split('\t');
            if (parts.Length == 6 && parts[0] == targetName)
            {
                int rawFlags = parts[1].StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    ? int.Parse(parts[1].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    : int.Parse(parts[1], CultureInfo.InvariantCulture);
                if (rawFlags == targetFlags)
                {
                    return (
                        Convert.FromHexString(parts[3]),
                        Encoding.Latin1.GetString(Convert.FromHexString(parts[5])));
                }
            }
        }

        throw new InvalidOperationException($"Oracle case '{targetName}' (0x{targetFlags:X}) not found.");
    }
}
