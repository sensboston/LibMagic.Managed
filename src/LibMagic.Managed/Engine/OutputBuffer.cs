// Upstream: src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_printf()/file_vprintf() (src/funcs.c:198-220), file_push_buffer()
// (src/funcs.c:813-840) and file_pop_buffer() (src/funcs.c:842-870), plus
// file_printable() (src/funcs.c:872-905). Line numbers in comments refer to
// src/funcs.c at tag FILE5_48.
//
// This port owns a StringBuilder buffer instead of ms->o.buf, and the printf
// engine below is a small glibc-style clone (C locale) implementing the
// conversions actually used in Magdir. The full specifier inventory taken
// straight from Magdir (regenerated with tools/PrintfOracle/extract.py) is
// documented in tests/LibMagic.Managed.Tests/Engine/PrintfOracleTests.cs.
// Floating-point precision is clamped to 99 digits (.NET's F/E/G formats
// support 0..99); no Magdir format needs more.
//
// Deliberate deviations from upstream:
//   * no 1024-char per-call / 1 MiB total buffer limits - upstream clears the
//     buffer and fails with "Output buffer space exceeded"
//     (src/funcs.c:204-215);
//   * MAGIC_RAW is a parameter of FilePrintable, not of the buffer set.

using System.Globalization;
using System.Text;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Buffered identification output: upstream's <c>struct out</c>
/// (<c>o.buf</c>/<c>o.blen</c>, src/file.h:493-499) with
/// <c>file_printf</c>/<c>file_push_buffer</c>/<c>file_pop_buffer</c>.
/// </summary>
internal sealed class OutputBuffer
{
    private StringBuilder _buffer = new();
    private readonly Stack<string> _stack = new();

    /// <summary>Gets the currently buffered text.</summary>
    public string Contents => _buffer.ToString();

    /// <summary>Gets the currently buffered length in characters.</summary>
    public int Length => _buffer.Length;

    /// <summary>Appends <paramref name="text"/> unchanged.</summary>
    public void Append(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _buffer.Append(text);
    }

    /// <summary>Clears the buffer (upstream: file_clearbuf(), src/funcs.c:87-93).</summary>
    public void Clear() => _buffer.Clear();

    // Equivalent to file_replace(ms, "<suffix>$", replacement) for the fixed suffixes
    // used by file_ascmagic_with_encoding() (src/ascmagic.c:218-235).
    internal bool ReplaceTrailing(string suffix, string replacement)
    {
        if (!EndsWith(suffix))
        {
            return false;
        }

        _buffer.Length -= suffix.Length;
        _buffer.Append(replacement);
        return true;
    }

    // Port of trim_separator() (src/funcs.c:303-318): strips trailing FILE_SEPARATOR
    // ("\n- ") only when the buffer length is at least sizeof(FILE_SEPARATOR) == 4.
    internal void TrimTrailingSeparator()
    {
        const string separator = "\n- ";
        if (_buffer.Length >= separator.Length + 1 && EndsWith(separator))
        {
            _buffer.Length -= separator.Length;
        }
    }

    internal bool EndsWith(string suffix)
    {
        if (_buffer.Length < suffix.Length)
        {
            return false;
        }

        int start = _buffer.Length - suffix.Length;
        for (int i = 0; i < suffix.Length; i++)
        {
            if (_buffer[start + i] != suffix[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Port of <c>file_push_buffer()</c> (src/funcs.c:813-840): saves the current
    /// buffer and starts a fresh one. Call <see cref="PopBuffer"/> to restore the
    /// previous buffer and take ownership of the completed text.
    /// </summary>
    public void PushBuffer()
    {
        _stack.Push(_buffer.ToString());
        _buffer = new StringBuilder();
    }

    /// <summary>
    /// Port of <c>file_pop_buffer()</c> (src/funcs.c:842-870): returns the text
    /// produced since the matching <see cref="PushBuffer"/> and restores the
    /// previous buffer.
    /// </summary>
    public string PopBuffer()
    {
        string completed = _buffer.ToString();
        _buffer = _stack.Count > 0 ? new StringBuilder(_stack.Pop()) : new StringBuilder();
        return completed;
    }

    // file_getbuffer() (src/funcs.c:562-636), C locale. Unlike file_printable,
    // this applies to the final assembled buffer, including separators and literal
    // description bytes. Internal byte strings use Latin-1, not UTF-8 re-encoding.
    internal static string GetBuffer(string contents, bool raw) =>
        raw || contents.AsSpan().IndexOfAnyExceptInRange(' ', '~') < 0
            ? contents : FilePrintable(Encoding.Latin1.GetBytes(contents));

    /// <summary>
    /// Port of <c>file_printable()</c> (src/funcs.c:872-905): converts bytes to a
    /// printable C-string copy. Non-printable bytes (anything outside 0x20-0x7E)
    /// are written as <c>\ooo</c> octal escapes unless <paramref name="raw"/> is
    /// true; copying stops at the first NUL byte, like upstream (which loops while
    /// the pointer stays in range and the byte is non-zero).
    /// </summary>
    public static string FilePrintable(ReadOnlySpan<byte> data, bool raw = false)
    {
        var sb = new StringBuilder(data.Length);
        foreach (byte b in data)
        {
            if (b == 0)
            {
                break; // *s == '\0' stops the copy upstream
            }

            if (raw || b is >= 0x20 and <= 0x7E)
            {
                sb.Append((char)b);
                continue;
            }

            sb.Append('\\');
            sb.Append((char)('0' + ((b >> 6) & 7)));
            sb.Append((char)('0' + ((b >> 3) & 7)));
            sb.Append((char)('0' + (b & 7)));
        }

        return sb.ToString();
    }

    /// <summary>
    /// Port of <c>file_printf()</c>/<c>file_vprintf()</c> (src/funcs.c:198-220):
    /// formats <paramref name="format"/> like glibc printf in the C locale and
    /// appends the result to the buffer. Returns <see langword="true"/> on
    /// success; on a format error the buffer is cleared, like upstream
    /// (file_clearbuf() on vasprintf failure, src/funcs.c:211-215), and
    /// <see langword="false"/> is returned.
    /// </summary>
    /// <param name="format">printf format string.</param>
    /// <param name="args">Values to format: <c>string</c>, numeric primitives
    /// and <c>char</c>. A <see langword="null"/> string argument renders as
    /// <c>(null)</c>, like glibc.</param>
    public bool FilePrintf(string format, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(format);

        PrintfArg[] parsed = NormalizeArgs(args);
        if (!Render(format, parsed, out string? rendered))
        {
            Clear();
            return false;
        }

        ArgumentNullException.ThrowIfNull(rendered); // Render assigns it on success

        // The oracle generates expectations from glibc vsnprintf into a
        // NUL-terminated buffer, so a NUL byte in the output (e.g. %c of 0,
        // or %s stopping at an embedded NUL) terminates the visible text,
        // exactly like a C string. Mirror that here.
        int nul = rendered.IndexOf('\0');
        if (nul >= 0)
        {
            rendered = rendered[..nul];
        }

        _buffer.Append(rendered);
        return true;
    }

    private static PrintfArg[] NormalizeArgs(object?[]? args)
    {
        if (args is null)
        {
            return Array.Empty<PrintfArg>();
        }

        PrintfArg[] result = new PrintfArg[args.Length];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = NormalizeArg(args[i]);
        }

        return result;
    }

    private static PrintfArg NormalizeArg(object? arg) => arg switch
    {
        null => new PrintfArg(PrintfArgKind.String),
        string s => new PrintfArg(PrintfArgKind.String, text: s),
        char c => new PrintfArg(PrintfArgKind.Char, unsignedValue: c),
        double d => new PrintfArg(PrintfArgKind.Floating, floating: d),
        float f => new PrintfArg(PrintfArgKind.Floating, floating: f),
        sbyte s => new PrintfArg(PrintfArgKind.Signed, signed: s),
        byte b => new PrintfArg(PrintfArgKind.Unsigned, unsignedValue: b),
        short s => new PrintfArg(PrintfArgKind.Signed, signed: s),
        ushort u => new PrintfArg(PrintfArgKind.Unsigned, unsignedValue: u),
        int i => new PrintfArg(PrintfArgKind.Signed, signed: i),
        uint u => new PrintfArg(PrintfArgKind.Unsigned, unsignedValue: u),
        long l => new PrintfArg(PrintfArgKind.Signed, signed: l),
        ulong u => new PrintfArg(PrintfArgKind.Unsigned, unsignedValue: u),
        _ => throw new FormatException($"unsupported printf argument type: {arg.GetType()}")
    };

    private enum PrintfArgKind
    {
        Signed,
        Unsigned,
        Floating,
        String,
        Char,
    }

    private readonly struct PrintfArg
    {
        public PrintfArg(PrintfArgKind kind, long signed = 0, ulong unsignedValue = 0, double floating = 0, string? text = null)
        {
            Kind = kind;
            Signed = signed;
            Unsigned = unsignedValue;
            Double = floating;
            Text = text;
        }

        public readonly PrintfArgKind Kind;
        public readonly long Signed;
        public readonly ulong Unsigned;
        public readonly double Double;
        public readonly string? Text;
    }

    private sealed class PrintfSpec
    {
        public char Spec;
        public bool Alt;       // #
        public bool Zero;      // 0
        public bool Left;      // -
        public bool Space;     // ' '
        public bool Plus;      // +
        public int? Width;
        public int? Precision;
        public LengthMod Length;
    }

    private enum LengthMod
    {
        None,
        Hh,
        H,
        L,
        Ll,
        LongLong, // q, j, z, t are treated as 64-bit, like glibc on this platform
    }

    private static bool Render(string format, PrintfArg[] args, out string? result)
    {
        var sb = new StringBuilder(format.Length + 16);
        int argIndex = 0;
        int i = 0;

        while (i < format.Length)
        {
            char c = format[i++];
            if (c != '%')
            {
                sb.Append(c);
                continue;
            }

            if (i < format.Length && format[i] == '%')
            {
                sb.Append('%');
                i++;
                continue;
            }

            if (!TryParseSpec(format, ref i, out PrintfSpec spec))
            {
                result = null;
                return false;
            }

            PrintfArg arg = argIndex < args.Length ? args[argIndex++] : default;
            if (!RenderOne(spec, arg, sb))
            {
                result = null;
                return false;
            }
        }

        result = sb.ToString();
        return true;
    }

    /// <summary>Parses one printf specification starting at the character after <c>%</c>.</summary>
    private static bool TryParseSpec(string format, ref int i, out PrintfSpec spec)
    {
        spec = new PrintfSpec { Spec = '\0' };

        while (i < format.Length)
        {
            char c = format[i];
            if (c is '#' or '0' or '-' or '+' or ' ')
            {
                switch (c)
                {
                    case '#': spec.Alt = true; break;
                    case '0': spec.Zero = true; break;
                    case '-': spec.Left = true; break;
                    case '+': spec.Plus = true; break;
                    case ' ': spec.Space = true; break;
                }

                i++;
                continue;
            }

            break;
        }

        // Width: digits only; '*' is rejected upstream (src/funcs.c:212-216).
        if (i < format.Length && char.IsDigit(format[i]))
        {
            long width = 0;
            while (i < format.Length && char.IsDigit(format[i]))
            {
                width = width * 10 + (format[i] - '0');
                i++;
                if (width > int.MaxValue)
                {
                    return false;
                }
            }

            spec.Width = (int)width;
        }

        // Precision.
        if (i < format.Length && format[i] == '.')
        {
            i++;
            if (i < format.Length && char.IsDigit(format[i]))
            {
                long precision = 0;
                while (i < format.Length && char.IsDigit(format[i]))
                {
                    precision = precision * 10 + (format[i] - '0');
                    i++;
                    if (precision > int.MaxValue)
                    {
                        return false;
                    }
                }

                spec.Precision = (int)precision;
            }
        }

        // Length modifier. "ll" is consumed as a unit; a lone "l" is 64-bit on
        // this platform, like "ll" (src/funcs.c does not distinguish either).
        if (i + 1 < format.Length && format[i] == 'h' && format[i + 1] == 'h')
        {
            spec.Length = LengthMod.Hh;
            i += 2;
        }
        else if (i + 1 < format.Length && format[i] == 'l' && format[i + 1] == 'l')
        {
            spec.Length = LengthMod.LongLong;
            i += 2;
        }
        else if (i < format.Length && format[i] is 'h' or 'l' or 'L' or 'q' or 'j' or 'z' or 't')
        {
            char c = format[i++];
            spec.Length = c switch
            {
                'h' => LengthMod.H,
                'l' or 'L' or 'q' or 'j' or 'z' or 't' => LengthMod.LongLong,
                _ => LengthMod.None,
            };
        }

        if (i >= format.Length)
        {
            // Incomplete format (src/funcs.c:218-221).
            return false;
        }

        spec.Spec = format[i++];
        if (!char.IsAsciiLetter(spec.Spec) && spec.Spec != '%')
        {
            // Bad format char (src/funcs.c:225-229).
            return false;
        }

        return spec.Spec is 'd' or 'i' or 'u' or 'o' or 'x' or 'X'
            or 'e' or 'E' or 'f' or 'F' or 'g' or 'G'
            or 'c' or 's';
    }

    private static bool RenderOne(PrintfSpec spec, PrintfArg arg, StringBuilder sb)
    {
        if (spec.Spec == '%')
        {
            sb.Append('%');
            return true;
        }

        return spec.Spec switch
        {
            'd' or 'i' => RenderInteger(sb, arg, true, spec),
            'u' or 'o' or 'x' or 'X' => RenderInteger(sb, arg, false, spec),
            'c' => RenderChar(sb, arg, spec),
            's' => RenderString(sb, arg, spec),
            'e' or 'E' or 'f' or 'F' or 'g' or 'G' => RenderFloat(sb, arg.Double, spec),
            _ => false,
        };
    }

    // Truncates the argument to the length modifier (hh → 8 bits, h → 16 bits,
    // Converts a non-negative value to its digit string in the given base
    // (lowercase a-f for hex), like snprintf's %o/%x conversions.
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

    // nothing/l/ll → full 64 bits), then reinterprets as signed when the
    // conversion is signed (d/i), like glibc's cast chain in printf.
    private static ulong TruncateInteger(PrintfArg arg, PrintfSpec spec, bool signedConversion)
    {
        ulong v = arg.Kind == PrintfArgKind.Signed ? unchecked((ulong)arg.Signed) : arg.Unsigned;
        // glibc casts to (unsigned char)/(unsigned short) then reinterprets as
        // signed for d/i; sign-extend back so the negative test below sees the
        // right value (%hhd of 0xFF is "-1").
        switch (spec.Length)
        {
            case LengthMod.None:
                // The conversion, not the managed argument's signedness, determines
                // how printf interprets the low 32 bits of an int argument.
                v = signedConversion
                    ? unchecked((ulong)(long)(int)v)
                    : (uint)v;

                break;
            case LengthMod.Hh:
                v = (byte)v;
                if (signedConversion && (v & 0x80) != 0)
                {
                    v |= 0xFFFFFFFFFFFFFF00ul;
                }

                break;
            case LengthMod.H:
                v = (ushort)v;
                if (signedConversion && (v & 0x8000) != 0)
                {
                    v |= 0xFFFFFFFFFFFF0000ul;
                }

                break;
        }

        return v;
    }

    // Integer rendering (d, i, u, o, x, X). Matches glibc: the alternative form
    // adds the 0/0x/0X prefix only when the value is non-zero (a glibc quirk:
    // %#x of 0 prints "0", verified against the oracle).
    private static bool RenderInteger(StringBuilder sb, PrintfArg arg, bool signedConversion, PrintfSpec spec)
    {
        ulong magnitude = TruncateInteger(arg, spec, signedConversion);
        bool negative = signedConversion && unchecked((long)magnitude) < 0;
        if (negative)
        {
            // Two's-complement negation gives |(long)magnitude|, even for
            // long.MinValue (glibc prints the full magnitude there, e.g.
            // %lld of LONG_MIN prints "-9223372036854775808").
            magnitude = unchecked(0ul - magnitude);
        }

        char sign = negative ? '-' : (spec.Plus ? '+' : spec.Space ? ' ' : '\0');
        string digits;
        string prefix = string.Empty;
        if (magnitude == 0 && spec.Precision == 0)
        {
            // %.0d of 0 is empty; %#.0o of 0 is "0" (alternative octal forces a
            // single zero digit), %#.0x of 0 is empty (no prefix for zero).
            digits = spec.Alt && spec.Spec == 'o' ? "0" : string.Empty;
        }
        else
        {
            digits = ConvertDigits(magnitude, spec.Spec switch
            {
                'o' => 8,
                'x' or 'X' => 16,
                _ => 10,
            });
            if (spec.Spec == 'X')
            {
                digits = digits.ToUpperInvariant();
            }

            if (spec.Precision.HasValue && digits.Length < spec.Precision.Value)
            {
                digits = new string('0', spec.Precision.Value - digits.Length) + digits;
            }

            if (spec.Alt && magnitude != 0)
            {
                if (spec.Spec == 'o' && digits[0] != '0')
                {
                    digits = "0" + digits; // alternative octal forces a leading zero
                }
                else if (spec.Spec is 'x' or 'X')
                {
                    prefix = spec.Spec == 'x' ? "0x" : "0X";
                }
            }
        }

        return RenderPadded(sb, sign, prefix, digits, spec);
    }

    // Sign, optional prefix, digits, then zero-padding ('0' flag ignored with
    // a precision; zeros go between the sign/prefix and the digits), then
    // space padding.
    private static bool RenderPadded(StringBuilder sb, char sign, string prefix, string digits, PrintfSpec spec)
    {
        int len = (sign != '\0' ? 1 : 0) + prefix.Length + digits.Length;
        if (spec.Width.HasValue && spec.Width.Value > len)
        {
            int pad = spec.Width.Value - len;
            bool zeroPad = spec.Zero && !spec.Precision.HasValue && !spec.Left;
            if (spec.Left)
            {
                if (sign != '\0') sb.Append(sign);
                sb.Append(prefix);
                sb.Append(digits);
                sb.Append(' ', pad);
            }
            else if (zeroPad)
            {
                if (sign != '\0') sb.Append(sign);
                sb.Append(prefix);
                sb.Append('0', pad);
                sb.Append(digits);
            }
            else
            {
                sb.Append(' ', pad);
                if (sign != '\0') sb.Append(sign);
                sb.Append(prefix);
                sb.Append(digits);
            }
        }
        else
        {
            if (sign != '\0') sb.Append(sign);
            sb.Append(prefix);
            sb.Append(digits);
        }

        return true;
    }

    private static bool RenderChar(StringBuilder sb, PrintfArg arg, PrintfSpec spec)
    {
        ulong v = arg.Kind == PrintfArgKind.Signed ? unchecked((ulong)arg.Signed) : arg.Unsigned;
        char ch = (char)(byte)v; // glibc converts the int argument to unsigned char
        int width = spec.Width ?? 1;
        if (width > 1)
        {
            if (spec.Left)
            {
                sb.Append(ch);
                sb.Append(' ', width - 1);
            }
            else
            {
                sb.Append(' ', width - 1);
                sb.Append(ch);
            }
        }
        else
        {
            sb.Append(ch);
        }

        return true;
    }

    private static bool RenderString(StringBuilder sb, PrintfArg arg, PrintfSpec spec)
    {
        string text = arg.Text ?? "(null)"; // glibc prints "(null)" for a NULL string
        if (spec.Precision.HasValue && text.Length > spec.Precision.Value)
        {
            text = text.Substring(0, spec.Precision.Value);
        }

        int len = text.Length;
        if (spec.Width.HasValue && spec.Width.Value > len)
        {
            int pad = spec.Width.Value - len;
            if (spec.Left)
            {
                sb.Append(text);
                sb.Append(' ', pad);
            }
            else
            {
                sb.Append(' ', pad);
                sb.Append(text);
            }
        }
        else
        {
            sb.Append(text);
        }

        return true;
    }

    // Floating-point rendering (e, E, f, F, g, G). .NET's F/E/G formatting is
    // correctly rounded (round-to-nearest, ties-to-even) like glibc; precision
    // is clamped to 99 digits because .NET's standard numeric formats only
    // support 0..99.
    private static bool RenderFloat(StringBuilder sb, double value, PrintfSpec spec)
    {
        int precision = spec.Precision ?? 6;

        if (double.IsInfinity(value))
        {
            return RenderPaddedLiteral(sb, spec.Spec is 'F' ? "INF" : "inf", spec);
        }

        if (double.IsNaN(value))
        {
            return RenderPaddedLiteral(sb, spec.Spec is 'F' ? "NAN" : "nan", spec);
        }

        bool upper = spec.Spec is 'E' or 'F' or 'G';
        char exponent = upper ? 'E' : 'e';
        int start = sb.Length;

        switch (spec.Spec)
        {
            case 'f':
            case 'F':
                if (precision > 99) precision = 99;
                sb.Append(value.ToString($"F{precision}", CultureInfo.InvariantCulture));
                break;
            case 'e':
            case 'E':
                if (precision > 99) precision = 99;
                sb.Append(NormalizeExponent(value.ToString($"E{precision}", CultureInfo.InvariantCulture).Replace('E', exponent)));
                break;
            case 'g':
            case 'G':
                return RenderGeneral(sb, value, precision, upper, exponent, spec);
            default:
                return false;
        }

        // glibc never zero-pads floating point; space padding only.
        return RenderPaddedSimple(sb, start, spec);
    }

    // %g/%G: P significant digits (default 6; precision 0 means 1); exponent
    // notation when the exponent is < -4 or >= P, then trailing zeros (and the
    // point unless '#') are stripped.
    private static bool RenderGeneral(StringBuilder sb, double value, int precision, bool upper, char exponent, PrintfSpec spec)
    {
        int P = precision == 0 ? 1 : precision;
        if (P > 99) P = 99;

        int exp = value == 0 ? 0 : (int)Math.Floor(Math.Log10(Math.Abs(value)));
        string s;
        if (exp < -4 || exp >= P)
        {
            s = NormalizeExponent(value.ToString($"E{P - 1}", CultureInfo.InvariantCulture).Replace('E', exponent));
        }
        else
        {
            int fprec = P - (exp + 1);
            s = value.ToString($"F{fprec}", CultureInfo.InvariantCulture);
        }

        if (!spec.Alt)
        {
            s = StripTrailingZeros(s);
        }

        sb.Append(s);
        return RenderPaddedSimple(sb, sb.Length, spec);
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

        string exponent = expPos < s.Length ? s[expPos..] : string.Empty;

        int end = expPos;
        while (end > point + 1 && s[end - 1] == '0')
        {
            end--;
        }

        if (end == point + 1)
        {
            // No decimal digits remain: drop the point, keep only the exponent.
            // %g of 0 -> "0", not "000000"; %g of 1e5 -> "1e+05", not "100e+05".
            return s[..point] + exponent;
        }

        return s[..end] + exponent;
    }

    // .NET's "E"/"e" format always emits a minimum of three exponent digits
    // (e.g. "1.500000e+000"), while glibc printf uses a minimum of two
    // (e.g. "1.500000e+00") and only widens to three for exponents of
    // magnitude >= 100. Normalize a 3-digit exponent down to 2 digits when
    // the leading digit is zero, so %e/%g output matches the C locale oracle.
    internal static string NormalizeExponent(string s)
    {
        int eIndex = -1;
        for (int k = s.Length - 1; k >= 0; k--)
        {
            if (s[k] is 'e' or 'E')
            {
                eIndex = k;
                break;
            }
        }

        if (eIndex < 0 || eIndex + 3 >= s.Length)
        {
            return s;
        }

        // s[eIndex] = 'e'/'E', s[eIndex + 1] = sign, s[eIndex + 2..] = digits
        int digitStart = eIndex + 2;
        int digitLen = s.Length - digitStart;
        if (digitLen == 3 && s[digitStart] == '0')
        {
            // "+006" -> "+06", "+000" -> "+00", "-005" -> "-05"
            return s[..digitStart] + s[(digitStart + 1)..];
        }

        return s;
    }

    private static bool RenderPaddedLiteral(StringBuilder sb, string text, PrintfSpec spec)
    {
        int start = sb.Length;
        sb.Append(text);
        return RenderPaddedSimple(sb, start, spec);
    }

    private static bool RenderPaddedSimple(StringBuilder sb, int start, PrintfSpec spec)
    {
        int len = sb.Length - start;
        if (spec.Width.HasValue && spec.Width.Value > len)
        {
            int pad = spec.Width.Value - len;
            string text = sb.ToString(start, len);
            sb.Length = start;
            if (spec.Left)
            {
                sb.Append(text);
                sb.Append(' ', pad);
            }
            else
            {
                sb.Append(' ', pad);
                sb.Append(text);
            }
        }

        return true;
    }
}
