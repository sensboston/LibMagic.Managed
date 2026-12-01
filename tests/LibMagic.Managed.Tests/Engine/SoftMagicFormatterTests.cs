// Unit tests for Engine/SoftMagicFormatter.cs (mprint/print_sep/handle_annotation/varexpand,
// src/softmagic.c:600-648 & 695-820 & 2556-2594, src/funcs.c:276-296, FILE5_48).
// MagicRule and ExtractedValue are internal but visible via InternalsVisibleTo.

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class SoftMagicFormatterTests
{
    private static string Print(MagicRule rule, ExtractedValue value, bool executable = false)
    {
        var output = new OutputBuffer();
        Assert.True(SoftMagicFormatter.MPrint(output, rule, value, executable));
        return output.Contents;
    }

    private static MagicRule NumericRule(MagicFileType type, string description, RuleFlags flags = RuleFlags.None) =>
        new() { Type = type, Description = description, Flags = flags };

    [Fact]
    public void ByteDescriptionWithHexFormat()
    {
        var rule = NumericRule(MagicFileType.Byte, "%02x");
        var value = new ExtractedValue { B = 255 };
        // byte is sign-extended per file_signextend (0xFF → -1 as int), then
        // truncated to unsigned int (32-bit) for %x, like C integer promotion
        // in varargs. int -1 as unsigned int = 0xFFFFFFFF → "ffffffff".
        Assert.Equal("ffffffff", Print(rule, value));
    }

    [Fact]
    public void UnsignedBytePrintsUnsigned()
    {
        var rule = NumericRule(MagicFileType.Byte, "%u", RuleFlags.Unsigned);
        var value = new ExtractedValue { B = 255 };
        Assert.Equal("255", Print(rule, value));
    }

    [Fact]
    public void SignedByteSignExtends()
    {
        var rule = NumericRule(MagicFileType.Byte, "%d");
        var value = new ExtractedValue { B = 0xFF };
        Assert.Equal("-1", Print(rule, value));
    }

    [Fact]
    public void ShortAndLongFormats()
    {
        var rule = NumericRule(MagicFileType.BeShort, "%04x");
        var value = new ExtractedValue { H = 0xABCD };
        // short is sign-extended per file_signextend (0xABCD → -21555 as int),
        // then truncated to unsigned int (32-bit) for %x, like C integer
        // promotion in varargs. int -21555 as unsigned int = 0xFFFFABCD → "ffffabcd".
        Assert.Equal("ffffabcd", Print(rule, value));

        rule = NumericRule(MagicFileType.LeLong, "%d");
        value = new ExtractedValue { L = 0xFFFFFFFEu };
        Assert.Equal("-2", Print(rule, value));
    }

    [Fact]
    public void QuadUsesLongLong()
    {
        var rule = NumericRule(MagicFileType.BeQuad, "%lld");
        var value = new ExtractedValue { Q = unchecked((ulong)-1L) };
        Assert.Equal("-1", Print(rule, value));

        rule = NumericRule(MagicFileType.Quad, "%llu", RuleFlags.Unsigned);
        value = new ExtractedValue { Q = unchecked((ulong)-1L) };
        Assert.Equal("18446744073709551615", Print(rule, value));
    }

    [Fact]
    public void OffsetRulePrintsTheOffset()
    {
        var rule = NumericRule(MagicFileType.Offset, "at %d");
        Assert.Equal("at 64", Print(rule, new ExtractedValue { Q = 64 }));
    }

    [Fact]
    public void LiteralDescriptionWithoutSpecifier()
    {
        var rule = NumericRule(MagicFileType.Byte, "just text");
        Assert.Equal("just text", Print(rule, new ExtractedValue()));
    }

    [Fact]
    public void StringFormatInNumericDescriptionPreformatsTheNumber()
    {
        // check_fmt() == 1: desc contains %s, so the number is printed as decimal
        // text and desc is used as the format (src/softmagic.c:619-636).
        var rule = NumericRule(MagicFileType.Byte, "version %s");
        var value = new ExtractedValue { B = 42 };
        Assert.Equal("version 42", Print(rule, value));
    }

    [Fact]
    public void FloatAndDoubleFormats()
    {
        var rule = NumericRule(MagicFileType.Float, "%f");
        var value = new ExtractedValue { F = 1.5f };
        Assert.Equal("1.500000", Print(rule, value));

        rule = NumericRule(MagicFileType.LeDouble, "%.2f");
        value = new ExtractedValue { D = 2.5 };
        Assert.Equal("2.50", Print(rule, value));

        rule = NumericRule(MagicFileType.Float, "%g");
        value = new ExtractedValue { F = 1e-5f };
        Assert.Equal("1e-05", Print(rule, value));
    }

    [Fact]
    public void StringRuleWithEqualsPrintsThePattern()
    {
        // reln '='/'!': mprint prints the rule's pattern, not the file bytes
        // (src/softmagic.c:693-704).
        var rule = new MagicRule
        {
            Type = MagicFileType.String,
            Description = "named %s",
            Relation = (byte)'=',
            ValueLength = 4,
        };
        rule.Value.WriteBytes(new byte[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' }, 0);
        var fileBytes = new ExtractedValue();
        fileBytes.WriteBytes(new byte[] { (byte)'o', (byte)'t', (byte)'h', (byte)'e', (byte)'r' }, 0);
        Assert.Equal("named data", Print(rule, fileBytes));
    }

    [Fact]
    public void StringRulePrintsExtractedText()
    {
        var rule = new MagicRule { Type = MagicFileType.String, Description = "%s", Relation = (byte)'x' };
        var value = new ExtractedValue();
        value.WriteBytes("hello"u8.ToArray(), 0);
        Assert.Equal("hello", Print(rule, value));
    }

    [Fact]
    public void EmptyPatternCutsTextAtNewline()
    {
        // if (*m->value.s == '\0') str[strcspn(str, "\r\n")] = '\0';
        var rule = new MagicRule { Type = MagicFileType.String, Description = "%s", Relation = (byte)'x' };
        var value = new ExtractedValue();
        value.WriteBytes(new byte[] { (byte)'h', (byte)'e', (byte)'\r', (byte)'\n', (byte)'l', (byte)'l', (byte)'o' }, 0);
        Assert.Equal("he", Print(rule, value));
    }

    [Fact]
    public void StringPrecisionAndTrimming()
    {
        var rule = new MagicRule { Type = MagicFileType.String, Description = "%-.3s", Relation = (byte)'x' };
        var value = new ExtractedValue();
        value.WriteBytes("hello"u8.ToArray(), 0);
        Assert.Equal("hel", Print(rule, value));

        rule = new MagicRule
        {
            Type = MagicFileType.String,
            Description = "%s",
            Relation = (byte)'x',
            StringFlags = StringModifierFlags.StringTrim,
        };
        value = new ExtractedValue();
        value.WriteBytes("  hi  "u8.ToArray(), 0);
        Assert.Equal("hi", Print(rule, value));
    }

    [Fact]
    public void NonPrintableBytesAreEscapedInStringOutput()
    {
        var rule = new MagicRule { Type = MagicFileType.String, Description = "%s", Relation = (byte)'x' };
        var value = new ExtractedValue();
        value.WriteBytes(new byte[] { (byte)'a', (byte)'\t', (byte)'b', 0, (byte)'c' }, 0); // stops at NUL
        // file_printable escapes non-printable bytes as \ooo octal: tab (0x09) -> \011
        Assert.Equal("a\\011b", Print(rule, value));
    }

    [Fact]
    public void DefaultAndClearPrintLiterally()
    {
        foreach (MagicFileType type in new[] { MagicFileType.Default, MagicFileType.Clear })
        {
            var rule = new MagicRule { Type = type, Description = "literal text" };
            Assert.Equal("literal text", Print(rule, new ExtractedValue()));
        }
    }

    [Fact]
    public void IndirectUseAndNamePrintNothing()
    {
        foreach (MagicFileType type in new[] { MagicFileType.Indirect, MagicFileType.Use, MagicFileType.Name })
        {
            var rule = new MagicRule { Type = type, Description = "%d" };
            Assert.Equal(string.Empty, Print(rule, new ExtractedValue()));
        }
    }

    [Fact]
    public void Separator()
    {
        var output = new OutputBuffer();
        Assert.True(SoftMagicFormatter.PrintSep(output, firstLine: true));
        Assert.Equal(string.Empty, output.Contents);
        Assert.True(SoftMagicFormatter.PrintSep(output, firstLine: false));
        Assert.Equal("\n- ", output.Contents); // FILE_SEPARATOR
    }

    [Fact]
    public void VarexpandSelectsBranchByExecuteBit()
    {
        Assert.True(SoftMagicFormatter.Varexpand("${x?executable:not}", executable: true, out string? e1));
        Assert.Equal("executable", e1);
        Assert.True(SoftMagicFormatter.Varexpand("${x?executable:not}", executable: false, out string? e2));
        Assert.Equal("not", e2);
        Assert.True(SoftMagicFormatter.Varexpand("plain ${x?yes:no} tail", executable: true, out string? e4));
        Assert.Equal("plain yes tail", e4);

        // Malformed ${...} is left untouched (upstream returns -1 and keeps desc).
        Assert.False(SoftMagicFormatter.Varexpand("${?a:b}", executable: true, out string? e3));
        Assert.Equal("${?a:b}", e3);
        Assert.False(SoftMagicFormatter.Varexpand("${x?a:b", executable: true, out string? e5));
        Assert.Equal("${x?a:b", e5);
    }

    [Fact]
    public void HandleAnnotationPrintsAppleExtensionOrMime()
    {
        var apple = new MagicRule { Type = MagicFileType.String, AppleType = "APPL" };
        var output = new OutputBuffer();
        Assert.True(SoftMagicFormatter.HandleAnnotation(output, apple, firstLine: false,
            wantApple: true, wantExtension: false, wantMime: false, executable: false));
        Assert.Equal("\n- APPL", output.Contents); // "%.8s", m->apple

        var ext = new MagicRule { Type = MagicFileType.String, Extensions = "txt" };
        output = new OutputBuffer();
        Assert.True(SoftMagicFormatter.HandleAnnotation(output, ext, firstLine: true,
            wantApple: false, wantExtension: true, wantMime: false, executable: false));
        Assert.Equal("txt", output.Contents);

        var mime = new MagicRule { Type = MagicFileType.String, MimeType = "text/${x?xhtml:html}" };
        output = new OutputBuffer();
        Assert.True(SoftMagicFormatter.HandleAnnotation(output, mime, firstLine: true,
            wantApple: false, wantExtension: false, wantMime: true, executable: true));
        Assert.Equal("text/xhtml", output.Contents);
    }

    [Fact]
    public void HandleAnnotationPrintsNothingWhenNothingIsRequested()
    {
        var rule = new MagicRule { Type = MagicFileType.String, AppleType = "APPL" };
        var output = new OutputBuffer();
        Assert.False(SoftMagicFormatter.HandleAnnotation(output, rule, firstLine: false,
            wantApple: false, wantExtension: false, wantMime: false, executable: false));
        Assert.Equal(string.Empty, output.Contents);
    }

    [Fact]
    public void DateAndMsDosTypesFormatExpectedText()
    {
        var dateRule = new MagicRule { Type = MagicFileType.Date, Description = "at %s" };
        var dateVal = new ExtractedValue { L = 0 };
        var outBuf = new OutputBuffer();
        Assert.True(SoftMagicFormatter.MPrint(outBuf, dateRule, dateVal, executable: false, timeZone: TimeZoneInfo.Utc));
        Assert.Equal("at Thu Jan  1 00:00:00 1970", outBuf.Contents);

        var dosDateRule = new MagicRule { Type = MagicFileType.LeMsDosDate, Description = "dos %s" };
        var dosDateVal = new ExtractedValue { H = (ushort)(((2026 - 1980) << 9) | (11 << 5) | 29) };
        Assert.Equal("dos Nov 29 2026", Print(dosDateRule, dosDateVal));

        var dosTimeRule = new MagicRule { Type = MagicFileType.LeMsDosTime, Description = "time %s" };
        var dosTimeVal = new ExtractedValue { H = (ushort)((14 << 11) | (35 << 5) | 21) };
        Assert.Equal("time 14:35:42", Print(dosTimeRule, dosTimeVal));
    }

    [Fact]
    public void GuidLeGuidAndBeGuidFormatUppercaseUuid()
    {
        byte[] raw = [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10];
        var val = new ExtractedValue();
        val.WriteBytes(raw, 0);

        Assert.Equal("UUID 04030201-0605-0807-090A-0B0C0D0E0F10",
            Print(new MagicRule { Type = MagicFileType.Guid, Description = "UUID %s" }, val));
        Assert.Equal("UUID 04030201-0605-0807-090A-0B0C0D0E0F10",
            Print(new MagicRule { Type = MagicFileType.LeGuid, Description = "UUID %s" }, val));
        Assert.Equal("UUID 01020304-0506-0708-090A-0B0C0D0E0F10",
            Print(new MagicRule { Type = MagicFileType.BeGuid, Description = "UUID %s" }, val));
    }
}
