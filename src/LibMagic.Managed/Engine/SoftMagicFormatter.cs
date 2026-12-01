// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of mprint() (src/softmagic.c:695-820), varexpand() (src/softmagic.c:600-648)
// and handle_annotation() (src/softmagic.c:2556-2594); print_sep() is the
// FILE_SEPARATOR wrapper from src/funcs.c:276-296. Line numbers in comments
// refer to src/softmagic.c/src/funcs.c at tag FILE5_48.
//
// This is a formatter, not an engine: SoftMagicEngine calls it to expand one
// matched rule's description into an OutputBuffer given the rule's value
// (ms->ms_value). The surrounding match() continuation traversal lives in
// SoftMagicEngine (src/softmagic.c:205-510).
//
// check_format()/check_format_type() (Compiler/MagicFormatChecker.cs) already
// validated the description's printf specifier against the rule type at compile
// time, so here we only dispatch on the kind of format found in the
// description, mirroring upstream's check_fmt()/fmtcheck() split:
//
//   * desc matches %[-0-9.]*s            - check_fmt() == 1: for numeric types
//     the number is pre-formatted as decimal text and desc is used as a %s
//     format; for string types desc (or %s) is used with the printable text.
//   * desc has another % conversion      - used verbatim when its category
//     (integer vs float vs string) matches the type, else the default format
//     (%d/%u for numbers, %g for floats, %s for strings).
//   * desc has no % at all               - printed literally.
//
// GUIDs and varints follow file_print_guid and file_fmtvarint in src/print.c.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Port of <c>mprint()</c> (src/softmagic.c:695-820) with
/// <c>varexpand()</c> (src/softmagic.c:600-648),
/// <c>handle_annotation()</c> (src/softmagic.c:2556-2594) and
/// <c>print_sep()</c> (src/funcs.c:276-296).
/// </summary>
internal static partial class SoftMagicFormatter
{
    /// <summary>
    /// Port of <c>mprint()</c> (src/softmagic.c:695-820): expands
    /// <paramref name="rule"/>'s description, printing the extracted
    /// <paramref name="value"/> where the description contains a printf
    /// specifier, and appends the result to <paramref name="output"/>.
    /// </summary>
    /// <param name="output">Output buffer to append to.</param>
    /// <param name="rule">The matched rule.</param>
    /// <param name="value">The extracted and converted value (<c>ms->ms_value</c>).</param>
    /// <param name="executable">Whether the identified file has an execute bit
    /// set (<c>ms->mode &amp; 0111</c>), used by <see cref="Varexpand"/>.</param>
    /// <param name="raw">Whether non-printable string bytes should be emitted unchanged (<c>MAGIC_RAW</c>).</param>
    /// <param name="activeBufferBytes">Active input buffer slice for <c>FILE_SEARCH</c>/<c>FILE_REGEX</c> printing.</param>
    /// <param name="searchState">Current <c>ms-&gt;search</c> state for <c>FILE_SEARCH</c>/<c>FILE_REGEX</c>.</param>
    /// <param name="timeZone">Timezone used for local-time and Windows FILETIME date rules.</param>
    /// <returns><see langword="true"/> on success; <see langword="false"/> on a
    /// formatting error (the buffer is cleared, like upstream).</returns>
    public static bool MPrint(
        OutputBuffer output,
        MagicRule rule,
        ExtractedValue value,
        bool executable,
        bool raw = false,
        ReadOnlySpan<byte> activeBufferBytes = default,
        SearchState searchState = default,
        TimeZoneInfo? timeZone = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);

        string desc = rule.Description;
        if (!Varexpand(desc, executable, out string? expanded))
        {
            expanded = desc; // malformed ${...}: upstream keeps m->desc unchanged
        }

        desc = expanded!;

        switch (rule.Type)
        {
            // FILE_BYTE, FILE_SHORT, FILE_LONG, FILE_QUAD, FILE_OFFSET and their
            // endianness variants: PRINTER() (src/softmagic.c:607-636).
            case MagicFileType.Byte:
            case MagicFileType.Short:
            case MagicFileType.BeShort:
            case MagicFileType.LeShort:
            case MagicFileType.Long:
            case MagicFileType.BeLong:
            case MagicFileType.LeLong:
            case MagicFileType.MeLong:
            case MagicFileType.Quad:
            case MagicFileType.BeQuad:
            case MagicFileType.LeQuad:
            case MagicFileType.Offset:
                return MPrintInteger(output, rule, value, desc);

            // FILE_FLOAT, FILE_DOUBLE and endianness variants
            // (src/softmagic.c:744-794).
            case MagicFileType.Float:
            case MagicFileType.BeFloat:
            case MagicFileType.LeFloat:
            case MagicFileType.Double:
            case MagicFileType.BeDouble:
            case MagicFileType.LeDouble:
                return MPrintFloat(output, rule, value, desc);

            // FILE_STRING, FILE_PSTRING, FILE_BESTRING16, FILE_LESTRING16
            // (src/softmagic.c:668-732).
            case MagicFileType.String:
            case MagicFileType.PString:
            case MagicFileType.BeString16:
            case MagicFileType.LeString16:
                return MPrintString(output, rule, value, desc, raw);

            // FILE_DATE, FILE_LDATE, FILE_QDATE, FILE_QLDATE, FILE_QWDATE and
            // endianness variants (src/softmagic.c:702-745).
            case MagicFileType.Date:
            case MagicFileType.BeDate:
            case MagicFileType.LeDate:
            case MagicFileType.MeDate:
                return MPrintDateTime(output, desc, value.L, DateTimeFormatFlags.None, timeZone);

            case MagicFileType.LDate:
            case MagicFileType.BeLDate:
            case MagicFileType.LeLDate:
            case MagicFileType.MeLDate:
                return MPrintDateTime(output, desc, value.L, DateTimeFormatFlags.Local, timeZone);

            case MagicFileType.QDate:
            case MagicFileType.BeQDate:
            case MagicFileType.LeQDate:
                return MPrintDateTime(output, desc, value.Q, DateTimeFormatFlags.None, timeZone);

            case MagicFileType.QLDate:
            case MagicFileType.BeQLDate:
            case MagicFileType.LeQLDate:
                return MPrintDateTime(output, desc, value.Q, DateTimeFormatFlags.Local, timeZone);

            case MagicFileType.QWDDate:
            case MagicFileType.BeQWDDate:
            case MagicFileType.LeQWDDate:
                return MPrintDateTime(output, desc, value.Q, DateTimeFormatFlags.Windows, timeZone);

            // FILE_REGEX, FILE_SEARCH (src/softmagic.c:808-827).
            case MagicFileType.Regex:
            case MagicFileType.Search:
                return MPrintSearchRegex(output, rule, desc, raw, activeBufferBytes, searchState);

            // FILE_DEFAULT, FILE_CLEAR: the description is printed literally
            // (src/softmagic.c:806-810).
            case MagicFileType.Default:
            case MagicFileType.Clear:
                return output.FilePrintf("%s", desc);

            // FILE_INDIRECT, FILE_USE, FILE_NAME: nothing to print
            // (src/softmagic.c:812-815).
            case MagicFileType.Indirect:
            case MagicFileType.Use:
            case MagicFileType.Name:
                return true;

            // FILE_DER: printable bytes formatted through desc (src/softmagic.c:819-824).
            case MagicFileType.Der:
                return MPrintFormattedText(
                    output,
                    desc,
                    OutputBuffer.FilePrintable(value.ReadBytes(0, ExtractedValue.MaxBytes), raw));

            // FILE_GUID, FILE_LEGUID (src/softmagic.c:825-830): file_print_leguid().
            case MagicFileType.Guid:
            case MagicFileType.LeGuid:
                return MPrintFormattedText(output, desc, ValueFormatter.FormatLeGuid(value.ReadBytes(0, 16)));

            // FILE_BEGUID (src/softmagic.c:831-835): file_print_beguid().
            case MagicFileType.BeGuid:
                return MPrintFormattedText(output, desc, ValueFormatter.FormatBeGuid(value.ReadBytes(0, 16)));

            // FILE_MSDOSDATE, FILE_MSDOSTIME and endianness variants
            // (src/softmagic.c:838-849).
            case MagicFileType.MsDosDate:
            case MagicFileType.BeMsDosDate:
            case MagicFileType.LeMsDosDate:
                return MPrintFormattedText(output, desc, ValueFormatter.FormatMsDosDate(value.H));

            case MagicFileType.MsDosTime:
            case MagicFileType.BeMsDosTime:
            case MagicFileType.LeMsDosTime:
                return MPrintFormattedText(output, desc, ValueFormatter.FormatMsDosTime(value.H));

            // FILE_OCTAL: file_fmtnum(buf, sizeof(buf), m->value.s, 8) (src/softmagic.c:850-854).
            case MagicFileType.Octal:
                return MPrintFormattedText(
                    output,
                    desc,
                    ValueFormatter.FormatOctalNumber(rule.Value.ReadBytes(0, ExtractedValue.MaxBytes)));

            default:
                throw new NotSupportedException(
                    string.Create(CultureInfo.InvariantCulture,
                        $"printf output for type {rule.Type} is not implemented yet"));
        }
    }

    /// <summary>Numeric arm of mprint() (PRINTER macro, src/softmagic.c:607-636).</summary>
    private static bool MPrintInteger(OutputBuffer output, MagicRule rule, ExtractedValue value, string desc)
    {
        bool unsigned_ = (rule.Flags & RuleFlags.Unsigned) != 0;
        bool quad = rule.Type is MagicFileType.Quad or MagicFileType.BeQuad
            or MagicFileType.LeQuad or MagicFileType.Offset;

        // PRINTER(p->b, ...), PRINTER(p->h, ...), PRINTER(p->l, ...), PRINTER(p->q, ...)
        // (src/softmagic.c:637-657): read the type-width union member BEFORE sign-extending,
        // so trailing bytes copied into the 128-byte union do not leak through `value.Q`.
        ulong rawValue = rule.Type switch
        {
            MagicFileType.Byte => value.B,
            MagicFileType.Short or MagicFileType.BeShort or MagicFileType.LeShort => value.H,
            MagicFileType.Long or MagicFileType.BeLong or MagicFileType.LeLong or MagicFileType.MeLong => value.L,
            _ => value.Q,
        };
        ulong v = SignExtend.Extend(rule.Type, rule.Flags, rawValue);

        string defaultFmt = unsigned_
            ? (quad ? "%llu" : "%u")
            : (quad ? "%lld" : "%d");

        if (HasStringFormat(desc))
        {
            // check_fmt() == 1: desc contains a %s-like format; pre-format the
            // number as plain decimal text and print it through desc.
            string number = FormatDecimal(v, unsigned_);
            return output.FilePrintf(desc, number);
        }

        // fmtcheck(desc, defaultFmt): desc verbatim when its format category is
        // integer-compatible, otherwise the default %d/%u format.
        string fmt = IsIntegerFormat(desc) ? desc : defaultFmt;

        // C integer promotion: non-quad integer arguments are passed to printf as
        // int/uint (32-bit), like upstream file/mprint. Quad stays 64-bit.
        // SignExtend.Extend() mirrors file_signextend(); here we truncate to the
        // C argument size before formatting so %x of a byte/short prints the
        // 32-bit value, not all 64 bits.
        object? arg;
        if (quad)
        {
            arg = unsigned_ ? (object?)v : (long)v;
        }
        else
        {
            uint v32 = (uint)(v & 0xFFFFFFFFul);
            arg = unsigned_ ? (object?)v32 : (int)(long)v32;
        }
        return output.FilePrintf(fmt, arg);
    }

    /// <summary>Floating-point arm of mprint() (src/softmagic.c:744-794).</summary>
    private static bool MPrintFloat(OutputBuffer output, MagicRule rule, ExtractedValue value, string desc)
    {
        double d = rule.Type is MagicFileType.Double or MagicFileType.BeDouble or MagicFileType.LeDouble
            ? value.D
            : value.F;

        if (HasStringFormat(desc))
        {
            // check_fmt() == 1: pre-format with %g and print through desc.
            string number = FormatGeneral(d, 6, upper: false);
            return output.FilePrintf(desc, number);
        }

        // fmtcheck(desc, "%g"): desc verbatim when it is a floating-point format
        // or has no format at all, otherwise %g.
        string fmt = IsFloatFormat(desc) ? desc : "%g";
        return output.FilePrintf(fmt, d);
    }

    /// <summary>String arm of mprint() (src/softmagic.c:690-732).</summary>
    private static bool MPrintString(OutputBuffer output, MagicRule rule, ExtractedValue value, string desc, bool raw)
    {
        ReadOnlySpan<byte> pattern = rule.Value.ReadBytes(0, ExtractedValue.MaxBytes);
        bool patternEmpty = pattern.Length > 0 && pattern[0] == 0;

        ReadOnlySpan<byte> bytes;
        if (rule.Relation is (byte)'=' or (byte)'!')
        {
            // reln '='/'!': mprint prints the rule's PATTERN, not the file bytes
            // (src/softmagic.c:693-704).
            bytes = pattern;
        }
        else
        {
            bytes = value.ReadBytes(0, ExtractedValue.MaxBytes);

            // if (*m->value.s == '\0') str[strcspn(str, "\r\n")] = '\0';
            if (patternEmpty)
            {
                bytes = CutAtNewline(bytes);
            }

            if ((rule.StringFlags & StringModifierFlags.StringTrim) != 0)
            {
                // Cut at NUL first (upstream's string is null-terminated,
                // src/funcs.c:872-905), then trim. ReadBytes returns all
                // MaxBytes including trailing zeros which TrimString does not
                // skip, and FilePrintable stops at NUL so any spaces after the
                // string but before NUL would leak through.
                int nul = -1;
                for (int k = 0; k < bytes.Length; k++)
                {
                    if (bytes[k] == 0)
                    {
                        nul = k;
                        break;
                    }
                }

                if (nul >= 0)
                {
                    bytes = bytes[..nul];
                }

                bytes = TrimString(bytes);
            }
        }

        string printable = OutputBuffer.FilePrintable(bytes, raw);

        // fmtcheck(desc, "%s"): desc verbatim when it is a string format or has
        // no format at all, otherwise %s.
        string fmt = IsStringFormat(desc) ? desc : "%s";
        return output.FilePrintf(fmt, printable);
    }

    /// <summary>Regex and search arm of mprint() (src/softmagic.c:808-827).</summary>
    private static bool MPrintSearchRegex(
        OutputBuffer output,
        MagicRule rule,
        string desc,
        bool raw,
        ReadOnlySpan<byte> activeBufferBytes,
        SearchState searchState)
    {
        if (!searchState.HasBuffer)
        {
            // mprint() case FILE_REGEX / FILE_SEARCH: `if (ms->search.s == NULL) break;`
            // (src/softmagic.c:790-791) prints nothing at all when ms->search.s is NULL.
            return true;
        }

        ReadOnlySpan<byte> bytes = ReadOnlySpan<byte>.Empty;
        if (searchState.MatchLength > 0 &&
            searchState.BufferStart >= 0 &&
            searchState.BufferStart < activeBufferBytes.Length)
        {
            int maxLen = Math.Min(searchState.MatchLength, activeBufferBytes.Length - searchState.BufferStart);
            bytes = activeBufferBytes.Slice(searchState.BufferStart, maxLen);

            int nul = bytes.IndexOf((byte)0);
            if (nul >= 0)
            {
                bytes = bytes[..nul];
            }

            if ((rule.StringFlags & StringModifierFlags.StringTrim) != 0)
            {
                bytes = TrimString(bytes);
            }
        }

        string printable = OutputBuffer.FilePrintable(bytes, raw);
        string fmt = IsStringFormat(desc) ? desc : "%s";
        return output.FilePrintf(fmt, printable);
    }

    /// <summary>Date arm of mprint() (src/softmagic.c:702-745).</summary>
    private static bool MPrintDateTime(
        OutputBuffer output,
        string desc,
        ulong rawValue,
        DateTimeFormatFlags flags,
        TimeZoneInfo? timeZone) =>
        MPrintFormattedText(output, desc, ValueFormatter.FormatDateTime(rawValue, flags, timeZone));

    /// <summary>String-formatted pre-rendered value arm: <c>file_printf(ms, F(ms, desc, "%s"), text)</c>.</summary>
    private static bool MPrintFormattedText(OutputBuffer output, string desc, string formatted)
    {
        string fmt = IsStringFormat(desc) ? desc : "%s";
        return output.FilePrintf(fmt, formatted);
    }

    /// <summary>Port of <c>print_sep()</c> (src/funcs.c:276-296 via FILE_SEPARATOR).</summary>
    /// <param name="output">Output buffer to append to.</param>
    /// <param name="firstLine">Upstream <c>firstline</c>: nothing is printed for
    /// the first line of a description.</param>
    /// <returns><see langword="true"/> always (upstream returns -1 only on
    /// allocation failure, which this port cannot do).</returns>
    public static bool PrintSep(OutputBuffer output, bool firstLine)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (!firstLine)
        {
            // FILE_SEPARATOR = "\n- " (src/funcs.c:276).
            return output.FilePrintf("\n- ");
        }

        return true;
    }

    /// <summary>
    /// Port of <c>file_printf(ms, F(ms, m-&gt;desc, "%u"), offset)</c> in <c>mget()</c>
    /// <c>case FILE_INDIRECT</c> (src/softmagic.c:1983-1988).
    /// </summary>
    public static bool FormatIndirectDescription(OutputBuffer output, string desc, uint offset)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(desc);

        if (desc.Length == 0 || desc[0] == '\0')
        {
            return true;
        }

        string fmt = IsIntegerFormat(desc) ? desc : "%u";
        return output.FilePrintf(fmt, offset);
    }

    /// <summary>
    /// Port of <c>handle_annotation()</c> (src/softmagic.c:2556-2594): prints an
    /// <c>!:apple</c>/<c>!:ext</c>/<c>!:mime</c> annotation (in that order) and
    /// returns whether an annotation matched.
    /// </summary>
    public static bool HandleAnnotation(
        OutputBuffer output,
        MagicRule rule,
        bool firstLine,
        bool wantApple,
        bool wantExtension,
        bool wantMime,
        bool executable,
        bool wantContinue = true)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(rule);

        if (wantApple && rule.AppleType.Length > 0)
        {
            if (!firstLine && !wantContinue)
            {
                return true;
            }

            if (!firstLine && !PrintSep(output, firstLine: false))
            {
                return false;
            }

            // "%.8s", m->apple (src/softmagic.c:2562-2566).
            return output.FilePrintf("%.8s", rule.AppleType);
        }

        if (wantExtension && rule.Extensions.Length > 0)
        {
            if (!firstLine && !wantContinue)
            {
                return true;
            }

            if (!firstLine && !PrintSep(output, firstLine: false))
            {
                return false;
            }

            return output.FilePrintf("%s", rule.Extensions);
        }

        if (wantMime && rule.MimeType.Length > 0)
        {
            if (!firstLine && !wantContinue)
            {
                return true;
            }

            if (!firstLine && !PrintSep(output, firstLine: false))
            {
                return false;
            }

            string mime = rule.MimeType;
            if (!Varexpand(mime, executable, out string? expanded))
            {
                expanded = mime;
            }

            return output.FilePrintf("%s", expanded!);
        }

        return false;
    }

    /// <summary>
    /// Port of <c>varexpand()</c> (src/softmagic.c:600-648): expands
    /// <c>${x?true:false}</c> depending on <paramref name="executable"/>
    /// (<c>ms->mode &amp; 0111</c>). Only the <c>x</c> variable is supported,
    /// like upstream. Returns <see langword="false"/> for a malformed
    /// <paramref name="desc"/> (upstream returns -1 and keeps the original).
    /// </summary>
    public static bool Varexpand(string desc, bool executable, out string? result)
    {
        ArgumentNullException.ThrowIfNull(desc);

        var sb = new StringBuilder(desc.Length);
        int sptr = 0;

        while (true)
        {
#pragma warning disable CA2249 // We need the position of the match, not just its presence.
            int p = desc.IndexOf("${", sptr, StringComparison.Ordinal);
#pragma warning restore CA2249
            if (p < 0)
            {
                break;
            }

            sb.Append(desc, sptr, p - sptr);
            int ptr = p + 2; // points at the variable name

            if (ptr + 1 >= desc.Length || desc[ptr + 1] != '?')
            {
                // Malformed ${...}: upstream returns -1 and keeps m->desc unchanged.
                result = desc;
                return false;
            }

            ptr += 2; // points at the start of the true-branch
            int t = ptr;
            int et = t;
            while (et < desc.Length && desc[et] != ':')
            {
                et++;
            }

            if (et >= desc.Length || desc[et] != ':')
            {
                result = desc;
                return false;
            }

            int ee = et + 1;
            while (ee < desc.Length && desc[ee] != '}')
            {
                ee++;
            }

            if (ee >= desc.Length || desc[ee] != '}')
            {
                result = desc;
                return false;
            }

            string branch;
            if (desc[p + 2] == 'x') // the variable name character
            {
                branch = executable
                    ? desc.Substring(t, et - t)
                    : desc.Substring(et + 1, ee - et - 1);
            }
            else
            {
                result = desc;
                return false;
            }

            sb.Append(branch);
            sptr = ee + 1;
        }

        sb.Append(desc, sptr, desc.Length - sptr);
        result = sb.ToString();
        return true;
    }

    // check_fmt() (src/softmagic.c:530-553): desc matches %[-0-9.]*s.
    private static bool HasStringFormat(string desc) =>
        desc.Contains('%') && RegexStringFormat().IsMatch(desc);

    [GeneratedRegex(@"%[-0-9.]*s")]
    private static partial Regex RegexStringFormat();

    // fmtcheck()-style category checks (src/fmtcheck.c). A description with no
    // % at all is compatible with anything (fmtcheck returns f1 unchanged).
    private static bool IsIntegerFormat(string desc) =>
        ClassifyFormat(desc) is FormatCategory.None or FormatCategory.Integer;
    private static bool IsStringFormat(string desc) =>
        ClassifyFormat(desc) is FormatCategory.None or FormatCategory.String;
    private static bool IsFloatFormat(string desc) =>
        ClassifyFormat(desc) is FormatCategory.None or FormatCategory.Float;

    private enum FormatCategory
    {
        None,
        Integer,
        Float,
        String,
        Other,
    }

    private static FormatCategory ClassifyFormat(string desc)
    {
        int i = 0;
        while (i < desc.Length)
        {
            if (desc[i] != '%')
            {
                i++;
                continue;
            }

            if (i + 1 < desc.Length && desc[i + 1] == '%')
            {
                i += 2;
                continue;
            }

            return CategoryOfFormat(desc, ref i);
        }

        return FormatCategory.None;
    }

    private static FormatCategory CategoryOfFormat(string desc, ref int i)
    {
        // Skip flags [#0+ -].
        i++;
        while (i < desc.Length && desc[i] is '#' or '0' or '-' or '+' or ' ')
        {
            i++;
        }

        // Skip width digits.
        while (i < desc.Length && char.IsDigit(desc[i]))
        {
            i++;
        }

        // Skip precision.
        if (i < desc.Length && desc[i] == '.')
        {
            i++;
            while (i < desc.Length && char.IsDigit(desc[i]))
            {
                i++;
            }
        }

        // Skip length modifier ("hh" and "ll" are two-character modifiers).
        if (i + 1 < desc.Length &&
            ((desc[i] == 'h' && desc[i + 1] == 'h') ||
             (desc[i] == 'l' && desc[i + 1] == 'l')))
        {
            i += 2;
        }
        else if (i < desc.Length && desc[i] is 'h' or 'l' or 'L' or 'q' or 'j' or 'z' or 't')
        {
            i++;
        }

        if (i >= desc.Length)
        {
            return FormatCategory.Other; // incomplete: upstream fmtcheck returns f2
        }

        char spec = desc[i++];
        return spec switch
        {
            'd' or 'i' or 'u' or 'o' or 'x' or 'X' or 'c' => FormatCategory.Integer,
            'e' or 'E' or 'f' or 'F' or 'g' or 'G' => FormatCategory.Float,
            's' => FormatCategory.String,
            _ => FormatCategory.Other,
        };
    }

    /// <summary>Plain decimal text, like snprintf(buf, "%d"/"%u", v).</summary>
    private static string FormatDecimal(ulong bits, bool signed)
    {
        if (signed)
        {
            long v = unchecked((long)bits);
            if (v < 0)
            {
                ulong magnitude = unchecked((ulong)(-(v + 1)) + 1);
                return "-" + ConvertDigits(magnitude, 10);
            }

            return ConvertDigits((ulong)v, 10);
        }

        return ConvertDigits(bits, 10);
    }

    /// <summary>
    /// P significant digits (%g/ %g pre-formatted text for check_fmt() == 1).
    /// </summary>
    private static string FormatGeneral(double value, int precision, bool upper)
    {
        int P = precision == 0 ? 1 : precision;
        int exp = value == 0 ? 0 : (int)Math.Floor(Math.Log10(Math.Abs(value)));
        string s;
        bool useE = exp < -4 || exp >= P;
        if (useE)
        {
            // .NET's "E" format emits a 3-digit exponent minimum; glibc uses 2.
            s = OutputBuffer.NormalizeExponent(value.ToString($"E{P - 1}", CultureInfo.InvariantCulture));
            if (!upper)
            {
                s = s.Replace('E', 'e');
            }
        }
        else
        {
            s = value.ToString($"F{P - (exp + 1)}", CultureInfo.InvariantCulture);
        }

        return StripTrailingZeros(s);
    }

    private static string StripTrailingZeros(string s)
    {
        int point = s.IndexOf('.');
        if (point < 0)
        {
            return s;
        }

        int expPos = s.Length;
        for (int k = point + 1; k < s.Length; k++)
        {
            if (s[k] is 'e' or 'E')
            {
                expPos = k;
                break;
            }
        }

        // Save the exponent substring before the while loop moves expPos.
        string exponent = expPos < s.Length ? s[expPos..] : string.Empty;

        int end = expPos;
        while (end > point + 1 && s[end - 1] == '0')
        {
            end--;
        }

        if (end == point + 1)
        {
            return s[..point] + exponent;
        }

        return s[..end] + exponent;
    }

    private static string ConvertDigits(ulong value, int @base)
    {
        if (value == 0)
        {
            return "0";
        }

        var chars = new char[64];
        int pos = chars.Length;
        while (value != 0)
        {
            int digit = (int)(value % (ulong)@base);
            chars[--pos] = digit < 10 ? (char)('0' + digit) : (char)('a' + digit - 10);
            value /= (ulong)@base;
        }

        return new string(chars, pos, chars.Length - pos);
    }

    /// <summary>Cuts <paramref name="bytes"/> at the first CR or LF byte.</summary>
    private static ReadOnlySpan<byte> CutAtNewline(ReadOnlySpan<byte> bytes)
    {
        for (int k = 0; k < bytes.Length; k++)
        {
            if (bytes[k] is (byte)'\r' or (byte)'\n')
            {
                return bytes[..k];
            }
        }

        return bytes;
    }

    /// <summary>Trims leading and trailing whitespace (C locale isspace).</summary>
    private static ReadOnlySpan<byte> TrimString(ReadOnlySpan<byte> bytes)
    {
        int start = 0;
        while (start < bytes.Length && IsSpace(bytes[start]))
        {
            start++;
        }

        int end = bytes.Length;
        while (end > start && IsSpace(bytes[end - 1]))
        {
            end--;
        }

        return bytes[start..end];
    }

    private static bool IsSpace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\n'
        or (byte)'\v' or (byte)'\f' or (byte)'\r';
}
