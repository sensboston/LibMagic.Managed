// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Tests for the composition of mcopy() + the "Verify we have enough data" bounds
// check (src/softmagic.c:1888-1952) + mconvert() (src/softmagic.c:1204-1368) + the
// magiccheck() call from match() (src/softmagic.c:289-300), as performed by
// NumericRuleEvaluator.Evaluate. Line numbers in comments refer to src/softmagic.c
// at tag FILE5_48.

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class NumericRuleEvaluatorTests
{
    // ---------- bounds check: truncated input (src/softmagic.c:1888-1952) ----------

    [Fact]
    public void LongRuleOnShortBufferDoesNotMatch()
    {
        // FILE_LONG needs 4 bytes (src/softmagic.c:1902-1907); a 2-byte buffer is a
        // no-match. This is the bounds switch that keeps CVE-2014-1943-class overreads
        // impossible: mcopy() zero-pads, and then the bounds check rejects the rule.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tlelong\tx\tneeds 4 bytes", [0x01, 0x02]));
    }

    [Fact]
    public void LongRuleOnExactlyFourBytesMatches()
    {
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tlelong\tx\t4 bytes", [0x01, 0x02, 0x03, 0x04]));
    }

    [Fact]
    public void BeShortRuleOnOneByteDoesNotMatch()
    {
        // src/softmagic.c:1896-1900
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tbeshort\tx\tneeds 2 bytes", [0x01]));
    }

    [Fact]
    public void DoubleRuleOnSevenBytesDoesNotMatch()
    {
        // FILE_DOUBLE needs 8 bytes (src/softmagic.c:1916-1921)
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tdouble\tx\tneeds 8 bytes", [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07]));
    }

    [Fact]
    public void QuadRuleOutOfBoundsUsesZeroPadding()
    {
        // Upstream omits quad types from the final bounds switch.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tquad\tx\tneeds 8 bytes", [0x01, 0x02]));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tlequad\tx\tneeds 8 bytes", [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07]));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tlequad\tx\thas 8 bytes", [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]));
    }

    // ---------- msdosdate family: zero-padded extraction ----------

    [Fact]
    public void MsDosDateOutOfBoundsUsesZeroPadding()
    {
        // Upstream omits MS-DOS date/time types from the final bounds switch.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("4\tmsdosdate\t=0\tout of bounds", [0xAA, 0xBB, 0xCC]));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tlemsdostime\tx\ttoo short", [0xAA]));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tmsdosdate\t=0\tnot zero", [0xAA, 0xBB, 0xCC]));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tlemsdosdate\t=0\tin bounds zero", [0x00, 0x00]));
    }

    // ---------- FILE_OFFSET: mcopy stores the offset, no file bytes read ----------

    [Fact]
    public void OffsetRuleComparesAgainstTheOffsetNotTheBuffer()
    {
        // FILE_OFFSET stores the offset itself (src/softmagic.c:1490-1493); magiccheck
        // compares q vs. the rule constant (src/softmagic.c:2218-2234).
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("4\toffset\t=4\toffset is 4", [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]));
        // Even on a buffer shorter than the offset: mcopy() stores the offset before
        // the truncation branch, and FILE_OFFSET has no bounds check.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0x100\toffset\t=256\toffset is 256", [0x00, 0x01]));
    }

    [Fact]
    public void OffsetRuleWithRelationXMatchesOnEmptyBuffer()
    {
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\toffset\tx\talways", Array.Empty<byte>()));
    }

    // ---------- medate and friends go through their own conversion paths ----------

    [Fact]
    public void MeDateConvertsMiddleEndian()
    {
        // ME32(p) = (p[1]<<24)|(p[0]<<16)|(p[3]<<8)|p[2] (src/softmagic.c:100-104);
        // oracle: "0 meldate 0x34127856" matches the bytes 12 34 56 78.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tmeldate\t=0x34127856\tmiddle endian", [0x12, 0x34, 0x56, 0x78]));
    }

    // ---------- full-pipeline: mask -> endian -> compare ----------

    [Fact]
    public void BeLongMaskedAndCompared()
    {
        // (0x12345678 & 0xFF00FF00) == 0x12005600
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tbelong&0xFF00FF00\t=0x12005600\tmasked", [0x12, 0x34, 0x56, 0x78]));
    }

    [Fact]
    public void ConvertedFloatComparedAgainstConstant()
    {
        // 1.5f big-endian compares equal to the constant 1.5.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tbefloat\t=1.5\tfloat", [0x3F, 0xC0, 0x00, 0x00]));
    }

    [Fact]
    public void FloatRuleOnShortBufferDoesNotMatch()
    {
        // FILE_FLOAT has a 4-byte bounds check (src/softmagic.c:1902-1914): a 2-byte file never matches.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.Evaluate("0\tfloat\tx\tneeds 4 bytes", [0x00, 0x00]));
    }

    // ---------- date/ldate and quad families ----------

    [Fact]
    public void LeLDateConvertsLittleEndian()
    {
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tleldate\t=0x12345678\tdelta", [0x78, 0x56, 0x34, 0x12]));
    }

    [Fact]
    public void BeQuadComparesSixtyFourBits()
    {
        // oracle: "0 bequad 0x0807060504030201" matches 01 02 03 04 05 06 07 08.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tbequad\t=0x0102030405060708\tquad", [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]));
    }

    [Fact]
    public void SignedQuadAboveLongRange()
    {
        // Quad rule with a constant above int64.MaxValue parses via strtoull
        // (src/apprentice.c:2944-2951); relation '=' compares the raw words.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.Evaluate("0\tbequad\t=0xFFFFFFFFFFFFFFFF\tmax quad", [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]));
    }
}
