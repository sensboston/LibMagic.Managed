// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Tests for mcopy() (extraction, zero padding, FILE_OFFSET) and mconvert()
// (endian conversion, DO_CVT1/DO_CVT2 mask arithmetic, CHECKOVFL overflow guard).
//
// Every rule line is parsed by the real parser (MagicTextParser) before evaluation,
// so parse-time sign extension of the mask operand applies exactly as upstream
// (file_signextend() is called by parse_op_modifier(), src/apprentice.c:1927).
//
// Expected values were derived from the FILE5_48 sources; the tricky ones were
// double-checked with the upstream C binary built from the FILE5_48 tag
// ("oracle: ..." notes say what it prints).

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class ValueConverterTests
{
    private static readonly byte[] Bits = [0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC, 0xDE, 0xF0];

    // ---------- mcopy() extraction (src/softmagic.c:1378-1520) ----------

    [Fact]
    public void ExtractByteCopiesOneByte()
    {
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tubyte\tx\tt"), [0x42, 0x00, 0x00], 0);
        Assert.Equal(0x42, v.B);
    }

    [Fact]
    public void ExtractShortReadsLittleEndianNatively()
    {
        // FILE_SHORT is native-endian; the port stores the union little-endian
        // (src/softmagic.c:1215-1219).
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tshort\tx\tt"), [0x34, 0x12, 0x00], 0);
        Assert.Equal(0x1234, v.H);
    }

    [Fact]
    public void ExtractBeShortSwapsBigEndian()
    {
        // p->h = CAST(short, BE16(p->hs)) (src/softmagic.c:1268-1271)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tbeshort\tx\tt"), Bits, 0);
        Assert.Equal(0x1234, v.H);
    }

    [Fact]
    public void ExtractLeShortKeepsLittleEndian()
    {
        // p->h = CAST(short, LE16(p->hs)) (src/softmagic.c:1287-1290)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tleshort\tx\tt"), Bits, 0);
        Assert.Equal(0x3412, v.H);
    }

    [Fact]
    public void ExtractLongReadsLittleEndianNatively()
    {
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tlong\tx\tt"), Bits, 0);
        Assert.Equal(0x78563412U, v.L);
    }

    [Fact]
    public void ExtractBeLongSwapsBigEndian()
    {
        // p->l = CAST(int32_t, BE32(p->hl)) (src/softmagic.c:1274-1276)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tbelong\tx\tt"), Bits, 0);
        Assert.Equal(0x12345678U, v.L);
    }

    [Fact]
    public void ExtractLeLongKeepsLittleEndian()
    {
        // p->l = CAST(int32_t, LE32(p->hl)) (src/softmagic.c:1293-1295)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tlelong\tx\tt"), Bits, 0);
        Assert.Equal(0x78563412U, v.L);
    }

    [Fact]
    public void ExtractMeLongSwapsMiddleEndianWords()
    {
        // ME32(p) = (p[1]<<24)|(p[0]<<16)|(p[3]<<8)|p[2] (src/softmagic.c:100-104);
        // p->l = CAST(int32_t, ME32(p->hl)) (src/softmagic.c:1306-1308).
        // oracle: "0 melong 0x34127856" matches the bytes 12 34 56 78.
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tmelong\tx\tt"), Bits, 0);
        Assert.Equal(0x34127856U, v.L);
    }

    [Fact]
    public void ExtractQuadReadsLittleEndianNatively()
    {
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tquad\tx\tt"), Bits, 0);
        Assert.Equal(0xF0DEBC9A78563412UL, v.Q);
    }

    [Fact]
    public void ExtractBeQuadSwapsBigEndian()
    {
        // p->q = CAST(uint64_t, BE64(p->hq)) (src/softmagic.c:1280-1282)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tbequad\tx\tt"), Bits, 0);
        Assert.Equal(0x123456789ABCDEF0UL, v.Q);
    }

    [Fact]
    public void ExtractLeQuadKeepsLittleEndian()
    {
        // p->q = CAST(uint64_t, LE64(p->hq)) (src/softmagic.c:1299-1301)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tlequad\tx\tt"), Bits, 0);
        Assert.Equal(0xF0DEBC9A78563412UL, v.Q);
    }

    [Fact]
    public void ExtractFloatKeepsNativeBits()
    {
        // FILE_FLOAT: native-endian IEEE 754 single (src/softmagic.c:1316-1319)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tfloat\tx\tt"), [0x00, 0x00, 0xC0, 0x3F], 0); // 1.5f little-endian
        Assert.Equal(1.5f, v.F);
    }

    [Fact]
    public void ExtractBeFloatSwapsBigEndian()
    {
        // p->l = BE32(p->hl) (src/softmagic.c:1320-1322)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tbefloat\tx\tt"), [0x3F, 0xC0, 0x00, 0x00], 0); // 1.5f big-endian
        Assert.Equal(1.5f, v.F);
    }

    [Fact]
    public void ExtractLeFloatKeepsLittleEndian()
    {
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tlefloat\tx\tt"), [0x00, 0x00, 0xC0, 0x3F], 0);
        Assert.Equal(1.5f, v.F);
    }

    [Fact]
    public void ExtractDoubleKeepsNativeBits()
    {
        // 2.25 double, little-endian
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tdouble\tx\tt"), [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x40], 0);
        Assert.Equal(2.25d, v.D);
    }

    [Fact]
    public void ExtractBeDoubleSwapsBigEndian()
    {
        // p->q = BE64(p->hq) (src/softmagic.c:1334-1336)
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tbedouble\tx\tt"), [0x40, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00], 0);
        Assert.Equal(2.25d, v.D);
    }

    [Fact]
    public void ExtractLeDoubleKeepsLittleEndian()
    {
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tledouble\tx\tt"), [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x40], 0);
        Assert.Equal(2.25d, v.D);
    }

    [Fact]
    public void ExtractTruncatedBufferZeroPadsUnion()
    {
        // mcopy() copies min(nbytes - offset, sizeof(*p)) bytes and zero-fills the
        // rest (src/softmagic.c:1499-1516); the union is 128 bytes wide.
        MagicRule rule = RuleTestHelper.ParseRule("0\tbelong\tx\tt");
        var value = new ExtractedValue();
        ValueExtractor.Extract(rule, [0x01, 0x02, 0x03], 0, value);
        Assert.Equal(new byte[] { 0x01, 0x02, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00 }, value.ReadBytes(0, 8).ToArray());
        Assert.Equal(0x00030201U, value.L);
    }

    [Fact]
    public void ExtractOffsetAtOrPastEndOfBufferZeroesValue()
    {
        // if (offset >= nbytes) { memset(p, '\0', sizeof(*p)); return 0; }
        // (src/softmagic.c:1495-1497)
        MagicRule rule = RuleTestHelper.ParseRule("0\tbelong\tx\tt");
        var value = new ExtractedValue();
        value.Q = 0xAAAAAAAAAAAAAAAAUL; // pre-dirty the union
        ValueExtractor.Extract(rule, [], 0, value);
        Assert.Equal(0UL, value.Q);
    }

    [Fact]
    public void ExtractOffsetTypeStoresOffsetItselfNotFileBytes()
    {
        // FILE_OFFSET: memset; p->q = offset (src/softmagic.c:1490-1493). This runs
        // before the truncation branch, so an offset past the buffer still extracts.
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("16\toffset\tx\tt"), [0x00, 0x00], 16);
        Assert.Equal(16UL, v.Q);
    }

    [Fact]
    public void ExtractDateTypesBehaveAsTheirEndianness()
    {
        // FILE_LEDATE goes through the cvt_32 path
        // (src/softmagic.c:1221-1225); it is a plain little-endian 32-bit integer here.
        ExtractedValue v = RuleTestHelper.ConvertRule(RuleTestHelper.ParseRule("0\tledate\tx\tt"), Bits, 0);
        Assert.Equal(0x78563412U, v.L);
    }

    // ---------- cvt_flip() (src/softmagic.c:1033-1078) ----------

    [Theory]
    [InlineData("leshort", "beshort")]
    [InlineData("lelong", "belong")]
    [InlineData("ledate", "bedate")]
    [InlineData("leldate", "beldate")]
    [InlineData("lequad", "bequad")]
    [InlineData("leqdate", "beqdate")]
    [InlineData("lefloat", "befloat")]
    [InlineData("ledouble", "bedouble")]
    [InlineData("lemsdosdate", "bemsdosdate")]
    [InlineData("lemsdostime", "bemsdostime")]
    public void ConvertFlipSwapsLittleForBigEndian(string little, string big)
    {
        // FILE_LESHORT with flip converts as FILE_BESHORT etc. (src/softmagic.c:1049-1070).
        MagicRule flipped = RuleTestHelper.ParseRule("0\t" + little + "\tx\tt");
        ExtractedValue withFlip = new();
        ValueExtractor.Extract(flipped, Bits, 0, withFlip);
        Assert.True(ValueConverter.Convert(flipped, withFlip, flip: true));

        MagicRule direct = RuleTestHelper.ParseRule("0\t" + big + "\tx\tt");
        ExtractedValue directValue = new();
        ValueExtractor.Extract(direct, Bits, 0, directValue);
        Assert.True(ValueConverter.Convert(direct, directValue, flip: false));

        Assert.Equal(directValue.Q, withFlip.Q);
    }

    [Fact]
    public void ConvertFlipLeavesUnlistedTypesUnchanged()
    {
        // cvt_flip() default: return type (src/softmagic.c:1071-1073).
        MagicRule rule = RuleTestHelper.ParseRule("0\tmelong\tx\tt");
        ExtractedValue v = new();
        ValueExtractor.Extract(rule, Bits, 0, v);
        Assert.True(ValueConverter.Convert(rule, v, flip: true));
        Assert.Equal(0x34127856U, v.L);
    }
}

public sealed class MaskOperatorTests
{
    private static readonly byte[] Bits = [0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC, 0xDE, 0xF0];

    // ---------- byte, signed (DO_CVT1 with int8_t, src/softmagic.c:1113-1136) ----------
    // 0x85 as sbyte is -123 (CAST(signed char, 0x85)).

    [Theory]
    [InlineData("+3", (sbyte)-120)]  // -123 + 3 = -120
    [InlineData("-3", (sbyte)-126)]  // -123 - 3 = -126
    [InlineData("*4", (sbyte)20)]    // -123 * 4 = -492; C wraps mod 256 -> 20 (0x14)
    [InlineData("/2", (sbyte)-61)]   // C truncates toward zero: -123 / 2 = -61
    [InlineData("%2", (sbyte)-1)]    // remainder takes the dividend's sign: -123 % 2 = -1
    [InlineData("&0xF0", (sbyte)-128)] // -123 & -16 == -128
    [InlineData("|0x01", (sbyte)-123)] // 0x85 | 0x01 == 0x85
    [InlineData("^0xFF", (sbyte)122)]  // -123 ^ -1 == 122
    public void SignedByteMaskArithmetic(string op, sbyte expected)
    {
        MagicRule rule = RuleTestHelper.ParseRule("0\tbyte" + op + "\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x85, 0x00, 0x00, 0x00], 0);
        Assert.Equal(expected, v.Sb);
    }

    [Fact]
    public void SignedByteInverseOnly()
    {
        // mask_op = FILE_OPINVERSE with num_mask == 0: only the ~ applies, no arithmetic
        // (src/softmagic.c:1133-1136). oracle: "0 byte~ 0x7A" matches the byte 0x85;
        // "0 byte~+1 0xBC" matches 0x42 (see SignedByteInverseAfterArithmetic).
        MagicRule rule = RuleTestHelper.ParseRule("0\tbyte~\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x85, 0x00, 0x00], 0);
        Assert.Equal((sbyte)0x7A, v.Sb); // ~-123 == 122
    }

    [Fact]
    public void SignedByteInverseAfterArithmetic()
    {
        // ~+1: arithmetic first, then bitwise NOT (src/softmagic.c:1114-1136).
        // oracle: "0 byte~+1 0xBC" matches the byte 0x42 ((~(0x42+1)) == 0xBC).
        MagicRule rule = RuleTestHelper.ParseRule("0\tubyte~+1\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x42, 0x00, 0x00], 0);
        Assert.Equal((byte)0xBC, v.B);
    }

    [Theory]
    [InlineData("+3", (byte)136)]
    [InlineData("-3", (byte)130)]
    [InlineData("*4", (byte)20)]     // 133 * 4 = 532; wraps mod 256 -> 20
    [InlineData("/2", (byte)66)]     // 133 / 2 = 66
    [InlineData("%2", (byte)1)]
    [InlineData("&0xF0", (byte)0x80)]
    [InlineData("|0x01", (byte)0x85)]
    [InlineData("^0xFF", (byte)0x7A)]
    public void UnsignedByteMaskArithmetic(string op, byte expected)
    {
        MagicRule rule = RuleTestHelper.ParseRule("0\tubyte" + op + "\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x85, 0x00, 0x00], 0);
        Assert.Equal(expected, v.B);
    }

    // ---------- short (DO_CVT1 with int16_t/uint16_t, src/softmagic.c:1113-1136) ----------

    [Theory]
    [InlineData("+1", 0x1235)]
    [InlineData("-1", 0x1233)]
    [InlineData("*2", 0x2468)]
    [InlineData("/2", 0x091A)]   // 0x1234 / 2 == 0x091A (integer division)
    [InlineData("%2", 0x0000)]
    [InlineData("&0x00FF", 0x0034)]
    [InlineData("|0xFF00", 0xFF34)]
    [InlineData("^0xFFFF", 0xEDCB)]
    public void BeShortMaskArithmetic(string op, int expected)
    {
        MagicRule rule = RuleTestHelper.ParseRule("0\tbeshort" + op + "\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, Bits, 0);
        Assert.Equal((short)expected, v.Sh);
    }

    [Fact]
    public void UnsignedShortAddWrapsAtSixteenBits()
    {
        // (ushort)(0xFFFF + 1) == 0
        MagicRule rule = RuleTestHelper.ParseRule("0\tuleshort+1\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0xFF, 0xFF], 0);
        Assert.Equal((ushort)0, v.H);
    }

    [Fact]
    public void SignedShortAddWrapsAtSixteenBits()
    {
        // (short)(0x7FFF + 1) == -32768 after C truncation to int16_t
        MagicRule rule = RuleTestHelper.ParseRule("0\tshort+1\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0xFF, 0x7F], 0); // LE 0x7FFF
        Assert.Equal(short.MinValue, v.Sh);
    }

    // ---------- long (DO_CVT1 with int32_t/uint32_t, src/softmagic.c:1113-1136) ----------

    [Theory]
    [InlineData("+1", 0x12345679U)]
    [InlineData("-1", 0x12345677U)]
    [InlineData("*2", 0x2468ACF0U)]
    [InlineData("/2", 0x091A2B3CU)]
    [InlineData("%7", 0x12345678U % 7U)]
    [InlineData("&0xFF00FF00", 0x12005600U)]
    [InlineData("|0x0000FF00", 0x1234FF78U)]
    [InlineData("^0xFFFFFFFF", 0xEDCBA987U)]
    public void BeLongMaskArithmetic(string op, uint expected)
    {
        MagicRule rule = RuleTestHelper.ParseRule("0\tubelong" + op + "\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, Bits, 0);
        Assert.Equal(expected, v.L);
    }

    [Fact]
    public void UnsignedLongAddWrapsAtThirtyTwoBits()
    {
        // (uint)(0xFFFFFFFF + 1) == 0
        MagicRule rule = RuleTestHelper.ParseRule("0\tulelong+1\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0xFF, 0xFF, 0xFF, 0xFF], 0);
        Assert.Equal(0U, v.L);
    }

    [Fact]
    public void SignedLongMultiplyWrapsAtThirtyTwoBits()
    {
        // 0x40000000 * 4 == 0 mod 2^32
        MagicRule rule = RuleTestHelper.ParseRule("0\tlong*4\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x00, 0x00, 0x00, 0x40], 0); // LE 0x40000000
        Assert.Equal(0, v.Sl);
    }

    [Fact]
    public void SignedLongAddDoesNotOverflowCheckButWraps()
    {
        // 0x7FFFFFFF + 1 == int.MinValue (unchecked)
        MagicRule rule = RuleTestHelper.ParseRule("0\tlong+1\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0xFF, 0xFF, 0xFF, 0x7F], 0); // LE 0x7FFFFFFF
        Assert.Equal(int.MinValue, v.Sl);
    }

    // ---------- quad (DO_CVT1 with int64_t/uint64_t, src/softmagic.c:1113-1136) ----------

    [Fact]
    public void UnsignedQuadAddWrapsAtSixtyFourBits()
    {
        // (uint64_t)(0xFFFFFFFFFFFFFFFF + 1) == 0
        MagicRule rule = RuleTestHelper.ParseRule("0\tulequad+1\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF], 0);
        Assert.Equal(0UL, v.Q);
    }

    [Fact]
    public void SignedQuadMultiplyWrapsAtSixtyFourBits()
    {
        // 0x7FFFFFFFFFFFFFFF * 2 == 0xFFFFFFFFFFFFFFFE == -2 (unchecked)
        MagicRule rule = RuleTestHelper.ParseRule("0\tquad*2\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F], 0); // LE 0x7FFFFFFFFFFFFFFF
        Assert.Equal(-2L, v.Sq);
    }

    // ---------- float / double mask ops (DO_CVT2, src/softmagic.c:1169-1202) ----------
    // Only ADD, MINUS, MULTIPLY, DIVIDE exist for floats; the parser accepts the other
    // ops but they hit the (empty) switch and are ignored, and FILE_OPINVERSE is never
    // applied to floats (src/softmagic.c:1171-1184).

    [Theory]
    [InlineData("+2", 6.0f, 8.0f)]
    [InlineData("-2", 6.0f, 4.0f)]
    [InlineData("*3", 2.0f, 6.0f)]
    [InlineData("/2", 6.0f, 3.0f)]
    public void FloatMaskArithmetic(string op, float input, float expected)
    {
        MagicRule rule = RuleTestHelper.ParseRule("0\tfloat" + op + "\tx\tt");
        byte[] bits = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bits, input); // union storage is LE
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, bits, 0);
        Assert.Equal(expected, v.F);
    }

    // Mask operands are C integers (strtoull, src/apprentice.c:1922-1924); double rules
    // in Magdir files use integer masks.
    [Theory]
    [InlineData("+2", 1.0d, 3.0d)]
    [InlineData("-2", 4.0d, 2.0d)]
    [InlineData("*4", 2.5d, 10.0d)]
    [InlineData("/4", 10.0d, 2.5d)]
    public void DoubleMaskArithmetic(string op, double input, double expected)
    {
        MagicRule rule = RuleTestHelper.ParseRule("0\tdouble" + op + "\tx\tt");
        byte[] bits = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(bits, input); // union storage is LE
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, bits, 0);
        Assert.Equal(expected, v.D);
    }

    [Fact]
    public void FloatInverseOpIsIgnoredLikeUpstream()
    {
        // DO_CVT2 never looks at FILE_OPINVERSE; "~" on a float rule is a no-op value-wise.
        MagicRule rule = RuleTestHelper.ParseRule("0\tfloat~\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x00, 0x00, 0xC0, 0x3F], 0); // 1.5f
        Assert.Equal(1.5f, v.F);
    }

    [Fact]
    public void FloatOpWithNumericMaskZeroSkipsTheOperation()
    {
        // if (m->num_mask) guards the whole DO_CVT2 body; "float/0" stores num_mask == 0
        // (parse-time file_signextend() of 0), so the division never happens and no
        // diagnostic is emitted. oracle: "0 float/0 3.0" on 6.0 prints "data" and no error.
        MagicRule rule = RuleTestHelper.ParseRule("0\tfloat/0\tx\tt");
        byte[] bits = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(bits, 6.0f);
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, bits, 0);
        Assert.Equal(6.0f, v.F);
    }
}

public sealed class ConvertFailureTests
{
    // mconvert() returns 0 on zero divide / overflow / underflow; the rule does not
    // match and upstream reports "zerodivide/overflow/underflow in mconvert()"
    // (src/softmagic.c:1361-1366). These tests assert the false return of Convert().

    public static TheoryData<string, byte[]> ZeroDivideCases => new()
    {
        // Unsigned masks are NOT sign-extended by the parser, so truncation to zero
        // reaches the CAST(type, num_mask) == 0 guard (src/softmagic.c:1119-1123).
        // oracle: "0 ubyte/256 x" prints "ERROR: line 1: zerodivide/overflow/underflow".
        { "0\tubyte/256\tx\tt", [0x42, 0x00, 0x00, 0x00] },
        { "0\tuleshort/65536\tx\tt", [0x42, 0x00, 0x00, 0x00] },
        // 0x100000000 truncated to uint32_t == 0
        // oracle: "0 ulong/4294967296 1" prints the same error.
        { "0\tulong/4294967296\tx\tt", [0x42, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00] },
        // CHECKOVFL(type, a, b, 32, 1): INT32_MIN / -1 (src/softmagic.c:1103-1107).
        // oracle: "0 long/-1 x" on 00 00 00 80 fails with the same error.
        { "0\tlong/-1\tx\tt", [0x00, 0x00, 0x00, 0x80] },
        { "0\tlong%-1\tx\tt", [0x00, 0x00, 0x00, 0x80] },
        // CHECKOVFL(type, a, b, 64, 1): INT64_MIN / -1 (src/softmagic.c:1108-1110).
        // oracle: "0 quad/-1 x" on 00 00 00 00 00 00 00 80 fails with the same error.
        { "0\tquad/-1\tx\tt", [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80] },
        { "0\tquad%-1\tx\tt", [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80] },
    };

    [Theory]
    [MemberData(nameof(ZeroDivideCases))]
    public void ConvertReturnsFalseOnZeroDivideOrOverflow(string ruleLine, byte[] buffer)
    {
        MagicRule rule = RuleTestHelper.ParseRule(ruleLine);
        ExtractedValue value = new();
        ValueExtractor.Extract(rule, buffer, 0, value);
        Assert.False(ValueConverter.Convert(rule, value));
    }

    [Fact]
    public void Signed32MaskZeroViaParseMeansNoOperation()
    {
        // parse_op_modifier() calls file_signextend() on the mask operand
        // (src/apprentice.c:1927); for a signed long, 4294967296 truncates to 0, so
        // num_mask == 0 and DO_CVT1 never applies any operation at all.
        // oracle: "0 long/4294967296 0" matches the zero long (value 0).
        MagicRule rule = RuleTestHelper.ParseRule("0\tlong/4294967296\tx\tt");
        Assert.Equal(0UL, rule.NumericMask);
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x2A, 0x00, 0x00, 0x00], 0);
        Assert.Equal(0x2A, v.Sl); // unchanged: no division happened
    }

    [Fact]
    public void Signed8MaskZeroViaParseMeansNoOperation()
    {
        // CAST(signed char, 256) == 0, same truncation path.
        MagicRule rule = RuleTestHelper.ParseRule("0\tbyte/256\tx\tt");
        Assert.Equal(0UL, rule.NumericMask);
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x2A, 0x00, 0x00], 0);
        Assert.Equal((sbyte)0x2A, v.Sb);
    }

    [Fact]
    public void Signed32MaskZeroAfterSignextendTruncatesBelowGuard()
    {
        // Constructed directly: file_signextend() truncates LONG constants to 32
        // bits, so for signed types the "(int)mask == 0" guard with a NONZERO num_mask
        // is unreachable through the parser. The unsigned paths (reachable via rule
        // text, e.g. ulong/4294967296 above) exercise the same guard. Here num_mask is
        // 0x100000000: nonzero, but (int)num_mask == 0.
        var rule = new MagicRule
        {
            Type = MagicFileType.Long,
            MaskOp = MagicOperator.OpDivide,
            NumericMask = 0x0000000100000000UL,
        };
        ExtractedValue value = new();
        ValueExtractor.Extract(rule, [0x2A, 0x00, 0x00, 0x00], 0, value);
        Assert.False(ValueConverter.Convert(rule, value));
    }

    [Fact]
    public void DivideByMinusOneOfNonMinValueSucceeds()
    {
        // 100 / -1 == -100 (no CHECKOVFL: operand is not INT32_MIN)
        // oracle: "0 long/-1 =-100" matches the little-endian 100.
        MagicRule rule = RuleTestHelper.ParseRule("0\tlong/-1\t=-100\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x64, 0x00, 0x00, 0x00], 0);
        Assert.Equal(-100, v.Sl);
    }

    [Fact]
    public void ModuloByMinusOneOfNonMinValueSucceeds()
    {
        // 100 % -1 == 0
        MagicRule rule = RuleTestHelper.ParseRule("0\tlong%-1\t=0\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x64, 0x00, 0x00, 0x00], 0);
        Assert.Equal(0, v.Sl);
    }

    [Fact]
    public void EightBitSignedMinDividedByMinusOneDoesNotHitCheckovfl()
    {
        // CHECKOVFL only applies at sizes 32 and 64; int8 ops promote to int,
        // so -128 / -1 promotes to 128 and truncates back to sbyte -128 (wraps),
        // exactly like C. oracle: "0 byte/-1 x" matches the byte 0x80.
        MagicRule rule = RuleTestHelper.ParseRule("0\tbyte/-1\tx\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x80, 0x00, 0x00], 0);
        Assert.Equal((sbyte)-128, v.Sb);
    }

    [Fact]
    public void SignedByteMaskIsSignExtendedAtParse()
    {
        // parse_op_modifier() calls file_signextend() on the mask operand
        // (src/apprentice.c:1927). For a signed byte, 0x80 becomes 0xFFFFFFFFFFFFFF80.
        // oracle: "0 byte&0x80 0x80" matches the byte 0x80.
        MagicRule rule = RuleTestHelper.ParseRule("0\tbyte&0x80\tx\tt");
        Assert.Equal(0xFFFFFFFFFFFFFF80UL, rule.NumericMask);
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x85, 0x00, 0x00], 0);
        Assert.Equal((sbyte)-128, v.Sb); // 0x85 & 0x80 == 0x80 == -128
    }

    [Fact]
    public void Beid3AsRuleTypeNeverConverts()
    {
        // FILE_BEID3/FILE_LEID3 have no case in mconvert(); the default path calls
        // file_magerror("invalid type %d in mconvert()") and returns 0
        // (src/softmagic.c:1353-1357). beid3/leid3 only make sense as indirect
        // operand types (in_type, src/softmagic.c:1803-1819).
        MagicRule rule = RuleTestHelper.ParseRule("0\tbeid3\tx\tt");
        ExtractedValue v = new();
        ValueExtractor.Extract(rule, [0x00, 0x00, 0x00, 0x00], 0, v);
        Assert.False(ValueConverter.Convert(rule, v));
    }
}
