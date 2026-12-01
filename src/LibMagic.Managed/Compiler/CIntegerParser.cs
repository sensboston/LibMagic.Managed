// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Base-0 integer conversion and eatsize, ported from getvalue/eatsize internals
// (src/apprentice.c:2922-3010, 3273-3293). Line numbers in comments refer to
// src/apprentice.c at tag FILE5_48.

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Outcome of a C <c>strtoull</c>/<c>strtol</c> conversion (base 0).
/// Mirrors the pointer/length contract: <see cref="HasValue"/> is false when
/// <c>endptr == nptr</c> (no conversion performed), and <see cref="ConsumedBytes"/>
/// is <c>endptr - nptr</c> otherwise (digits are consumed even on range error).
/// <see cref="RangeError"/> mirrors <c>errno == ERANGE</c> (glibc returns
/// <c>ULLONG_MAX</c>/<c>LLONG_MAX</c>/<c>LLONG_MIN</c> in that case).
/// </summary>
internal readonly struct CIntegerParseResult
{
    private CIntegerParseResult(bool hasValue, bool rangeError, ulong unsignedValue, long signedValue, int consumedBytes)
    {
        HasValue = hasValue;
        RangeError = rangeError;
        UnsignedValue = unsignedValue;
        SignedValue = signedValue;
        ConsumedBytes = consumedBytes;
    }

    /// <summary>True when at least one digit was parsed (C: <c>endptr != nptr</c>).</summary>
    public bool HasValue { get; }

    /// <summary>True when the correct value does not fit the result type (C: <c>errno == ERANGE</c>).</summary>
    public bool RangeError { get; }

    /// <summary>Result of the unsigned conversion (wraps modulo 2^64 for negative input, like <c>strtoull</c>).</summary>
    public ulong UnsignedValue { get; }

    /// <summary>Result of the signed conversion when parsed with <see cref="CIntegerParser.ParseSignedBase0"/>.</summary>
    public long SignedValue { get; }

    /// <summary>Number of source bytes consumed (<c>endptr - nptr</c>), 0 when <see cref="HasValue"/> is false.</summary>
    public int ConsumedBytes { get; }

    internal static CIntegerParseResult NoValue { get; } = new CIntegerParseResult(false, false, 0, 0, 0);

    internal static CIntegerParseResult FromUnsigned(ulong value, bool rangeError, int consumedBytes) =>
        new CIntegerParseResult(true, rangeError, value, unchecked((long)value), consumedBytes);

    internal static CIntegerParseResult FromSigned(long value, ulong rawMagnitudeResult, bool rangeError, int consumedBytes) =>
        new CIntegerParseResult(true, rangeError, rawMagnitudeResult, value, consumedBytes);
}

/// <summary>
/// C99 base-0 integer parsing, matching glibc <c>strtoull(nptr, &amp;endptr, 0)</c> and
/// <c>strtol(nptr, &amp;endptr, 0)</c> for the subject sequence form used by magic(5)
/// files: leading <c>isspace()</c> whitespace (C locale: space, tab, newline, vertical
/// tab, form feed, carriage return), an optional single <c>+</c>/<c>-</c> sign, then
/// <c>0x</c>/<c>0X</c> hex, <c>0</c> octal, or decimal digits.
///
/// Base-0 prefix detection follows glibc exactly (verified against the local libc):
/// the leading <c>0</c> is consumed as the first octal digit unless it is followed by
/// <c>x</c>/<c>X</c> and at least one hex digit, in which case the two prefix bytes are
/// consumed and hexadecimal is used. Consequently <c>"0x"</c> parses to 0 consuming only
/// <c>"0"</c>, and <c>"08"</c> parses to 0 consuming only <c>"0"</c>.
///
/// Magnitudes that overflow the destination type are clamped and set <c>ERANGE</c>, even
/// for negative input (verified against glibc: <c>strtoull("-18446744073709551616")</c>
/// returns <c>ULLONG_MAX</c> with <c>ERANGE</c>, while the non-overflowing
/// <c>"-18446744073709551615"</c> returns 1). Negation is applied modulo 2^64 only after a
/// non-overflowing accumulation.
/// </summary>
internal static class CIntegerParser
{
    // C locale isspace(): space, \t, \n, \v, \f, \r (glibc/POSIX).
    private static bool IsSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or (byte)'\v' or (byte)'\f';

    // C locale tolower()/LOWCASE for ASCII (src/apprentice.c:58 defines LOWCASE with
    // isupper/tolower, ASCII in the C locale).
    private static byte LowCase(byte c) => c is >= (byte)'A' and <= (byte)'Z' ? (byte)(c | 0x20) : c;

    private static int DigitValue(byte c, int radix) => radix switch
    {
        16 => c switch
        {
            >= (byte)'0' and <= (byte)'9' => c - (byte)'0',
            >= (byte)'a' and <= (byte)'f' => c - (byte)'a' + 10,
            >= (byte)'A' and <= (byte)'F' => c - (byte)'A' + 10,
            _ => -1,
        },
        10 => c is >= (byte)'0' and <= (byte)'9' ? c - (byte)'0' : -1,
        _ => c is >= (byte)'0' and <= (byte)'7' ? c - (byte)'0' : -1, // base 8
    };

    private static int SkipWhitespaceAndSign(ReadOnlySpan<byte> source, out bool negative)
    {
        negative = false;
        int i = 0;
        while (i < source.Length && IsSpace(source[i]))
        {
            i++;
        }

        if (i < source.Length)
        {
            if (source[i] == (byte)'+')
            {
                i++;
            }
            else if (source[i] == (byte)'-')
            {
                negative = true;
                i++;
            }
        }

        return i;
    }

    private static int DetectRadix(ReadOnlySpan<byte> source, ref int i)
    {
        if (i < source.Length && source[i] == (byte)'0')
        {
            if (i + 1 < source.Length
                && (source[i + 1] == (byte)'x' || source[i + 1] == (byte)'X')
                && i + 2 < source.Length
                && DigitValue(source[i + 2], 16) >= 0)
            {
                i += 2; // consume "0x" prefix; the hex digits are consumed by Accumulate
                return 16;
            }

            return 8; // leading '0' stays as the first octal digit
        }

        return 10;
    }

    // Accumulates digits, clamping to 'limit' and reporting overflow. Digits are consumed
    // even after an overflow so ConsumedBytes matches glibc (endptr walks all digits).
    private static ulong Accumulate(ReadOnlySpan<byte> source, ref int i, int radix, ulong limit, out bool overflow)
    {
        ulong acc = 0;
        overflow = false;
        ulong divisor = (ulong)radix;
        while (i < source.Length)
        {
            int digit = DigitValue(source[i], radix);
            if (digit < 0)
            {
                break;
            }

            ulong ud = (ulong)digit;
            if (acc > (limit - ud) / divisor)
            {
                overflow = true;
                acc = limit;
            }
            else
            {
                acc = (acc * divisor) + ud;
            }

            i++;
        }

        return acc;
    }

    /// <summary>
    /// glibc <c>strtoull(source, &amp;endptr, 0)</c> equivalent for the whole span.
    /// </summary>
    public static CIntegerParseResult ParseUnsignedBase0(ReadOnlySpan<byte> source)
    {
        bool negative = false;
        int i = SkipWhitespaceAndSign(source, out negative);
        int radix = DetectRadix(source, ref i);

        int digitsStart = i;
        ulong acc = Accumulate(source, ref i, radix, ulong.MaxValue, out bool overflow);
        if (i == digitsStart)
        {
            return CIntegerParseResult.NoValue;
        }

        ulong value;
        if (overflow)
        {
            // glibc clamps to ULLONG_MAX on ERANGE and does not re-negate (verified against libc).
            value = ulong.MaxValue;
        }
        else if (negative)
        {
            value = unchecked(0UL - acc); // wrap modulo 2^64
        }
        else
        {
            value = acc;
        }

        return CIntegerParseResult.FromUnsigned(value, overflow, i);
    }

    /// <summary>
    /// glibc <c>strtol(source, &amp;endptr, 0)</c> equivalent for the whole span.
    /// Unlike upstream builds where <c>long</c> may be 32 bits (MSVC), this port always
    /// parses to 64 bits.
    /// </summary>
    public static CIntegerParseResult ParseSignedBase0(ReadOnlySpan<byte> source)
    {
        bool negative = false;
        int i = SkipWhitespaceAndSign(source, out negative);
        int radix = DetectRadix(source, ref i);

        int digitsStart = i;
        ulong limit = negative ? 9223372036854775808UL : 9223372036854775807UL;
        ulong acc = Accumulate(source, ref i, radix, limit, out bool overflow);
        if (i == digitsStart)
        {
            return CIntegerParseResult.NoValue;
        }

        long value;
        if (overflow)
        {
            value = negative ? long.MinValue : long.MaxValue;
        }
        else if (negative)
        {
            value = unchecked((long)(0UL - acc)); // two's complement wrap
        }
        else
        {
            value = (long)acc;
        }

        return CIntegerParseResult.FromSigned(value, negative ? unchecked(0UL - acc) : acc, overflow, i);
    }

    /// <summary>
    /// eatsize() port (src/apprentice.c:3273-3293): eat an optional <c>u</c> followed by a
    /// single size letter <c>l</c>, <c>s</c>, <c>h</c>, <c>b</c> or <c>c</c> (ASCII
    /// case-insensitive) from <paramref name="source"/> starting at <paramref name="index"/>.
    /// Note upstream deliberately does NOT eat <c>q</c> (so <c>10uq</c> leaves <c>q</c> unread).
    /// Returns the new index.
    /// </summary>
    public static int EatSize(ReadOnlySpan<byte> source, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        int i = index;
        if (i < source.Length && LowCase(source[i]) == (byte)'u')
        {
            i++;
        }

        if (i < source.Length)
        {
            byte c = LowCase(source[i]);
            if (c is (byte)'l' or (byte)'s' or (byte)'h' or (byte)'b' or (byte)'c')
            {
                i++;
            }
        }

        return i;
    }
}
