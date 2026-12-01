// Upstream: src/file.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Model behavior of MagicRule (struct magic) and ExtractedValue (union VALUETYPE),
// in particular the overlapping storage of the union members.

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Internal;

public sealed class MagicRuleTests
{
    [Fact]
    public void NumericMaskAndStringRangeAndStringFlagsShareTheUnion()
    {
        // union { uint64_t _mask; struct { uint32_t _count; uint32_t _flags; } _s; } (src/file.h:371-380)
        var rule = new MagicRule
        {
            NumericMask = 0xDEADBEEFCAFEBABEUL,
        };

        Assert.Equal(0xCAFEBABEu, rule.StringRange);
        Assert.Equal((StringModifierFlags)0xDEADBEEFu, rule.StringFlags);
    }

    [Fact]
    public void StringRangeAndStringFlagsShareTheSameEightBytes()
    {
        var rule = new MagicRule
        {
            StringRange = 0xA5A5A5A5u,
            StringFlags = StringModifierFlags.StringTrim | StringModifierFlags.StringFullWord,
        };

        // 0x2000 (STRING_TRIM) | 0x4000 (STRING_FULL_WORD) = 0x6000 in the high word
        Assert.Equal(0x00006000A5A5A5A5UL, rule.NumericMask);
        Assert.Equal(0xA5A5A5A5u, rule.StringRange);
        Assert.Equal(StringModifierFlags.StringTrim | StringModifierFlags.StringFullWord, rule.StringFlags);
    }

    [Fact]
    public void StringFlagsUpdatePreservesStringRange()
    {
        var rule = new MagicRule { StringRange = 42 };
        rule.StringFlags = StringModifierFlags.StringIgnoreLowercase;

        Assert.Equal(42u, rule.StringRange);
        Assert.Equal(0x000000040000002AUL, rule.NumericMask);
        Assert.Equal(StringModifierFlags.StringIgnoreLowercase, rule.StringFlags);
    }

    [Fact]
    public void ValueUnionOverlapsIntegerAndFloatMembers()
    {
        // union VALUETYPE (src/file.h:204-221): setting Q makes L hold its low 32 bits.
        var rule = new MagicRule();
        rule.Value.Q = 0x1122334455667788UL;

        Assert.Equal(0x55667788u, rule.Value.L);
        Assert.Equal(0x55667788u, unchecked((uint)rule.Value.Sl));
        Assert.Equal(0x7788, rule.Value.H);
        Assert.Equal(unchecked((ulong)0x1122334455667788L), rule.Value.Q);
    }

    [Fact]
    public void ValueUnionOverlapsGuidWords()
    {
        var rule = new MagicRule();
        rule.Value.GuidLow = 0xDEADBEEFFEEDFACEUL;
        rule.Value.GuidHigh = 0x0011223344556677UL;

        Assert.Equal(0xDEADBEEFFEEDFACEUL, rule.Value.Q);
        Assert.Equal(0x0011223344556677UL, rule.Value.GuidHigh);
    }

    [Fact]
    public void ExtractedValueReadWriteBytesRoundTrips()
    {
        var rule = new MagicRule();
        rule.Value.WriteBytes(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, 0);

        Assert.Equal(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, rule.Value.ReadBytes(0, 4).ToArray());
        Assert.Equal(0x04034B50u, rule.Value.L); // bytes land little-endian at offset 0
    }

    [Fact]
    public void ExtractedValueClearZeroesStorage()
    {
        var rule = new MagicRule();
        rule.Value.Q = ulong.MaxValue;
        rule.Value.Clear();

        Assert.Equal(0UL, rule.Value.Q);
    }

    [Fact]
    public void ExtractedValueFloatAndDoubleOverlapIntegers()
    {
        var rule = new MagicRule();
        rule.Value.F = 1.5f;

        // Bit pattern of 1.5f is 0x3FC00000 (src/file.h:219, overlapping f with l).
        Assert.Equal(0x3FC00000u, rule.Value.L);
    }
}
