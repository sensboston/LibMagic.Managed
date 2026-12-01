// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Tests for mcopy() (src/softmagic.c:1378-1520) and mconvert() (src/softmagic.c:1204-1368)
// on the string types: FILE_STRING, FILE_PSTRING (all four length encodings plus the
// PSTRING_LENGTH_INCLUDES_ITSELF modifier), FILE_BESTRING16, FILE_LESTRING16 and
// FILE_OCTAL.
//
// Every rule line is parsed by the real parser (MagicTextParser), so the string
// modifiers are set exactly as parse_string_modifier() does it
// (src/apprentice.c:1931-2032). Expected values were derived from the FILE5_48 sources
// and cross-checked with a native file binary built from that tag ("oracle: ..." notes
// say what it prints). Line numbers in comments refer to src/softmagic.c at tag FILE5_48.

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class StringConversionTests
{
    // ---------- mcopy(): plain strings and the str_range clamp ----------

    [Fact]
    public void StringCopyFillsTheUnionAndZeroPads()
    {
        // memcpy(p, s + offset, nbytes) then zero fill to sizeof(*p) = 128
        // (src/softmagic.c:1499-1516).
        MagicRule rule = RuleTestHelper.ParseRule("0\tstring\tABC\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x41, 0x42, 0x43], 0);
        Assert.Equal(new byte[] { 0x41, 0x42, 0x43 }, v.ReadBytes(0, 3).ToArray());
        Assert.Equal(0, v.ReadBytes(3, 1)[0]);
    }

    [Fact]
    public void StringRangeClampsTheCopyLengthOnly()
    {
        // if (m->str_range != 0 && m->str_range < sizeof(*p)) size = m->str_range;
        // (src/softmagic.c:1478-1488). Only bytes 0..1 are filled here, so byte 2 keeps
        // the zero it had; the comparison still runs with the full pattern
        // (vallen is 3, magiccheck() calls file_strncmp() with vallen).
        // oracle: "0 string/2 ABC" does not match 41 42 43.
        MagicRule rule = RuleTestHelper.ParseRule("0\tstring/2\tABC\tt");
        var v = new ExtractedValue();
        ValueExtractor.Extract(rule, [0x41, 0x42, 0x43], 0, v);
        Assert.Equal(new byte[] { 0x41, 0x42, 0x00 }, v.ReadBytes(0, 3).ToArray());
    }

    [Fact]
    public void StringRangeAboveTheUnionSizeIsIgnored()
    {
        // m->str_range < sizeof(*p) is required for the clamp; 200 leaves size 128.
        MagicRule rule = RuleTestHelper.ParseRule("0\tstring/200\tABC\tt");
        var v = new ExtractedValue();
        ValueExtractor.Extract(rule, [0x41, 0x42, 0x43], 0, v);
        Assert.Equal(new byte[] { 0x41, 0x42, 0x43 }, v.ReadBytes(0, 3).ToArray());
    }

    // ---------- mconvert(): the null-terminate-and-eat-trailing-return case ----------

    [Fact]
    public void StringConvertOnlyForcesTheLastUnionByteToNul()
    {
        // case FILE_STRING/FILE_BESTRING16/FILE_LESTRING16/FILE_OCTAL:
        // p->s[sizeof(p->s) - 1] = '\0' (src/softmagic.c:1233-1240).
        MagicRule rule = RuleTestHelper.ParseRule("0\tstring\tA\tt");
        var v = new ExtractedValue();
        byte[] all = new byte[128];
        Array.Fill(all, (byte)'Z');
        ValueExtractor.Extract(rule, all, 0, v);
        Assert.Equal((byte)'Z', v.ReadBytes(127, 1)[0]);
        Assert.True(ValueConverter.Convert(rule, v));
        Assert.Equal(0, v.ReadBytes(127, 1)[0]);
        Assert.Equal((byte)'Z', v.ReadBytes(126, 1)[0]);
    }

    // ---------- mconvert(): FILE_PSTRING ----------

    [Fact]
    public void PString1BeShiftsThePayloadDownOverTheLengthByte()
    {
        // ptr1 = p->s; ptr2 = ptr1 + 1; len = file_pstring_get_length() = 3;
        // while (len--) *ptr1++ = *ptr2++; *ptr1 = '\0'; (src/softmagic.c:1241-1266)
        MagicRule rule = RuleTestHelper.ParseRule("0\tpstring\tABC\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x03, 0x41, 0x42, 0x43], 0);
        Assert.Equal(new byte[] { 0x41, 0x42, 0x43, 0x00 }, v.ReadBytes(0, 4).ToArray());
    }

    [Theory]
    // The four encodings of a length of 3; the default (no modifier) is PSTRING_1_LE
    // (src/apprentice.c:2339), the same as /B because PSTRING_1_BE == PSTRING_1_LE.
    [InlineData("0\tpstring\tA\tt", new byte[] { 0x01, 0x41 })]
    [InlineData("0\tpstring/B\tA\tt", new byte[] { 0x01, 0x41 })]
    [InlineData("0\tpstring/h\tA\tt", new byte[] { 0x01, 0x00, 0x41 })]
    [InlineData("0\tpstring/H\tA\tt", new byte[] { 0x00, 0x01, 0x41 })]
    [InlineData("0\tpstring/l\tA\tt", new byte[] { 0x01, 0x00, 0x00, 0x00, 0x41 })]
    [InlineData("0\tpstring/L\tA\tt", new byte[] { 0x00, 0x00, 0x00, 0x01, 0x41 })]
    public void PStringLengthEncodingsAreDecoded(string ruleLine, byte[] data)
    {
        MagicRule rule = RuleTestHelper.ParseRule(ruleLine);
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, data, 0);
        Assert.Equal(new byte[] { 0x41, 0x00 }, v.ReadBytes(0, 2).ToArray());
        // vallen counts the length prefix (src/apprentice.c:3182): the 1-byte pattern
        // plus 1, 2 or 4 prefix bytes, and the prefix size is the data length minus the
        // single payload byte.
        int prefixSize = data.Length - 1;
        Assert.Equal(1 + prefixSize, rule.ValueLength);
    }

    [Fact]
    public void PStringValueLengthIncludesThePrefix()
    {
        // getstr(): m->vallen += file_pstring_length_size() (src/apprentice.c:3186-3188).
        // The /J flag does not change the stored length; it only changes how the length
        // prefix is interpreted at match time.
        MagicRule one = RuleTestHelper.ParseRule("0\tpstring\tABC\tt");
        MagicRule two = RuleTestHelper.ParseRule("0\tpstring/h\tABC\tt");
        MagicRule four = RuleTestHelper.ParseRule("0\tpstring/l\tABC\tt");
        MagicRule fourJ = RuleTestHelper.ParseRule("0\tpstring/lJ\tABC\tt");
        Assert.Equal(4, one.ValueLength);
        Assert.Equal(5, two.ValueLength);
        Assert.Equal(7, four.ValueLength);
        Assert.Equal(7, fourJ.ValueLength);
    }

    [Fact]
    public void PStringLengthIncludesItselfSubtractsThePrefix()
    {
        // PSTRING_LENGTH_INCLUDES_ITSELF: len -= file_pstring_length_size()
        // (src/apprentice.c:3684-3688). A declared 4 with a 1-byte prefix is a
        // payload of 3 bytes.
        MagicRule rule = RuleTestHelper.ParseRule("0\tpstring/BJ\tABC\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x04, 0x41, 0x42, 0x43], 0);
        Assert.Equal(new byte[] { 0x41, 0x42, 0x43, 0x00 }, v.ReadBytes(0, 4).ToArray());
    }

    [Fact]
    public void PStringDeclaredLengthShorterThanItsPrefixUnderflowsAndClampsToTheMaximum()
    {
        // len -= l on size_t: a declared 0 with a 2-byte prefix becomes 2^64 - 2, and
        // the >= sizeof(p->s) clamp then caps it at 126 (src/softmagic.c:1254-1256).
        // oracle: "0 pstring/hJ ABC" matches 00 00 41 42 43 (the shifted copy is
        // zero-filled because the clamp walks over the zero padding).
        MagicRule rule = RuleTestHelper.ParseRule("0\tpstring/hJ\tABC\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x00, 0x00, 0x41, 0x42, 0x43], 0);
        Assert.Equal((byte)0x41, v.ReadBytes(0, 1)[0]);
        Assert.Equal((byte)0x42, v.ReadBytes(1, 1)[0]);
        Assert.Equal((byte)0x43, v.ReadBytes(2, 1)[0]);
        Assert.Equal(0, v.ReadBytes(126, 1)[0]);
    }

    [Fact]
    public void PStringLengthAboveTheUnionIsClampedToTheMaximum()
    {
        // if (len >= sizeof(p->s) - sz) len = sizeof(p->s) - sz; (src/softmagic.c:1254-1256).
        // A declared 200 with a 1-byte prefix shifts 127 bytes, so the NUL lands at
        // index 127.
        MagicRule rule = RuleTestHelper.ParseRule("0\tpstring\tABC\tt");
        byte[] data = new byte[128];
        data[0] = 200;
        Array.Fill(data, (byte)'A', 1, 127);
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, data, 0);
        Assert.Equal((byte)'A', v.ReadBytes(126, 1)[0]);
        Assert.Equal(0, v.ReadBytes(127, 1)[0]);
    }

    [Fact]
    public void PStringZeroLengthGivesAnEmptyString()
    {
        // len = 0: no shift, just *ptr1 = '\0'. oracle: "0 pstring/h \\0" matches
        // 00 00 00 00.
        MagicRule rule = RuleTestHelper.ParseRule("0\tpstring/h\t\\0\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x00, 0x00, 0x00, 0x00], 0);
        Assert.Equal(0, v.ReadBytes(0, 1)[0]);
    }

    // ---------- mcopy(): FILE_BESTRING16 / FILE_LESTRING16 ----------

    [Fact]
    public void BeString16CopiesEverySecondByteStartingAfterTheFirst()
    {
        // src = s + offset; if (FILE_BESTRING16) src++; then src += 2 per byte
        // (src/softmagic.c:1448-1451).
        MagicRule rule = RuleTestHelper.ParseRule("0\tbestring16\tABC\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x00, 0x41, 0x00, 0x42, 0x00, 0x43], 0);
        Assert.Equal(new byte[] { 0x41, 0x42, 0x43, 0x00 }, v.ReadBytes(0, 4).ToArray());
    }

    [Fact]
    public void LeString16CopiesEverySecondByteStartingAtOffset()
    {
        MagicRule rule = RuleTestHelper.ParseRule("0\tlestring16\tABC\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x41, 0x00, 0x42, 0x00, 0x43, 0x00], 0);
        Assert.Equal(new byte[] { 0x41, 0x42, 0x43, 0x00 }, v.ReadBytes(0, 4).ToArray());
    }

    [Fact]
    public void BeString16TurnsAnUnalignedNulIntoASpace()
    {
        // if (*dst == '\0' && *(src - 1) != '\0') *dst = ' '; (src/softmagic.c:1465-1474):
        // the high byte of a BE pair decides whether the low byte's NUL is a separator
        // or a terminator. A pair that is all NUL ends the string.
        // oracle: "0 bestring16 A\\ B" matches 00 41 41 00 00 42 (A, space, B) and
        // does not match 00 41 00 00 00 42 (that is "A" followed by the terminator).
        MagicRule rule = RuleTestHelper.ParseRule("0\tbestring16\tA\\ B\tt");
        byte[] data = [0x00, 0x41, 0x41, 0x00, 0x00, 0x42];
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, data, 0);
        Assert.Equal(new byte[] { 0x41, 0x20, 0x42, 0x00 }, v.ReadBytes(0, 4).ToArray());
    }

    [Fact]
    public void LeString16TurnsAnUnalignedNulIntoASpace()
    {
        // For LE the partner is the high byte of the same pair, *(src + 1), and it must
        // be inside the buffer (src + 1 < esrc). oracle: "0 lestring16 A\\ B" matches
        // 41 00 00 41 42 00 and does not match 41 00 00 00 42 00.
        MagicRule rule = RuleTestHelper.ParseRule("0\tlestring16\tA\\ B\tt");
        byte[] data = [0x41, 0x00, 0x00, 0x41, 0x42, 0x00];
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, data, 0);
        Assert.Equal(new byte[] { 0x41, 0x20, 0x42, 0x00 }, v.ReadBytes(0, 4).ToArray());
    }

    [Fact]
    public void String16TruncatedBufferStopsAtTheLastCompletePair()
    {
        // The loop stops at esrc = s + nbytes, so a half pair at the end is ignored and
        // the string ends there. oracle: "0 bestring16 ABC" does not match 00 41 00 42
        // (only "AB" is there) and matches 00 41 00 42 00 43.
        MagicRule rule = RuleTestHelper.ParseRule("0\tbestring16\tABC\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x00, 0x41, 0x00, 0x42], 0);
        Assert.Equal(new byte[] { 0x41, 0x42, 0x00 }, v.ReadBytes(0, 3).ToArray());
    }

    [Fact]
    public void String16OffsetPastTheBufferLeavesOnlyTheTerminator()
    {
        // if (offset >= nbytes) break; then *edst = '\0' (src/softmagic.c:1457-1459,
        // 1475). The bytes after output[0] are untouched by this path - here the target
        // starts zeroed.
        MagicRule rule = RuleTestHelper.ParseRule("10\tbestring16\tx\tt");
        var v = new ExtractedValue();
        ValueExtractor.Extract(rule, [0x41, 0x42], 10, v);
        Assert.Equal(0, v.ReadBytes(0, 1)[0]);
        Assert.Equal(0, v.ReadBytes(127, 1)[0]);
    }

    [Fact]
    public void String16StopsWritingAtTheUnionBoundary()
    {
        // dst < edst with edst = &p->s[127]: the 128th byte of a bestring16 stream is
        // where the loop breaks (src/softmagic.c:1460-1464). 128 pairs -> 127 bytes.
        // oracle: "0 bestring16 x" on 256 bytes matches; byte 127 of the value is NUL.
        MagicRule rule = RuleTestHelper.ParseRule("0\tbestring16\tx\tt");
        byte[] data = new byte[256];
        for (int i = 0; i < 128; i++)
        {
            data[(i * 2) + 1] = (byte)(0x30 + (i % 10));
        }

        ExtractedValue v = RuleTestHelper.ConvertRule(rule, data, 0);
        Assert.Equal((byte)'6', v.ReadBytes(126, 1)[0]); // i = 126 -> 0x30 + 6
        Assert.Equal(0, v.ReadBytes(127, 1)[0]);
    }

    // ---------- mconvert(): FILE_OCTAL ----------

    [Fact]
    public void OctalConvertOnlyTerminatesTheUnion()
    {
        // FILE_OCTAL shares the string case of mconvert() (src/softmagic.c:1233-1240);
        // the octal value itself is parsed later, by magiccheck()'s strtoull() only in
        // the INDIR path - as a rule type it is a plain string compare.
        MagicRule rule = RuleTestHelper.ParseRule("0\toctal\t123\tt");
        ExtractedValue v = RuleTestHelper.ConvertRule(rule, [0x31, 0x32, 0x33], 0);
        Assert.Equal(new byte[] { 0x31, 0x32, 0x33 }, v.ReadBytes(0, 3).ToArray());
    }
}
