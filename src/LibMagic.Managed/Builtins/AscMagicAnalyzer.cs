// Upstream: src/ascmagic.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_ascmagic(), file_ascmagic_with_encoding(), trim_nuls(), encode_utf8(),
// and file_replace() text-suffix adjustment.

using System.Globalization;

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Builtins;

/// <summary>
/// Port of upstream <c>src/ascmagic.c</c>: determines text properties (line terminators,
/// long lines, escape sequences, overstriking) and evaluates <c>TEXTTEST</c> soft-magic
/// rules on the UTF-8 re-encoded representation.
/// </summary>
internal static class AscMagicAnalyzer
{
    private const int MaxLineLength = 300; // MAXLINELEN (src/ascmagic.c:48)

    /// <summary>
    /// Port of <c>file_ascmagic()</c> (<c>src/ascmagic.c:69-97</c>).
    /// Returns <c>1</c> if text was identified, <c>0</c> if not text, or <c>-1</c> on error.
    /// </summary>
    public static int Analyze(
        SoftMagicEngine softMagic,
        ReadOnlySpan<byte> input,
        int encodingMax,
        bool looksText,
        SoftMagicEngine.MatchState state)
    {
        int trimmedLen = TrimNuls(input);
        // Avoid trimming at an odd byte if the original buffer was evenly sized;
        // this avoids losing the last character on UTF-16 LE text (src/ascmagic.c:83-88).
        if ((trimmedLen & 1) != 0 && (input.Length & 1) == 0)
        {
            trimmedLen++;
        }

        ReadOnlySpan<byte> bb = input[..trimmedLen];
        EncodingResult encoding = EncodingDetector.Detect(bb, encodingMax, decodeUnicode: true);
        if (!encoding.LooksText)
        {
            return 0;
        }

        return AnalyzeWithEncoding(softMagic, bb, encoding, looksText, state);
    }

    // Port of file_ascmagic_with_encoding() (src/ascmagic.c:99-297).
    private static int AnalyzeWithEncoding(
        SoftMagicEngine softMagic,
        ReadOnlySpan<byte> bb,
        EncodingResult encoding,
        bool looksText,
        SoftMagicEngine.MatchState state)
    {
        int nbytes = TrimNuls(bb);
        if (nbytes <= 1)
        {
            return 0;
        }

        int rv = -1;
        bool needSeparator = false;
        int ulen = encoding.UnicodeLength;
        uint[]? ubuf = encoding.UnicodeBuffer;

        if (ulen > 0 && ubuf is not null && (state.Flags & MagicFlags.NoCheckSoft) == 0)
        {
            if (!TryEncodeUtf8(ubuf.AsSpan(0, ulen), out byte[] utf8Bytes))
            {
                return 0;
            }

            var utf8Buffer = new InputBuffer(utf8Bytes);
            int softResult = softMagic.FileSoftMagic(utf8Buffer, RuleFlags.TextTest, looksText, state);
            if (softResult == -1)
            {
                return -1;
            }

            if (softResult == 0)
            {
                rv = -1;
            }
            else
            {
                rv = softResult;
                needSeparator = true;
            }

            if ((state.Flags & (MagicFlags.Apple | MagicFlags.Extension)) != 0)
            {
                return rv == -1 ? 0 : 1;
            }
        }

        if ((state.Flags & (MagicFlags.Apple | MagicFlags.Extension)) != 0)
        {
            return 0;
        }

        int nCrlf = 0;
        int nLf = 0;
        int nCr = 0;
        int nNel = 0;
        bool seenCr = false;
        int lastLineEnd = -1;
        int hasLongLines = 0;
        bool hasEscapes = false;
        bool hasBackspace = false;

        if (ubuf is not null)
        {
            for (int i = 0; i < ulen; i++)
            {
                uint ch = ubuf[i];
                if (ch == '\n')
                {
                    if (seenCr)
                    {
                        nCrlf++;
                    }
                    else
                    {
                        nLf++;
                    }

                    lastLineEnd = i;
                }
                else if (seenCr)
                {
                    nCr++;
                }

                seenCr = ch == '\r';
                if (seenCr)
                {
                    lastLineEnd = i;
                }

                if (ch == 0x85)
                {
                    nNel++;
                    lastLineEnd = i;
                }

                // If this line is longer than MAXLINELEN, record its longest seen length.
                if (i > lastLineEnd + MaxLineLength)
                {
                    int ll = i - lastLineEnd;
                    if (ll > hasLongLines)
                    {
                        hasLongLines = ll;
                    }
                }

                if (ch == 0x1B)
                {
                    hasEscapes = true;
                }

                if (ch == 0x08)
                {
                    hasBackspace = true;
                }
            }
        }

        if (seenCr && nCr == 0 && nCrlf == 0)
        {
            nCr++;
        }

        if (string.Equals(encoding.FileType, "binary", StringComparison.Ordinal))
        {
            return 0;
        }

        int len = state.Output.Length;
        MagicFlags mime = state.Flags & MagicFlags.Mime;
        if (mime != 0)
        {
            if ((mime & MagicFlags.MimeType) != 0)
            {
                if (len != 0)
                {
                    if ((state.Flags & MagicFlags.Continue) == 0)
                    {
                        state.Metadata.MimeType ??= "text/plain";
                        return 1;
                    }

                    if (needSeparator)
                    {
                        state.Output.Append("\n- ");
                    }
                }

                state.Output.Append("text/plain");
            }

            state.Metadata.MimeType ??= "text/plain";
            return 1;
        }

        bool executable = false;
        if (len != 0)
        {
            if (!state.Output.ReplaceTrailing(" text", ", "))
            {
                if (state.Output.ReplaceTrailing(" text executable", ", "))
                {
                    executable = true;
                }
                else
                {
                    state.Output.Append(", ");
                }
            }
        }

        state.Output.Append(encoding.Code);
        state.Output.Append(" ");
        state.Output.Append(encoding.FileType);

        if (executable)
        {
            state.Output.Append(" executable");
        }

        if (hasLongLines > 0)
        {
            state.Output.Append(string.Create(
                CultureInfo.InvariantCulture,
                $", with very long lines ({hasLongLines})"));
        }

        // Only report line terminators if one other than LF is present, or none at all.
        if ((nCrlf == 0 && nCr == 0 && nNel == 0 && nLf == 0) ||
            (nCrlf != 0 || nCr != 0 || nNel != 0))
        {
            state.Output.Append(", with");

            if (nCrlf == 0 && nCr == 0 && nNel == 0 && nLf == 0)
            {
                state.Output.Append(" no");
            }
            else
            {
                if (nCrlf != 0)
                {
                    state.Output.Append(" CRLF");
                    if (nCr != 0 || nLf != 0 || nNel != 0)
                    {
                        state.Output.Append(",");
                    }
                }

                if (nCr != 0)
                {
                    state.Output.Append(" CR");
                    if (nLf != 0 || nNel != 0)
                    {
                        state.Output.Append(",");
                    }
                }

                if (nLf != 0)
                {
                    state.Output.Append(" LF");
                    if (nNel != 0)
                    {
                        state.Output.Append(",");
                    }
                }

                if (nNel != 0)
                {
                    state.Output.Append(" NEL");
                }
            }

            state.Output.Append(" line terminators");
        }

        if (hasEscapes)
        {
            state.Output.Append(", with escape sequences");
        }

        if (hasBackspace)
        {
            state.Output.Append(", with overstriking");
        }

        state.Metadata.MimeType ??= "text/plain";
        return 1;
    }

    // Undo NUL padding while keeping at least one byte (src/ascmagic.c:62-67).
    private static int TrimNuls(ReadOnlySpan<byte> buf)
    {
        int nbytes = buf.Length;
        while (nbytes > 1 && buf[nbytes - 1] == 0)
        {
            nbytes--;
        }

        return nbytes;
    }

    // Port of encode_utf8() (src/ascmagic.c:302-360), preserving 1..6 byte sequences
    // up to 0x7FFFFFFF and returning false if any code point exceeds 0x7FFFFFFF.
    private static bool TryEncodeUtf8(ReadOnlySpan<uint> ubuf, out byte[] utf8Bytes)
    {
        long totalBytes = 0;
        for (int i = 0; i < ubuf.Length; i++)
        {
            uint ch = ubuf[i];
            if (ch <= 0x7F)
            {
                totalBytes += 1;
            }
            else if (ch <= 0x7FF)
            {
                totalBytes += 2;
            }
            else if (ch <= 0xFFFF)
            {
                totalBytes += 3;
            }
            else if (ch <= 0x1FFFFF)
            {
                totalBytes += 4;
            }
            else if (ch <= 0x3FFFFFF)
            {
                totalBytes += 5;
            }
            else if (ch <= 0x7FFFFFFF)
            {
                totalBytes += 6;
            }
            else
            {
                utf8Bytes = Array.Empty<byte>();
                return false;
            }
        }

        if (totalBytes > int.MaxValue)
        {
            utf8Bytes = Array.Empty<byte>();
            return false;
        }

        byte[] buffer = new byte[(int)totalBytes];
        int pos = 0;

        for (int i = 0; i < ubuf.Length; i++)
        {
            uint ch = ubuf[i];
            if (ch <= 0x7F)
            {
                buffer[pos++] = (byte)ch;
            }
            else if (ch <= 0x7FF)
            {
                buffer[pos++] = (byte)((ch >> 6) + 0xC0);
                buffer[pos++] = (byte)((ch & 0x3F) + 0x80);
            }
            else if (ch <= 0xFFFF)
            {
                buffer[pos++] = (byte)((ch >> 12) + 0xE0);
                buffer[pos++] = (byte)(((ch >> 6) & 0x3F) + 0x80);
                buffer[pos++] = (byte)((ch & 0x3F) + 0x80);
            }
            else if (ch <= 0x1FFFFF)
            {
                buffer[pos++] = (byte)((ch >> 18) + 0xF0);
                buffer[pos++] = (byte)(((ch >> 12) & 0x3F) + 0x80);
                buffer[pos++] = (byte)(((ch >> 6) & 0x3F) + 0x80);
                buffer[pos++] = (byte)((ch & 0x3F) + 0x80);
            }
            else if (ch <= 0x3FFFFFF)
            {
                buffer[pos++] = (byte)((ch >> 24) + 0xF8);
                buffer[pos++] = (byte)(((ch >> 18) & 0x3F) + 0x80);
                buffer[pos++] = (byte)(((ch >> 12) & 0x3F) + 0x80);
                buffer[pos++] = (byte)(((ch >> 6) & 0x3F) + 0x80);
                buffer[pos++] = (byte)((ch & 0x3F) + 0x80);
            }
            else
            {
                buffer[pos++] = (byte)((ch >> 30) + 0xFC);
                buffer[pos++] = (byte)(((ch >> 24) & 0x3F) + 0x80);
                buffer[pos++] = (byte)(((ch >> 18) & 0x3F) + 0x80);
                buffer[pos++] = (byte)(((ch >> 12) & 0x3F) + 0x80);
                buffer[pos++] = (byte)(((ch >> 6) & 0x3F) + 0x80);
                buffer[pos++] = (byte)((ch & 0x3F) + 0x80);
            }
        }

        utf8Bytes = buffer;
        return true;
    }
}
