using System.Text;
using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Tests.Engine;

public sealed class ExactSearchTests
{
    // Public magic_buffer outputs captured with unmodified FILE5_48 (HAVE_MEMMEM, C locale).
    // The second continuation exposes the offset to the caller, not just a hit bit.
    [Theory]
    [InlineData("5s", "AB", "##1234ABAB!?", "root found at=6")]      // last legal start, first of two occurrences
    [InlineData("5s", "AB", "##12345AB!?", "root")]                 // complete needle, one start too late
    [InlineData("5", "AB", "##12345AB!?", "root found at=9")]        // flagless memmem includes start 5
    [InlineData("1s", "AB", "##ABAB!?", "root found at=2")]
    [InlineData("1s", "AB", "##_AB", "root")]
    [InlineData("5t", "AB", "##1234AB!?", "root found at=8")]        // without /s: continuation after needle
    [InlineData("5ts", "AB", "##1234AB!?", "root found at=6")]
    [InlineData("5b", @"\0\xff", "##1234\0\u00ffZ", "root found at=8")]
    [InlineData("5bs", @"\0\xff", "##1234\0\u00ffZ", "root found at=6")]
    [InlineData("5b", @"\0\xff", "##12345\0\u00ffZ", "root")]
    [InlineData("0xffffffffs", "AB", "##0123456789ABC", "root found at=12")] // widen before addition
    [InlineData("5s", "!AB", "##12345AB!?", "root found at=2")]      // negated miss leaves original offset
    [InlineData("5s", "!AB", "##1234ABAB!?", "root")]              // found needle makes the negation false
    [InlineData("1s", "x", "##AB!", "root found at=2")]             // empty pattern stays scalar
    [InlineData("2s", "<M", "##ZA---", "root found at=2")]            // last compare is 'A' - 'M', not 1
    [InlineData("2s", ">M", "##ZA---", "root")]
    [InlineData("2s", ">M", "##AZ---", "root found at=2")]
    [InlineData("8s", ">M", "##AA", "root found at=2")]               // buffer, not range, exhausted: v = 1
    [InlineData("8s", "<M", "##AA", "root")]
    [InlineData("5sc", "aB", "##XXABxx", "root found at=4")]         // these modifiers aren't byte-exact
    [InlineData("5sf", "AB", "##ABxAB !", "root found at=5")]
    [InlineData("5sW", @"A\ B", "##A\t B!", "root found at=2")]
    [InlineData("5sw", @"A\ B", "##AB!", "root found at=2")]
    public void PublicResultMatchesNative(string modifiers, string test, string input, string expected)
    {
        Assert.Equal(expected, Identify(modifiers, test, input, "found"));
    }

    [Theory]
    [InlineData("##1234ABAB!?", "root found=[1234AB] at=6")]
    [InlineData("##1234AB", "root found=[12] at=6")]
    public void PercentSPrintsFromTheOriginalPointerForTheRemainingLength(string input, string expected)
    {
        // Upstream search does NOT move search.s. It can print bytes preceding the match.
        Assert.Equal(expected, Identify("5s", "AB", input, "found=[%s]"));
    }

    private static string Identify(string modifiers, string test, string input, string label)
    {
        string text = $"0\tbyte\tx\troot\n>2\tsearch/{modifiers}\t{test}\t{label}\n>>&0\toffset\tx\tat=%llu\n";
        using var rules = new MemoryStream(Encoding.ASCII.GetBytes(text));
        var magic = new Magic(MagicDatabase.Load(rules));
        return magic.Identify(Encoding.Latin1.GetBytes(input)).Description;
    }

    [Fact]
    public void ZeroRangeSearchesToEofAndMissLeavesOldMatchLengthAlone()
    {
        var rule = RuleTestHelper.ParseRule("0 search/5s AB hit");
        rule.StringRange = 0; // engine sentinel; a checking text parser rejects a missing range
        ReadOnlySpan<byte> input = "__012345AB"u8;
        SearchState state = default;
        SearchRegexEvaluator.Prepare(rule, input, 2, 8192, ref state);
        Assert.Equal(MatchResult.Matched, SearchRegexEvaluator.Check(rule, input, ref state));
        Assert.Equal(2, state.BufferStart); // offset advances, window pointer does not
        Assert.Equal(8, state.MatchOffset);
        Assert.Equal(2, state.MatchLength);  // full remaining length, not the bounded search window

        // A different match in the same window: never shorten rm_len to strlen(needle).
        ReadOnlySpan<byte> repeated = "__xxABAB---"u8;
        rule.StringRange = 3;
        SearchRegexEvaluator.Prepare(rule, repeated, 2, 8192, ref state);
        Assert.Equal(MatchResult.Matched, SearchRegexEvaluator.Check(rule, repeated, ref state));
        Assert.Equal(2, state.BufferStart);
        Assert.Equal(4, state.MatchOffset);
        Assert.Equal(7, state.MatchLength);

        rule.StringRange = 2;
        SearchRegexEvaluator.Prepare(rule, repeated, 2, 8192, ref state);
        Assert.Equal(MatchResult.NotMatched, SearchRegexEvaluator.Check(rule, repeated, ref state));
        Assert.Equal(2, state.BufferStart);
        Assert.Equal(2, state.MatchOffset);
        Assert.Equal(7, state.MatchLength);
    }
}
