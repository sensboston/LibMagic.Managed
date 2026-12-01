// Public API and file_buffer() fallback behavior tests.

using System.Text;

namespace LibMagic.Managed.Tests;

public sealed class MagicApiTests
{
    private static readonly string[] SampleExtensions = ["exm", "exam"];

    private const string SampleMagic =
        "0 string TEST Example file\n" +
        "!:mime application/x-example\n" +
        "!:ext exm/exam\n" +
        "!:apple TESTtest\n";

    [Fact]
    public void LoadStreamAndIdentifyPopulatesStructuredMetadata()
    {
        using var source = new MemoryStream(Encoding.ASCII.GetBytes(SampleMagic));
        MagicDatabase database = MagicDatabase.Load(source);

        Assert.True(source.CanRead);
        var result = new Magic(database).Identify("TEST"u8);

        Assert.Equal("Example file", result.Description);
        Assert.Equal("application/x-example", result.MimeType);
        Assert.Equal("us-ascii", result.MimeEncoding);
        Assert.Equal(SampleExtensions, result.Extensions);
        Assert.Equal("TESTtest", result.AppleType);
        Assert.NotEmpty(result.MatchedRules);
    }

    [Theory]
    [InlineData(MagicFlags.MimeType, "application/x-example")]
    [InlineData(MagicFlags.Extension, "exm/exam")]
    [InlineData(MagicFlags.Apple, "TESTtest")]
    public void MetadataFlagsSelectExpectedFormattedOutput(MagicFlags flags, string expected)
    {
        MagicDatabase database = LoadSampleDatabase();

        MagicResult result = new Magic(database, flags).Identify("TEST"u8);

        Assert.Equal(expected, result.Description);
    }

    [Fact]
    public void LoadTextDatabaseFromFilePath()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, SampleMagic, Encoding.ASCII);
        try
        {
            MagicDatabase database = MagicDatabase.Load(path);

            Assert.Equal("Example file", new Magic(database).Identify("TEST"u8).Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void StreamIdentificationRestoresSeekableStreamPosition()
    {
        MagicDatabase database = LoadSampleDatabase();
        using var input = new MemoryStream(Encoding.ASCII.GetBytes("TEST"));
        input.Position = 1;

        MagicResult result = new Magic(database).Identify(input);

        Assert.Equal("ASCII text, with no line terminators", result.Description);
        Assert.Equal(1, input.Position);
        Assert.True(input.CanRead);
    }

    [Fact]
    public void IdentifyFileReadsAndIdentifiesContent()
    {
        MagicDatabase database = LoadSampleDatabase();
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("TEST"));
        try
        {
            Assert.Equal("Example file", new Magic(database).IdentifyFile(path).Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void NoCheckSoftSkipsLoadedRules()
    {
        MagicDatabase database = LoadSampleDatabase();

        MagicResult result = new Magic(database, MagicFlags.NoCheckSoft).Identify("TEST"u8);

        Assert.Equal("ASCII text, with no line terminators", result.Description);
        Assert.Empty(result.MatchedRules);

        MagicResult noText = new Magic(database, MagicFlags.NoCheckSoft | MagicFlags.NoCheckText).Identify("TEST"u8);
        Assert.Equal("data", noText.Description);
        Assert.Empty(noText.MatchedRules);
    }

    [Fact]
    public void DescriptionlessRootStillChecksMatchingContinuations()
    {
        const string magicText =
            "0 string TEST\n" +
            ">4 byte 1 Continuation description\n";
        MagicDatabase database = LoadDatabase(magicText);

        MagicResult result = new Magic(database).Identify([0x54, 0x45, 0x53, 0x54, 0x01]);

        Assert.Equal("Continuation description", result.Description);
    }

    [Fact]
    public void RawFlagPreservesNonprintableStringBytes()
    {
        const string magicText = "0 string \\001 Control byte: %s\n";
        MagicDatabase database = LoadDatabase(magicText);
        byte[] input = [0x01, 0x02];

        string escaped = new Magic(database).Identify(input).Description;
        string raw = new Magic(database, MagicFlags.Raw).Identify(input).Description;

        Assert.Equal("Control byte: \\001", escaped);
        Assert.Equal("Control byte: \u0001", raw);
    }

    [Fact]
    public void TextOnlyRulesObeyNoCheckFlags()
    {
        const string magicText = "0 string/t TEST Text signature\n";
        MagicDatabase database = LoadDatabase(magicText);

        Assert.Equal("Text signature, ASCII text, with no line terminators", new Magic(database).Identify("TEST"u8).Description);
        Assert.Equal("data", new Magic(database, MagicFlags.NoCheckText).Identify("TEST"u8).Description);
        Assert.Equal("ASCII text, with no line terminators", new Magic(database, MagicFlags.NoCheckEncoding).Identify("TEST"u8).Description);
        Assert.Equal("data", new Magic(database, MagicFlags.NoCheckText | MagicFlags.NoCheckEncoding).Identify("TEST"u8).Description);
    }

    [Fact]
    public void ContinueFlagEscapesSeparatorsUnlessRaw()
    {
        const string magicText =
            "0 string TEST First signature\n" +
            "1 string ES Second signature\n";
        MagicDatabase database = LoadDatabase(magicText);

        MagicResult first = new Magic(database).Identify("TEST"u8);
        MagicResult softOnly = new Magic(database, MagicFlags.Continue | MagicFlags.NoCheckText).Identify("TEST"u8);
        MagicResult all = new Magic(database, MagicFlags.Continue).Identify("TEST"u8);

        Assert.Equal("First signature", first.Description);
        Assert.Equal("First signature\\012- Second signature", softOnly.Description);
        Assert.Equal("First signature\\012- Second signature\\012- , ASCII text, with no line terminators", all.Description);
        MagicResult raw = new Magic(database, MagicFlags.Continue | MagicFlags.Raw).Identify("TEST"u8);
        Assert.Equal("First signature\n- Second signature\n- , ASCII text, with no line terminators", raw.Description);
        Assert.Equal(2, all.MatchedRules.Count);
    }

    [Theory]
    [InlineData("!NOPE", "TEST", "Negated string match")]
    [InlineData("!NOPE", "NOPE", "ASCII text, with no line terminators")]
    [InlineData("!LONG", "XY", "Negated string match")]
    public void NegatedStringRulesMatchNonmatchingOrUnavailableValues(
        string relationAndPattern,
        string input,
        string expected)
    {
        string magicText = $"0 string {relationAndPattern} Negated string match\n";
        MagicDatabase database = LoadDatabase(magicText);

        Assert.Equal(expected, new Magic(database).Identify(Encoding.ASCII.GetBytes(input)).Description);
    }

    [Fact]
    public void EmptyAndShortInputsUseUpstreamFallbackDescriptions()
    {
        MagicDatabase database = LoadDatabase(string.Empty);
        var magic = new Magic(database);

        Assert.Equal("empty", magic.Identify(ReadOnlySpan<byte>.Empty).Description);
        Assert.Equal("very short file (no magic)", magic.Identify([0x42]).Description);
        Assert.Equal("data", magic.Identify([0x00, 0x01]).Description);
        Assert.Equal("ASCII text, with no line terminators", magic.Identify([0x42, 0x43]).Description);

        var mimeEncoding = new Magic(database, MagicFlags.MimeEncoding);
        Assert.Equal("binary", mimeEncoding.Identify(ReadOnlySpan<byte>.Empty).MimeEncoding);
        Assert.Equal("binary", mimeEncoding.Identify([0x42]).MimeEncoding);
    }

    [Fact]
    public void MimeTypeFlagUsesDefaultFallback()
    {
        MagicDatabase database = LoadDatabase(string.Empty);

        MagicResult binaryResult = new Magic(database, MagicFlags.MimeType).Identify([0x00, 0x01]);
        Assert.Equal("application/octet-stream", binaryResult.Description);
        Assert.Equal("application/octet-stream", binaryResult.MimeType);

        MagicResult textResult = new Magic(database, MagicFlags.MimeType).Identify([0x42, 0x43]);
        Assert.Equal("text/plain", textResult.Description);
        Assert.Equal("text/plain", textResult.MimeType);

        MagicResult noTextResult = new Magic(database, MagicFlags.MimeType | MagicFlags.NoCheckText).Identify([0x42, 0x43]);
        Assert.Equal("application/octet-stream", noTextResult.Description);
        Assert.Equal("application/octet-stream", noTextResult.MimeType);
    }

    [Fact]
    public void MimeTypeFlagStopsAtFirstMatchWithoutAnnotation()
    {
        const string magicText =
            "0 byte 1 First match without MIME metadata\n" +
            "!:strength +100\n" +
            "0 byte 1 Later match with MIME metadata\n" +
            "!:mime application/x-later\n";
        MagicDatabase database = LoadDatabase(magicText);

        MagicResult result = new Magic(database, MagicFlags.MimeType).Identify([0x01, 0x00]);

        Assert.Equal("application/octet-stream", result.Description);
        Assert.Equal("application/octet-stream", result.MimeType);
    }

    [Fact]
    public void EncodingMaxLimitsMimeEncodingWindow()
    {
        MagicDatabase database = LoadDatabase(string.Empty);
        var options = new MagicOptions { EncodingMax = 4 };
        var magic = new Magic(database, MagicFlags.MimeEncoding, options);

        MagicResult result = magic.Identify([0x54, 0x45, 0x53, 0x54, 0x00]);

        Assert.Equal("us-ascii", result.MimeEncoding);
        Assert.Equal("us-ascii", result.Description);
    }

    [Fact]
    public async Task ConcurrentDefaultAccessReturnsOneDatabase()
    {
        var loads = Enumerable.Range(0, 16).Select(_ => Task.Run(static () => MagicDatabase.Default));
        MagicDatabase[] databases = await Task.WhenAll(loads);
        Assert.All(databases, database => Assert.Same(databases[0], database));
    }

    [Fact]
    public void DefaultFacadeAndDerivedSettingsDoNotReconfigureExistingIdentifiers()
    {
        var embedded = new Magic();
        Assert.Same(MagicDatabase.Default, embedded.Database);
        Assert.Same(MagicOptions.Default, embedded.Options);
        Assert.Equal(MagicFlags.None, embedded.Flags);

        var description = new Magic(LoadSampleDatabase(), options: new MagicOptions { BytesMax = 4 });
        var mime = description.WithFlags(MagicFlags.MimeType);
        var shorter = new Magic(description.Database, options: description.Options with { BytesMax = 3 });
        Assert.Same(description.Database, mime.Database);
        Assert.Same(description.Options, mime.Options);
        Assert.DoesNotContain("Example file", shorter.Identify("TEST"u8).Description, StringComparison.Ordinal);
        Assert.Equal("application/x-example", mime.Identify("TEST"u8).Description);
        Assert.Equal("Example file", description.Identify("TEST"u8).Description);
        Assert.Equal(4, description.Options.BytesMax);
    }

    [Fact]
    public void OptionsUseFile548DefaultLimits()
    {
        var options = new MagicOptions();

        Assert.Equal(50, options.IndirMax);
        Assert.Equal(150, options.NameMax);
        Assert.Equal(2048, options.ElfPhNumMax);
        Assert.Equal(32768, options.ElfShNumMax);
        Assert.Equal(256, options.ElfNotesMax);
        Assert.Equal(8192, options.RegexMax);
        Assert.Equal(7 * 1024 * 1024, options.BytesMax);
        Assert.Equal(64 * 1024, options.EncodingMax);
        Assert.Equal(128L * 1024 * 1024, options.ElfShSizeMax);
        Assert.Equal(64, options.MagWarnMax);
    }

    [Fact]
    public void ByteLimitAppliesToBuffersAndStreams()
    {
        MagicDatabase database = LoadSampleDatabase();
        var options = new MagicOptions { BytesMax = 3 };
        var magic = new Magic(database, options: options);
        byte[] inputBytes = Encoding.ASCII.GetBytes("TEST");

        Assert.Equal("ASCII text, with no line terminators", magic.Identify(inputBytes).Description);

        using var seekable = new MemoryStream(inputBytes);
        Assert.Equal("ASCII text, with no line terminators", magic.Identify(seekable).Description);
        Assert.Equal(0, seekable.Position);

        using var nonSeekable = new NonSeekableMemoryStream(inputBytes);
        Assert.Equal("ASCII text, with no line terminators", magic.Identify(nonSeekable).Description);
        Assert.Equal(3, nonSeekable.Position);
        Assert.True(nonSeekable.CanRead);

        MagicDatabase binaryDb = LoadDatabase("0 belong 0x01020304 Four\n");
        Assert.Equal("data", new Magic(binaryDb, options: options).Identify([0x01, 0x02, 0x03, 0x04]).Description);
    }

    [Fact]
    public void OptionsRejectNegativeLimitsAndUshortOverflow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MagicOptions { BytesMax = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new MagicOptions { EncodingMax = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new MagicOptions { ElfShSizeMax = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new MagicOptions { IndirMax = 65536 });
    }

    private sealed class NonSeekableMemoryStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private static MagicDatabase LoadSampleDatabase() => LoadDatabase(SampleMagic);

    private static MagicDatabase LoadDatabase(string magicText)
    {
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(magicText));
        return MagicDatabase.Load(stream);
    }
}
