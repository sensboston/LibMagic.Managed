// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_signextend() (src/apprentice.c:1652-1737). Line numbers in comments
// refer to src/apprentice.c at tag FILE5_48.

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

public sealed class SignExtendTests
{
    [Theory]
    // FILE_BYTE: CAST(signed char, v) (src/apprentice.c:1661-1663)
    [InlineData((byte)MagicFileType.Byte, 0x0000000000000080UL, 0xFFFFFFFFFFFFFF80UL)]
    [InlineData((byte)MagicFileType.Byte, 0x000000000000007FUL, 0x000000000000007FUL)]
    [InlineData((byte)MagicFileType.Byte, 0x00000000000000FFUL, 0xFFFFFFFFFFFFFFFFUL)]
    [InlineData((byte)MagicFileType.Byte, 0xFFFFFFFFFFFFFF80UL, 0xFFFFFFFFFFFFFF80UL)]
    // FILE_SHORT/FILE_BESHORT/FILE_LESHORT: CAST(short, v) (src/apprentice.c:1664-1668)
    [InlineData((byte)MagicFileType.Short, 0x0000000000008000UL, 0xFFFFFFFFFFFF8000UL)]
    [InlineData((byte)MagicFileType.BeShort, 0x0000000000008000UL, 0xFFFFFFFFFFFF8000UL)]
    [InlineData((byte)MagicFileType.LeShort, 0x0000000000008000UL, 0xFFFFFFFFFFFF8000UL)]
    [InlineData((byte)MagicFileType.Short, 0x0000000000007FFFUL, 0x0000000000007FFFUL)]
    [InlineData((byte)MagicFileType.Short, 0x000000000000FFFFUL, 0xFFFFFFFFFFFFFFFFUL)]
    public void SignExtendsByteAndShort(byte type, ulong input, ulong expected)
    {
        Assert.Equal(expected, SignExtend.Extend((MagicFileType)type, RuleFlags.None, input));
    }

    [Theory]
    // 32-bit group: CAST(int32_t, v) (src/apprentice.c:1669-1691).
    // Covers native, big/little/middle-endian and MS-DOS date/time types, which
    // upstream sign-extends even though their meaningful size is 16 bits.
    [InlineData((byte)MagicFileType.Date)]
    [InlineData((byte)MagicFileType.BeDate)]
    [InlineData((byte)MagicFileType.LeDate)]
    [InlineData((byte)MagicFileType.MeDate)]
    [InlineData((byte)MagicFileType.LDate)]
    [InlineData((byte)MagicFileType.BeLDate)]
    [InlineData((byte)MagicFileType.LeLDate)]
    [InlineData((byte)MagicFileType.MeLDate)]
    [InlineData((byte)MagicFileType.Long)]
    [InlineData((byte)MagicFileType.BeLong)]
    [InlineData((byte)MagicFileType.LeLong)]
    [InlineData((byte)MagicFileType.MeLong)]
    [InlineData((byte)MagicFileType.Float)]
    [InlineData((byte)MagicFileType.BeFloat)]
    [InlineData((byte)MagicFileType.LeFloat)]
    [InlineData((byte)MagicFileType.MsDosDate)]
    [InlineData((byte)MagicFileType.BeMsDosDate)]
    [InlineData((byte)MagicFileType.LeMsDosDate)]
    [InlineData((byte)MagicFileType.MsDosTime)]
    [InlineData((byte)MagicFileType.BeMsDosTime)]
    [InlineData((byte)MagicFileType.LeMsDosTime)]
    public void SignExtendsThirtyTwoBitGroup(byte type)
    {
        MagicFileType t = (MagicFileType)type;
        Assert.Equal(0xFFFFFFFF80000000UL, SignExtend.Extend(t, RuleFlags.None, 0x0000000080000000UL));
        Assert.Equal(0x000000007FFFFFFFUL, SignExtend.Extend(t, RuleFlags.None, 0x000000007FFFFFFFUL));
        Assert.Equal(0xFFFFFFFFFFFFFFFFUL, SignExtend.Extend(t, RuleFlags.None, 0x00000000FFFFFFFFUL));
        Assert.Equal(0x0000000000000000UL, SignExtend.Extend(t, RuleFlags.None, 0x0000000000000000UL));
    }

    [Theory]
    // 64-bit group: CAST(int64_t, v), i.e. an identity for 64-bit values
    // (src/apprentice.c:1692-1711).
    [InlineData((byte)MagicFileType.Quad)]
    [InlineData((byte)MagicFileType.BeQuad)]
    [InlineData((byte)MagicFileType.LeQuad)]
    [InlineData((byte)MagicFileType.QDate)]
    [InlineData((byte)MagicFileType.QLDate)]
    [InlineData((byte)MagicFileType.QWDDate)]
    [InlineData((byte)MagicFileType.BeQDate)]
    [InlineData((byte)MagicFileType.BeQLDate)]
    [InlineData((byte)MagicFileType.BeQWDDate)]
    [InlineData((byte)MagicFileType.LeQDate)]
    [InlineData((byte)MagicFileType.LeQLDate)]
    [InlineData((byte)MagicFileType.LeQWDDate)]
    [InlineData((byte)MagicFileType.Double)]
    [InlineData((byte)MagicFileType.BeDouble)]
    [InlineData((byte)MagicFileType.LeDouble)]
    [InlineData((byte)MagicFileType.Offset)]
    [InlineData((byte)MagicFileType.BeVarInt)]
    [InlineData((byte)MagicFileType.LeVarInt)]
    public void SignExtendsSixtyFourBitGroup(byte type)
    {
        MagicFileType t = (MagicFileType)type;
        Assert.Equal(0x8000000000000000UL, SignExtend.Extend(t, RuleFlags.None, 0x8000000000000000UL));
        Assert.Equal(0xFFFFFFFFFFFFFFFFUL, SignExtend.Extend(t, RuleFlags.None, 0xFFFFFFFFFFFFFFFFUL));
    }

    [Theory]
    // No-extend group: value returned unchanged (src/apprentice.c:1712-1728).
    [InlineData((byte)MagicFileType.String)]
    [InlineData((byte)MagicFileType.PString)]
    [InlineData((byte)MagicFileType.BeString16)]
    [InlineData((byte)MagicFileType.LeString16)]
    [InlineData((byte)MagicFileType.Regex)]
    [InlineData((byte)MagicFileType.Search)]
    [InlineData((byte)MagicFileType.Default)]
    [InlineData((byte)MagicFileType.Indirect)]
    [InlineData((byte)MagicFileType.Name)]
    [InlineData((byte)MagicFileType.Use)]
    [InlineData((byte)MagicFileType.Clear)]
    [InlineData((byte)MagicFileType.Der)]
    [InlineData((byte)MagicFileType.Guid)]
    [InlineData((byte)MagicFileType.LeGuid)]
    [InlineData((byte)MagicFileType.BeGuid)]
    [InlineData((byte)MagicFileType.Octal)]
    public void SignExtendSkipsStringAndSpecialTypes(byte type)
    {
        Assert.Equal(0x8000000080000000UL, SignExtend.Extend((MagicFileType)type, RuleFlags.None, 0x8000000080000000UL));
    }

    [Theory]
    // UNSIGNED flag: no sign extension happens at all (src/apprentice.c:1654).
    [InlineData((byte)MagicFileType.Byte)]
    [InlineData((byte)MagicFileType.Short)]
    [InlineData((byte)MagicFileType.Long)]
    [InlineData((byte)MagicFileType.Quad)]
    public void UnsignedFlagDisablesSignExtension(byte type)
    {
        Assert.Equal(0xFFFFFFFFFFFF80FFUL, SignExtend.Extend((MagicFileType)type, RuleFlags.Unsigned, 0xFFFFFFFFFFFF80FFUL));
    }

    [Fact]
    public void UnknownTypeReturnsFileBadSize()
    {
        // "cannot happen" branch returns FILE_BADSIZE (src/apprentice.c:1729-1733)
        Assert.Equal(MagicLimits.FileBadSize, SignExtend.Extend((MagicFileType)200, RuleFlags.None, 0x1122334455667788UL));
        Assert.Equal(MagicLimits.FileBadSize, SignExtend.Extend(MagicFileType.NamesSize, RuleFlags.None, 0x1122334455667788UL));
    }

    [Fact]
    public void NegativeOctalLiteralPatternRoundTrips()
    {
        // getvalue() passes the raw strtoull() result here; for e.g. "-1" strtoull returns
        // 2^64-1 and the sign extension is a no-op (src/apprentice.c:2922-2932)
        Assert.Equal(0xFFFFFFFFFFFFFFFFUL, SignExtend.Extend(MagicFileType.Byte, RuleFlags.None, unchecked(0UL - 1)));
    }
}
