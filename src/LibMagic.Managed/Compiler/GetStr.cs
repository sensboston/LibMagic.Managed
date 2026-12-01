// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// C-style string escape decoding, ported from getstr() and hextoint()
// (src/apprentice.c:3013-3206), plus PSTRING length accounting from getstr's
// epilogue (src/apprentice.c:3181-3189) and file_pstring_length_size()
// (src/apprentice.c:3629-3645). Line numbers in comments refer to
// src/apprentice.c at tag FILE5_48.

using System.Globalization;

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Outcome of <see cref="GetStr.Parse"/>. Mirrors getstr()'s contract: returns the
/// unescaped pattern, its length (<c>m-&gt;vallen</c>), and the updated scan position
/// (the character that terminated the token, or <see cref="EndIndex"/> equal to
/// <c>source.Length</c> at the virtual NUL terminator). Warnings are the
/// <c>file_magwarn()</c>-equivalents emitted when <c>warn</c> is set.
/// </summary>
internal readonly struct GetStrResult
{
    private GetStrResult(bool success, string? errorMessage, byte[] pattern, int valueLength, int endIndex, string[] warnings)
    {
        Success = success;
        ErrorMessage = errorMessage;
        Pattern = pattern;
        ValueLength = valueLength;
        EndIndex = endIndex;
        Warnings = warnings;
    }

    /// <summary>True when the string was decoded (upstream: non-NULL result).</summary>
    public bool Success { get; }

    /// <summary>Upstream <c>file_error()</c>/<c>file_pstring_length_size()</c> text when <see cref="Success"/> is false.</summary>
    public string? ErrorMessage { get; }

    /// <summary>Unescaped bytes only (upstream: <c>m-&gt;value.s</c>); length can be smaller than <see cref="ValueLength"/> for PSTRING rules.</summary>
    public byte[] Pattern { get; }

    /// <summary>Length of the unescaped pattern in bytes (<c>m-&gt;vallen</c>).</summary>
    public int ValueLength { get; }

    /// <summary>
    /// Index into the source span where scanning stopped: the position of the unescaped
    /// whitespace that terminated the token, or <c>source.Length</c> at the virtual NUL
    /// terminator (upstream: <c>*s</c> returned by getstr, src/apprentice.c:3175,3189).
    /// </summary>
    public int EndIndex { get; }

    /// <summary>Messages collected from <c>file_magwarn()</c> calls; empty when <c>warn</c> is false.</summary>
    public string[] Warnings { get; }

    internal static GetStrResult Ok(byte[] pattern, int valueLength, int endIndex, List<string>? warnings) =>
        new GetStrResult(true, null, pattern, valueLength, endIndex, warnings?.ToArray() ?? Array.Empty<string>());

    internal static GetStrResult Fail(string errorMessage, List<string>? warnings) =>
        new GetStrResult(false, errorMessage, Array.Empty<byte>(), 0, 0, warnings?.ToArray() ?? Array.Empty<string>());
}

/// <summary>
/// Port of getstr() (src/apprentice.c:3013-3190): convert C character escapes in a
/// magic(5) string token into raw bytes, stopping at an unescaped space or tab.
///
/// Byte-oriented port. The input span is exactly the token text (upstream receives a
/// pointer into a NUL-terminated line buffer; reads at <c>source.Length</c> are treated
/// as the terminating NUL). The output pattern is at most MAXstring-1 = 127 bytes, like
/// upstream's <c>p &lt; pmax</c> guard (src/apprentice.c:3019,3027).
/// </summary>
internal static class GetStr
{
    // C locale isprint(): 0x20-0x7E.
    private static bool IsPrint(byte c) => c is >= (byte)' ' and <= (byte)'~';

    // C locale isspace(): src/apprentice.c uses it to terminate the token (line 3025).
    private static bool IsSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or (byte)'\v' or (byte)'\f';

    // Reads one byte, treating positions >= source.Length as the virtual NUL that
    // terminates a C string. The virtual NUL is consumed like a real one (i advances),
    // matching upstream *s++ on the terminator.
    private static byte ReadByte(ReadOnlySpan<byte> source, ref int i)
    {
        if (i < source.Length)
        {
            return source[i++];
        }

        i++;
        return 0;
    }

    // hextoint() (src/apprentice.c:3195-3206): single hex char to int; -1 if not hex.
    private static int HexToInt(byte c)
    {
        if (c > 0x7F) // !isascii() (src/apprentice.c:3197)
        {
            return -1;
        }

        if (c is >= (byte)'0' and <= (byte)'9') // isdigit() (src/apprentice.c:3199)
        {
            return c - (byte)'0';
        }

        if (c is >= (byte)'a' and <= (byte)'f') // (src/apprentice.c:3201)
        {
            return c + 10 - (byte)'a';
        }

        if (c is >= (byte)'A' and <= (byte)'F') // (src/apprentice.c:3203)
        {
            return c + 10 - (byte)'A';
        }

        return -1; // (src/apprentice.c:3205)
    }

    // file_pstring_length_size() (src/apprentice.c:3629-3645).
    // Returns 1, 2, 4, or MagicLimits.FileBadSize (upstream FILE_BADSIZE) on bad flags.
    private static ulong FilePStringLengthSize(StringModifierFlags strFlags)
    {
        switch (strFlags & StringModifierFlags.PStringLen)
        {
            case StringModifierFlags.PString1Le: // == PString1Be == BIT(7)
                return 1;
            case StringModifierFlags.PString2Le:
            case StringModifierFlags.PString2Be:
                return 2;
            case StringModifierFlags.PString4Le: // == REGEX_LINE_COUNT
            case StringModifierFlags.PString4Be:
                return 4;
            default:
                // "corrupt magic file (bad pascal string length)" (src/apprentice.c:3641)
                return MagicLimits.FileBadSize;
        }
    }

    /// <summary>
    /// Decodes one magic(5) string token. <paramref name="source"/> is the token text
    /// (not including any trailing newline), <paramref name="type"/> the rule type
    /// (only used for REGEX-specific warnings), <paramref name="strFlags"/> the rule's
    /// string modifier flags (only used for the FILE_PSTRING epilogue), and
    /// <paramref name="warn"/> enables <c>file_magwarn()</c>-equivalent messages.
    /// </summary>
    public static GetStrResult Parse(
        ReadOnlySpan<byte> source,
        MagicFileType type,
        StringModifierFlags strFlags = StringModifierFlags.None,
        bool warn = false)
    {
        const int maxLen = MagicLimits.MaxStringBytes; // plen = sizeof(m->value.s) (src/apprentice.c:3017)
        const int pMax = maxLen - 1;                   // pmax = p + plen - 1 (src/apprentice.c:3019,3027)

        byte[] buffer = new byte[maxLen];
        List<string>? warnings = warn ? new List<string>() : null;
        int i = 0;   // scan position in source (s)
        int p = 0;   // write position in buffer (p - origp)
        int bracketNesting = 0;

        int endIndex;
        while (true)
        {
            if (i >= source.Length)
            {
                // Virtual NUL reached (loop condition in C already consumed it).
                endIndex = source.Length;
                break;
            }

            byte c = source[i++];
            if (IsSpace(c)) // unescaped space/tab terminates the token (src/apprentice.c:3025)
            {
                endIndex = i - 1; // upstream returns a pointer to the terminating char (s--, src/apprentice.c:3175)
                break;
            }

            if (p >= pMax) // (src/apprentice.c:3027-3030)
            {
                // file_error(ms, 0, "string too long: `%s'", origs); return NULL;
                return GetStrResult.Fail("string too long", warnings);
            }

            if (c != (byte)'\\')
            {
                if (c == (byte)'[')
                {
                    bracketNesting++; // (src/apprentice.c:3032-3034)
                }

                if (c == (byte)']' && bracketNesting > 0)
                {
                    bracketNesting--; // (src/apprentice.c:3035-3037)
                }

                buffer[p++] = c; // (src/apprentice.c:3038)
                continue;
            }

            c = ReadByte(source, ref i); // switch(c = *s++) (src/apprentice.c:3041)
            switch (c)
            {
                case 0: // incomplete escape at end of string (src/apprentice.c:3043-3047)
                    warnings?.Add("incomplete escape");
                    endIndex = source.Length; // upstream s-- points at the NUL, then goto out
                    goto Done;

                case (byte)'.': // escaped dot (src/apprentice.c:3048-3055)
                    if (type == MagicFileType.Regex && bracketNesting == 0 && warn)
                    {
                        // prints: escaped dot ('.') found, use \\. instead
                        warnings?.Add("escaped dot ('.') found, use \\\\. instead");
                    }

                    warn = false;
                    goto case (byte)'\t';

                case (byte)'\t': // escaped tab found in source (src/apprentice.c:3056-3062)
                    if (warn)
                    {
                        // prints: escaped tab found, use \\t instead
                        warnings?.Add("escaped tab found, use \\\\t instead");
                        warn = false; // already did
                    }

                    goto default;

                default: // (src/apprentice.c:3063-3082)
                    if (warn)
                    {
                        if (IsPrint(c))
                        {
                            // Allow escaping of ``relations'' (src/apprentice.c:3068-3075)
                            bool isRelation = c is (byte)'<' or (byte)'>' or (byte)'&' or (byte)'^' or (byte)'=' or (byte)'!';
                            bool isRegexMeta = type == MagicFileType.Regex
                                && c is (byte)'[' or (byte)']' or (byte)'(' or (byte)')'
                                    or (byte)'.' or (byte)'*' or (byte)'?' or (byte)'^' or (byte)'$'
                                    or (byte)'|' or (byte)'{' or (byte)'}';
                            if (!isRelation && !isRegexMeta)
                            {
                                warnings?.Add(string.Create(CultureInfo.InvariantCulture, $"no need to escape `{(char)c}'"));
                            }
                        }
                        else
                        {
                            // "unknown escape sequence: \\%03o" (src/apprentice.c:3076-3080)
                            warnings?.Add(string.Create(CultureInfo.InvariantCulture, $"unknown escape sequence: \\{Convert.ToString(c, 8).PadLeft(3, '0')}"));
                        }
                    }

                    goto case (byte)' ';

                // Relations, space and backslash itself (src/apprentice.c:3084,3094-3104)
                case (byte)' ':
                case (byte)'>':
                case (byte)'<':
                case (byte)'&':
                case (byte)'^':
                case (byte)'=':
                case (byte)'!':
                case (byte)'\\':
                    buffer[p++] = c;
                    break;

                case (byte)'a': // \a (src/apprentice.c:3106-3108)
                    buffer[p++] = 0x07;
                    break;

                case (byte)'b': // \b (src/apprentice.c:3110-3112)
                    buffer[p++] = 0x08;
                    break;

                case (byte)'f': // \f (src/apprentice.c:3114-3116)
                    buffer[p++] = 0x0C;
                    break;

                case (byte)'n': // \n (src/apprentice.c:3118-3120)
                    buffer[p++] = 0x0A;
                    break;

                case (byte)'r': // \r (src/apprentice.c:3122-3124)
                    buffer[p++] = 0x0D;
                    break;

                case (byte)'t': // \t (src/apprentice.c:3126-3128)
                    buffer[p++] = 0x09;
                    break;

                case (byte)'v': // \v (src/apprentice.c:3130-3132)
                    buffer[p++] = 0x0B;
                    break;

                case >= (byte)'0' and <= (byte)'7': // \ and up to 3 octal digits (src/apprentice.c:3134-3156)
                    {
                        int val = c - (byte)'0';
                        c = ReadByte(source, ref i); // try for 2 (src/apprentice.c:3144)
                        if (c is >= (byte)'0' and <= (byte)'7')
                        {
                            val = (val << 3) | (c - (byte)'0');
                            c = ReadByte(source, ref i); // try for 3 (src/apprentice.c:3147)
                            if (c is >= (byte)'0' and <= (byte)'7')
                            {
                                val = (val << 3) | (c - (byte)'0');
                            }
                            else
                            {
                                i--; // --s (src/apprentice.c:3151)
                            }
                        }
                        else
                        {
                            i--; // --s (src/apprentice.c:3154)
                        }

                        buffer[p++] = (byte)val; // CAST(char, val): high bits are truncated, e.g. \400 -> 0x00
                        break;
                    }

                case (byte)'x': // \x and up to 2 hex digits (src/apprentice.c:3158-3172)
                    {
                        int val = 'x'; // default 'x' (0x78) if there are no digits (src/apprentice.c:3160)
                        c = ReadByte(source, ref i);
                        int hc = HexToInt(c); // (src/apprentice.c:3161)
                        if (hc >= 0)
                        {
                            val = hc;
                            c = ReadByte(source, ref i); // (src/apprentice.c:3164)
                            hc = HexToInt(c);
                            if (hc >= 0)
                            {
                                val = (val << 4) + hc; // (src/apprentice.c:3166)
                            }
                            else
                            {
                                i--; // --s (src/apprentice.c:3168)
                            }
                        }
                        else
                        {
                            i--; // --s (src/apprentice.c:3170)
                        }

                        buffer[p++] = (byte)val; // CAST(char, val)
                        break;
                    }
            }
        }

    Done:
        // Epilogue (src/apprentice.c:3176-3189)
        int vallen = p;

        if (type == MagicFileType.PString)
        {
            ulong lengthSize = FilePStringLengthSize(strFlags); // (src/apprentice.c:3182)
            if (lengthSize == MagicLimits.FileBadSize) // FILE_BADSIZE
            {
                // file_pstring_length_size() already reported "corrupt magic file" (src/apprentice.c:3641)
                return GetStrResult.Fail("corrupt magic file (bad pascal string length)", warnings);
            }

            if (vallen + (int)lengthSize > maxLen) // m->vallen + l > sizeof(m->value.s) (src/apprentice.c:3185)
            {
                return GetStrResult.Fail("string too long", warnings);
            }

            vallen += (int)lengthSize; // m->vallen += l (src/apprentice.c:3187)
        }

        // value.s holds only the decoded bytes (p bytes); vallen additionally counts the
        // PSTRING length-prefix size (src/file.h: union VALUETYPE, src/apprentice.c:3181-3189)
        byte[] pattern = new byte[p];
        Buffer.BlockCopy(buffer, 0, pattern, 0, p);
        return GetStrResult.Ok(pattern, vallen, endIndex, warnings);
    }
}
