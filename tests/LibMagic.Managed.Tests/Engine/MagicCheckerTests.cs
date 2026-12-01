// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Tests for magiccheck() (src/softmagic.c:2170-2460): the signed/unsigned relation
// switch, the float/double comparison paths, and their composition with mcopy() +
// mconvert() by NumericRuleEvaluator.
//
// MagicChecker itself is exercised only through NumericRuleEvaluator.Evaluate, i.e.
// through the same call sequence match() uses (mget() then magiccheck(),
// src/softmagic.c:289-300). Every rule line is parsed by the real parser, so
// parse-time sign extension of the rule constant applies exactly as upstream
// (getvalue() calls file_signextend() on m->value.q, src/apprentice.c:2951).
//
// Line numbers in comments refer to src/softmagic.c at tag FILE5_48.

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class MagicCheckerTests
{
    // ---------- signedness of integer comparisons (src/softmagic.c:2483-2517) ----------

    [Fact]
    public void SignedByteGreaterUsesSignExtension()
    {
        // l = file_signextend(0x7F7F... constant) stays 0x7F; v = CAST(int8_t, 0x80) = -128.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tbyte\t>0x7F\tsigned", [0x80, 0x00, 0x00]));
        // Same bytes as ubyte (UNSIGNED flag): 128 > 127 matches.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tubyte\t>0x7F\tunsigned", [0x80, 0x00, 0x00]));
    }

    [Fact]
    public void SignedByteLessThanUsesSignExtension()
    {
        // -128 < 127 matches in the signed comparison...
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tbyte\t<0x7F\tsigned", [0x80, 0x00, 0x00]));
        // ...but 128 < 127 does not in the unsigned one.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tubyte\t<0x7F\tunsigned", [0x80, 0x00, 0x00]));
    }

    [Fact]
    public void SignedByteEqualityMatchesSignExtendedConstant()
    {
        // file_signextend() of 0x80 for a signed byte is 0xFFFFFFFFFFFFFF80, and v
        // sign-extends the same way, so the equality holds (src/apprentice.c:1661-1663).
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tbyte\t=0x80\tsigned", [0x80, 0x00, 0x00]));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tubyte\t=0x80\tunsigned", [0x80, 0x00, 0x00]));
    }

    [Fact]
    public void SignedLongGreaterWithNegativeValue()
    {
        // 0x80000000 as a signed long is -2147483648; it is not > 0. Sign-extended l
        // (0x0000000100000000 -> (int)0x0000000100000000) truncates to 0 at parse.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tlong\t>0\tsigned", [0x00, 0x00, 0x00, 0x80, 0x00, 0x00]));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tulong\t>0\tunsigned", [0x00, 0x00, 0x00, 0x80, 0x00, 0x00]));
    }

    // ---------- relations on a 16-bit rule ----------

    private static readonly byte[] Sample = [0x12, 0x34]; // BE 0x1234

    // The & and ^ relation characters are also mask operators; the parser eats them as
    // mask operands in the post-type position (src/apprentice.c:2226-2236). They are only
    // reachable as relations after a mask op, e.g. "+0&...". The "+0&" forms below are
    // mask +0 (a no-op) with relation & or ^. oracle:
    // "0 ulong+0&0x40 x" on LE 41 00 00 00 prints the description; "^0x80" does too
    // ((0x41 & 0x80) != 0x80), "&0x80" does not.
    [Theory]
    [InlineData("=0x1234", true)]
    [InlineData("=0x1235", false)]
    [InlineData("!0x1234", false)]
    [InlineData("!0x1235", true)]
    [InlineData(">0x1233", true)]
    [InlineData(">0x1234", false)]
    [InlineData("<0x1235", true)]
    [InlineData("<0x1234", false)]
    [InlineData("+0&0x1000", true)]   // (0x1234 & 0x1000) == 0x1000
    [InlineData("+0&0xF000", false)]  // (0x1234 & 0xF000) == 0x1000 != 0xF000
    [InlineData("+0^0xF000", true)]   // (0x1234 & 0xF000) != 0xF000
    [InlineData("+0^0x1000", false)]  // (0x1234 & 0x1000) == 0x1000
    public void RelationMatrix(string relation, bool expected)
    {
        // The mask ("+0&") and the relation attach to the type without whitespace,
        // like "byte&0x80 =0x80" in Magdir; a separating tab would make the token the
        // relation and leave the value unparsable.
        MatchResult result = RuleTestHelper.Evaluate("0\tbeshort" + relation + "\tt", Sample);
        Assert.Equal(expected, result == MatchResult.Matched);
    }

    [Fact]
    public void RelationXMatchesAnything()
    {
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tbeshort\tx\tt", Sample));
    }

    // ---------- mask converts before the comparison ----------

    [Fact]
    public void MaskedValueIsComparedNotRawValue()
    {
        // 0x42 + 1 == 0x43: matches "=0x43", not "=0x42".
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tubyte+1\t=0x43\tmasked", [0x42, 0x00, 0x00]));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tubyte+1\t=0x42\tmasked", [0x42, 0x00, 0x00]));
    }

    [Fact]
    public void MaskWrapsBeforeComparison()
    {
        // LE 0x40000000 * 4 == 0 mod 2^32; "long*4 =0" matches.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tlong*4\t=0\twraps", [0x00, 0x00, 0x00, 0x40, 0x00, 0x00]));
    }

    [Fact]
    public void DividedValueIsCompared()
    {
        // 0x1234 / 2 == 0x091A.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tbeshort/2\t=0x091A\tdiv", Sample));
    }

    // ---------- float comparison (src/softmagic.c:2214-2249) ----------

    // 1.5f big-endian; NaN big-endian (quiet NaN 0x7FC00000).
    private static readonly byte[] BeFloatOnePointFive = [0x3F, 0xC0, 0x00, 0x00];
    private static readonly byte[] BeFloatNaN = [0x7F, 0xC0, 0x00, 0x00];

    [Theory]
    [InlineData("=1.5", true)]
    [InlineData("!1.5", false)]
    [InlineData(">1.0", true)]
    [InlineData(">1.5", false)]
    [InlineData("<2.0", true)]
    [InlineData("<1.5", false)]
    [InlineData("x", true)]
    public void FloatRelations(string relation, bool expected)
    {
        MatchResult result = RuleTestHelper.Evaluate("0\tbefloat\t" + relation + "\tt", BeFloatOnePointFive);
        Assert.Equal(expected, result == MatchResult.Matched);
    }

    [Theory]
    // isunordered(fl, fv) with fv NaN: '=' cannot match, '!' must match,
    // isgreater/isless are false, 'x' still matches (src/softmagic.c:2219-2238).
    [InlineData("=1.5", false)]
    [InlineData("!1.5", true)]
    [InlineData(">1.0", false)]
    [InlineData("<2.0", false)]
    [InlineData("x", true)]
    public void FloatNanIsUnordered(string relation, bool expected)
    {
        MatchResult result = RuleTestHelper.Evaluate("0\tbefloat\t" + relation + "\tt", BeFloatNaN);
        Assert.Equal(expected, result == MatchResult.Matched);
    }

    // ---------- double comparison (src/softmagic.c:2251-2285) ----------

    private static readonly byte[] LeDoubleTwoPointTwoFive = [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x40]; // 2.25 LE

    [Theory]
    [InlineData("=2.25", true)]
    [InlineData("!2.25", false)]
    [InlineData(">2.0", true)]
    [InlineData("<3.0", true)]
    [InlineData("<2.25", false)]
    public void DoubleRelations(string relation, bool expected)
    {
        MatchResult result = RuleTestHelper.Evaluate("0\tledouble\t" + relation + "\tt", LeDoubleTwoPointTwoFive);
        Assert.Equal(expected, result == MatchResult.Matched);
    }

    // ---------- error vs no-match ----------

    [Fact]
    public void ImpossibleRelationForFloatIsAnError()
    {
        // The float switch has no case for '&': file_magerror + return -1
        // (src/softmagic.c:2239-2247). Upstream exit status 1; here: MatchResult.Error.
        // '&' only reaches the relation position after a mask op ("+0&").
        Assert.Equal(MatchResult.Error, RuleTestHelper.Evaluate("0\tfloat+0&1\tt", [0x00, 0x00, 0xC0, 0x3F]));
    }

    [Fact]
    public void ImpossibleRelationForDoubleIsAnError()
    {
        // (src/softmagic.c:2277-2285)
        Assert.Equal(MatchResult.Error, RuleTestHelper.Evaluate("0\tdouble+0^1\tt", [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x40]));
    }

    [Fact]
    public void DefaultRuleWithRelationXMatches()
    {
        // FILE_DEFAULT/FILE_CLEAR force l = 0, v = 0 (src/softmagic.c:2356-2360), so a
        // 'x' rule compares equal. This is the only form corpus Magdir files use.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tdefault\tx\tt", [0x00]));
    }

    [Fact]
    public void DefaultRuleWithValueTokenIsRejectedAtParse()
    {
        // typesize(FILE_DEFAULT) == FILE_BADSIZE (src/apprentice.c:854-929), so getvalue()
        // reports "Expected numeric type" and parse() drops the rule
        // (src/apprentice.c:2961-2968): no rule with reln != 'x' ever reaches magiccheck.
        var parser = new LibMagic.Managed.Compiler.MagicTextParser();
        parser.ParseFile("test.magic", "0\tdefault\t=0\tt\n"u8);
        Assert.Equal(1, parser.ErrorCount);
        Assert.Empty(parser.Rules);
    }

    [Fact]
    public void Beid3IsRejectedByMconvertNotMagiccheck()
    {
        // No case for FILE_BEID3 in mconvert(): upstream logs "invalid type" and mget()
        // returns 0 (src/softmagic.c:1353-1357) -- a plain no-match.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tbeid3\tx\tt", [0x00, 0x00, 0x00, 0x00]));
    }

    [Fact]
    public void ZeroDivideMaskIsNoMatchNotError()
    {
        // mconvert() returns 0 on zero divide/overflow (src/softmagic.c:1361-1366);
        // mget() returns 0, which is a plain no-match (src/softmagic.c:2053-2055).
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tubyte/256\t=0\tt", [0x42, 0x00, 0x00]));
    }

    [Theory]
    [InlineData("0\tguid\t=01020304-0506-0708-090a-0b0c0d0e0f10\tt", new byte[] { 0x04, 0x03, 0x02, 0x01, 0x06, 0x05, 0x08, 0x07, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10 }, true)]
    [InlineData("0\tguid\t!01020304-0506-0708-090a-0b0c0d0e0f10\tt", new byte[] { 0x04, 0x03, 0x02, 0x01, 0x06, 0x05, 0x08, 0x07, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x11 }, true)]
    [InlineData("0\tleguid\t=01020304-0506-0708-090a-0b0c0d0e0f10\tt", new byte[] { 0x04, 0x03, 0x02, 0x01, 0x06, 0x05, 0x08, 0x07, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10 }, true)]
    [InlineData("0\tguid\tx\tt", new byte[] { 0x04, 0x03, 0x02, 0x01, 0x06, 0x05, 0x08, 0x07, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F }, false)]
    public void GuidRulesCheck16BytesAndBounds(string ruleLine, byte[] buffer, bool expected)
    {
        Assert.Equal(expected, RuleTestHelper.Evaluate(ruleLine, buffer) == MatchResult.Matched);
    }
}
