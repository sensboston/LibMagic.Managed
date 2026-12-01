// Upstream: src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of check_regex() (src/funcs.c:691-743), the parse-time half of
// file_regcomp() (src/funcs.c:746-777). Line numbers in comments refer to
// src/funcs.c at tag FILE5_48.
//
// getvalue() compiles every FILE_REGEX pattern while parsing a magic file
// (src/apprentice.c:2903-2911); a pattern that check_regex() rejects, or that
// regcomp() refuses, makes the rule a parse error. The runtime regex engine is a
// later milestone (docs/REGEX.md), so this file only ports the *validation*: the
// byte-level checks of check_regex() plus the translations documented in REGEX.md
// that decide whether the pattern can compile at all.
//
// The .NET translation itself lives in the regex milestone. To keep the two in step,
// Validate() answers the only question parse() asks: would file_regcomp() return 0
// for this pattern?

using System.Globalization;
using System.Text;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Port of <c>check_regex()</c> (src/funcs.c:691-743): reject the patterns that
/// upstream refuses before calling <c>regcomp()</c>.
/// </summary>
internal static class MagicRegexValidator
{
    // The characters that may not follow one another (wild[] in check_regex()).
    private const string Wild = "?*+{";

    /// <summary>
    /// Validates one unescaped FILE_REGEX pattern, emitting the same
    /// <c>file_magwarn()</c> messages upstream prints. Returns true when
    /// <c>file_regcomp()</c> would succeed.
    /// </summary>
    /// <param name="parser">The parser that collects the diagnostics.</param>
    /// <param name="pattern">The pattern bytes as stored in <c>m-&gt;value.s</c>.</param>
    public static bool Validate(MagicTextParser parser, ReadOnlySpan<byte> pattern)
    {
        // regcomp() stops at the first NUL byte (docs/REGEX.md section 4.2).
        int nul = pattern.IndexOf((byte)0);
        if (nul >= 0)
        {
            pattern = pattern[..nul];
        }

        // for (p = pat; *p; p++)
        byte oc = 0;
        for (int i = 0; i < pattern.Length; i++)
        {
            byte c = pattern[i];

            // Avoid repetition of wild characters.
            if (oc != 0 && Wild.Contains((char)oc, StringComparison.Ordinal) && c != 0
                && Wild.Contains((char)c, StringComparison.Ordinal))
            {
                parser.Warn("repetition-operator operand `" + Char(oc) + Char(c) +
                    "' invalid in regex `" + Printable(pattern) + "'");
                return false;
            }

            if (c == (byte)'{')
            {
                if (oc == (byte)'}')
                {
                    parser.Warn("cascading repetition operators in regex `" + Printable(pattern) + "'");
                    return false;
                }

                // l = strtoul(p + 1, &ep, 10); if (ep != p + 1 && l > 1000) goto bounds;
                if (!CheckBounds(pattern, i + 1, out ulong bounds))
                {
                    parser.Warn(string.Create(CultureInfo.InvariantCulture,
                        $"bounds too large {bounds} in regex `{Printable(pattern)}'"));
                    return false;
                }
            }

            oc = c;

            if (IsPrint(c) || IsSpace(c) || c == (byte)'\b' || c == 0x8a)
            {
                continue;
            }

            parser.Warn(string.Create(CultureInfo.InvariantCulture,
                $"non-ascii characters in regex \\0{Convert.ToString(c, 8)} `{Printable(pattern)}'"));
            return false;
        }

        return true;
    }

    // The two strtoul() calls after '{': the lower bound, then an optional ",upper"
    // bound. Only a bound above 1000 is an error (src/funcs.c:729-740).
    private static bool CheckBounds(ReadOnlySpan<byte> pattern, int index, out ulong bounds)
    {
        bounds = ParseBound(pattern, index, out int ep);
        if (ep != index && bounds > 1000)
        {
            return false;
        }

        if (ep < pattern.Length && pattern[ep] == (byte)',')
        {
            bounds = ParseBound(pattern, ep + 1, out int eep);
            if (eep != ep + 1 && bounds > 1000)
            {
                return false;
            }
        }

        return true;
    }

    // strtoul(s, &ep, 10) on a base-10 digit run; leading whitespace and a sign are
    // accepted like strtoul() does, and any other prefix leaves the value at 0 and
    // reports "no digits" through end == start.
    private static ulong ParseBound(ReadOnlySpan<byte> pattern, int index, out int end)
    {
        int i = index;
        while (i < pattern.Length && IsSpace(pattern[i]))
        {
            i++;
        }

        bool negative = false;
        if (i < pattern.Length && (pattern[i] == (byte)'+' || pattern[i] == (byte)'-'))
        {
            negative = pattern[i] == (byte)'-';
            i++;
        }

        int digits = i;
        ulong value = 0;
        while (i < pattern.Length && pattern[i] is >= (byte)'0' and <= (byte)'9')
        {
            value = (value > ulong.MaxValue / 10) ? ulong.MaxValue : (value * 10) + (ulong)(pattern[i] - (byte)'0');
            i++;
        }

        if (i == digits)
        {
            end = index;
            return 0;
        }

        end = i;
        if (negative)
        {
            // strtoul() negates the result, which for the 1000 comparison only ever
            // yields a huge value.
            value = unchecked(0UL - value);
        }

        return value;
    }

    private static string Char(byte c) => ((char)c).ToString(CultureInfo.InvariantCulture);

    private static bool IsPrint(byte c) => c is >= 0x20 and <= 0x7E;

    private static bool IsSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r';

    // file_printable() (src/funcs.c:540-637): printable bytes are copied, everything
    // else becomes a three-digit octal escape.
    private static string Printable(ReadOnlySpan<byte> bytes)
    {
        var sb = new StringBuilder(bytes.Length);
        foreach (byte c in bytes)
        {
            if (c == 0)
            {
                break;
            }

            if (IsPrint(c))
            {
                sb.Append((char)c);
            }
            else
            {
                sb.Append('\\');
                sb.Append(Convert.ToString(c, 8).PadLeft(3, '0'));
            }
        }

        return sb.ToString();
    }
}
