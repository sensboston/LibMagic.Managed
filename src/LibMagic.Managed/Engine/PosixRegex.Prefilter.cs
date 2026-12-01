// Negative-only filter for the language of the validated byte ERE. Never use a .NET
// match end: ordered .NET matches and POSIX leftmost-longest spans can differ.
using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LibMagic.Managed.Engine;

internal sealed partial class PosixRegex
{
    private static Lazy<Regex?>? CreatePrefilter(ReadOnlySpan<byte> pattern, bool ignoreCase)
    {
        // This cache belongs to the database, not an individual Magic instance. The
        // warm throughput win can cost tens of MiB per exercised database; opt in
        // before loading it. The default builds no extra patterns, lazies or Regexes.
        if (!AppContext.TryGetSwitch("LibMagic.Managed.UseStandardRegexPrefilter", out bool enabled) || !enabled)
        {
            return null;
        }
        // Keep only the short unescaped pattern, not a second AST for every unused rule.
        byte[] bytes = pattern.ToArray();
        return new Lazy<Regex?>(() =>
        {
            var parser = new EreParser(bytes, ignoreCase);
            if (!parser.TryParse(out AstNode? root) || root is null) { return null; }
            try
            {
                return new Regex(ToStandardPattern(root), RegexOptions.NonBacktracking | RegexOptions.Multiline |
                    RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, Regex.InfiniteMatchTimeout);
            }
            catch (NotSupportedException) { return null; } // e.g. the runtime's symbolic graph-size cap
            catch (RegexParseException) { return null; } // the byte program, not this filter, defines validity
        });
    }

    // Caller has already truncated at the first NUL. Each byte must widen to exactly
    // one char, including 0x80..0xff; UTF-8 and Unicode case folding change the language.
    private static bool MayMatch(Regex filter, ReadOnlySpan<byte> input)
    {
        char[]? rented = null;
        Span<char> chars = input.Length <= 256 ? stackalloc char[input.Length] :
            (rented = ArrayPool<char>.Shared.Rent(input.Length)).AsSpan(0, input.Length);
        try
        {
            Encoding.Latin1.GetChars(input, chars);
            return filter.IsMatch(chars);
        }
        finally
        {
            if (rented is not null)
            {
                chars.Clear(); // Do not return file contents to the shared pool.
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    // Emit a regular language, not Magdir spelling or .NET shorthands. The parser has
    // already folded ASCII case, expanded POSIX classes, and removed LF from negations.
    private static string ToStandardPattern(AstNode root)
    {
        var pattern = new StringBuilder();
        WriteNode(root, pattern);
        return pattern.ToString();
    }

    private static void WriteNode(AstNode node, StringBuilder target)
    {
        switch (node.Kind)
        {
            case AstKind.Empty: target.Append("(?:)"); break;
            case AstKind.Bol: target.Append('^'); break;
            case AstKind.Eol: target.Append('$'); break;
            case AstKind.AnyNotNewline: target.Append('.'); break;
            case AstKind.Literal: Hex(target, node.Literal); break;
            case AstKind.Class:
                target.Append('[');
                bool empty = true;
                for (int i = 0; i < 256; i++)
                {
                    if (!node.CharClass!.Contains((byte)i)) { continue; }
                    empty = false;
                    int first = i;
                    while (i < 255 && node.CharClass.Contains((byte)(i + 1))) { i++; }
                    Hex(target, first);
                    if (first != i) { Hex(target.Append('-'), i); }
                }
                if (empty) { Hex(target, 256); } // cannot occur in Latin-1
                target.Append(']');
                break;
            case AstKind.Sequence:
                foreach (var child in node.Children!) { WriteNode(child, target); }
                break;
            case AstKind.Alternation:
                target.Append("(?:");
                for (int i = 0; i < node.Children!.Count; i++)
                {
                    if (i != 0) { target.Append('|'); }
                    WriteNode(node.Children[i], target);
                }
                target.Append(')');
                break;
            case AstKind.Repeat:
                target.Append("(?:");
                WriteNode(node.Child!, target);
                target.Append("){").Append(node.MinRepeat.ToString(CultureInfo.InvariantCulture));
                if (node.MinRepeat != node.MaxRepeat)
                {
                    target.Append(',');
                    if (node.MaxRepeat >= 0) { target.Append(node.MaxRepeat.ToString(CultureInfo.InvariantCulture)); }
                }
                target.Append('}');
                break;
            default: throw new InvalidOperationException("Unknown ERE node");
        }
    }

    private static void Hex(StringBuilder target, int code) =>
        target.Append("\\u").Append(code.ToString("X4", CultureInfo.InvariantCulture));
}
