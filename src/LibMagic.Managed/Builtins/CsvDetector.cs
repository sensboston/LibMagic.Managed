// Upstream: src/is_csv.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_is_csv(), csv_parse(), and eatquote().

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Builtins;

/// <summary>
/// Port of upstream <c>src/is_csv.c</c>: detects RFC-4180/RFC-7111 comma-separated value
/// text files matching upstream line-limit (<c>CSV_LINES = 10</c>) and quote-eating rules.
/// </summary>
internal static class CsvDetector
{
    private const int CsvLines = 10; // CSV_LINES (src/is_csv.c:55)

    /// <summary>
    /// Port of <c>file_is_csv()</c> (<c>src/is_csv.c:116-143</c>).
    /// Returns <c>1</c> if CSV matched, or <c>0</c> otherwise.
    /// </summary>
    public static int Detect(
        ReadOnlySpan<byte> input,
        bool looksText,
        string? code,
        SoftMagicEngine.MatchState state)
    {
        if (!looksText)
        {
            return 0;
        }

        if ((state.Flags & (MagicFlags.Apple | MagicFlags.Extension)) != 0)
        {
            return 0;
        }

        if (!CsvParse(input))
        {
            return 0;
        }

        const string mimeType = "text/csv";
        state.Metadata.MimeType ??= mimeType;

        MagicFlags mime = state.Flags & MagicFlags.Mime;
        if (mime == MagicFlags.MimeEncoding)
        {
            return 1;
        }

        if (mime != 0)
        {
            state.Output.Append(mimeType);
            return 1;
        }

        state.Output.Append("CSV ");
        if (!string.IsNullOrEmpty(code))
        {
            state.Output.Append(code);
            state.Output.Append(" ");
        }

        state.Output.Append("text");
        return 1;
    }

    // Port of eatquote() (src/is_csv.c:60-81).
    private static int EatQuote(ReadOnlySpan<byte> buf, int pos)
    {
        bool quote = false;

        while (pos < buf.Length)
        {
            byte c = buf[pos++];
            if (c != (byte)'"')
            {
                if (quote)
                {
                    return pos - 1;
                }

                continue;
            }

            if (quote)
            {
                // "" escapes a quote inside a quoted field.
                quote = false;
                continue;
            }

            quote = true;
        }

        return buf.Length;
    }

    // Port of csv_parse() (src/is_csv.c:83-113).
    private static bool CsvParse(ReadOnlySpan<byte> buf)
    {
        int nf = 0;
        int tf = 0;
        int nl = 0;
        int pos = 0;

        while (pos < buf.Length)
        {
            switch (buf[pos++])
            {
                case (byte)'"':
                    pos = EatQuote(buf, pos);
                    break;
                case (byte)',':
                    nf++;
                    break;
                case (byte)'\n':
                    nl++;
                    if (nl == CsvLines)
                    {
                        return tf > 1 && tf == nf;
                    }

                    if (tf == 0)
                    {
                        if (nf == 0)
                        {
                            return false;
                        }

                        tf = nf;
                    }
                    else if (tf != nf)
                    {
                        return false;
                    }

                    nf = 0;
                    break;
                default:
                    break;
            }
        }

        return tf >= 1 && nl >= 2;
    }
}
