// Renders parsed rules in the exact format of the upstream oracle dump, so a whole
// corpus run can be compared byte for byte with TestData/oracle-fileorder.txt.gz.
//
// The oracle is the FILE5_48 tree compiled with load_1() instrumented to print every
// struct magic in file order; see docs/UPSTREAM.md for how it was produced. Field names
// in the output mirror struct magic (src/file.h:220-400).

using System.Globalization;
using System.Text;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

internal static class RuleDumper
{
    public static string Dump(MagicTextParser parser, string fileName)
    {
        var text = new StringBuilder();
        foreach (MagicRule m in parser.Rules)
        {
            text.Append("F ").Append(fileName).Append(' ')
                .Append((uint)m.Flags).Append(" Ft ").Append(m.StrengthFactor)
                .Append(" R ").Append(m.Relation)
                .Append(" V ").Append(m.ValueLength)
                .Append(" T ").Append((int)m.Type)
                .Append(" IT ").Append((int)m.IndirectType)
                .Append(" IO ").Append((int)m.IndirectOp)
                .Append(" MO ").Append((int)m.MaskOp)
                .Append(" CD ").Append((int)m.Condition)
                .Append(" FO ").Append(m.StrengthFactorOp)
                .Append(" O ").Append(m.Offset)
                .Append(" Io ").Append(m.IndirectOffset)
                .Append(" L ").Append(m.LineNumber)
                .Append(" M ").Append(m.NumericMask)
                .Append(" SR ").Append(m.StringRange)
                .Append(" SF ").Append((uint)m.StringFlags)
                .Append(" Q ").Append(m.Value.Q.ToString("x", CultureInfo.InvariantCulture))
                .Append(" D [");
            ReadOnlySpan<byte> bytes = m.Value.ReadBytes(0, Math.Min((int)m.ValueLength, MagicLimits.MaxStringBytes));
            foreach (byte b in bytes)
            {
                text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            }

            text.Append("] Dx ").Append(Hex(m.Description)).Append(' ').Append(Hex(m.MimeType))
                .Append(' ').Append(Hex(m.AppleType)).Append(' ').Append(Hex(m.Extensions))
                .Append(" C").Append(m.ContinuationLevel).Append('\n');
        }

        return text.ToString();
    }

    // The C side prints with printf("%02x") over a NUL-terminated char[]; the loop stops
    // at the first NUL, which is what makes the empty-description "\0<file>" fallback
    // print as "[]".
    private static string Hex(string value)
    {
        var sb = new StringBuilder("[");
        foreach (char c in value)
        {
            if (c == '\0')
            {
                break;
            }

            sb.Append(((byte)c).ToString("x2", CultureInfo.InvariantCulture));
        }

        return sb.Append(']').ToString();
    }
}
