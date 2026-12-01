// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of getstr() (src/apprentice.c:3013-3190).
// Expected values below were verified against the actual upstream getstr() extracted
// from FILE5_48 and compiled with gcc (see PR description). Line numbers in comments
// refer to src/apprentice.c at tag FILE5_48.

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

public sealed class GetStrTests
{
    private static GetStrResult Parse(string token, MagicFileType type = MagicFileType.String, StringModifierFlags flags = StringModifierFlags.None, bool warn = false)
        => GetStr.Parse(System.Text.Encoding.ASCII.GetBytes(token), type, flags, warn);

    private static byte[] Bytes(params int[] values) => values.Select(v => (byte)v).ToArray();

    [Fact]
    public void ParsesPkzipSignatureFromMagdirArchive()
    {
        // magic/Magdir/archive:1847 "0 string PK\003\004"
        GetStrResult r = Parse("PK\\003\\004");

        Assert.True(r.Success);
        Assert.Equal(Bytes(0x50, 0x4B, 0x03, 0x04), r.Pattern);
        Assert.Equal(4, r.ValueLength);
        Assert.Equal(10, r.EndIndex);
    }

    [Fact]
    public void ParsesUf2Signature()
    {
        // magic/Magdir/uf2:10 "0 string UF2\n"
        GetStrResult r = Parse("UF2\\n");

        Assert.True(r.Success);
        Assert.Equal(Bytes(0x55, 0x46, 0x32, 0x0A), r.Pattern);
        Assert.Equal(4, r.ValueLength);
        Assert.Equal(5, r.EndIndex);
    }

    [Fact]
    public void ParsesRtfdSignature()
    {
        // magic/Magdir/rtf:97 "0 string rtfd\0\0\0\0"
        GetStrResult r = Parse("rtfd\\0\\0\\0\\0");

        Assert.True(r.Success);
        Assert.Equal(Bytes(0x72, 0x74, 0x66, 0x64, 0x00, 0x00, 0x00, 0x00), r.Pattern);
        Assert.Equal(8, r.ValueLength);
        Assert.Equal(12, r.EndIndex);
    }

    [Fact]
    public void ParsesOctalEscape()
    {
        // magic/Magdir/amigaos:202 uses \040 for space
        GetStrResult r = Parse("\\040");

        Assert.Equal(Bytes(0x20), r.Pattern);
        Assert.Equal(1, r.ValueLength);
        Assert.Equal(4, r.EndIndex);
    }

    [Fact]
    public void ParsesHexEscapeLowercaseAndUppercase()
    {
        GetStrResult lo = Parse("\\x20");
        GetStrResult hi = Parse("\\xFF\\xA8");
        GetStrResult mixed = Parse("\\x4a");

        Assert.Equal(Bytes(0x20), lo.Pattern);
        Assert.Equal(Bytes(0xFF, 0xA8), hi.Pattern);
        Assert.Equal(Bytes(0x4A), mixed.Pattern);
    }

    [Fact]
    public void ParsesEscapedSpaceAsByte()
    {
        // magic/Magdir/amigaos:202 "AMOS\040Basic\040 " - an escaped trailing space is part of the value
        GetStrResult r = Parse("AMOS\\040Basic\\040 ");

        Assert.Equal(Bytes(0x41, 0x4D, 0x4F, 0x53, 0x20, 0x42, 0x61, 0x73, 0x69, 0x63, 0x20), r.Pattern);
        Assert.Equal(11, r.ValueLength);
        Assert.Equal(17, r.EndIndex); // terminates at the unescaped space
    }

    [Fact]
    public void ParsesInterplayString()
    {
        // magic/Magdir/animation:1115 "Interplay\040MVE\040File\032"
        GetStrResult r = Parse("Interplay\\040MVE\\040File\\032");

        Assert.Equal(Bytes(0x49, 0x6E, 0x74, 0x65, 0x72, 0x70, 0x6C, 0x61, 0x79, 0x20, 0x4D, 0x56, 0x45, 0x20, 0x46, 0x69, 0x6C, 0x65, 0x1A), r.Pattern);
        Assert.Equal(19, r.ValueLength);
    }

    [Fact]
    public void ParsesArchivePrefixEndingAtUnescapedSpace()
    {
        // magic/Magdir/archive:2195 ">>8 string !\040Archive.\032 \b, at 8" - token stops at the literal space
        GetStrResult r = Parse("!\\040Archive.\\032 x");

        Assert.Equal(Bytes(0x21, 0x20, 0x41, 0x72, 0x63, 0x68, 0x69, 0x76, 0x65, 0x2E, 0x1A), r.Pattern);
        Assert.Equal(11, r.ValueLength);
        Assert.Equal(17, r.EndIndex);
    }

    [Fact]
    public void ParsesPackedBytesFromCompressMagdir()
    {
        // magic/Magdir/compress:149 "0 string \377\037"
        GetStrResult r = Parse("\\377\\037");

        Assert.Equal(Bytes(0xFF, 0x1F), r.Pattern);
        Assert.Equal(2, r.ValueLength);
    }

    [Fact]
    public void ParsesClarisSignature()
    {
        // magic/Magdir/claris:16 "514 string \377\377\377\377\000"
        GetStrResult r = Parse("\\377\\377\\377\\377\\000");

        Assert.Equal(Bytes(0xFF, 0xFF, 0xFF, 0xFF, 0x00), r.Pattern);
        Assert.Equal(5, r.ValueLength);
    }

    [Fact]
    public void ParsesAppleProdosSignature()
    {
        // magic/Magdir/apple:94
        GetStrResult r = Parse("\\x01\\xA8\\x8A\\x20\\x7B\\xF8\\x29\\x07\\x09\\xC0\\x99\\x30");

        Assert.Equal(Bytes(0x01, 0xA8, 0x8A, 0x20, 0x7B, 0xF8, 0x29, 0x07, 0x09, 0xC0, 0x99, 0x30), r.Pattern);
        Assert.Equal(12, r.ValueLength);
    }

    [Fact]
    public void ParsesClassTokenFromAndroidMagdir()
    {
        // magic/Magdir/android:221 "0 string/t .class\x20"
        GetStrResult r = Parse(".class\\x20");

        Assert.Equal(Bytes(0x2E, 0x63, 0x6C, 0x61, 0x73, 0x73, 0x20), r.Pattern);
        Assert.Equal(7, r.ValueLength);
    }

    [Fact]
    public void ParsesPk00PkSignature()
    {
        // magic/Magdir/archive:2388 "0 string PK00PK\003\004"
        GetStrResult r = Parse("PK00PK\\003\\004");

        Assert.Equal(Bytes(0x50, 0x4B, 0x30, 0x30, 0x50, 0x4B, 0x03, 0x04), r.Pattern);
        Assert.Equal(8, r.ValueLength);
    }

    [Fact]
    public void ParsesControlEscapes()
    {
        GetStrResult r = Parse("\\a\\b\\f\\n\\r\\t\\v");

        Assert.Equal(Bytes(0x07, 0x08, 0x0C, 0x0A, 0x0D, 0x09, 0x0B), r.Pattern);
        Assert.Equal(7, r.ValueLength);
    }

    [Fact]
    public void ParsesDoubleBackslashAsSingleByte()
    {
        GetStrResult r = Parse("\\\\");

        Assert.Equal(Bytes(0x5C), r.Pattern);
        Assert.Equal(1, r.ValueLength);
    }

    [Theory]
    // Verified against upstream getstr() built from FILE5_48 (see PR description).
    // The C code keeps `val` as `int` and stores CAST(char, val): high bits are lost,
    // so \400 yields 0x00, not an error (src/apprentice.c:3143-3155).
    [InlineData("\\400", 0x00)]
    [InlineData("\\777", 0xFF)]
    [InlineData("\\377", 0xFF)]
    [InlineData("\\200", 0x80)]
    public void OctalEscapeTruncatesToChar(string token, byte expected)
    {
        GetStrResult r = Parse(token);

        Assert.True(r.Success);
        Assert.Equal(new[] { expected }, r.Pattern);
    }

    [Fact]
    public void OctalEscapeReadsAtMostThreeDigits()
    {
        // \123 = 0x53 ('S'), then '4' is a literal byte (src/apprentice.c:3143-3156)
        GetStrResult r = Parse("\\1234");

        Assert.Equal(Bytes(0x53, 0x34), r.Pattern);
    }

    [Fact]
    public void OctalEscapeStopsAtNonOctalDigit()
    {
        // second digit '8' is not octal: --s (src/apprentice.c:3150-3154); '8' becomes a literal byte
        GetStrResult r = Parse("\\28");

        Assert.Equal(Bytes(0x02, 0x38), r.Pattern);
    }

    [Fact]
    public void OctalEscapeWithNonDigitSecondByteKeepsOneDigit()
    {
        // \0 then 'x','y','z' (src/apprentice.c:3144-3155)
        GetStrResult r = Parse("\\0xyz");

        Assert.Equal(Bytes(0x00, 0x78, 0x79, 0x7A), r.Pattern);
    }

    [Fact]
    public void OctalEscapeBeforeNonOctalLetter()
    {
        // \7 then 'a' (src/apprentice.c:3144-3155)
        GetStrResult r = Parse("\\7a");

        Assert.Equal(Bytes(0x07, 0x61), r.Pattern);
    }

    [Fact]
    public void OctalEscapeAtEndOfInputUsesVirtualNul()
    {
        GetStrResult r = Parse("\\0");

        Assert.Equal(Bytes(0x00), r.Pattern);
        Assert.Equal(2, r.EndIndex);
    }

    [Fact]
    public void HexEscapeWithoutDigitsYieldsCharacterX()
    {
        // val = 'x' default (src/apprentice.c:3160); verified against upstream: "\\x" -> 'x' (0x78)
        GetStrResult r = Parse("\\x");

        Assert.Equal(Bytes(0x78), r.Pattern);
        Assert.Equal(1, r.ValueLength);
        Assert.Equal(2, r.EndIndex);
    }

    [Fact]
    public void HexEscapeWithOneDigitKeepsThatDigit()
    {
        // src/apprentice.c:3162-3169
        GetStrResult r = Parse("\\x2");

        Assert.Equal(Bytes(0x02), r.Pattern);
    }

    [Fact]
    public void HexEscapeWithInvalidFirstDigitYieldsCharacterX()
    {
        // hextoint('g') == -1 -> --s (src/apprentice.c:3169-3171); "\\xg1" -> "xg1"
        GetStrResult r = Parse("\\xg1");

        Assert.Equal(Bytes(0x78, 0x67, 0x31), r.Pattern);
    }

    [Fact]
    public void HexEscapeWithInvalidSecondDigitKeepsFirstDigit()
    {
        // one hex digit kept, then --s (src/apprentice.c:3164-3169); "\\x4g" -> [0x04, 'g']
        GetStrResult r = Parse("\\x4g");

        Assert.Equal(Bytes(0x04, 0x67), r.Pattern);
    }

    [Fact]
    public void HexEscapeIsCaseInsensitive()
    {
        GetStrResult lower = Parse("\\xab");
        GetStrResult upper = Parse("\\xAB");
        GetStrResult mixed = Parse("\\xaB");

        Assert.Equal(Bytes(0xAB), lower.Pattern);
        Assert.Equal(Bytes(0xAB), upper.Pattern);
        Assert.Equal(Bytes(0xAB), mixed.Pattern);
    }

    [Fact]
    public void IncompleteEscapeAtEndOfStringYieldsEmptyPattern()
    {
        // lone backslash: case '\0' warns "incomplete escape", goto out with vallen = 0
        // (src/apprentice.c:3043-3047)
        GetStrResult r = Parse("\\", warn: true);

        Assert.True(r.Success); // not an error; a warning only
        Assert.Equal(0, r.ValueLength);
        Assert.Empty(r.Pattern);
        Assert.Equal(1, r.EndIndex);
        Assert.Contains("incomplete escape", r.Warnings);
    }

    [Fact]
    public void IncompleteEscapeKeepsPartialPattern()
    {
        // "PK\\" -> pattern "PK", warning, scan pointer at the virtual NUL
        // (src/apprentice.c:3043-3047). Verified against upstream getstr().
        GetStrResult r = Parse("PK\\", warn: true);

        Assert.True(r.Success);
        Assert.Equal(Bytes(0x50, 0x4B), r.Pattern);
        Assert.Equal(2, r.ValueLength);
        Assert.Equal(3, r.EndIndex);
        Assert.Contains("incomplete escape", r.Warnings);
    }

    [Fact]
    public void NonOctalDigitAfterBackslashIsLiteralWithWarning()
    {
        // '8' matches neither octal cases nor relations -> default: writes '8' and
        // warns "no need to escape `8'" (src/apprentice.c:3063-3104)
        GetStrResult r = Parse("\\8", warn: true);

        Assert.Equal(Bytes(0x38), r.Pattern);
        Assert.Contains("no need to escape `8'", r.Warnings);
    }

    [Fact]
    public void EscapedSpaceDoesNotTerminateToken()
    {
        // "a\ b" -> "a b" (src/apprentice.c:3084). Verified against upstream getstr().
        GetStrResult r = Parse("a\\ b");

        Assert.Equal(Bytes(0x61, 0x20, 0x62), r.Pattern);
        Assert.Equal(3, r.ValueLength);
    }

    [Theory]
    // Relations may be escaped (src/apprentice.c:3094-3102); warnings are not emitted for them.
    [InlineData("\\>", 0x3E)]
    [InlineData("\\<", 0x3C)]
    [InlineData("\\&", 0x26)]
    [InlineData("\\^", 0x5E)]
    [InlineData("\\=", 0x3D)]
    [InlineData("\\!", 0x21)]
    public void EscapedRelationIsLiteralWithoutWarning(string token, byte expected)
    {
        GetStrResult r = Parse(token, warn: true);

        Assert.Equal(new[] { expected }, r.Pattern);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void EscapedBackslashIsLiteral()
    {
        GetStrResult r = Parse("\\\\", warn: true);

        Assert.Equal(Bytes(0x5C), r.Pattern);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void UnknownEscapeWarnsButKeepsByte()
    {
        // \q: 'q' is printable, not a relation, not a regex meta char -> warning, byte kept
        // (src/apprentice.c:3063-3082)
        GetStrResult r = Parse("\\q", warn: true);

        Assert.Equal(Bytes(0x71), r.Pattern);
        Assert.Contains("no need to escape `q'", r.Warnings);
    }

    [Fact]
    public void UnknownNonPrintableEscapeWarnsOctal()
    {
        // \<0x01>: not printable -> "unknown escape sequence: \001" (src/apprentice.c:3076-3080)
        byte[] input = { (byte)'\\', 0x01 };
        GetStrResult r = GetStr.Parse(input, MagicFileType.String, StringModifierFlags.None, warn: true);

        Assert.Equal(new byte[] { 0x01 }, r.Pattern);
        Assert.Contains("unknown escape sequence: \\001", r.Warnings);
    }

    [Fact]
    public void EscapedDotInRegexWarnsEscapedDot()
    {
        // type == FILE_REGEX and bracket nesting == 0 -> "escaped dot" warning
        // (src/apprentice.c:3048-3054)
        GetStrResult r = Parse("\\.", MagicFileType.Regex, warn: true);

        Assert.Equal(Bytes(0x2E), r.Pattern);
        Assert.Contains("escaped dot ('.') found, use \\\\. instead", r.Warnings);
    }

    [Fact]
    public void EscapedDotInRegexInsideBracketsDoesNotWarn()
    {
        // bracket_nesting > 0 suppresses the warning (src/apprentice.c:3049-3053).
        // Verified against upstream getstr().
        GetStrResult r = Parse("[\\.]", MagicFileType.Regex, warn: true);

        Assert.Equal(Bytes(0x5B, 0x2E, 0x5D), r.Pattern);
        Assert.DoesNotContain(r.Warnings, w => w.Contains("escaped dot", StringComparison.Ordinal));
    }

    [Fact]
    public void EscapedDotInPlainStringWarnsNothing()
    {
        // type != FILE_REGEX: the dot case sets warn = 0 unconditionally, so the
        // generic "no need to escape" warning is also suppressed (src/apprentice.c:3048-3055).
        // Verified against upstream getstr().
        GetStrResult r = Parse("\\.", MagicFileType.String, warn: true);

        Assert.Equal(Bytes(0x2E), r.Pattern);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void RawTabAfterBackslashIsLiteralTabWithWarning()
    {
        // backslash followed by a literal TAB: writes 0x09 and warns "escaped tab found"
        // (src/apprentice.c:3056-3062). Verified against upstream getstr().
        byte[] input = { (byte)'a', (byte)'\\', 0x09, (byte)'b' };
        GetStrResult r = GetStr.Parse(input, MagicFileType.String, StringModifierFlags.None, warn: true);

        Assert.Equal(Bytes(0x61, 0x09, 0x62), r.Pattern);
        Assert.Contains("escaped tab found, use \\\\t instead", r.Warnings);
    }

    [Fact]
    public void UnterminatedBracketStillDecodes()
    {
        GetStrResult r = Parse("a[\\.", MagicFileType.Regex, warn: true);

        Assert.Equal(Bytes(0x61, 0x5B, 0x2E), r.Pattern);
        Assert.DoesNotContain(r.Warnings, w => w.Contains("escaped dot", StringComparison.Ordinal));
    }

    [Fact]
    public void BackslashDotDot()
    {
        // "..\.." -> "...." (each \. is a dot)
        GetStrResult r = Parse("..\\..");

        Assert.Equal(Bytes(0x2E, 0x2E, 0x2E, 0x2E), r.Pattern);
    }

    [Fact]
    public void NonAsciiBytePassesThrough()
    {
        byte[] input = { 0x80, 0xFF, 0x41 };
        GetStrResult r = GetStr.Parse(input, MagicFileType.String);

        Assert.Equal(new byte[] { 0x80, 0xFF, 0x41 }, r.Pattern);
    }

    [Fact]
    public void ExactlyMaxStringMinusOneBytesSucceeds()
    {
        // 127 bytes = pmax limit (plen - 1, src/apprentice.c:3017-3030)
        byte[] input = Enumerable.Repeat((byte)'a', 127).ToArray();
        GetStrResult r = GetStr.Parse(input, MagicFileType.String);

        Assert.True(r.Success);
        Assert.Equal(127, r.ValueLength);
        Assert.Equal(127, r.Pattern.Length);
    }

    [Fact]
    public void MaxStringLimitRejectsOneMoreByte()
    {
        // 128 bytes: the p >= pmax guard fails before the 128th write (src/apprentice.c:3027-3030)
        byte[] input = Enumerable.Repeat((byte)'a', 128).ToArray();
        GetStrResult r = GetStr.Parse(input, MagicFileType.String);

        Assert.False(r.Success);
        Assert.Equal("string too long", r.ErrorMessage);
    }

    [Fact]
    public void EscapeAtExactlyMaxStringMinusOneSucceeds()
    {
        // 126 'a' + \n (2 escape bytes -> 1 byte) = 127 value bytes; allowed
        byte[] input = Enumerable.Repeat((byte)'a', 126).Concat(new byte[] { (byte)'\\', (byte)'n' }).ToArray();
        GetStrResult r = GetStr.Parse(input, MagicFileType.String);

        Assert.True(r.Success);
        Assert.Equal(127, r.ValueLength);
        Assert.Equal((byte)0x0A, r.Pattern[^1]);
    }

    [Fact]
    public void EscapeBeyondMaxStringMinusOneFails()
    {
        // 127 'a' + \n: the p >= pmax guard fails before the escape write (src/apprentice.c:3027-3030)
        byte[] input = Enumerable.Repeat((byte)'a', 127).Concat(new byte[] { (byte)'\\', (byte)'n' }).ToArray();
        GetStrResult r = GetStr.Parse(input, MagicFileType.String);

        Assert.False(r.Success);
        Assert.Equal("string too long", r.ErrorMessage);
    }

    [Fact]
    public void PStringLengthSizeAddsOneForOneByteLength()
    {
        // vallen += l (src/apprentice.c:3181-3188); pattern bytes themselves are unchanged
        GetStrResult r = Parse("AB", MagicFileType.PString, StringModifierFlags.PString1Le);

        Assert.True(r.Success);
        Assert.Equal(new byte[] { 0x41, 0x42 }, r.Pattern);
        Assert.Equal(3, r.ValueLength);
    }

    [Fact]
    public void PStringLengthSizeAddsTwoForTwoByteLength()
    {
        GetStrResult r = Parse("AB", MagicFileType.PString, StringModifierFlags.PString2Be);

        Assert.Equal(4, r.ValueLength);
    }

    [Fact]
    public void PStringLengthSizeAddsFourForFourByteLength()
    {
        GetStrResult r = Parse("AB", MagicFileType.PString, StringModifierFlags.PString4Le);

        Assert.Equal(6, r.ValueLength);
    }

    [Fact]
    public void PStringLengthSizeRejectsBadFlags()
    {
        // file_pstring_length_size() fails on unknown PSTRING_LEN bits (src/apprentice.c:3638-3644)
        GetStrResult r = Parse("AB", MagicFileType.PString, StringModifierFlags.None);

        Assert.False(r.Success);
        Assert.Equal("corrupt magic file (bad pascal string length)", r.ErrorMessage);
    }

    [Fact]
    public void PStringLengthSizeIncludesItselfIsNotCountedHere()
    {
        // PSTRING_LENGTH_INCLUDES_ITSELF is applied at match time (file_pstring_get_length,
        // src/apprentice.c:3667-3682), not here; getstr only adds l to vallen.
        GetStrResult r = Parse("AB", MagicFileType.PString, StringModifierFlags.PString1Le | StringModifierFlags.PStringLengthIncludesItself);

        Assert.Equal(3, r.ValueLength);
    }

    [Fact]
    public void TokenTerminatesAtWhitespaceBeforeEnd()
    {
        // "UF2\n foo": token is "UF2\n", terminator index points at the space
        GetStrResult r = GetStr.Parse("UF2\\n foo"u8, MagicFileType.String);

        Assert.Equal(Bytes(0x55, 0x46, 0x32, 0x0A), r.Pattern);
        Assert.Equal(5, r.EndIndex);
    }

    [Fact]
    public void TokenTerminatesAtTab()
    {
        GetStrResult r = GetStr.Parse("abc\tdef"u8, MagicFileType.String);

        Assert.Equal(Bytes(0x61, 0x62, 0x63), r.Pattern);
        Assert.Equal(3, r.EndIndex);
    }

    [Fact]
    public void Utf8DescriptionBytesPassThroughUnescaped()
    {
        // descriptions may contain raw UTF-8 bytes; only ASCII escapes are decoded
        byte[] input = { (byte)'M', (byte)'I', 0xE2, 0x80, 0x94, (byte)'x' }; // EM-dash in raw UTF-8
        GetStrResult r = GetStr.Parse(input, MagicFileType.String);

        Assert.Equal(input, r.Pattern);
    }
}
