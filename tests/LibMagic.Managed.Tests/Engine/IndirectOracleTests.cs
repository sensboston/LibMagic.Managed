// Upstream: src/softmagic.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Native FILE5_48 oracle, unit, and security tests for indirect:
// FILE_INDIRECT, INDIRECT_RELATIVE (/r), cumulative IndirMax limits, and FormatIndirectDescription.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Engine;
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Engine;

public sealed class IndirectOracleTests
{
    private const string OracleRelativePath = "Engine/TestData/IndirectOracle.tsv.gz";

    private static readonly Lazy<MagicDatabase> MagdirDatabase = new(LoadMagdirDatabase);

    private static readonly byte[] ValidMinimalPng =
    [
        0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
        0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x08, 0x08, 0x02, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00,
    ];

    [Fact]
    public void AllIndirectCasesMatchUpstreamOracle()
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
            Assert.Equal(7, parts.Length);

            string category = parts[0];
            string ruleId = parts[1];
            string caseLabel = parts[2];
            MagicFlags flags = ParseFlags(parts[3]);
            string magicHex = parts[4];
            byte[] inputBytes = Convert.FromHexString(parts[5]);
            string expectedOutput = Encoding.Latin1.GetString(Convert.FromHexString(parts[6]));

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

        Assert.True(totalCases >= 30, $"Expected at least 30 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void NestedIndirectChainMatchesExactIndirMaxBoundary()
    {
        const string magicText =
            "0\tstring\tEND\tLEAF\n" +
            "0\tstring\tGO\tSTEP\n" +
            ">2\tindirect\tx\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = Encoding.ASCII.GetBytes("GOGOGOEND\0");

        InvalidOperationException ex2 = Assert.Throws<InvalidOperationException>(
            () => new Magic(db, MagicFlags.None, new MagicOptions { IndirMax = 2 }).Identify(input));
        Assert.Contains("indirect count (2) exceeded", ex2.Message, StringComparison.Ordinal);

        InvalidOperationException ex3 = Assert.Throws<InvalidOperationException>(
            () => new Magic(db, MagicFlags.None, new MagicOptions { IndirMax = 3 }).Identify(input));
        Assert.Contains("indirect count (3) exceeded", ex3.Message, StringComparison.Ordinal);

        MagicResult ok = new Magic(db, MagicFlags.None, new MagicOptions { IndirMax = 4 }).Identify(input);
        Assert.Equal("STEPSTEPSTEPLEAF", ok.Description);
    }

    [Fact]
    public void SiblingIndirectsAccumulateIndirCountWithoutDecrement()
    {
        // Unlike NameCount (nesting depth), IndirCount is cumulative across the whole
        // identification pass (src/softmagic.c:1961 never decrements *indir_count).
        const string magicText =
            "0\tstring\tOK\tX\n\n" +
            "0\tstring\tHEAD\tH\n" +
            ">4\tindirect\tx\n" +
            ">4\tindirect\tx\n" +
            ">4\tindirect\tx\n" +
            ">4\tindirect\tx\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = Encoding.ASCII.GetBytes("HEADOK\0");

        InvalidOperationException ex3 = Assert.Throws<InvalidOperationException>(
            () => new Magic(db, MagicFlags.None, new MagicOptions { IndirMax = 3 }).Identify(input));
        Assert.Contains("indirect count (3) exceeded", ex3.Message, StringComparison.Ordinal);

        InvalidOperationException ex4 = Assert.Throws<InvalidOperationException>(
            () => new Magic(db, MagicFlags.None, new MagicOptions { IndirMax = 4 }).Identify(input));
        Assert.Contains("indirect count (4) exceeded", ex4.Message, StringComparison.Ordinal);

        MagicResult ok = new Magic(db, MagicFlags.None, new MagicOptions { IndirMax = 5 }).Identify(input);
        Assert.Equal("HX\\012- X\\012- X\\012- X", ok.Description);
    }

    [Fact]
    public void HostileId3v2BombTerminatesAtIndirMaxAndPreservesInstanceHealth()
    {
        // 60 stacked 10-byte ID3v2.3.0 headers (synchsafe size 0) recursively invoke
        // Magdir/audio:322 `>(6.I+10) indirect \b, contains:`.
        byte[] header = [(byte)'I', (byte)'D', (byte)'3', 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        byte[] bomb = new byte[(60 * header.Length) + 16];
        for (int i = 0; i < 60; i++)
        {
            Buffer.BlockCopy(header, 0, bomb, i * header.Length, header.Length);
        }

        var defaultMagic = new Magic(MagdirDatabase.Value);
        InvalidOperationException defaultEx = Assert.Throws<InvalidOperationException>(
            () => defaultMagic.Identify(bomb));
        Assert.Contains("indirect count (50) exceeded", defaultEx.Message, StringComparison.Ordinal);

        // Same instance remains healthy for subsequent valid inputs.
        MagicResult afterDefault = defaultMagic.Identify(ValidMinimalPng);
        Assert.Equal("PNG image data, 16 x 8, 8-bit/color RGB, non-interlaced", afterDefault.Description);

        var tightMagic = new Magic(MagdirDatabase.Value, MagicFlags.None, new MagicOptions { IndirMax = 5 });
        InvalidOperationException tightEx = Assert.Throws<InvalidOperationException>(
            () => tightMagic.Identify(bomb));
        Assert.Contains("indirect count (5) exceeded", tightEx.Message, StringComparison.Ordinal);

        MagicResult afterTight = tightMagic.Identify(ValidMinimalPng);
        Assert.Equal("PNG image data, 16 x 8, 8-bit/color RGB, non-interlaced", afterTight.Description);
    }

    [Fact]
    public void IndirectAtOffsetZeroDoesNotRecurseOrConsumeIndirCount()
    {
        // Both literal offset 0 and pointer-resolved offset 0 must return 0 without
        // recursing or incrementing IndirCount (src/softmagic.c:1952-1953).
        const string magicText =
            "0\tstring\tSELF\tOuter\n" +
            ">0\tindirect\tx\tbad_literal\n" +
            ">(4.l)\tindirect\tx\tbad_ptr\n" +
            ">8\tbyte\t0x77\tsurvived\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = [(byte)'S', (byte)'E', (byte)'L', (byte)'F', 0, 0, 0, 0, 0x77, 0];

        MagicResult result = new Magic(db, MagicFlags.None, new MagicOptions { IndirMax = 1 }).Identify(input);
        Assert.Equal("Outer survived", result.Description);
    }

    [Fact]
    public void IndirectPreservesOuterOffsetForRelativeChild()
    {
        // file_push_buffer/file_pop_buffer saves and restores ms->offset (src/funcs.c:825-849),
        // so a >>&0 child after `>4 indirect` sees outer offset 4, not the inner rule's offset.
        const string magicText =
            "0\tstring\tSUB\tSubMatch\n" +
            ">5\tubyte\tx\tsub5=%u\n\n" +
            "0\tstring\tHDR\tHeader\n" +
            ">4\tindirect\tx\tinner:\n" +
            ">>&0\toffset\tx\tafter_ind_off=%llu\n";
        MagicDatabase db = LoadFromText(magicText);
        byte[] input = [(byte)'H', (byte)'D', (byte)'R', 0x00, (byte)'S', (byte)'U', (byte)'B', 0x00, 0x00, 0x2A, 0x00];

        MagicResult result = new Magic(db).Identify(input);
        Assert.Equal("Headerinner:SubMatch sub5=42  after_ind_off=4", result.Description);
    }

    [Theory]
    [InlineData("", 12u, "")]
    [InlineData(", contains:", 12u, ", contains:")]
    [InlineData("@%u:", 30u, "@30:")]
    [InlineData("@%#x:", 30u, "@0x1e:")]
    [InlineData("off=%d", 42u, "off=42")]
    [InlineData("bad=%s", 99u, "99")]
    public void FormatIndirectDescriptionCoversFormatsAndFallback(string desc, uint offset, string expected)
    {
        var output = new OutputBuffer();
        Assert.True(SoftMagicFormatter.FormatIndirectDescription(output, desc, offset));
        Assert.Equal(expected, output.Contents);
    }

    [Fact]
    public void FormatIndirectDescriptionGuardsNullArguments()
    {
        var output = new OutputBuffer();
        Assert.Throws<ArgumentNullException>(() => SoftMagicFormatter.FormatIndirectDescription(null!, "x", 1u));
        Assert.Throws<ArgumentNullException>(() => SoftMagicFormatter.FormatIndirectDescription(output, null!, 1u));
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
