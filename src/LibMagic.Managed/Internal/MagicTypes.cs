// Upstream: src/file.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Core constants and enums ported from src/file.h. Line numbers in comments
// refer to src/file.h at tag FILE5_48.

using System.Diagnostics.CodeAnalysis;

namespace LibMagic.Managed.Internal;

/// <summary>
/// Comparison types for magic rules (upstream <c>FILE_INVALID</c> ..
/// <c>FILE_OCTAL</c> and <c>FILE_NAMES_SIZE</c>, src/file.h:245-307).
/// </summary>
internal enum MagicFileType : byte
{
    Invalid = 0,        // FILE_INVALID        (src/file.h:245)
    Byte = 1,           // FILE_BYTE           (src/file.h:246)
    Short = 2,          // FILE_SHORT          (src/file.h:247)
    Default = 3,        // FILE_DEFAULT        (src/file.h:248)
    Long = 4,           // FILE_LONG           (src/file.h:249)
    String = 5,         // FILE_STRING         (src/file.h:250)
    Date = 6,           // FILE_DATE           (src/file.h:251)
    BeShort = 7,        // FILE_BESHORT        (src/file.h:252)
    BeLong = 8,         // FILE_BELONG         (src/file.h:253)
    BeDate = 9,         // FILE_BEDATE         (src/file.h:254)
    LeShort = 10,       // FILE_LESHORT        (src/file.h:255)
    LeLong = 11,        // FILE_LELONG         (src/file.h:256)
    LeDate = 12,        // FILE_LEDATE         (src/file.h:257)
    PString = 13,       // FILE_PSTRING        (src/file.h:258)
    LDate = 14,         // FILE_LDATE          (src/file.h:259)
    BeLDate = 15,       // FILE_BELDATE        (src/file.h:260)
    LeLDate = 16,       // FILE_LELDATE        (src/file.h:261)
    Regex = 17,         // FILE_REGEX          (src/file.h:262)
    BeString16 = 18,    // FILE_BESTRING16     (src/file.h:263)
    LeString16 = 19,    // FILE_LESTRING16     (src/file.h:264)
    Search = 20,        // FILE_SEARCH         (src/file.h:265)
    MeDate = 21,        // FILE_MEDATE         (src/file.h:266)
    MeLDate = 22,       // FILE_MELDATE        (src/file.h:267)
    MeLong = 23,        // FILE_MELONG         (src/file.h:268)
    Quad = 24,          // FILE_QUAD           (src/file.h:269)
    LeQuad = 25,        // FILE_LEQUAD         (src/file.h:270)
    BeQuad = 26,        // FILE_BEQUAD         (src/file.h:271)
    QDate = 27,         // FILE_QDATE          (src/file.h:272)
    LeQDate = 28,       // FILE_LEQDATE        (src/file.h:273)
    BeQDate = 29,       // FILE_BEQDATE        (src/file.h:274)
    QLDate = 30,        // FILE_QLDATE         (src/file.h:275)
    LeQLDate = 31,      // FILE_LEQLDATE       (src/file.h:276)
    BeQLDate = 32,      // FILE_BEQLDATE       (src/file.h:277)
    Float = 33,         // FILE_FLOAT          (src/file.h:278)
    BeFloat = 34,       // FILE_BEFLOAT        (src/file.h:279)
    LeFloat = 35,       // FILE_LEFLOAT        (src/file.h:280)
    Double = 36,        // FILE_DOUBLE         (src/file.h:281)
    BeDouble = 37,      // FILE_BEDOUBLE       (src/file.h:282)
    LeDouble = 38,      // FILE_LEDOUBLE       (src/file.h:283)
    BeId3 = 39,         // FILE_BEID3          (src/file.h:284)
    LeId3 = 40,         // FILE_LEID3          (src/file.h:285)
    Indirect = 41,      // FILE_INDIRECT       (src/file.h:286)
    QWDDate = 42,       // FILE_QWDATE         (src/file.h:287)
    LeQWDDate = 43,     // FILE_LEQWDATE       (src/file.h:288)
    BeQWDDate = 44,     // FILE_BEQWDATE       (src/file.h:289)
    Name = 45,          // FILE_NAME           (src/file.h:290)
    Use = 46,           // FILE_USE            (src/file.h:291)
    Clear = 47,         // FILE_CLEAR          (src/file.h:292)
    Der = 48,           // FILE_DER            (src/file.h:293)
    Guid = 49,          // FILE_GUID           (src/file.h:294)
    LeGuid = 50,        // FILE_LEGUID         (src/file.h:295)
    BeGuid = 51,        // FILE_BEGUID         (src/file.h:296)
    Offset = 52,        // FILE_OFFSET         (src/file.h:297)
    BeVarInt = 53,      // FILE_BEVARINT       (src/file.h:298)
    LeVarInt = 54,      // FILE_LEVARINT       (src/file.h:299)
    MsDosDate = 55,     // FILE_MSDOSDATE      (src/file.h:300)
    LeMsDosDate = 56,   // FILE_LEMSDOSDATE    (src/file.h:301)
    BeMsDosDate = 57,   // FILE_BEMSDOSDATE    (src/file.h:302)
    MsDosTime = 58,     // FILE_MSDOSTIME      (src/file.h:303)
    LeMsDosTime = 59,   // FILE_LEMSDOSTIME    (src/file.h:304)
    BeMsDosTime = 60,   // FILE_BEMSDOSTIME    (src/file.h:305)
    Octal = 61,         // FILE_OCTAL          (src/file.h:306)
    NamesSize = 62,     // FILE_NAMES_SIZE     (src/file.h:307)
}

/// <summary>
/// <c>struct magic</c> flag bitmask (Word 1 of <c>struct magic</c>,
/// src/file.h:224-235).
/// </summary>
[Flags]
internal enum RuleFlags : ushort
{
    /// <summary>No flag bits set.</summary>
    None = 0x0000,

    Indir = 0x01,        // INDIR        (src/file.h:226)
    OffAdd = 0x02,       // OFFADD       (src/file.h:227)
    IndirOffAdd = 0x04,  // INDIROFFADD  (src/file.h:228)
    Unsigned = 0x08,     // UNSIGNED     (src/file.h:229)
    NoSpace = 0x10,      // NOSPACE      (src/file.h:230)
    BinTest = 0x20,      // BINTEST      (src/file.h:231)
    TextTest = 0x40,     // TEXTTEST     (src/file.h:233)
    OffNegative = 0x80,  // OFFNEGATIVE  (src/file.h:234)
    OffPositive = 0x100, // OFFPOSITIVE  (src/file.h:235)
}

/// <summary>
/// Operator for indirection and mask arithmetic (<c>in_op</c> and <c>mask_op</c>,
/// src/file.h:344-357). The low three bits hold the arithmetic operator; the high
/// bits carry <c>FILE_OPSIGNED</c>, <c>FILE_OPINVERSE</c> and <c>FILE_OPINDIRECT</c>.
/// <c>FILE_OPMODULO</c> and <c>FILE_OPS_MASK</c> are both 0x07 upstream (src/file.h:351-352).
/// </summary>
[Flags]
[SuppressMessage("Design", "CA1069:Enums values should not be duplicated",
    Justification = "Matches upstream file.h exactly: FILE_OPMODULO == FILE_OPS_MASK == 0x07 (src/file.h:351-352).")]
internal enum MagicOperator : byte
{
    OpAnd = 0x00,       // FILE_OPAND      (src/file.h:344)
    OpOr = 0x01,        // FILE_OPOR       (src/file.h:345)
    OpXor = 0x02,       // FILE_OPXOR      (src/file.h:346)
    OpAdd = 0x03,       // FILE_OPADD      (src/file.h:347)
    OpMinus = 0x04,     // FILE_OPMINUS    (src/file.h:348)
    OpMultiply = 0x05,  // FILE_OPMULTIPLY (src/file.h:349)
    OpDivide = 0x06,    // FILE_OPDIVIDE   (src/file.h:350)
    OpModulo = 0x07,    // FILE_OPMODULO   (src/file.h:351)
    OpsMask = 0x07,     // FILE_OPS_MASK   (src/file.h:352, mask for the ops above)
    Unused1 = 0x08,     // FILE_UNUSED_1   (src/file.h:353)
    Unused2 = 0x10,     // FILE_UNUSED_2   (src/file.h:354)
    OpSigned = 0x20,    // FILE_OPSIGNED   (src/file.h:355)
    OpInverse = 0x40,   // FILE_OPINVERSE  (src/file.h:356)
    OpIndirect = 0x80,  // FILE_OPINDIRECT (src/file.h:357)
}

/// <summary>
/// Conditional type of a rule under <c>ENABLE_CONDITIONALS</c>
/// (<c>cond</c>, src/file.h:360-363).
/// </summary>
internal enum RuleCondition : byte
{
    None = 0, // COND_NONE (src/file.h:360)
    If = 1,   // COND_IF   (src/file.h:361)
    Elif = 2, // COND_ELIF (src/file.h:362)
    Else = 3, // COND_ELSE (src/file.h:363)
}

/// <summary>
/// Modifier flags for string types (<c>str_flags</c> union with
/// <c>num_mask</c>, src/file.h:395-414). Upstream reuses bit positions in the
/// same word for unrelated purposes: <c>INDIRECT_RELATIVE</c> overlaps
/// <c>STRING_COMPACT_WHITESPACE</c>, and <c>REGEX_LINE_COUNT</c> overlaps
/// <c>PSTRING_4_LE</c>. <c>PSTRING_1_BE</c> and <c>PSTRING_1_LE</c> are both BIT(7).
/// </summary>
[Flags]
[SuppressMessage("Design", "CA1069:Enums values should not be duplicated",
    Justification = "Matches upstream file.h exactly: PSTRING_1_BE == PSTRING_1_LE (BIT(7), src/file.h:403-404), REGEX_LINE_COUNT == PSTRING_4_LE (BIT(11), src/file.h:408-409) and INDIRECT_RELATIVE == STRING_COMPACT_WHITESPACE (BIT(0), src/file.h:396,435).")]
internal enum StringModifierFlags : uint
{
    /// <summary>No string modifier flags set.</summary>
    None = 0x0000,

    StringCompactWhitespace = 0x0001,         // STRING_COMPACT_WHITESPACE         src/file.h:396 (BIT(0))
    StringCompactOptionalWhitespace = 0x0002, // STRING_COMPACT_OPTIONAL_WHITESPACE src/file.h:397 (BIT(1))
    StringIgnoreLowercase = 0x0004,           // STRING_IGNORE_LOWERCASE           src/file.h:398 (BIT(2))
    StringIgnoreUppercase = 0x0008,           // STRING_IGNORE_UPPERCASE           src/file.h:399 (BIT(3))
    RegexOffsetStart = 0x0010,                // REGEX_OFFSET_START                 src/file.h:400 (BIT(4))
    StringTextTest = 0x0020,                  // STRING_TEXTTEST                    src/file.h:401 (BIT(5))
    StringBinTest = 0x0040,                   // STRING_BINTEST                     src/file.h:402 (BIT(6))
    PString1Be = 0x0080,                      // PSTRING_1_BE                       src/file.h:403 (BIT(7))
    PString1Le = PString1Be,                  // PSTRING_1_LE                       src/file.h:404 (BIT(7))
    PString2Be = 0x0100,                      // PSTRING_2_BE                       src/file.h:405 (BIT(8))
    PString2Le = 0x0200,                      // PSTRING_2_LE                       src/file.h:406 (BIT(9))
    PString4Be = 0x0400,                      // PSTRING_4_BE                       src/file.h:407 (BIT(10))
    PString4Le = 0x0800,                      // PSTRING_4_LE                       src/file.h:408 (BIT(11))
    RegexLineCount = PString4Le,              // REGEX_LINE_COUNT                   src/file.h:409 (BIT(11))
    PStringLengthIncludesItself = 0x1000,     // PSTRING_LENGTH_INCLUDES_ITSELF     src/file.h:412 (BIT(12))
    StringTrim = 0x2000,                      // STRING_TRIM                        src/file.h:413 (BIT(13))
    StringFullWord = 0x4000,                  // STRING_FULL_WORD                   src/file.h:414 (BIT(14))

    /// <summary>Composite <c>STRING_IGNORE_CASE</c> (src/file.h:431).</summary>
    StringIgnoreCase = StringIgnoreLowercase | StringIgnoreUppercase,

    /// <summary>Composite <c>PSTRING_LEN</c> (src/file.h:410-411).</summary>
    PStringLen = PString1Be | PString2Be | PString2Le | PString4Be | PString4Le,

    /// <summary><c>INDIRECT_RELATIVE</c> (src/file.h:435). Shares bit 0 with <c>STRING_COMPACT_WHITESPACE</c> by upstream design.</summary>
    IndirectRelative = 0x0001,
}

/// <summary>
/// <c>FILE_FMT_*</c> description format kinds (src/file.h:321-326). Used by
/// <c>check_format()</c> to validate the printf specifier in a rule description
/// against the rule type.
/// </summary>
internal enum MagicFormatKind
{
    None = 0,   // FILE_FMT_NONE   (src/file.h:321)
    Num = 1,    // FILE_FMT_NUM    (src/file.h:322), "cduxXi"
    Str = 2,    // FILE_FMT_STR    (src/file.h:323), "s"
    Quad = 3,   // FILE_FMT_QUAD   (src/file.h:324), "ll"
    Float = 4,  // FILE_FMT_FLOAT  (src/file.h:325), "eEfFgG"
    Double = 5, // FILE_FMT_DOUBLE (src/file.h:326), "eEfFgG"
}

/// <summary>
/// Fixed limits from src/file.h used by the rule model and the compiler.
/// </summary>
internal static class MagicLimits
{
    /// <summary>max len of text description/MIME type (MAXDESC, src/file.h:176).</summary>
    public const int MaxDescriptionBytes = 64;

    /// <summary>max len of text MIME type (MAXMIME, src/file.h:177).</summary>
    public const int MaxMimeBytes = 80;

    /// <summary>max len of text extensions (MAXEXT, src/file.h:178).</summary>
    public const int MaxExtensionsBytes = 120;

    /// <summary>max len of "string" types (MAXstring, src/file.h:179).</summary>
    public const int MaxStringBytes = 128;

    /// <summary>
    /// <c>FILE_BADSIZE</c> (src/file.h:175): <c>CAST(size_t, ~0ul)</c>, i.e. all-ones
    /// on 64-bit platforms. Returned by helpers that upstream signals with this sentinel.
    /// </summary>
    public const ulong FileBadSize = 0xFFFFFFFFFFFFFFFFUL;
}

/// <summary>
/// Character forms of the <c>!:...</c> directive names and of the string
/// modifier letters (src/file.h:415-436), collected in one place so the parser
/// and the tests use the same literals.
/// </summary>
internal static class MagicChars
{
    // !:... directives, bang[] table (src/apprentice.c:167-176).
    public const string DirectiveMime = "mime";
    public const string DirectiveApple = "apple";
    public const string DirectiveExt = "ext";
    public const string DirectiveStrength = "strength";

    // String modifier characters understood by parse_string_modifier()
    // (src/file.h:415-436).
    public const byte CompactWhitespace = (byte)'W';          // CHAR_COMPACT_WHITESPACE           (src/file.h:415)
    public const byte CompactOptionalWhitespace = (byte)'w';  // CHAR_COMPACT_OPTIONAL_WHITESPACE  (src/file.h:416)
    public const byte IgnoreLowercase = (byte)'c';            // CHAR_IGNORE_LOWERCASE             (src/file.h:417)
    public const byte IgnoreUppercase = (byte)'C';            // CHAR_IGNORE_UPPERCASE             (src/file.h:418)
    public const byte RegexOffsetStart = (byte)'s';           // CHAR_REGEX_OFFSET_START           (src/file.h:419)
    public const byte TextTest = (byte)'t';                   // CHAR_TEXTTEST                     (src/file.h:420)
    public const byte Trim = (byte)'T';                       // CHAR_TRIM                         (src/file.h:421)
    public const byte FullWord = (byte)'f';                   // CHAR_FULL_WORD                    (src/file.h:422)
    public const byte BinTest = (byte)'b';                    // CHAR_BINTEST                      (src/file.h:423)
    public const byte PString1Be = (byte)'B';                 // CHAR_PSTRING_1_BE / _1_LE         (src/file.h:424-425)
    public const byte PString1Le = (byte)'B';                 // CHAR_PSTRING_1_LE                 (src/file.h:425)
    public const byte PString2Be = (byte)'H';                 // CHAR_PSTRING_2_BE                 (src/file.h:426)
    public const byte PString2Le = (byte)'h';                 // CHAR_PSTRING_2_LE                 (src/file.h:427)
    public const byte PString4Be = (byte)'L';                 // CHAR_PSTRING_4_BE                 (src/file.h:428)
    public const byte PString4Le = (byte)'l';                 // CHAR_PSTRING_4_LE                 (src/file.h:429)
    public const byte PStringLengthIncludesItself = (byte)'J'; // CHAR_PSTRING_LENGTH_INCLUDES_ITSELF (src/file.h:430)
    public const byte IndirectRelative = (byte)'r';           // CHAR_INDIRECT_RELATIVE            (src/file.h:436)

    // FILE_FACTOR_OP_* (src/file.h:340-343).
    public const byte FactorOpPlus = (byte)'+';
    public const byte FactorOpMinus = (byte)'-';
    public const byte FactorOpTimes = (byte)'*';
    public const byte FactorOpDiv = (byte)'/';
    public const byte FactorOpNone = 0; // '\0'
}
