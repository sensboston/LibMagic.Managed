using System.Text;
using LibMagic.Managed.Compiler;
using LibMagic.Managed.Database;
using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class RootDispatchTests
{
    // Fixture descriptions and annotation outputs were checked with unmodified FILE5_48.
    // The managed ordered trace and scratch-state checks are separate.
    private static MagicDatabase Load(bool compiled, string? magic = null)
    {
        using Stream text = magic is null
            ? File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Engine", "TestData", "root-dispatch.magic"))
            : new MemoryStream(Encoding.ASCII.GetBytes(magic + "\n"));
        if (!compiled) { return MagicDatabase.Load(text); }
        using var lmdb = new MemoryStream();
        MagicBinaryWriter.Write(MagicTextLoader.Load(text), lmdb);
        lmdb.Position = 0;
        return MagicDatabase.LoadCompiled(lmdb);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BothLoadersRetainEachHitAndOneFailurePerRunForEveryKey(bool compiled)
    {
        MagicDatabase db = Load(compiled);
        var all = db.GetEntries(RuleFlags.BinTest).ToArray();
        var empty = db.GetOuterEntries(RuleFlags.BinTest, [], out var noCandidates);
        Assert.Equal(all, empty.ToArray());
        Assert.True(noCandidates.IsEmpty);
        var front = new byte[1];
        // The first outer pass intentionally skips building the root-dispatch index for cold-start speed.
        db.GetOuterEntries(RuleFlags.BinTest, front, out _);
        for (int b = 0; b <= byte.MaxValue; b++)
        {
            var expected = new List<(int, int)>();
            bool previousRejected = false;
            foreach (var entry in all)
            {
                MagicRule rule = db.Rules[entry.Start];
                // In this fixture the nonzero-offset and case-folded roots are the only exceptions.
                bool reject = rule.LineNumber is not (10 or 20) && rule.Value.B != b;
                if (!reject || !previousRejected) { expected.Add(entry); }
                previousRejected = reject;
            }
            front[0] = (byte)b;
            var common = db.GetOuterEntries(RuleFlags.BinTest, front, out var hits).ToArray();
            var bucket = hits.ToArray();
            Assert.Equal(common.OrderBy(e => e.Start), common);
            Assert.Equal(bucket.OrderBy(e => e.Start), bucket);
            Assert.Equal(expected, common.Concat(bucket).OrderBy(e => e.Start));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PriorityChildrenAnnotationsAndRecursiveWindows(bool compiled)
    {
        var magic = new Magic(Load(compiled));
        string Identify(string hex, MagicFlags flags = MagicFlags.None) =>
            magic.WithFlags(flags).Identify(Convert.FromHexString(hex)).Description;
        Assert.Equal("empty", Identify(""));
        Assert.Equal("very short file (no magic)", Identify("00"));
        Assert.Equal("nul", Identify("00423F"));
        Assert.Equal(@"hi:\377Z", Identify("FF5A21"));
        Assert.Equal("hi:\u00FFZ", Identify("FF5A21", MagicFlags.Raw));
        Assert.Equal("four", Identify("41424344"));
        Assert.Equal("folded", Identify("4142")); // too short for the same-first-byte four-byte root
        Assert.Equal("outerinside:sub ", Identify("484452235355422300")); // indirect at +4
        Assert.Equal("caller named", Identify("555345235355422300")); // use at +4

        const string ab = "41422100";
        Assert.Equal("fallback", Identify(ab));
        Assert.Equal("application/x-fallback", Identify(ab, MagicFlags.MimeType));
        Assert.Equal("fb/bin", Identify(ab, MagicFlags.Extension));
        Assert.Equal("FALLBACK", Identify(ab, MagicFlags.Apple));
        Assert.Equal(@"application/x-fallback\012- application/octet-stream", Identify(ab, MagicFlags.MimeType | MagicFlags.Continue));
        var continued = magic.WithFlags(MagicFlags.Continue | MagicFlags.Raw).Identify(Convert.FromHexString(ab));
        Assert.Equal("fallback\n- folded\n- omega\n- alpha bang\n- data", continued.Description);
        Assert.Equal("application/x-fallback", continued.MimeType);
        Assert.Equal("binary", continued.MimeEncoding);
        Assert.Equal("FALLBACK", continued.AppleType);
        Assert.Equal(["fb", "bin"], continued.Extensions);
        Assert.Equal(["<stream>:10 String at 1 - fallback", "<stream>:20 String at 0 - folded",
            "<stream>:16 String at 0 - omega", "<stream>:4 String at 0 - alpha", "<stream>:8 Byte at 0 - bang"],
            continued.MatchedRules);
    }

    [Fact]
    public void EveryUnsupportedPredicateBreaksARejectRun()
    {
        static MagicRule Plain() => RuleTestHelper.ParseRule("0 string A hit");
        static void Check(Action<MagicRule> change)
        {
            var other = Plain();
            change(other);
            Assert.Null(RootDispatch.Build([Plain(), other, Plain()], [(0, 1), (1, 1), (2, 1)]));
        }
        foreach (RuleFlags flag in Enum.GetValues<RuleFlags>())
        {
            if (flag is not (0 or RuleFlags.BinTest or RuleFlags.TextTest)) { Check(r => r.Flags |= flag); }
        }
        Check(r => r.ContinuationLevel = 1);
        Check(r => r.Type = MagicFileType.PString);
        Check(r => r.Relation = (byte)'!');
        Check(r => r.ValueLength = 0);
        Check(r => r.Offset = 1);
        Check(r => r.StringRange = 2);
        Check(r => r.StringFlags = StringModifierFlags.StringIgnoreLowercase);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(150)]
    public void BothShortAndConvertedMismatchesLeaveTheSameScratch(int length)
    {
        // Includes the largest value allowed in an LMDB. Out-of-bounds MGet does NOT
        // call Convert, which would zero byte 127. Test both possible representatives.
        const int max = ExtractedValue.MaxBytes;
        foreach (bool longFirst in new[] { true, false })
        {
            var rules = new[] { RuleTestHelper.ParseRule("0 string A a"), RuleTestHelper.ParseRule("0 string B b") };
            foreach (var rule in rules) { rule.Flags = RuleFlags.BinTest; }
            rules[longFirst ? 0 : 1].ValueLength = max;
            var db = new MagicDatabase(rules, [(0, 1), (1, 1)], [], []);
            var state = new SoftMagicEngine.MatchState(new(), new(), [], MagicFlags.None, false, 8192, 50, 150, TimeZoneInfo.Utc)
            {
                Offset = 7, EndOffset = 9, Search = new SearchState { HasBuffer = true, MatchOffset = 5 },
            };
            state.Value.WriteBytes(Enumerable.Repeat((byte)0xee, max).ToArray(), 0);
            byte[] data = Enumerable.Repeat((byte)0xcc, length).ToArray();
            Assert.Equal(0, new SoftMagicEngine(db).FileSoftMagic(new InputBuffer(data), RuleFlags.BinTest, false, state));
            var expected = new byte[max];
            data.AsSpan(0, Math.Min(max - 1, length)).CopyTo(expected);
            Assert.Equal(expected, state.Value.ReadBytes(0, max).ToArray());
            Assert.Equal(0u, state.Offset);
            Assert.Equal(0u, state.EndOffset);
            Assert.True(state.Search.HasBuffer);
            Assert.Equal(5, state.Search.MatchOffset);
            Assert.Empty(state.MatchedRules);
        }
    }

    [Theory]
    [InlineData(0, 20, "indirect count (0) exceeded")]
    [InlineData(20, 0, "name use count (0) exceeded")]
    public void AllMismatchesStillCheckLimits(int indir, int name, string error)
    {
        var magic = new Magic(Load(false, "0 string AA a\n0 string BB b\n0 string CC c"),
            options: new MagicOptions { IndirMax = indir, NameMax = name });
        Assert.Equal(error, Assert.Throws<InvalidOperationException>(() => magic.Identify("??"u8)).Message);
    }

    [Fact]
    public void TextDispatchUsesTheDecodedPassNotTheRawBom()
    {
        static MagicRule Literal(string s) => RuleTestHelper.ParseRule($"0 string {s} matched");
        MagicRule[] text = [Literal("XX"), Literal("YY"), Literal("AB")];
        foreach (var rule in text) { rule.Flags = RuleFlags.TextTest; }
        var db = new MagicDatabase(text, [], [(0, 1), (1, 1), (2, 1)], []);
        MagicResult result = new Magic(db).Identify(Convert.FromHexString("FFFE410042000A00"));
        Assert.Contains("matched", result.Description, StringComparison.Ordinal);
        Assert.Single(result.MatchedRules);
    }
}
