// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of check_format() (src/apprentice.c:2822-2876) and check_format_type()
// (src/apprentice.c:2628-2819). Line numbers in comments refer to src/apprentice.c
// at tag FILE5_48.
//
// The format table is init_file_tables()'s file_formats[] (src/apprentice.c:419-427),
// i.e. the FILE_FMT_* column of type_tbl[]; file_names[] is the matching name column.

using System.Globalization;

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Port of <c>check_format()</c> and <c>check_format_type()</c>: validate the optional
/// printf specifier in a rule description against the rule type.
/// </summary>
internal static class MagicFormatChecker
{
    /// <summary>
    /// <c>check_format()</c> (src/apprentice.c:2822-2876). Returns 0 when the
    /// description has no format string or it is valid, and -1 when the check fails
    /// (which makes <c>parse()</c> reject the line).
    /// </summary>
    public static int Check(MagicTextParser parser, MagicRule m)
    {
        string desc = m.Description;
        int percent = desc.IndexOf('%', StringComparison.Ordinal);
        if (percent < 0)
        {
            // No format string; ok
            return 1;
        }

        MagicFormatKind format = FormatOf(m.Type);
        if (format == MagicFormatKind.None)
        {
            parser.Warn("No format string for `" + desc + "' with description `" + NameOf(m.Type) + "'");
            return -1;
        }

        int ptr = percent + 1;
        if (CheckFormatType(desc, ref ptr, m.Type, out string error) < 0)
        {
            parser.Warn("Printf format is " + error + " for type `" + NameOf(m.Type) +
                "' in description `" + desc + "'");
            return -1;
        }

        for (; ptr < desc.Length; ptr++)
        {
            if (desc[ptr] == '%')
            {
                parser.Warn("Too many format strings (should have at most one) for `" + NameOf(m.Type) +
                    "' with description `" + desc + "'");
                return -1;
            }
        }

        return 0;
    }

    /// <summary>
    /// <c>check_format_type()</c> (src/apprentice.c:2628-2819). <paramref name="ptr"/>
    /// starts just after the <c>%</c> and is not updated for the caller (upstream does
    /// keep walking from it, so it is passed by reference).
    /// </summary>
    private static int CheckFormatType(string desc, ref int ptr, MagicFileType type, out string error)
    {
        error = string.Empty;
        if (ptr >= desc.Length)
        {
            error = "missing format spec";
            return -1;
        }

        switch (FormatOf(type))
        {
            case MagicFormatKind.Quad:
            case MagicFormatKind.Num:
                {
                    int h = 0;
                    if (FormatOf(type) == MagicFormatKind.Num)
                    {
                        h = type switch
                        {
                            MagicFileType.Byte => 2,
                            MagicFileType.Short or MagicFileType.BeShort or MagicFileType.LeShort => 1,
                            _ => 0,
                        };
                    }

                    while (ptr < desc.Length && desc[ptr] is '+' or '-' or '.' or '#')
                    {
                        ptr++;
                    }

                    if (!CheckLength(desc, ref ptr, out error))
                    {
                        return -1;
                    }

                    if (ptr < desc.Length && desc[ptr] == '.')
                    {
                        ptr++;
                    }

                    if (!CheckLength(desc, ref ptr, out error))
                    {
                        return -1;
                    }

                    if (FormatOf(type) == MagicFormatKind.Quad)
                    {
                        if (ptr >= desc.Length || desc[ptr++] != 'l'
                            || ptr >= desc.Length || desc[ptr++] != 'l')
                        {
                            error = "not valid";
                            return -1;
                        }
                    }

                    if (ptr >= desc.Length)
                    {
                        error = "not valid";
                        return -1;
                    }

                    char c = desc[ptr++];
                    switch (c)
                    {
                        case 'c':
                            if (h == 2)
                            {
                                return 0;
                            }

                            error = "not valid";
                            return -1;
                        case 'i':
                        case 'd':
                        case 'u':
                        case 'o':
                        case 'x':
                        case 'X':
                            return 0;
                        default:
                            error = "not valid";
                            return -1;
                    }
                }

            case MagicFormatKind.Float:
            case MagicFormatKind.Double:
                {
                    if (ptr < desc.Length && desc[ptr] == '-')
                    {
                        ptr++;
                    }

                    if (ptr < desc.Length && desc[ptr] == '.')
                    {
                        ptr++;
                    }

                    if (!CheckLength(desc, ref ptr, out error))
                    {
                        return -1;
                    }

                    if (ptr < desc.Length && desc[ptr] == '.')
                    {
                        ptr++;
                    }

                    if (!CheckLength(desc, ref ptr, out error))
                    {
                        return -1;
                    }

                    if (ptr >= desc.Length)
                    {
                        error = "not valid";
                        return -1;
                    }

                    switch (desc[ptr++])
                    {
                        case 'e':
                        case 'E':
                        case 'f':
                        case 'F':
                        case 'g':
                        case 'G':
                            return 0;
                        default:
                            error = "not valid";
                            return -1;
                    }
                }

            case MagicFormatKind.Str:
                {
                    if (ptr < desc.Length && desc[ptr] == '-')
                    {
                        ptr++;
                    }

                    while (ptr < desc.Length && IsDigit(desc[ptr]))
                    {
                        ptr++;
                    }

                    if (ptr < desc.Length && desc[ptr] == '.')
                    {
                        ptr++;
                        while (ptr < desc.Length && IsDigit(desc[ptr]))
                        {
                            ptr++;
                        }
                    }

                    if (ptr < desc.Length && desc[ptr] == 's')
                    {
                        ptr++;
                        return 0;
                    }

                    error = "not valid";
                    return -1;
                }

            default:
                // Upstream abort()s here: type_tbl[] only has the five kinds above.
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"Bad file format {(int)FormatOf(type)}"));
        }
    }

    // CHECKLEN() (src/apprentice.c:2674-2680): skip digits, rejecting more than five
    // of them or a value above 1024.
    private static bool CheckLength(string desc, ref int ptr, out string error)
    {
        error = string.Empty;
        long len = 0;
        int cnt = 0;
        while (ptr < desc.Length && IsDigit(desc[ptr]))
        {
            len = (len * 10) + (desc[ptr] - '0');
            ptr++;
            cnt++;
        }

        if (cnt > 5 || len > 1024)
        {
            error = "too long";
            return false;
        }

        return true;
    }

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    // file_formats[] values, i.e. the FILE_FMT_* column of type_tbl[]
    // (src/apprentice.c:216-282).
    private static MagicFormatKind FormatOf(MagicFileType type) => type switch
    {
        MagicFileType.Invalid => MagicFormatKind.None,
        MagicFileType.Byte => MagicFormatKind.Num,
        MagicFileType.Short => MagicFormatKind.Num,
        MagicFileType.Default => MagicFormatKind.None,
        MagicFileType.Long => MagicFormatKind.Num,
        MagicFileType.String => MagicFormatKind.Str,
        MagicFileType.Date => MagicFormatKind.Str,
        MagicFileType.BeShort => MagicFormatKind.Num,
        MagicFileType.BeLong => MagicFormatKind.Num,
        MagicFileType.BeDate => MagicFormatKind.Str,
        MagicFileType.LeShort => MagicFormatKind.Num,
        MagicFileType.LeLong => MagicFormatKind.Num,
        MagicFileType.LeDate => MagicFormatKind.Str,
        MagicFileType.PString => MagicFormatKind.Str,
        MagicFileType.LDate => MagicFormatKind.Str,
        MagicFileType.BeLDate => MagicFormatKind.Str,
        MagicFileType.LeLDate => MagicFormatKind.Str,
        MagicFileType.Regex => MagicFormatKind.Str,
        MagicFileType.BeString16 => MagicFormatKind.Str,
        MagicFileType.LeString16 => MagicFormatKind.Str,
        MagicFileType.Search => MagicFormatKind.Str,
        MagicFileType.MeDate => MagicFormatKind.Str,
        MagicFileType.MeLDate => MagicFormatKind.Str,
        MagicFileType.MeLong => MagicFormatKind.Num,
        MagicFileType.Quad => MagicFormatKind.Quad,
        MagicFileType.LeQuad => MagicFormatKind.Quad,
        MagicFileType.BeQuad => MagicFormatKind.Quad,
        MagicFileType.QDate => MagicFormatKind.Str,
        MagicFileType.LeQDate => MagicFormatKind.Str,
        MagicFileType.BeQDate => MagicFormatKind.Str,
        MagicFileType.QLDate => MagicFormatKind.Str,
        MagicFileType.LeQLDate => MagicFormatKind.Str,
        MagicFileType.BeQLDate => MagicFormatKind.Str,
        MagicFileType.Float => MagicFormatKind.Float,
        MagicFileType.BeFloat => MagicFormatKind.Float,
        MagicFileType.LeFloat => MagicFormatKind.Float,
        MagicFileType.Double => MagicFormatKind.Double,
        MagicFileType.BeDouble => MagicFormatKind.Double,
        MagicFileType.LeDouble => MagicFormatKind.Double,
        MagicFileType.LeId3 => MagicFormatKind.Num,
        MagicFileType.BeId3 => MagicFormatKind.Num,
        MagicFileType.Indirect => MagicFormatKind.Num,
        MagicFileType.QWDDate => MagicFormatKind.Str,
        MagicFileType.LeQWDDate => MagicFormatKind.Str,
        MagicFileType.BeQWDDate => MagicFormatKind.Str,
        MagicFileType.Name => MagicFormatKind.None,
        MagicFileType.Use => MagicFormatKind.None,
        MagicFileType.Clear => MagicFormatKind.None,
        MagicFileType.Der => MagicFormatKind.Str,
        MagicFileType.Guid => MagicFormatKind.Str,
        MagicFileType.LeGuid => MagicFormatKind.Str,
        MagicFileType.BeGuid => MagicFormatKind.Str,
        MagicFileType.Offset => MagicFormatKind.Quad,
        MagicFileType.BeVarInt => MagicFormatKind.Str,
        MagicFileType.LeVarInt => MagicFormatKind.Str,
        MagicFileType.MsDosDate => MagicFormatKind.Str,
        MagicFileType.LeMsDosDate => MagicFormatKind.Str,
        MagicFileType.BeMsDosDate => MagicFormatKind.Str,
        MagicFileType.MsDosTime => MagicFormatKind.Str,
        MagicFileType.LeMsDosTime => MagicFormatKind.Str,
        MagicFileType.BeMsDosTime => MagicFormatKind.Str,
        MagicFileType.Octal => MagicFormatKind.Str,
        _ => MagicFormatKind.None,
    };

    // file_names[] values (the type_tbl[] name column), including the upstream quirk
    // that "leid3" maps to FILE_BEID3 and "beid3" to FILE_LEID3
    // (src/apprentice.c:258-259).
    private static string NameOf(MagicFileType type) => type switch
    {
        MagicFileType.Invalid => "invalid",
        MagicFileType.Byte => "byte",
        MagicFileType.Short => "short",
        MagicFileType.Default => "default",
        MagicFileType.Long => "long",
        MagicFileType.String => "string",
        MagicFileType.Date => "date",
        MagicFileType.BeShort => "beshort",
        MagicFileType.BeLong => "belong",
        MagicFileType.BeDate => "bedate",
        MagicFileType.LeShort => "leshort",
        MagicFileType.LeLong => "lelong",
        MagicFileType.LeDate => "ledate",
        MagicFileType.PString => "pstring",
        MagicFileType.LDate => "ldate",
        MagicFileType.BeLDate => "beldate",
        MagicFileType.LeLDate => "leldate",
        MagicFileType.Regex => "regex",
        MagicFileType.BeString16 => "bestring16",
        MagicFileType.LeString16 => "lestring16",
        MagicFileType.Search => "search",
        MagicFileType.MeDate => "medate",
        MagicFileType.MeLDate => "meldate",
        MagicFileType.MeLong => "melong",
        MagicFileType.Quad => "quad",
        MagicFileType.LeQuad => "lequad",
        MagicFileType.BeQuad => "bequad",
        MagicFileType.QDate => "qdate",
        MagicFileType.LeQDate => "leqdate",
        MagicFileType.BeQDate => "beqdate",
        MagicFileType.QLDate => "qldate",
        MagicFileType.LeQLDate => "leqldate",
        MagicFileType.BeQLDate => "beqldate",
        MagicFileType.Float => "float",
        MagicFileType.BeFloat => "befloat",
        MagicFileType.LeFloat => "lefloat",
        MagicFileType.Double => "double",
        MagicFileType.BeDouble => "bedouble",
        MagicFileType.LeDouble => "ledouble",
        MagicFileType.LeId3 => "leid3",
        MagicFileType.BeId3 => "beid3",
        MagicFileType.Indirect => "indirect",
        MagicFileType.QWDDate => "qwdate",
        MagicFileType.LeQWDDate => "leqwdate",
        MagicFileType.BeQWDDate => "beqwdate",
        MagicFileType.Name => "name",
        MagicFileType.Use => "use",
        MagicFileType.Clear => "clear",
        MagicFileType.Der => "der",
        MagicFileType.Guid => "guid",
        MagicFileType.LeGuid => "leguid",
        MagicFileType.BeGuid => "beguid",
        MagicFileType.Offset => "offset",
        MagicFileType.BeVarInt => "bevarint",
        MagicFileType.LeVarInt => "levarint",
        MagicFileType.MsDosDate => "msdosdate",
        MagicFileType.LeMsDosDate => "lemsdosdate",
        MagicFileType.BeMsDosDate => "bemsdosdate",
        MagicFileType.MsDosTime => "msdostime",
        MagicFileType.LeMsDosTime => "lemsdostime",
        MagicFileType.BeMsDosTime => "bemsdostime",
        MagicFileType.Octal => "octal",
        _ => "unknown",
    };
}
