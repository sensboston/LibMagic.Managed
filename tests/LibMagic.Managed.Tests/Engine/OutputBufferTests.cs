// Unit tests for Engine/OutputBuffer.cs (file_printf/file_printable/file_push_buffer/file_pop_buffer,
// src/funcs.c, FILE5_48). Expected strings are taken from the native glibc printf
// oracle (tools/PrintfOracle, committed table PrintfOracle.tsv).

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Tests.Engine;

public sealed class OutputBufferTests
{
    private static string Format(string format, params object?[] args)
    {
        var output = new OutputBuffer();
        Assert.True(output.FilePrintf(format, args));
        return output.Contents;
    }

    [Fact]
    public void IntegerFormats()
    {
        Assert.Equal("42", Format("%d", 42));
        Assert.Equal("-42", Format("%d", -42));
        Assert.Equal("-1734144767", Format("%d", 2560822529u));
        Assert.Equal("-1", Format("%i", uint.MaxValue));
        Assert.Equal("42", Format("%u", 42u));
        Assert.Equal("4294967295", Format("%u", 4294967295u));
        Assert.Equal("377", Format("%o", 255));
        Assert.Equal("10", Format("%o", 8));
        Assert.Equal("ff", Format("%x", 255));
        Assert.Equal("FF", Format("%X", 255));
        Assert.Equal("0xff", Format("%#x", 255));
        Assert.Equal("0XFF", Format("%#X", 255));
        // glibc quirk: the alternative-form prefix is not added for a zero value.
        Assert.Equal("0", Format("%#x", 0));
        Assert.Equal("0x0ff", Format("%#05x", 255)); // zeros go between the prefix and the digits
        Assert.Equal("0", Format("%#o", 0));
        Assert.Equal("010", Format("%#o", 8));
        Assert.Equal("7777", Format("%o", 4095));
        Assert.Equal("42", Format("%i", 42));
    }

    [Fact]
    public void WidthPrecisionAndFlags()
    {
        Assert.Equal("000000ff", Format("%08x", 255));
        Assert.Equal("00000000", Format("%08x", 0));
        Assert.Equal("42        ", Format("%-10d", 42));
        Assert.Equal("        42", Format("%10d", 42)); // width 10 → 8 spaces + "42"
        Assert.Equal("  006", Format("%05.3d", 6)); // precision wins over the '0' flag
        Assert.Equal("   42", Format("%5d", 42)); // width 5 → 3 spaces + "42"
        Assert.Equal("42   ", Format("%-5d", 42)); // width 5 → 3 spaces + "42"
        Assert.Equal("+42", Format("%+d", 42));
        Assert.Equal("-42", Format("%+d", -42));
        Assert.Equal(" 42", Format("% d", 42));
        Assert.Equal("-42", Format("% d", -42));
        Assert.Equal("", Format("%.0d", 0));
        Assert.Equal("42", Format("%.0d", 42));
        Assert.Equal("0001", Format("%04d", 1));
    }

    [Fact]
    public void LongLongFormats()
    {
        Assert.Equal("-1", Format("%lld", -1L));
        Assert.Equal("18446744073709551615", Format("%llu", 18446744073709551615UL));
        Assert.Equal("ffffffffffffffff", Format("%llx", -1L));
        Assert.Equal("1777777777777777777777", Format("%llo", -1L));
        Assert.Equal("0x000000000000ff", Format("%#016llx", 255L));
        Assert.Equal("42", Format("%ld", 42L));
    }

    [Fact]
    public void CharacterFormat()
    {
        Assert.Equal("A", Format("%c", 65));
        Assert.Equal("", Format("%c", 0)); // NUL converts to unsigned char 0, which terminates the
                                           // NUL-terminated buffer like the oracle (glibc vsnprintf + esc)
        Assert.Equal("\xff", Format("%c", -1)); // (unsigned char)-1 == 0xFF
        Assert.Equal("         A", Format("%10c", 65));
        Assert.Equal("A         ", Format("%-10c", 65));
    }

    [Fact]
    public void StringFormat()
    {
        Assert.Equal("hello", Format("%s", "hello"));
        Assert.Equal("hel", Format("%.3s", "hello"));
        Assert.Equal("     hello", Format("%10s", "hello"));
        Assert.Equal("hello     ", Format("%-10s", "hello"));
        Assert.Equal("hel       ", Format("%-10.3s", "hello"));
        Assert.Equal("", Format("%s", string.Empty));
        Assert.Equal("(null)", Format("%s", (string?)null));
        Assert.Equal("ab", Format("%.2s", "abcd"));
        Assert.Equal("%", Format("%%"));
    }

    [Fact]
    public void FloatingPointFormats()
    {
        Assert.Equal("1.500000", Format("%f", 1.5));
        Assert.Equal("1.500000", Format("%f", 1.5f));
        Assert.Equal("2", Format("%.0f", 1.5)); // round half to even (both modes agree)
        Assert.Equal("3", Format("%.0f", 2.6)); // rounding (both modes agree)
        Assert.Equal("-2.500000", Format("%f", -2.5));
        Assert.Equal("inf", Format("%f", double.PositiveInfinity));
        Assert.Equal("nan", Format("%f", double.NaN));
        Assert.Equal("INF", Format("%F", double.PositiveInfinity));
        Assert.Equal("NAN", Format("%F", double.NaN));
        Assert.Equal("1.500000e+00", Format("%e", 1.5));
        Assert.Equal("1.500000E+00", Format("%E", 1.5));
        Assert.Equal("1e-05", Format("%g", 1e-5));
        Assert.Equal("0.0001", Format("%g", 1e-4));
        Assert.Equal("123456", Format("%g", 123456.0));
        Assert.Equal("9999.9", Format("%g", 9999.9)); // glibc/Python: %g of 9999.9 -> "9999.9"
        Assert.Equal("1.23457e+06", Format("%g", 1234567.0));
    }

    [Fact]
    public void UnsupportedFormatClearsTheBufferLikeUpstream()
    {
        var output = new OutputBuffer();
        output.Append("already here");
        Assert.False(output.FilePrintf("%w", 42)); // 'w' is not a conversion
        Assert.Equal(string.Empty, output.Contents);
    }

    [Fact]
    public void PushPopBuffer()
    {
        var output = new OutputBuffer();
        output.Append("before");
        output.PushBuffer();
        output.Append("during");
        string completed = output.PopBuffer();
        Assert.Equal("during", completed);
        Assert.Equal("before", output.Contents);
    }

    [Fact]
    public void PrintableEscapesNonPrintableBytesAndStopsAtNul()
    {
        // file_printable emits \ooo octal escapes for non-printable bytes,
        // and copies stops at the first NUL byte. 'd' (0x64) is printable so it
        // is copied too; the NUL-stopping case is covered by the next assertion.
        Assert.Equal("ab\\011c\\012d", OutputBuffer.FilePrintable(new byte[] { (byte)'a', (byte)'b', (byte)'\t', (byte)'c', (byte)'\n', (byte)'d' }));
        Assert.Equal("~", OutputBuffer.FilePrintable(new byte[] { 0x7E })); // 0x7E is printable
        Assert.Equal("\\177", OutputBuffer.FilePrintable(new byte[] { 0x7F })); // DEL is escaped as \ooo octal
        Assert.Equal("ab", OutputBuffer.FilePrintable(new byte[] { (byte)'a', (byte)'b', 0, (byte)'c' })); // stops at NUL
        Assert.Equal(string.Empty, OutputBuffer.FilePrintable(ReadOnlySpan<byte>.Empty));
    }
}
