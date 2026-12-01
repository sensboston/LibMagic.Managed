// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of the "!:" directive handlers: parse_strength() (src/apprentice.c:2470-2535),
// parse_extra() (src/apprentice.c:2537-2583) and its three wrappers parse_apple() /
// parse_ext() / parse_mime() (src/apprentice.c:2586-2626). Line numbers in comments
// refer to src/apprentice.c at tag FILE5_48.
//
// All three handlers edit the *last* rule of the entry (upstream
// `me->mp[me->cont_count - 1]`) and all of them use file_magwarn(). The directive
// text itself arrives without the "!:" prefix and without the directive name, exactly
// like the `line` argument upstream passes.

using System.Globalization;
using System.Text;

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Port of the <c>!:</c> directive handlers. Each returns true when the directive was
/// accepted; a false result makes <c>load_1()</c> count an error
/// (src/apprentice.c:1394-1401).
/// </summary>
internal static class MagicDirectiveParser
{
    // apple[8] and ext[MAXEXT] / mimetype[MAXMIME] sizes (src/file.h:177-178,389-391).
    private const int AppleLength = 8;

    // goodchar() extra strings (src/apprentice.c:2589-2626).
    private const string AppleExtra = "!+-./?";
    private const string ExtExtra = ",!+-/@?_$&~.";
    private const string MimeExtra = "+-/.$?:{};=";

    /// <summary>Dispatches one directive to its upstream handler.</summary>
    public static bool Parse(
        MagicTextParser parser,
        MagicTextParser.PendingEntry pending,
        MagicTextParser.MagicDirective directive,
        ReadOnlySpan<byte> argument)
    {
        // parse_strength() edits me->mp[0], i.e. the level 0 rule of the entry
        // (src/apprentice.c:2478); parse_extra() edits the most recently added rule,
        // me->mp[me->cont_count - 1] (src/apprentice.c:2543).
        return directive switch
        {
            MagicTextParser.MagicDirective.Mime => ParseExtra(parser, pending.Last, argument, MagicField.Mime, MimeExtra, true),
            MagicTextParser.MagicDirective.Apple => ParseExtra(parser, pending.Last, argument, MagicField.Apple, AppleExtra, false),
            MagicTextParser.MagicDirective.Ext => ParseExtra(parser, pending.Last, argument, MagicField.Ext, ExtExtra, false),
            MagicTextParser.MagicDirective.Strength => ParseStrength(parser, pending.First, argument),
            _ => false,
        };
    }

    /// <summary>parse_strength() (src/apprentice.c:2470-2535).</summary>
    private static bool ParseStrength(MagicTextParser parser, MagicRule m, ReadOnlySpan<byte> line)
    {
        if (m.StrengthFactorOp != MagicChars.FactorOpNone)
        {
            parser.Warn(string.Create(CultureInfo.InvariantCulture,
                $"Current entry already has a strength type: {Char(m.StrengthFactorOp)} {m.StrengthFactor}"));
            return false;
        }

        if (m.Type == MagicFileType.Name)
        {
            // file_printable(ms, sbuf, sizeof(sbuf), m->value.s, sizeof(m->value.s))
            parser.Warn("Strength setting is not supported in \"name\" magic entries: " +
                Printable(m.Value.ReadBytes(0, m.ValueLength)));
            return false;
        }

        int l = 0;
        EatTab(line, ref l);

        switch (At(line, l))
        {
            case 0:
                break;
            case MagicChars.FactorOpPlus:
            case MagicChars.FactorOpMinus:
            case MagicChars.FactorOpTimes:
            case MagicChars.FactorOpDiv:
                m.StrengthFactorOp = At(line, l);
                l++;
                break;
            default:
                parser.Warn("Unknown factor op `" + Char(At(line, l)) + "'");
                return false;
        }

        EatTab(line, ref l);

        // factor = strtoul(l, &el, 0);
        if (l >= line.Length)
        {
            // strtoul() on "" leaves el == l, so upstream's `*el` check passes but the
            // factor stays 0.
            m.StrengthFactor = 0;
            return true;
        }

        CIntegerParseResult factorValue = CIntegerParser.ParseUnsignedBase0(line[l..]);
        ulong factor = factorValue.HasValue ? factorValue.UnsignedValue : 0;
        int el = l + (factorValue.HasValue ? factorValue.ConsumedBytes : 0);
        if (factor > 255)
        {
            parser.Warn(string.Create(CultureInfo.InvariantCulture, $"Too large factor `{factor}'"));
            m.StrengthFactorOp = MagicChars.FactorOpNone;
            m.StrengthFactor = 0;
            return false;
        }

        if (el < line.Length && !IsSpace(line[el]))
        {
            parser.Warn("Bad factor `" + MagicTextParser.CString(line[l..]) + "'");
            m.StrengthFactorOp = MagicChars.FactorOpNone;
            m.StrengthFactor = 0;
            return false;
        }

        m.StrengthFactor = (byte)factor;
        if (m.StrengthFactor == 0 && m.StrengthFactorOp == MagicChars.FactorOpDiv)
        {
            parser.Warn(string.Create(CultureInfo.InvariantCulture,
                $"Cannot have factor op `{Char(m.StrengthFactorOp)}' and factor {m.StrengthFactor}"));
            m.StrengthFactorOp = MagicChars.FactorOpNone;
            m.StrengthFactor = 0;
            return false;
        }

        return true;
    }

    private enum MagicField
    {
        Mime,
        Apple,
        Ext,
    }

    /// <summary>parse_extra() (src/apprentice.c:2537-2583).</summary>
    private static bool ParseExtra(
        MagicTextParser parser,
        MagicRule m,
        ReadOnlySpan<byte> line,
        MagicField field,
        string extra,
        bool nulTerminate)
    {
        (string Name, string Current, int Length) = field switch
        {
            MagicField.Mime => ("MIME", m.MimeType, MagicLimits.MaxMimeBytes),
            MagicField.Apple => ("APPLE", m.AppleType, AppleLength),
            _ => ("EXTENSION", m.Extensions, MagicLimits.MaxExtensionsBytes),
        };

        if (Current.Length != 0)
        {
            // file_magwarn(ms, "Current entry already has a %s type `%.*s', new type
            // `%s'", name, len, buf, l). For MIME the old type is printed with its full
            // width (nt != 0 means len = strlen(buf)).
            string old = Current;
            parser.Warn("Current entry already has a " + Name + " type `" + old + "', new type `" +
                MagicTextParser.CString(line) + "'");
            return false;
        }

        if (m.Description.Length == 0 || m.Description[0] == '\0')
        {
            parser.Warn("Current entry does not yet have a description for adding a " + Name + " type");
            return false;
        }

        int l = 0;
        EatTab(line, ref l);

        // for (i = 0; *l && i < llen && i < len && goodchar(*l, extra); buf[i++] = *l++)
        int i = 0;
        var buffer = new byte[Length];
        while (l < line.Length && i < line.Length && i < Length && GoodChar(line[l], extra))
        {
            buffer[i] = line[l];
            i++;
            l++;
        }

        bool truncated = false;
        if (i == Length && l < line.Length)
        {
            truncated = true;
            if (nulTerminate)
            {
                buffer[Length - 1] = 0;
            }
        }
        else if (l < line.Length && !IsSpace(line[l]) && !GoodChar(line[l], extra))
        {
            parser.Warn(Name + " type `" + MagicTextParser.CString(line) + "' has bad char '" +
                Char(line[l]) + "'");
        }

        string value = MagicTextParser.CString(buffer.AsSpan(0, i));
        switch (field)
        {
            case MagicField.Mime:
                m.MimeType = value;
                break;
            case MagicField.Apple:
                m.AppleType = value;
                break;
            default:
                m.Extensions = value;
                break;
        }

        if (truncated)
        {
            parser.Warn(Name + " type `" + MagicTextParser.CString(line) + "' truncated " +
                i.ToString(CultureInfo.InvariantCulture));
        }

        if (i > 0)
        {
            return true;
        }

        parser.ErrorNoLine("Bad magic entry '" + MagicTextParser.CString(line) + "'");
        return false;
    }

    // goodchar() (src/apprentice.c:2523-2526): isascii(x) && isalnum(x) || strchr(extra, x).
    private static bool GoodChar(byte x, string extra) =>
        (x < 0x80 && IsAlnum(x)) || extra.Contains((char)x, StringComparison.Ordinal);

    private static bool IsAlnum(byte c) => IsAlpha(c) || (c is >= (byte)'0' and <= (byte)'9');

    private static bool IsAlpha(byte c) =>
        c is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';

    // C locale isspace() for the ASCII range.
    private static bool IsSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r';

    private static byte At(ReadOnlySpan<byte> line, int index) =>
        index < line.Length ? line[index] : (byte)0;

    private static void EatTab(ReadOnlySpan<byte> line, ref int l)
    {
        while (l < line.Length && line[l] < 0x80 && IsSpace(line[l]))
        {
            l++;
        }
    }

    private static string Char(byte c) => ((char)c).ToString(CultureInfo.InvariantCulture);

    // file_printable() (src/funcs.c:540-637) with MAGIC_RAW unset: the characters that
    // survive are escaped backslash sequences for non-printables and a literal copy for
    // everything printable. Only used for the "name" strength warning.
    private static string Printable(ReadOnlySpan<byte> bytes)
    {
        var sb = new StringBuilder(bytes.Length);
        foreach (byte c in bytes)
        {
            switch (c)
            {
                case 0:
                    return sb.ToString();
                case (byte)'\\':
                    sb.Append("\\\\");
                    break;
                case (byte)'\a':
                    sb.Append("\\a");
                    break;
                case (byte)'\b':
                    sb.Append("\\b");
                    break;
                case (byte)'\f':
                    sb.Append("\\f");
                    break;
                case (byte)'\n':
                    sb.Append("\\n");
                    break;
                case (byte)'\r':
                    sb.Append("\\r");
                    break;
                case (byte)'\t':
                    sb.Append("\\t");
                    break;
                case (byte)'\v':
                    sb.Append("\\v");
                    break;
                default:
                    if (c >= 0x20 && c <= 0x7E)
                    {
                        sb.Append((char)c);
                    }
                    else
                    {
                        sb.Append('\\');
                        sb.Append(Convert.ToString(c, 8).PadLeft(3, '0'));
                    }

                    break;
            }
        }

        return sb.ToString();
    }
}
