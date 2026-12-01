// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_strncmp() (src/softmagic.c:2058-2126) and file_strncmp16()
// (src/softmagic.c:2128-2138). Line numbers in comments refer to src/softmagic.c
// at tag FILE5_48.

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// String comparison used by the string cases of <c>magiccheck()</c>:
/// <c>file_strncmp()</c> with the <c>STRING_*</c> modifier flags and its 16-bit
/// wrapper <c>file_strncmp16()</c>.
/// </summary>
/// <remarks>
/// The upstream function works on NUL-terminated C arrays and relies on
/// <c>m-&gt;vallen &lt;= sizeof(p-&gt;s)</c> holding; this port takes both operands as
/// spans and reads <c>0</c> past the end of the data buffer, exactly like the C code
/// reads the zero padding <c>mcopy()</c> leaves in <c>union VALUETYPE</c>. The return
/// value is <c>uint64_t</c> upstream and is compared against <c>0</c> by
/// <c>magiccheck()</c>; the sign only matters for the signed <c>'&lt;'</c> relation,
/// which treats it as <c>int64_t</c>.
/// </remarks>
internal static class FileStrncmp
{
    // C locale isspace() (the upstream build forces LC_CTYPE to "C",
    // src/funcs.c:752-759): space, \t, \n, \v, \f, \r.
    internal static bool IsSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r';

    // C locale islower()/isupper()/tolower()/toupper() for single-byte characters.
    private static bool IsLower(byte c) => c is >= (byte)'a' and <= (byte)'z';

    private static bool IsUpper(byte c) => c is >= (byte)'A' and <= (byte)'Z';

    private static byte ToLower(byte c) => IsUpper(c) ? (byte)(c + ('a' - 'A')) : c;

    private static byte ToUpper(byte c) => IsLower(c) ? (byte)(c - ('a' - 'A')) : c;

    /// <summary>
    /// Port of <c>file_strncmp(s1, s2, len, maxlen, flags)</c> (src/softmagic.c:2058-2126).
    /// </summary>
    /// <param name="s1">The unescaped rule pattern (<c>m-&gt;value.s</c>).</param>
    /// <param name="s2">
    /// The converted data value (<c>p-&gt;s</c>); reads past its end yield <c>0</c>, the
    /// NUL that terminates the C array and the zero padding of <c>union VALUETYPE</c>.
    /// </param>
    /// <param name="len">
    /// Number of pattern bytes to compare (<c>m-&gt;vallen</c>). For FILE_PSTRING this
    /// includes the length prefix (src/apprentice.c:3182), so the pattern span is
    /// shorter than <paramref name="len"/> and the comparison walks into the NULs
    /// that follow it - only the first <c>len</c> bytes can differ, and those are all
    /// NUL once the pattern is exhausted. That is exactly what upstream compares.
    /// </param>
    /// <param name="maxlen">Upper bound for the whitespace-compacting scans (<c>sizeof(p-&gt;s)</c> = 128).</param>
    /// <param name="flags">The rule's <c>str_flags</c>.</param>
    public static ulong Compare(ReadOnlySpan<byte> s1, ReadOnlySpan<byte> s2, int len, int maxlen, StringModifierFlags flags)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(len);
        ArgumentOutOfRangeException.ThrowIfNegative(maxlen);

        ReadOnlySpan<byte> a = s1;
        ReadOnlySpan<byte> b = s2;
        uint ws = (uint)(flags & (StringModifierFlags.StringCompactWhitespace | StringModifierFlags.StringCompactOptionalWhitespace));

        // const unsigned char *eb = b + (ws ? maxlen : len); (src/softmagic.c:2066)
        int eb = ws != 0 ? maxlen : len;
        ulong v = 0;

        // "What we want here is v = strncmp(s1, s2, len), but ignoring any nulls."
        // len++ turns the loop into exactly len iterations (src/softmagic.c:2074-2075).
        // The pattern span may be shorter than len (FILE_PSTRING: vallen counts the
        // length prefix, src/apprentice.c:3182); the bytes beyond it read as NUL.
        int n = len;
        n++;

        // b is indexed relative to its start; bi >= eb bails out like a C pointer past eb.
        int bi = 0;
        int ai = 0;

        if (flags == 0)
        {
            // normal string: do it fast (src/softmagic.c:2076-2081)
            while (--n > 0)
            {
                v = unchecked((ulong)(ByteAt(b, bi++) - ByteAt(a, ai++)));
                if (v != 0)
                {
                    break;
                }
            }

            return v;
        }

        // combine the others (src/softmagic.c:2082-2119)
        while (--n > 0)
        {
            if (bi >= eb)
            {
                v = 1;
                break;
            }

            if ((flags & StringModifierFlags.StringIgnoreLowercase) != 0 && IsLower(ByteAt(a, ai)))
            {
                v = unchecked((ulong)(ToLower(ByteAt(b, bi++)) - ByteAt(a, ai++)));
                if (v != 0)
                {
                    break;
                }
            }
            else if ((flags & StringModifierFlags.StringIgnoreUppercase) != 0 && IsUpper(ByteAt(a, ai)))
            {
                v = unchecked((ulong)(ToUpper(ByteAt(b, bi++)) - ByteAt(a, ai++)));
                if (v != 0)
                {
                    break;
                }
            }
            else if ((flags & StringModifierFlags.StringCompactWhitespace) != 0 && IsSpace(ByteAt(a, ai)))
            {
                ai++;
                if (IsSpace(ByteAt(b, bi)))
                {
                    bi++;
                    if (!IsSpace(ByteAt(a, ai)))
                    {
                        while (bi < eb && IsSpace(ByteAt(b, bi)))
                        {
                            bi++;
                        }
                    }
                }
                else
                {
                    v = 1;
                    break;
                }
            }
            else if ((flags & StringModifierFlags.StringCompactOptionalWhitespace) != 0 && IsSpace(ByteAt(a, ai)))
            {
                ai++;
                while (bi < eb && IsSpace(ByteAt(b, bi)))
                {
                    bi++;
                }
            }
            else
            {
                v = unchecked((ulong)(ByteAt(b, bi++) - ByteAt(a, ai++)));
                if (v != 0)
                {
                    break;
                }
            }
        }

        // if (len == 0 && v == 0 && (flags & STRING_FULL_WORD)) if (*b && !isspace(*b)) v = 1;
        // (src/softmagic.c:2120-2124). file_strncmp16() passes flags == 0 and can never
        // reach this branch.
        if (n == 0 && v == 0 && (flags & StringModifierFlags.StringFullWord) != 0)
        {
            byte tail = ByteAt(b, bi);
            if (tail != 0 && !IsSpace(tail))
            {
                v = 1;
            }
        }

        return v;
    }

    /// <summary>
    /// Port of <c>file_strncmp16(a, b, len, maxlen, flags)</c> (src/softmagic.c:2128-2138):
    /// it discards the modifiers and delegates to <see cref="Compare"/> with
    /// <c>flags = 0</c>. The upstream comment admits the 16-bit string compare should
    /// probably be done differently; keep the behaviour, flags included.
    /// </summary>
    public static ulong Compare16(ReadOnlySpan<byte> s1, ReadOnlySpan<byte> s2, int len, int maxlen, StringModifierFlags flags)
    {
        // "XXX - The 16-bit string compare probably needs to be done differently,
        // especially if the flags are to be supported. At the moment, I am unsure."
        // (src/softmagic.c:2131-2135): flags = 0.
        _ = flags;
        return Compare(s1, s2, len, maxlen, StringModifierFlags.None);
    }

    // Reads one byte of a C string: positions past the end are the terminating NUL
    // (union VALUETYPE s[] is zero filled by mcopy(), src/softmagic.c:1510-1516).
    private static byte ByteAt(ReadOnlySpan<byte> span, int index) =>
        index < span.Length ? span[index] : (byte)0;
}
