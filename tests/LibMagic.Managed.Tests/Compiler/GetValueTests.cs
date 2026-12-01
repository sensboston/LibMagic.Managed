// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of getvalue() (src/apprentice.c:2878-3010). Line numbers in comments
// refer to src/apprentice.c at tag FILE5_48.
//
// The numeric expectations below were verified with the local C library
// (strtoull/strtol base-0 semantics) and, for the sign-extension step, with the
// file_signextend() port tested in SignExtendTests.

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

public sealed class GetValueTests
{
    private static MagicRule Rule(
        MagicFileType type,
        ulong flags = 0UL,
        byte relation = (byte)'=',
        StringModifierFlags stringFlags = StringModifierFlags.None)
    {
        var rule = new MagicRule
        {
            Type = type,
            Flags = (RuleFlags)flags,
            Relation = relation,
        };
        rule.StringFlags = stringFlags;
        return rule;
    }

    private static GetValueResult Run(ReadOnlySpan<byte> source, MagicRule rule, bool warn = false, RegexCompile? regex = null)
        => GetValue.RuleValue(source, 0, rule, warn, regex);

    // ---------- string types (src/apprentice.c:2884-2913) ----------

    [Fact]
    public void StringTypeDecodesTokenAndStoresVallen()
    {
        MagicRule rule = Rule(MagicFileType.String);
        GetValueResult r = Run("Hello world"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(5, r.NewIndex); // points at the terminating space (src/apprentice.c:2886)
        Assert.Equal((byte)5, rule.ValueLength);
        Assert.Equal(new byte[] { 0x48, 0x65, 0x6C, 0x6C, 0x6F }, rule.Value.ReadBytes(0, 5).ToArray());
    }

    [Fact]
    public void StringTypeDecodesEscapesBeforeStoring()
    {
        MagicRule rule = Rule(MagicFileType.String);
        // Raw Magdir/archive:1847 "0 string PK\003\004"
        GetValueResult r = Run("PK\\003\\004 rest"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, rule.Value.ReadBytes(0, 4).ToArray());
        Assert.Equal((byte)4, rule.ValueLength);
        Assert.Equal(10, r.NewIndex);
    }

    [Fact]
    public void PStringTokenCountsLengthPrefixInVallen()
    {
        // FILE_PSTRING: vallen includes the length-prefix size (src/apprentice.c:3181-3188)
        MagicRule rule = Rule(MagicFileType.PString, stringFlags: StringModifierFlags.PString1Le);
        GetValueResult r = Run("AB rest"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(new byte[] { 0x41, 0x42 }, rule.Value.ReadBytes(0, 2).ToArray());
        Assert.Equal((byte)3, rule.ValueLength);
        Assert.Equal(2, r.NewIndex);
    }

    [Fact]
    public void StringTokenUsesStringFlagsForPStringEpilogue()
    {
        MagicRule rule = Rule(MagicFileType.PString, stringFlags: StringModifierFlags.PString4Be);
        GetValueResult r = Run("AB rest"u8, rule);

        Assert.Equal((byte)6, rule.ValueLength); // 2 value bytes + 4 for PSTRING_4_BE
    }

    [Fact]
    public void StringTypeWithGetStrFailureForStringTooLong()
    {
        MagicRule rule = Rule(MagicFileType.String);
        byte[] input = Enumerable.Repeat((byte)'a', 128).ToArray();
        GetValueResult r = Run(input, rule, warn: true);

        Assert.False(r.Success);
        Assert.Equal("string too long", r.ErrorMessage);
        Assert.Contains(r.Warnings, w => w.StartsWith("cannot get string from", StringComparison.Ordinal));
    }

    [Fact]
    public void StringTypeXRelationStillDecodes()
    {
        // 'x' reln only applies to non-string types (the switch intercepts strings first)
        MagicRule rule = Rule(MagicFileType.String, relation: (byte)'x');
        GetValueResult r = Run("abc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(3, r.NewIndex);
    }

    // ---------- REGEX branch (src/apprentice.c:2901-2909) ----------

    [Fact]
    public void RegexCompileSuccessReturnsZero()
    {
        bool sawIgnoreCase = true;
        byte[]? seenPattern = null;
        RegexCompile compiler = (pattern, ignoreCase) =>
        {
            seenPattern = pattern.ToArray();
            sawIgnoreCase = ignoreCase;
            return 0;
        };

        MagicRule rule = Rule(MagicFileType.Regex,
            stringFlags: StringModifierFlags.StringIgnoreLowercase);
        GetValueResult r = Run("a.c rest"u8, rule, regex: compiler);

        Assert.True(r.Success);
        Assert.Equal(new byte[] { 0x61, 0x2E, 0x63 }, seenPattern);
        Assert.True(sawIgnoreCase);
    }

    [Fact]
    public void RegexCompileFailureReturnsMinusOne()
    {
        RegexCompile compiler = (_, _) => 1;

        MagicRule rule = Rule(MagicFileType.Regex);
        GetValueResult r = Run("a.c rest"u8, rule, regex: compiler);

        Assert.False(r.Success);
        Assert.Equal("regex compile failed", r.ErrorMessage);
    }

    [Fact]
    public void RegexOutsideRegexCompileFailsFast()
    {
        MagicRule rule = Rule(MagicFileType.Regex);
        Assert.Throws<InvalidOperationException>(() => Run("a.c rest"u8, rule));
    }

    // ---------- 'x' relation on non-string types (src/apprentice.c:2915-2918) ----------

    [Fact]
    public void XRelationOnNonStringTypeAcceptsWithoutReading()
    {
        MagicRule rule = Rule(MagicFileType.Indirect, relation: (byte)'x');
        GetValueResult r = Run("garbage!!"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(0, r.NewIndex);
        Assert.Equal(0UL, rule.Value.Q); // value untouched
    }

    // ---------- numeric default case (src/apprentice.c:2948-3009) ----------

    [Fact]
    public void DecimalIntegerParsesAndSignExtendsByte()
    {
        MagicRule rule = Rule(MagicFileType.Byte);
        GetValueResult r = Run("-128 desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(4, r.NewIndex);
        Assert.Equal(0xFFFFFFFFFFFFFF80UL, rule.Value.Q); // file_signextend, CAST(signed char, v)
    }

    [Fact]
    public void LowByteSignExtensionOfWrappedNegativeIsAccepted()
    {
        // strtoull("-255") == 0xFFFFFFFFFFFFFF01; (sbyte)0x01 == 1; ts = 1 passes the range check
        MagicRule rule = Rule(MagicFileType.Byte);
        GetValueResult r = Run("-255 desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(1UL, rule.Value.Q);
        Assert.Equal(4, r.NewIndex);
    }

    [Fact]
    public void NegativeTooLargeForByteIsReportedAsOverflow()
    {
        // strtoull("-256") wraps; magnitude 256 does not fit 1 byte; warning prints the negated value.
        // Note: "-129" would NOT trip this (129 fits a byte).
        MagicRule rule = Rule(MagicFileType.Byte);
        GetValueResult r = Run("-256 desc"u8, rule);

        Assert.False(r.Success);
        Assert.Equal("Overflow for numeric type `byte' value 0x100", r.ErrorMessage);
        // m->value.q is still set (file_signextend runs before the check) (src/apprentice.c:2950)
        Assert.Equal(0UL, rule.Value.Q); // (sbyte)0x00 == 0
    }

    [Fact]
    public void SignExtensionPatternsAreAcceptedForShort()
    {
        // 0xFFFFFFFFFFFF8000 is the sign extension of a signed short; ts = 2 allows it
        MagicRule rule = Rule(MagicFileType.Short);
        GetValueResult r = Run("0xFFFFFFFFFFFF8000 desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(0xFFFFFFFFFFFF8000UL, rule.Value.Q);
        Assert.Equal(18, r.NewIndex);
    }

    [Fact]
    public void PartialSignExtensionPatternIsRejected()
    {
        // 0xFFFF0000 is neither a 2-byte value nor its sign extension
        MagicRule rule = Rule(MagicFileType.Short);
        GetValueResult r = Run("0xFFFF0000 desc"u8, rule);

        Assert.False(r.Success);
        Assert.Equal("Overflow for numeric type `short' value 0xffff0000", r.ErrorMessage);
    }

    [Fact]
    public void SignedShortAllowsFullUnsignedRange()
    {
        // Upstream quirk: a signed short accepts any value in 0..65535 (strtoull is unsigned)
        MagicRule rule = Rule(MagicFileType.Short);
        GetValueResult r = Run("65535 desc"u8, rule);

        Assert.True(r.Success);
        // 65535 does not fit a signed short; (short)65535 == -1, and file_signextend()
        // sign-extends it back to all-ones (src/apprentice.c:1664-1668). The unsigned
        // comparison range is what matters here: 65535 passes the ts = 2 check.
        Assert.Equal(0xFFFFFFFFFFFFFFFFUL, rule.Value.Q);
    }

    [Fact]
    public void ShortAboveUnsignedRangeIsRejected()
    {
        MagicRule rule = Rule(MagicFileType.Short);
        GetValueResult r = Run("65536 desc"u8, rule);

        Assert.False(r.Success);
        Assert.Equal("Overflow for numeric type `short' value 0x10000", r.ErrorMessage);
    }

    [Fact]
    public void LongIsFourBytesUpstream()
    {
        // Upstream treats "long" as a 4-byte integer (src/apprentice.c:211-215).
        // 9223372036854775808 does not fit a 4-byte value and is rejected.
        MagicRule rule = Rule(MagicFileType.Long);
        GetValueResult r = Run("9223372036854775808 desc"u8, rule);

        Assert.False(r.Success);
        Assert.Equal("Overflow for numeric type `long' value 0x8000000000000000", r.ErrorMessage);
    }

    [Fact]
    public void QuadAccepts64BitMagnitude()
    {
        MagicRule rule = Rule(MagicFileType.Quad);
        GetValueResult r = Run("9223372036854775808 desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(0x8000000000000000UL, rule.Value.Q); // CAST(int64_t) wraps
    }

    [Fact]
    public void EmptyInputTokenIsUnparsable()
    {
        MagicRule rule = Rule(MagicFileType.Long);
        GetValueResult r = Run("abc desc"u8, rule);

        Assert.False(r.Success);
        Assert.Equal("Unparsable number `abc desc'", r.ErrorMessage);
    }

    [Fact]
    public void OctalPrefixParsesAsBase8()
    {
        MagicRule rule = Rule(MagicFileType.Quad);
        GetValueResult r = Run("010"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(8UL, rule.Value.Q);
        Assert.Equal(3, r.NewIndex);
    }

    [Fact]
    public void HexPrefixParsesAsBase16()
    {
        MagicRule rule = Rule(MagicFileType.Quad);
        GetValueResult r = Run("0x10"u8, rule);

        Assert.Equal(16UL, rule.Value.Q);
        Assert.Equal(4, r.NewIndex);
    }

    [Fact]
    public void LeadingZeroEightConsumesOnlyTheZero()
    {
        // glibc base-0: "08" scans the octal "0" and stops at '8' (verified against libc)
        MagicRule rule = Rule(MagicFileType.Quad);
        GetValueResult r = Run("08"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(0UL, rule.Value.Q);
        Assert.Equal(1, r.NewIndex);
    }

    [Fact]
    public void OverflowingMagnitudeIsAcceptedWithClampedUInt64Max()
    {
        // strtoull("18446744073709551616") == ULLONG_MAX with ERANGE (glibc);
        // getvalue does not reject on ERANGE, it just leaves *p unadvanced (src/apprentice.c:3004-3009)
        MagicRule rule = Rule(MagicFileType.Quad);
        GetValueResult r = Run("18446744073709551616 desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(ulong.MaxValue, rule.Value.Q);
        Assert.Equal(0, r.NewIndex); // *p left unadvanced on ERANGE
    }

    [Fact]
    public void SignMinusPrefixQuadWrapsModulo2To64()
    {
        MagicRule rule = Rule(MagicFileType.Quad);
        GetValueResult r = Run("-9223372036854775808 desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(0x8000000000000000UL, rule.Value.Q);
    }

    [Fact]
    public void EatSizeConsumesUPlusOneSizeLetter()
    {
        MagicRule rule = Rule(MagicFileType.Long);
        GetValueResult r = Run("12uL desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(4, r.NewIndex); // past "12uL"
    }

    [Fact]
    public void EatSizeEatsOnlyOneLetter()
    {
        // upstream eatsize eats [uU]? + ONE size letter; the second 'L' stays
        MagicRule rule = Rule(MagicFileType.Long);
        GetValueResult r = Run("5LL desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(2, r.NewIndex); // past "5L"
    }

    [Fact]
    public void EatSizeDoesNotAcceptQ()
    {
        // 10uq: 'u' is eaten but 'q' is not a size letter (src/apprentice.c:3273-3293)
        MagicRule rule = Rule(MagicFileType.Long);
        GetValueResult r = Run("10uq desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(3, r.NewIndex); // past "10u"
    }

    [Fact]
    public void HexWithSizeSuffix()
    {
        MagicRule rule = Rule(MagicFileType.Long);
        GetValueResult r = Run("0x10uL desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(6, r.NewIndex); // past "0x10uL"
    }

    [Fact]
    public void NonNumericTypeFallsToDefaultAndIsRejected()
    {
        MagicRule rule = Rule(MagicFileType.Indirect);
        GetValueResult r = Run("123 desc"u8, rule);

        Assert.False(r.Success);
        Assert.Equal("Expected numeric type got `indirect'", r.ErrorMessage);
    }

    [Fact]
    public void DefaultTypeFallsToDefaultAndIsRejected()
    {
        MagicRule rule = Rule(MagicFileType.Default);
        GetValueResult r = Run("123 desc"u8, rule);

        Assert.False(r.Success);
        Assert.Equal("Expected numeric type got `default'", r.ErrorMessage);
    }

    [Fact]
    public void UnsignedFlagDisablesSignExtensionInGetvalue()
    {
        // signed short: 0x8000 sign-extends to 0xFFFFFFFFFFFF8000 (src/apprentice.c:1664-1668)
        var signedRule = Rule(MagicFileType.Short);
        _ = Run("0x8000 desc"u8, signedRule);
        Assert.Equal(0xFFFFFFFFFFFF8000UL, signedRule.Value.Q);

        // UNSIGNED flag: value passes through unchanged (src/apprentice.c:1654)
        var unsignedRule = Rule(MagicFileType.Short, (ulong)RuleFlags.Unsigned);
        _ = Run("0x8000 desc"u8, unsignedRule);
        Assert.Equal(0x0000000000008000UL, unsignedRule.Value.Q);
    }

    // ---------- FLOAT/DOUBLE branch (src/apprentice.c:2921-2938) ----------

    [Fact]
    public void FloatParsesAndStores()
    {
        MagicRule rule = Rule(MagicFileType.Float);
        GetValueResult r = Run("1.5 desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(3, r.NewIndex);
        Assert.Equal(1.5f, rule.Value.F);
    }

    [Fact]
    public void DoubleParsesAndStores()
    {
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run("1e3 desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(3, r.NewIndex);
        Assert.Equal(1000.0, rule.Value.D);
    }

    [Fact]
    public void DoubleWithLeadingDotFraction()
    {
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run(".5 desc"u8, rule);

        Assert.Equal(0.5, rule.Value.D);
        Assert.Equal(2, r.NewIndex);
    }

    [Fact]
    public void DoubleWithTrailingDot()
    {
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run("1. desc"u8, rule);

        Assert.Equal(1.0, rule.Value.D);
        Assert.Equal(2, r.NewIndex);
    }

    [Fact]
    public void DoubleNegativeWithExponent()
    {
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run("-2.5e-1 desc"u8, rule);

        Assert.Equal(-0.25, rule.Value.D);
        Assert.Equal(7, r.NewIndex);
    }

    [Fact]
    public void DoubleAcceptsInfAndNaNCaseInsensitively()
    {
        var r1 = Rule(MagicFileType.Double);
        GetValueResult t1 = Run("inf x"u8, r1);
        Assert.True(t1.Success);
        Assert.Equal(double.PositiveInfinity, r1.Value.D);
        Assert.Equal(3, t1.NewIndex);

        var r2 = Rule(MagicFileType.Double);
        GetValueResult t2 = Run("-INFinity x"u8, r2);
        Assert.Equal(double.NegativeInfinity, r2.Value.D);
        Assert.Equal(9, t2.NewIndex);

        var r3 = Rule(MagicFileType.Double);
        _ = Run("NaN x"u8, r3);
        Assert.True(double.IsNaN(r3.Value.D));
    }

    [Fact]
    public void LoneEAfterMantissaIsNotAnExponent()
    {
        // C99: "1e" parses as "1" with 'e' unconsumed (longest valid subject sequence)
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run("1e desc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(1.0, rule.Value.D);
        Assert.Equal(1, r.NewIndex);
    }

    [Fact]
    public void FloatAndDoubleAlwaysReturnZeroEvenOnGarbage()
    {
        // strtod() returns 0 with ep == nptr on non-numeric input; getvalue still returns 0
        MagicRule rule = Rule(MagicFileType.Float);
        GetValueResult r = Run("abc"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(0f, rule.Value.F);
        Assert.Equal(0, r.NewIndex);
    }

    [Fact]
    public void DoubleOverflowClampsToInfinityAndDoesNotAdvance()
    {
        // glibc strtod() returns HUGE_VAL + ERANGE on overflow; upstream leaves *p unadvanced
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run("1e9999 desc"u8, rule);

        Assert.True(r.Success); // getvalue always returns 0 for float types
        Assert.True(double.IsPositiveInfinity(rule.Value.D));
        Assert.Equal(0, r.NewIndex);
    }

    [Fact]
    public void FloatOverflowClampsToInfinityAndDoesNotAdvance()
    {
        MagicRule rule = Rule(MagicFileType.Float);
        GetValueResult r = Run("1e9999 desc"u8, rule);

        Assert.True(r.Success);
        Assert.True(float.IsPositiveInfinity(rule.Value.F));
        Assert.Equal(0, r.NewIndex);
    }

    [Fact]
    public void FloatBoundary38IsAcceptedAnd39IsRejected()
    {
        var ok = Rule(MagicFileType.Float);
        GetValueResult r1 = Run("1e38 x"u8, ok);
        Assert.Equal(4, r1.NewIndex);
        Assert.False(float.IsInfinity(ok.Value.F));

        var overflow = Rule(MagicFileType.Float);
        GetValueResult r2 = Run("1e39 x"u8, overflow);
        Assert.True(r2.Success);
        Assert.True(float.IsPositiveInfinity(overflow.Value.F));
        Assert.Equal(0, r2.NewIndex);
    }

    [Fact]
    public void DoubleUnderflowBelowMinSubnormalDoesNotAdvance()
    {
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run("1e-400 x"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(0.0, rule.Value.D);
        Assert.Equal(0, r.NewIndex);
    }

    [Fact]
    public void DoubleSubnormalIsKeptButTreatedAsRangeError()
    {
        // 1e-320 is subnormal in double; glibc sets ERANGE for denormal results
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run("1e-320 x"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(1e-320, rule.Value.D);
        Assert.Equal(0, r.NewIndex);
    }

    [Fact]
    public void HexFloatIsNotSupportedByThePort()
    {
        // Deliberate deviation: upstream strtod() accepts hex floats; Magdir has none.
        // Here the token stops after the "0", matching a decimal-only reader.
        MagicRule rule = Rule(MagicFileType.Double);
        GetValueResult r = Run("0x1p3 x"u8, rule);

        Assert.Equal(1, r.NewIndex);
    }

    // ---------- GUID branch (src/apprentice.c:2939-2947, src/funcs.c:925-957) ----------

    [Fact]
    public void GuidParsesIntoValueStorage()
    {
        // Example from Magdir/guid-like rules: byte order matches upstream on little-endian
        MagicRule rule = Rule(MagicFileType.Guid);
        GetValueResult r = Run("A8098C00-03F9-11D2-B279-00C04FC2DD34 tail"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(36, r.NewIndex);
        byte[] expected =
        {
            0x00, 0x8C, 0x09, 0xA8, // data1 LE
            0xF9, 0x03,             // data2 LE
            0xD2, 0x11,             // data3 LE
            0xB2, 0x79, 0x00, 0xC0, 0x4F, 0xC2, 0xDD, 0x34, // data4 raw
        };
        Assert.Equal(expected, rule.Value.ReadBytes(0, 16).ToArray());
    }

    [Fact]
    public void GuidHexMatchingIsCaseInsensitive()
    {
        MagicRule rule = Rule(MagicFileType.Guid);
        GetValueResult r = Run("a8098c00-03f9-11d2-b279-00c04fc2dd34"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(36, r.NewIndex);
    }

    [Fact]
    public void GuidWithBadHexDigitIsRejected()
    {
        MagicRule rule = Rule(MagicFileType.Guid);
        GetValueResult r = Run("Z8098C00-03F9-11D2-B279-00C04FC2DD34"u8, rule);

        Assert.False(r.Success);
        Assert.StartsWith("Error parsing guid", r.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void GuidOfWrongLengthIsRejected()
    {
        MagicRule rule = Rule(MagicFileType.Guid);
        GetValueResult r = Run("A8098C00-03F9-11D2-B279-00C04FC2DD3"u8, rule); // 35 chars

        Assert.False(r.Success);
        Assert.StartsWith("Error parsing guid", r.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void GuidWithMissingHyphenIsRejected()
    {
        MagicRule rule = Rule(MagicFileType.Guid);
        GetValueResult r = Run("A8098C0003F9-11D2-B279-00C04FC2DD34"u8, rule);

        Assert.False(r.Success);
    }

    [Fact]
    public void GuidLeadingWhitespaceIsRejected()
    {
        // upstream file_parse_guid() does not skip whitespace (the caller already skipped it)
        MagicRule rule = Rule(MagicFileType.Guid);
        GetValueResult r = Run(" A8098C00-03F9-11D2-B279-00C04FC2DD34"u8, rule);

        Assert.False(r.Success);
    }

    [Fact]
    public void GuidAtEndOfLineParses()
    {
        MagicRule rule = Rule(MagicFileType.LeGuid);
        GetValueResult r = Run("A8098C00-03F9-11D2-B279-00C04FC2DD34"u8, rule);

        Assert.True(r.Success);
        Assert.Equal(36, r.NewIndex);
    }
}
