// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of the magic(5) type tables: struct type_tbl_s, type_tbl[] and
// special_tbl[] (src/apprentice.c:202-282), get_type() (src/apprentice.c:284-296),
// get_standard_integer_type() (src/apprentice.c:307-413) and the two type
// predicates IS_STRING() (src/file.h:309-319). Line numbers in comments refer to
// the upstream tree at tag FILE5_48.

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// One row of upstream <c>type_tbl[]</c> / <c>special_tbl[]</c>
/// (src/apprentice.c:202-282).
/// </summary>
/// <param name="Name">The keyword text.</param>
/// <param name="Type">The <c>FILE_*</c> enum value it maps to.</param>
/// <param name="Format">The <c>FILE_FMT_*</c> value used by <c>check_format()</c>.</param>
internal readonly record struct MagicTypeTableRow(string Name, MagicFileType Type, MagicFormatKind Format)
{
    /// <summary>Gets the keyword length, upstream's <c>len</c> member.</summary>
    public int Length => Name.Length;
}

/// <summary>
/// Port of <c>type_tbl[]</c>, <c>special_tbl[]</c>, <c>get_type()</c> and
/// <c>get_standard_integer_type()</c>.
/// </summary>
/// <remarks>
/// Both tables are kept in upstream order. <c>get_type()</c> walks the table in
/// order and stops at the first row whose name is a prefix of the input
/// (src/apprentice.c:284-296), so the order is observable: "short" before
/// "string"? no, but "long" vs "lelong" and any future overlaps are order
/// sensitive, and a test pins the order.
/// </remarks>
internal static class MagicTypeTable
{
    /// <summary><c>type_tbl[]</c> (src/apprentice.c:216-282).</summary>
    public static readonly MagicTypeTableRow[] TypeTable =
    [
        new("invalid", MagicFileType.Invalid, MagicFormatKind.None),           // (src/apprentice.c:218)
        new("byte", MagicFileType.Byte, MagicFormatKind.Num),                  // (src/apprentice.c:219)
        new("short", MagicFileType.Short, MagicFormatKind.Num),                // (src/apprentice.c:220)
        new("default", MagicFileType.Default, MagicFormatKind.None),           // (src/apprentice.c:221)
        new("long", MagicFileType.Long, MagicFormatKind.Num),                  // (src/apprentice.c:222)
        new("string", MagicFileType.String, MagicFormatKind.Str),              // (src/apprentice.c:223)
        new("date", MagicFileType.Date, MagicFormatKind.Str),                  // (src/apprentice.c:224)
        new("beshort", MagicFileType.BeShort, MagicFormatKind.Num),            // (src/apprentice.c:225)
        new("belong", MagicFileType.BeLong, MagicFormatKind.Num),              // (src/apprentice.c:226)
        new("bedate", MagicFileType.BeDate, MagicFormatKind.Str),              // (src/apprentice.c:227)
        new("leshort", MagicFileType.LeShort, MagicFormatKind.Num),            // (src/apprentice.c:228)
        new("lelong", MagicFileType.LeLong, MagicFormatKind.Num),              // (src/apprentice.c:229)
        new("ledate", MagicFileType.LeDate, MagicFormatKind.Str),              // (src/apprentice.c:230)
        new("pstring", MagicFileType.PString, MagicFormatKind.Str),            // (src/apprentice.c:231)
        new("ldate", MagicFileType.LDate, MagicFormatKind.Str),                // (src/apprentice.c:232)
        new("beldate", MagicFileType.BeLDate, MagicFormatKind.Str),            // (src/apprentice.c:233)
        new("leldate", MagicFileType.LeLDate, MagicFormatKind.Str),            // (src/apprentice.c:234)
        new("regex", MagicFileType.Regex, MagicFormatKind.Str),                // (src/apprentice.c:235)
        new("bestring16", MagicFileType.BeString16, MagicFormatKind.Str),      // (src/apprentice.c:236)
        new("lestring16", MagicFileType.LeString16, MagicFormatKind.Str),      // (src/apprentice.c:237)
        new("search", MagicFileType.Search, MagicFormatKind.Str),              // (src/apprentice.c:238)
        new("medate", MagicFileType.MeDate, MagicFormatKind.Str),              // (src/apprentice.c:239)
        new("meldate", MagicFileType.MeLDate, MagicFormatKind.Str),            // (src/apprentice.c:240)
        new("melong", MagicFileType.MeLong, MagicFormatKind.Num),              // (src/apprentice.c:241)
        new("quad", MagicFileType.Quad, MagicFormatKind.Quad),                 // (src/apprentice.c:242)
        new("lequad", MagicFileType.LeQuad, MagicFormatKind.Quad),             // (src/apprentice.c:243)
        new("bequad", MagicFileType.BeQuad, MagicFormatKind.Quad),             // (src/apprentice.c:244)
        new("qdate", MagicFileType.QDate, MagicFormatKind.Str),                // (src/apprentice.c:245)
        new("leqdate", MagicFileType.LeQDate, MagicFormatKind.Str),            // (src/apprentice.c:246)
        new("beqdate", MagicFileType.BeQDate, MagicFormatKind.Str),            // (src/apprentice.c:247)
        new("qldate", MagicFileType.QLDate, MagicFormatKind.Str),              // (src/apprentice.c:248)
        new("leqldate", MagicFileType.LeQLDate, MagicFormatKind.Str),          // (src/apprentice.c:249)
        new("beqldate", MagicFileType.BeQLDate, MagicFormatKind.Str),          // (src/apprentice.c:250)
        new("float", MagicFileType.Float, MagicFormatKind.Float),              // (src/apprentice.c:251)
        new("befloat", MagicFileType.BeFloat, MagicFormatKind.Float),          // (src/apprentice.c:252)
        new("lefloat", MagicFileType.LeFloat, MagicFormatKind.Float),          // (src/apprentice.c:253)
        new("double", MagicFileType.Double, MagicFormatKind.Double),           // (src/apprentice.c:254)
        new("bedouble", MagicFileType.BeDouble, MagicFormatKind.Double),       // (src/apprentice.c:255)
        new("ledouble", MagicFileType.LeDouble, MagicFormatKind.Double),       // (src/apprentice.c:256)
        new("leid3", MagicFileType.LeId3, MagicFormatKind.Num),                // (src/apprentice.c:257)
        new("beid3", MagicFileType.BeId3, MagicFormatKind.Num),                // (src/apprentice.c:258)
        new("indirect", MagicFileType.Indirect, MagicFormatKind.Num),          // (src/apprentice.c:259)
        new("qwdate", MagicFileType.QWDDate, MagicFormatKind.Str),             // (src/apprentice.c:260)
        new("leqwdate", MagicFileType.LeQWDDate, MagicFormatKind.Str),         // (src/apprentice.c:261)
        new("beqwdate", MagicFileType.BeQWDDate, MagicFormatKind.Str),         // (src/apprentice.c:262)
        new("name", MagicFileType.Name, MagicFormatKind.None),                 // (src/apprentice.c:263)
        new("use", MagicFileType.Use, MagicFormatKind.None),                   // (src/apprentice.c:264)
        new("clear", MagicFileType.Clear, MagicFormatKind.None),               // (src/apprentice.c:265)
        new("der", MagicFileType.Der, MagicFormatKind.Str),                    // (src/apprentice.c:266)
        new("guid", MagicFileType.Guid, MagicFormatKind.Str),                  // (src/apprentice.c:267)
        new("leguid", MagicFileType.LeGuid, MagicFormatKind.Str),              // (src/apprentice.c:268)
        new("beguid", MagicFileType.BeGuid, MagicFormatKind.Str),              // (src/apprentice.c:269)
        new("offset", MagicFileType.Offset, MagicFormatKind.Quad),             // (src/apprentice.c:270)
        new("bevarint", MagicFileType.BeVarInt, MagicFormatKind.Str),          // (src/apprentice.c:271)
        new("levarint", MagicFileType.LeVarInt, MagicFormatKind.Str),          // (src/apprentice.c:272)
        new("msdosdate", MagicFileType.MsDosDate, MagicFormatKind.Str),        // (src/apprentice.c:273)
        new("lemsdosdate", MagicFileType.LeMsDosDate, MagicFormatKind.Str),    // (src/apprentice.c:274)
        new("bemsdosdate", MagicFileType.BeMsDosDate, MagicFormatKind.Str),    // (src/apprentice.c:275)
        new("msdostime", MagicFileType.MsDosTime, MagicFormatKind.Str),        // (src/apprentice.c:276)
        new("lemsdostime", MagicFileType.LeMsDosTime, MagicFormatKind.Str),    // (src/apprentice.c:277)
        new("bemsdostime", MagicFileType.BeMsDosTime, MagicFormatKind.Str),    // (src/apprentice.c:278)
        new("octal", MagicFileType.Octal, MagicFormatKind.Str),                // (src/apprentice.c:279)
    ];

    /// <summary>
    /// <c>special_tbl[]</c> (src/apprentice.c:288-294): types that cannot be
    /// prefixed by <c>u</c> to become unsigned.
    /// </summary>
    public static readonly MagicTypeTableRow[] SpecialTable =
    [
        new("der", MagicFileType.Der, MagicFormatKind.Str),     // (src/apprentice.c:289)
        new("name", MagicFileType.Name, MagicFormatKind.Str),   // (src/apprentice.c:290)
        new("use", MagicFileType.Use, MagicFormatKind.Str),     // (src/apprentice.c:291)
        new("octal", MagicFileType.Octal, MagicFormatKind.Str), // (src/apprentice.c:292)
    ];

    /// <summary>
    /// <c>get_type()</c> (src/apprentice.c:284-296): find the first table row whose
    /// name is a prefix of <paramref name="text"/> and return its type, with
    /// <paramref name="consumed"/> set to the matched name length (upstream
    /// <c>*t = l + p-&gt;len</c>).
    /// </summary>
    public static MagicFileType GetType(
        MagicTypeTableRow[] table,
        ReadOnlySpan<byte> text,
        out int consumed)
    {
        foreach (MagicTypeTableRow row in table)
        {
            if (StartsWith(text, row.Name))
            {
                consumed = row.Length;
                return row.Type;
            }
        }

        consumed = 0;
        return MagicFileType.Invalid;
    }

    /// <summary>
    /// <c>get_standard_integer_type()</c> (src/apprentice.c:307-413): parse an SUS
    /// integer type name (<c>d</c>/<c>u</c> optionally followed by <c>C</c>,
    /// <c>S</c>, <c>I</c>, <c>L</c>, <c>Q</c> or by 1, 2, 4, 8) starting at
    /// <paramref name="text"/>. Returns <see cref="MagicFileType.Invalid"/> when the
    /// text is not an SUS integer type, in which case <paramref name="consumed"/> is 0.
    /// </summary>
    public static MagicFileType GetStandardIntegerType(ReadOnlySpan<byte> text, out int consumed)
    {
        consumed = 0;

        // if (l[0] == '\0') return FILE_INVALID; if (l[1] == '\0') return FILE_INVALID;
        // (src/apprentice.c:311-314). The C code reads l[1] unconditionally after
        // checking l[0]; reading past the NUL is UB there, this port requires two bytes.
        if (text.Length < 2)
        {
            return MagicFileType.Invalid;
        }

        MagicFileType type;
        byte second = text[1];
        if (IsAlpha(second)) // (src/apprentice.c:315-359)
        {
            switch (second)
            {
                case (byte)'C':
                    type = MagicFileType.Byte; // "dC" and "uC" (src/apprentice.c:319-322)
                    break;
                case (byte)'S':
                    type = MagicFileType.Short; // "dS" and "uS" (src/apprentice.c:323-326)
                    break;
                case (byte)'I':
                case (byte)'L':
                    type = MagicFileType.Long; // "dI", "dL", "uI", "uL" (src/apprentice.c:327-343)
                    break;
                case (byte)'Q':
                    type = MagicFileType.Quad; // "dQ" and "uQ" (src/apprentice.c:344-347)
                    break;
                default:
                    return MagicFileType.Invalid; // (src/apprentice.c:348-351)
            }

            consumed = 2; // l += 2 (src/apprentice.c:352)
            return type;
        }

        if (IsDigit(second)) // (src/apprentice.c:353-390)
        {
            // Multi-digit values are rejected outright (src/apprentice.c:363-366).
            if (text.Length > 2 && IsDigit(text[2]))
            {
                return MagicFileType.Invalid;
            }

            type = second switch
            {
                (byte)'1' => MagicFileType.Byte,  // (src/apprentice.c:368-370)
                (byte)'2' => MagicFileType.Short, // (src/apprentice.c:371-373)
                (byte)'4' => MagicFileType.Long,  // (src/apprentice.c:374-376)
                (byte)'8' => MagicFileType.Quad,  // (src/apprentice.c:377-379)
                _ => MagicFileType.Invalid,       // 3, 5, 6, 7 (src/apprentice.c:380-383)
            };
            if (type == MagicFileType.Invalid)
            {
                return MagicFileType.Invalid;
            }

            consumed = 2; // l += 2 (src/apprentice.c:388)
            return type;
        }

        // "d" or "u" by itself (src/apprentice.c:391-396).
        consumed = 1; // ++l
        return MagicFileType.Long;
    }

    /// <summary>
    /// <c>IS_STRING()</c> (src/file.h:309-319): the types whose value is decoded
    /// with <c>getstr()</c> and which take string modifiers.
    /// </summary>
    public static bool IsString(MagicFileType type) => type
        is MagicFileType.String
        or MagicFileType.PString
        or MagicFileType.BeString16
        or MagicFileType.LeString16
        or MagicFileType.Regex
        or MagicFileType.Search
        or MagicFileType.Indirect
        or MagicFileType.Name
        or MagicFileType.Use
        or MagicFileType.Octal;

    private static bool StartsWith(ReadOnlySpan<byte> text, string name)
    {
        if (text.Length < name.Length)
        {
            return false;
        }

        for (int i = 0; i < name.Length; i++)
        {
            if (text[i] != (byte)name[i])
            {
                return false;
            }
        }

        return true;
    }

    // C locale isalpha() / isdigit() for the ASCII range used by the table names.
    private static bool IsAlpha(byte c) => c is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';

    private static bool IsDigit(byte c) => c is >= (byte)'0' and <= (byte)'9';
}
