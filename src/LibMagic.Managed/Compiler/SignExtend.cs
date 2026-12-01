// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_signextend() (src/apprentice.c:1652-1737). Line numbers in comments
// refer to src/apprentice.c at tag FILE5_48.

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Port of file_signextend() (src/apprentice.c:1652-1737): extend the sign of the
/// low bytes of an integer constant when the rule comparison is signed
/// (<c>UNSIGNED</c> not set). The casts below are vital; when the constant is later
/// compared with file data, the sign extension must have happened
/// (src/apprentice.c:1656-1660).
/// </summary>
internal static class SignExtend
{
    /// <summary>
    /// Sign-extends <paramref name="value"/> according to <paramref name="type"/> and
    /// <paramref name="flags"/>. Mirrors file_signextend() 1:1, including the
    /// <c>FILE_BADSIZE</c> sentinel returned for unknown types (the upstream
    /// <c>MAGIC_CHECK</c> warning on that unreachable path is omitted; the returned
    /// sentinel is identical).
    /// </summary>
    public static ulong Extend(MagicFileType type, RuleFlags flags, ulong value)
    {
        if ((flags & RuleFlags.Unsigned) != 0) // !(m->flag & UNSIGNED) (src/apprentice.c:1654)
        {
            return value;
        }

        switch (type) // (src/apprentice.c:1655)
        {
            case MagicFileType.Byte: // (src/apprentice.c:1661-1663)
                return unchecked((ulong)(sbyte)value);

            case MagicFileType.Short: // (src/apprentice.c:1664-1668)
            case MagicFileType.BeShort:
            case MagicFileType.LeShort:
                return unchecked((ulong)(short)value);

            case MagicFileType.Date: // (src/apprentice.c:1669-1691)
            case MagicFileType.BeDate:
            case MagicFileType.LeDate:
            case MagicFileType.MeDate:
            case MagicFileType.LDate:
            case MagicFileType.BeLDate:
            case MagicFileType.LeLDate:
            case MagicFileType.MeLDate:
            case MagicFileType.Long:
            case MagicFileType.BeLong:
            case MagicFileType.LeLong:
            case MagicFileType.MeLong:
            case MagicFileType.Float:
            case MagicFileType.BeFloat:
            case MagicFileType.LeFloat:
            case MagicFileType.MsDosDate:
            case MagicFileType.BeMsDosDate:
            case MagicFileType.LeMsDosDate:
            case MagicFileType.MsDosTime:
            case MagicFileType.BeMsDosTime:
            case MagicFileType.LeMsDosTime:
                return unchecked((ulong)(int)value);

            case MagicFileType.Quad: // (src/apprentice.c:1692-1711)
            case MagicFileType.BeQuad:
            case MagicFileType.LeQuad:
            case MagicFileType.QDate:
            case MagicFileType.QLDate:
            case MagicFileType.QWDDate:
            case MagicFileType.BeQDate:
            case MagicFileType.BeQLDate:
            case MagicFileType.BeQWDDate:
            case MagicFileType.LeQDate:
            case MagicFileType.LeQLDate:
            case MagicFileType.LeQWDDate:
            case MagicFileType.Double:
            case MagicFileType.BeDouble:
            case MagicFileType.LeDouble:
            case MagicFileType.Offset:
            case MagicFileType.BeVarInt:
            case MagicFileType.LeVarInt:
                return unchecked((ulong)(long)value);

            case MagicFileType.String: // (src/apprentice.c:1712-1728)
            case MagicFileType.PString:
            case MagicFileType.BeString16:
            case MagicFileType.LeString16:
            case MagicFileType.Regex:
            case MagicFileType.Search:
            case MagicFileType.Default:
            case MagicFileType.Indirect:
            case MagicFileType.Name:
            case MagicFileType.Use:
            case MagicFileType.Clear:
            case MagicFileType.Der:
            case MagicFileType.Guid:
            case MagicFileType.LeGuid:
            case MagicFileType.BeGuid:
            case MagicFileType.Octal:
                return value;

            default: // (src/apprentice.c:1729-1733)
                return MagicLimits.FileBadSize;
        }
    }
}
