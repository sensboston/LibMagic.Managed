// Upstream: src/softmagic.c, src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Native FILE5_48 oracle, unit, and security tests for name/use and string16:
// FILE_NAME / FILE_USE, cvt_flip, baseOffset propagation, and all 94 Magdir string16 rules.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Engine;

public sealed class NameUseString16OracleTests
{
    private const string OracleRelativePath = "Engine/TestData/NameUseString16Oracle.tsv.gz";

    private static readonly Lazy<MagicDatabase> MagdirDatabase = new(LoadMagdirDatabase);

    private static readonly byte[] OffNegSample = [0x01, 0x02, 0x03, 0x04, 0xBE, 0xEF];

    private static readonly byte[] ValidMinimalJpeg =
    [
        0xFF, 0xD8,
        0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00,
        0x01, 0x01, 0x01, 0x00, 0x48, 0x00, 0x48, 0x00, 0x00,
        0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x10, 0x00, 0x20, 0x03, 0x01, 0x11, 0x00,
        0xFF, 0xD9,
    ];

    [Fact]
    public void AllNameUseAndString16CasesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        MagicDatabase? cachedDatabase = null;
        string? cachedMagicHex = null;

        int totalCases = 0;
        var seenString16Rules = new HashSet<string>(StringComparer.Ordinal);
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

            if (string.Equals(category, "string16", StringComparison.Ordinal))
            {
                seenString16Rules.Add(ruleId);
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

        Assert.Equal(94, seenString16Rules.Count);
        Assert.True(totalCases >= 270, $"Expected at least 270 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void DirectSelfCycleHitsNameMaxAndThrows()
    {
        const string magicText =
            "0\tname\tloop\n" +
            ">0\tuse\tloop\n\n" +
            "0\tbyte\t0xAA\tROOT\n" +
            ">0\tuse\tloop\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = [0xAA, 0x00];

        InvalidOperationException defaultEx = Assert.Throws<InvalidOperationException>(
            () => new Magic(db).Identify(input));
        Assert.Contains("name use count (150) exceeded", defaultEx.Message, StringComparison.Ordinal);

        var limited = new Magic(db, MagicFlags.None, new MagicOptions { NameMax = 5 });
        InvalidOperationException limitedEx = Assert.Throws<InvalidOperationException>(
            () => limited.Identify(input));
        Assert.Contains("name use count (5) exceeded", limitedEx.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MutualCycleHitsNameMaxAndThrows()
    {
        const string magicText =
            "0\tname\tping\n" +
            ">0\tuse\tpong\n\n" +
            "0\tname\tpong\n" +
            ">0\tuse\tping\n\n" +
            "0\tbyte\t0xAA\tROOT\n" +
            ">0\tuse\tping\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = [0xAA, 0x00];

        var magic = new Magic(db, MagicFlags.None, new MagicOptions { NameMax = 7 });
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => magic.Identify(input));
        Assert.Contains("name use count (7) exceeded", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NestedUseChainMatchesExactNameMaxBoundary()
    {
        const string magicText =
            "0\tname\tn3\n" +
            ">0\tbyte\t0xAA\tEND\n\n" +
            "0\tname\tn2\n" +
            ">0\tuse\tn3\n\n" +
            "0\tname\tn1\n" +
            ">0\tuse\tn2\n\n" +
            "0\tbyte\t0xAA\tROOT\n" +
            ">0\tuse\tn1\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = [0xAA, 0x00];

        InvalidOperationException ex2 = Assert.Throws<InvalidOperationException>(
            () => new Magic(db, MagicFlags.None, new MagicOptions { NameMax = 2 }).Identify(input));
        Assert.Contains("name use count (2) exceeded", ex2.Message, StringComparison.Ordinal);

        InvalidOperationException ex3 = Assert.Throws<InvalidOperationException>(
            () => new Magic(db, MagicFlags.None, new MagicOptions { NameMax = 3 }).Identify(input));
        Assert.Contains("name use count (3) exceeded", ex3.Message, StringComparison.Ordinal);

        MagicResult ok = new Magic(db, MagicFlags.None, new MagicOptions { NameMax = 4 }).Identify(input);
        Assert.Equal("ROOT END", ok.Description);
    }

    [Fact]
    public void SiblingUsesDecrementNameCountAndSucceedBeyondNameMax()
    {
        const string magicText =
            "0\tname\tleaf\n" +
            ">0\tbyte\t0xAA\tL\n\n" +
            "0\tbyte\t0xAA\tROOT\n" +
            ">0\tuse\tleaf\n" +
            ">0\tuse\tleaf\n" +
            ">0\tuse\tleaf\n" +
            ">0\tuse\tleaf\n" +
            ">0\tuse\tleaf\n" +
            ">0\tuse\tleaf\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = [0xAA, 0x00];

        MagicResult result = new Magic(db, MagicFlags.None, new MagicOptions { NameMax = 2 }).Identify(input);
        Assert.Equal("ROOT L L L L L L", result.Description);
    }

    [Theory]
    [InlineData("nonexistent")]
    [InlineData("\\^nonexistent")]
    public void MissingUseTargetThrowsUpstreamError(string useOperand)
    {
        string magicText = $"0\tbyte\t0xAA\tROOT\n>0\tuse\t{useOperand}\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = [0xAA, 0x00];

        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => new Magic(db).Identify(input));
        Assert.Contains("cannot find entry `nonexistent'", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HostileJpegSegmentBombTerminatesAtNameMaxAndPreservesInstanceHealth()
    {
        // 200 back-to-back zero-body APP0 segments (\xFF\xE0\x00\x02) trigger deep
        // recursive `use jpeg_segment` calls in Magdir/jpeg.
        byte[] bomb = new byte[2 + (200 * 4)];
        bomb[0] = 0xFF;
        bomb[1] = 0xD8;
        for (int i = 0; i < 200; i++)
        {
            int pos = 2 + (i * 4);
            bomb[pos] = 0xFF;
            bomb[pos + 1] = 0xE0;
            bomb[pos + 2] = 0x00;
            bomb[pos + 3] = 0x02;
        }

        var defaultMagic = new Magic(MagdirDatabase.Value);
        InvalidOperationException defaultEx = Assert.Throws<InvalidOperationException>(
            () => defaultMagic.Identify(bomb));
        Assert.Contains("name use count (150) exceeded", defaultEx.Message, StringComparison.Ordinal);

        // Same instance remains healthy for subsequent valid inputs.
        MagicResult afterDefault = defaultMagic.Identify(ValidMinimalJpeg);
        Assert.StartsWith("JPEG image data, JFIF standard 1.01", afterDefault.Description, StringComparison.Ordinal);

        var tightMagic = new Magic(MagdirDatabase.Value, MagicFlags.None, new MagicOptions { NameMax = 5 });
        InvalidOperationException tightEx = Assert.Throws<InvalidOperationException>(
            () => tightMagic.Identify(bomb));
        Assert.Contains("name use count (5) exceeded", tightEx.Message, StringComparison.Ordinal);

        MagicResult afterTight = tightMagic.Identify(ValidMinimalJpeg);
        Assert.StartsWith("JPEG image data, JFIF standard 1.01", afterTight.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void ValueConverterCvtFlipSwapsAllEndianPairsSymmetrically()
    {
        (MagicFileType BigEndian, MagicFileType LittleEndian)[] pairs =
        [
            (MagicFileType.BeShort, MagicFileType.LeShort),
            (MagicFileType.BeLong, MagicFileType.LeLong),
            (MagicFileType.BeDate, MagicFileType.LeDate),
            (MagicFileType.BeLDate, MagicFileType.LeLDate),
            (MagicFileType.BeQuad, MagicFileType.LeQuad),
            (MagicFileType.BeQDate, MagicFileType.LeQDate),
            (MagicFileType.BeQLDate, MagicFileType.LeQLDate),
            (MagicFileType.BeQWDDate, MagicFileType.LeQWDDate),
            (MagicFileType.BeFloat, MagicFileType.LeFloat),
            (MagicFileType.BeDouble, MagicFileType.LeDouble),
            (MagicFileType.BeMsDosDate, MagicFileType.LeMsDosDate),
            (MagicFileType.BeMsDosTime, MagicFileType.LeMsDosTime),
        ];

        foreach ((MagicFileType bigEndian, MagicFileType littleEndian) in pairs)
        {
            Assert.Equal(bigEndian, ValueConverter.CvtFlip(bigEndian, flip: false));
            Assert.Equal(littleEndian, ValueConverter.CvtFlip(littleEndian, flip: false));
            Assert.Equal(littleEndian, ValueConverter.CvtFlip(bigEndian, flip: true));
            Assert.Equal(bigEndian, ValueConverter.CvtFlip(littleEndian, flip: true));
        }
    }

    [Fact]
    public void ValueConverterCvtFlipLeavesNonFlippableTypesUnchanged()
    {
        MagicFileType[] unchangedTypes =
        [
            MagicFileType.Byte,
            MagicFileType.Short,
            MagicFileType.Long,
            MagicFileType.Quad,
            MagicFileType.String,
            MagicFileType.BeString16,
            MagicFileType.LeString16,
            MagicFileType.MeLong,
            MagicFileType.MeDate,
            MagicFileType.MeLDate,
            MagicFileType.BeId3,
            MagicFileType.LeId3,
            MagicFileType.Guid,
            MagicFileType.LeGuid,
            MagicFileType.BeGuid,
            MagicFileType.Indirect,
            MagicFileType.Name,
            MagicFileType.Use,
        ];

        foreach (MagicFileType type in unchangedTypes)
        {
            Assert.Equal(type, ValueConverter.CvtFlip(type, flip: false));
            Assert.Equal(type, ValueConverter.CvtFlip(type, flip: true));
        }
    }

    [Fact]
    public void MagicDatabaseSeparatesRegularAndNamedEntriesWithFirstWinsOrdinalLookup()
    {
        const string magicText =
            "0\tname\tAlpha\n" +
            ">0\tbyte\t0x11\tFIRST\n\n" +
            "0\tname\tAlpha\n" +
            ">0\tbyte\t0x11\tSECOND\n\n" +
            "0\tbyte\t0xAA\tROOT\n" +
            ">1\tuse\tAlpha\n";
        MagicDatabase db = LoadFromText(magicText);

        Assert.Equal(6, db.Rules.Count);
        Assert.Equal(1, db.GetEntries(RuleFlags.BinTest).Length);
        Assert.Equal(0, db.GetEntries(RuleFlags.TextTest).Length);
        Assert.True(db.TryGetNamedEntry("Alpha", out (int Start, int Count) found));
        Assert.Equal(2, found.Count);
        Assert.Equal("FIRST", db.Rules[found.Start + 1].Description);
        Assert.False(db.TryGetNamedEntry("alpha", out _));
        Assert.False(db.TryGetNamedEntry("Missing", out _));
    }

    [Fact]
    public void OffNegativeInsideNonZeroBaseOffsetFlushesCleanly()
    {
        var rule = new MagicRule
        {
            Type = MagicFileType.BeShort,
            Flags = RuleFlags.OffNegative,
            Offset = 2,
            ContinuationLevel = 1,
        };
        var source = new InputBuffer(OffNegSample);
        InputBuffer active = source;
        uint msOffset = 0;
        uint msEndOffset = 0;

        // baseOffset == 0 succeeds and resolves from the end of the buffer.
        Assert.True(OffsetCalculator.SetOffset(rule, source, ref active, 0, 1, ref msOffset, ref msEndOffset));
        Assert.Equal(4u, msOffset);

        // baseOffset > 0 is rejected cleanly (matches msetoffset `if (o != 0) return -1`).
        Assert.False(OffsetCalculator.SetOffset(rule, source, ref active, 2, 1, ref msOffset, ref msEndOffset));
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
