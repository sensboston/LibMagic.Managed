// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e),
// base-0 conversion used by getvalue() (src/apprentice.c:2922-3010) and eatsize()
// (src/apprentice.c:3273-3293).
// glibc is the reference implementation: all expected values below were measured by
// calling strtoull/strtol in the local C library (the same semantics glibc documented
// for base 0), except where noted. Line numbers in comments refer to src/apprentice.c.

using LibMagic.Managed.Compiler;

namespace LibMagic.Managed.Tests.Compiler;

public sealed class CIntegerParserTests
{
    private static CIntegerParseResult ParseU(string s) => CIntegerParser.ParseUnsignedBase0(System.Text.Encoding.ASCII.GetBytes(s));

    private static CIntegerParseResult ParseS(string s) => CIntegerParser.ParseSignedBase0(System.Text.Encoding.ASCII.GetBytes(s));

    [Theory]
    [InlineData("0", 0UL, 1, false)]
    [InlineData("08", 0UL, 1, false)]              // octal: only "0" parses, '8' stops  (glibc: strtoull("08") -> 0, endptr at '8')
    [InlineData("010", 8UL, 3, false)]             // octal
    [InlineData("0777", 511UL, 4, false)]          // octal
    [InlineData("177", 177UL, 3, false)]           // decimal
    [InlineData("09", 0UL, 1, false)]              // '9' is not octal
    [InlineData("00", 0UL, 2, false)]
    [InlineData("000", 0UL, 3, false)]
    [InlineData("0x1F", 31UL, 4, false)]
    [InlineData("0X1f", 31UL, 4, false)]
    [InlineData("0XABCDEF", 11259375UL, 8, false)]
    [InlineData("0xaB", 171UL, 4, false)]
    [InlineData("0x", 0UL, 1, false)]              // no hex digits: parses "0" only (glibc behavior)
    [InlineData("0X", 0UL, 1, false)]
    [InlineData("0xg", 0UL, 1, false)]             // no hex digits after 0x: parses "0" only
    [InlineData("0b101", 0UL, 1, false)]           // base 0 has no binary: 'b' stops after "0"
    [InlineData("1_000", 1UL, 1, false)]           // C99 digit separators are not supported
    [InlineData("+5", 5UL, 2, false)]
    [InlineData("-5", 18446744073709551611UL, 2, false)]  // -5 mod 2^64 (glibc)
    [InlineData("  5", 5UL, 3, false)]
    [InlineData("\t\n5", 5UL, 3, false)]
    [InlineData("\r\n42", 42UL, 4, false)]
    [InlineData("  42  ", 42UL, 4, false)]         // trailing whitespace not consumed
    [InlineData("  -42", 18446744073709551574UL, 5, false)]
    [InlineData("+0x10", 16UL, 5, false)]
    [InlineData("-0x10", 18446744073709551600UL, 5, false)]
    [InlineData("-0", 0UL, 2, false)]
    [InlineData("123abc", 123UL, 3, false)]        // stops at first non-digit
    public void ParseUnsignedBase0MatchesGlibc(string input, ulong expected, int consumed, bool rangeError)
    {
        CIntegerParseResult r = ParseU(input);

        Assert.True(r.HasValue);
        Assert.Equal(expected, r.UnsignedValue);
        Assert.Equal(consumed, r.ConsumedBytes);
        Assert.Equal(rangeError, r.RangeError);
    }

    [Theory]
    [InlineData("18446744073709551615", ulong.MaxValue, 20, false)]       // ULLONG_MAX, ok
    [InlineData("18446744073709551616", ulong.MaxValue, 20, true)]        // 2^64: ERANGE, clamped
    [InlineData("18446744073709551614", 18446744073709551614UL, 20, false)]
    [InlineData("07777777777777777777777777", ulong.MaxValue, 26, true)]  // octal overflow: ERANGE
    [InlineData("0xffffffffffffffff", ulong.MaxValue, 18, false)]
    [InlineData("0xfffffffffffffffff", ulong.MaxValue, 19, true)]         // 9 hex digits too many: ERANGE
    [InlineData("0x10000000000000000", ulong.MaxValue, 19, true)]         // 2^64: ERANGE
    [InlineData("99999999999999999999999", ulong.MaxValue, 23, true)]     // decimal overflow: ERANGE
    [InlineData("9223372036854775808", 9223372036854775808UL, 19, false)] // fits strtoull (only strtol is capped at LLONG_MAX)
    [InlineData("-9223372036854775808", 9223372036854775808UL, 20, false)] // magnitude 2^63 fits strtoull
    [InlineData("-9223372036854775809", 9223372036854775807UL, 20, false)] // 2^64 - 9223372036854775809 = 9223372036854775807 (glibc)
    [InlineData("-18446744073709551615", 1UL, 21, false)]                 // -(2^64-1) wraps to 1 (glibc)
    [InlineData("-18446744073709551616", ulong.MaxValue, 21, true)]       // magnitude 2^64: ERANGE (glibc)
    [InlineData("-18446744073709551617", ulong.MaxValue, 21, true)]       // magnitude > 2^64: ERANGE (glibc)
    [InlineData("-0xffffffffffffffff", 1UL, 19, false)]                   // -(2^64-1) wraps to 1 (glibc)
    public void ParseUnsignedBase0OverflowMatchesGlibc(string input, ulong expected, int consumed, bool rangeError)
    {
        CIntegerParseResult r = ParseU(input);

        Assert.True(r.HasValue);
        Assert.Equal(expected, r.UnsignedValue);
        Assert.Equal(consumed, r.ConsumedBytes);
        Assert.Equal(rangeError, r.RangeError);
    }

    [Fact]
    public void ParseUnsignedBase0HasNoValueWhenNoDigits()
    {
        Assert.False(ParseU(string.Empty).HasValue);
        Assert.Equal(0, ParseU(string.Empty).ConsumedBytes);
        Assert.False(ParseU("-").HasValue);   // sign but no digits (glibc: endptr == nptr)
        Assert.Equal(0, ParseU("-").ConsumedBytes);
        Assert.False(ParseU("+").HasValue);
        Assert.False(ParseU("abc").HasValue);
        Assert.False(ParseU("x10").HasValue);
    }

    [Theory]
    [InlineData("2147483648", 2147483648L, 10, false)]
    [InlineData("-2147483649", -2147483649L, 11, false)]
    [InlineData("9223372036854775807", long.MaxValue, 19, false)]
    [InlineData("9223372036854775808", long.MaxValue, 19, true)]          // LLONG_MAX + ERANGE
    [InlineData("-9223372036854775807", -9223372036854775807L, 20, false)]
    [InlineData("-9223372036854775808", long.MinValue, 20, false)]        // LLONG_MIN is exactly representable
    [InlineData("-9223372036854775809", long.MinValue, 20, true)]         // LLONG_MIN - 1: ERANGE
    [InlineData("18446744073709551615", long.MaxValue, 20, true)]         // > LLONG_MAX: ERANGE
    [InlineData("0x7fffffffffffffff", long.MaxValue, 18, false)]
    [InlineData("0x8000000000000000", long.MaxValue, 18, true)]           // 2^63: ERANGE for signed
    [InlineData("010", 8L, 3, false)]
    [InlineData("08", 0L, 1, false)]                                      // parses "0", stops at '8' (glibc)
    [InlineData("-1", -1L, 2, false)]
    public void ParseSignedBase0MatchesGlibc(string input, long expected, int consumed, bool rangeError)
    {
        CIntegerParseResult r = ParseS(input);

        Assert.True(r.HasValue);
        Assert.Equal(expected, r.SignedValue);
        Assert.Equal(consumed, r.ConsumedBytes);
        Assert.Equal(rangeError, r.RangeError);
    }

    [Fact]
    public void ParseSignedBase0HasNoValueWhenNoDigits()
    {
        Assert.False(ParseS(string.Empty).HasValue);
        Assert.False(ParseS("-").HasValue);
        Assert.False(ParseS("  - 5").HasValue);
    }

    [Fact]
    public void ConsumedBytesCoversSignAndDigitsOnly()
    {
        // glibc stops at the first non-consumed character; everything from it on is left for the caller
        CIntegerParseResult r = ParseU("0x1F.5");

        Assert.Equal(31UL, r.UnsignedValue);
        Assert.Equal(4, r.ConsumedBytes); // "0x1F"; '.' not consumed
    }

    [Fact]
    public void RangeErrorStillConsumesAllDigits()
    {
        // glibc leaves endptr after all digits even on ERANGE
        CIntegerParseResult r = ParseU("99999999999999999999999.5");

        Assert.True(r.RangeError);
        Assert.Equal(23, r.ConsumedBytes);
    }

    [Theory]
    // eatsize() cases (src/apprentice.c:3273-3293): optional u/U then one of lLsShHbBcC.
    // LOWCASE applies ASCII case-insensitivity (src/apprentice.c:58,3277-3283).
    [InlineData("UL", 0, 2)]
    [InlineData("Ul", 0, 2)]
    [InlineData("uL", 0, 2)]
    [InlineData("ul", 0, 2)]
    [InlineData("L", 0, 1)]
    [InlineData("l", 0, 1)]
    [InlineData("S", 0, 1)]
    [InlineData("s", 0, 1)]
    [InlineData("H", 0, 1)]
    [InlineData("h", 0, 1)]
    [InlineData("B", 0, 1)]
    [InlineData("b", 0, 1)]
    [InlineData("C", 0, 1)]
    [InlineData("c", 0, 1)]
    [InlineData("HH", 0, 1)]      // only ONE size letter is eaten (switch, not loop)
    [InlineData("ll", 0, 1)]      // same for 'l'
    [InlineData("u", 0, 1)]       // trailing 'u' is eaten, no size letter follows
    [InlineData("uq", 0, 1)]      // 'q' is NOT eaten (no 'q' case)
    [InlineData("q", 0, 0)]       // not a size letter at all
    [InlineData("x", 0, 0)]
    [InlineData("UU", 0, 1)]      // one 'u' only; second 'U' is not a size letter
    [InlineData("", 0, 0)]        // empty input
    [InlineData("UL", 2, 2)]      // start index past the end stays in bounds
    public void EatSizeMatchesUpstream(string input, int startIndex, int expectedNewIndex)
    {
        Assert.Equal(expectedNewIndex, CIntegerParser.EatSize(System.Text.Encoding.ASCII.GetBytes(input), startIndex));
    }

    [Fact]
    public void EatSizeAndParseComposeLikeGetvalue()
    {
        // getvalue(): strtoull consumes "10", eatsize() consumes the following "UL"
        // (src/apprentice.c:2922-2931)
        const string token = "10UL rest";
        byte[] bytes = System.Text.Encoding.ASCII.GetBytes(token);
        CIntegerParseResult r = CIntegerParser.ParseUnsignedBase0(bytes);

        Assert.Equal(10UL, r.UnsignedValue);
        Assert.Equal(2, r.ConsumedBytes);
        Assert.Equal(4, CIntegerParser.EatSize(bytes, r.ConsumedBytes)); // "UL" eaten, index at ' '
    }
}
