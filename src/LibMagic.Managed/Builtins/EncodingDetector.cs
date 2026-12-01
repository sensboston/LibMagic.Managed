// Upstream: src/encoding.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_encoding(), looks_ascii(), looks_utf7(), looks_utf8_with_BOM(),
// file_looks_utf8(), looks_ucs32(), looks_ucs16(), looks_latin1(), looks_extended(),
// and from_ebcdic().

namespace LibMagic.Managed.Builtins;

/// <summary>
/// Result of <see cref="EncodingDetector.Detect"/> mirroring upstream <c>file_encoding()</c>.
/// </summary>
internal readonly record struct EncodingResult(
    bool LooksText,
    string Code,
    string MimeEncoding,
    string FileType,
    uint[]? UnicodeBuffer,
    int UnicodeLength);

/// <summary>
/// Byte-for-byte port of upstream <c>src/encoding.c</c>. Does not use
/// <see cref="System.Text.Encoding"/> heuristics for detection.
/// </summary>
internal static class EncodingDetector
{
    private const byte F = 0; // character never appears in text
    private const byte T = 1; // character appears in plain ASCII text
    private const byte I = 2; // character appears in ISO-8859 text
    private const byte X = 3; // character appears in non-ISO extended ASCII (Mac, IBM PC)

    // file_looks_utf8() return codes (src/encoding.c:309-313).
    private const int Utf8Invalid = -1;
    private const int Utf8Control = 0;
    private const int Utf8Ascii = 1;
    private const int Utf8MultiByte = 2;

    // first[] class encodings from src/encoding.c:318-327.
    private const byte Xx = 0xF1; // invalid: size 1
    private const byte As = 0xF0; // ASCII: size 1
    private const byte S1 = 0x02; // accept 0, size 2
    private const byte S2 = 0x13; // accept 1, size 3
    private const byte S3 = 0x03; // accept 0, size 3
    private const byte S4 = 0x23; // accept 2, size 3
    private const byte S5 = 0x34; // accept 3, size 4
    private const byte S6 = 0x04; // accept 0, size 4
    private const byte S7 = 0x44; // accept 4, size 4

    // text_chars[256] (src/encoding.c:246-266).
    private static readonly byte[] TextChars =
    [
        //                  BEL BS HT LF VT FF CR
        F, F, F, F, F, F, F, T, T, T, T, T, T, T, F, F, // 0x0X
        //                           SUB ESC
        F, F, F, F, F, F, F, F, F, F, T, T, F, F, F, F, // 0x1X
        T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, // 0x2X
        T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, // 0x3X
        T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, // 0x4X
        T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, // 0x5X
        T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, // 0x6X
        T, T, T, T, T, T, T, T, T, T, T, T, T, T, T, F, // 0x7X
        //            NEL
        X, X, X, X, X, T, X, X, X, X, X, X, X, X, X, X, // 0x8X
        X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, X, // 0x9X
        I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, // 0xAX
        I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, // 0xBX
        I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, // 0xCX
        I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, // 0xDX
        I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, // 0xEX
        I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, I, // 0xFX
    ];

    // ebcdic_to_ascii[256] (src/encoding.c:568-585).
    private static readonly byte[] EbcdicToAscii =
    [
          0,   1,   2,   3, 156,   9, 134, 127, 151, 141, 142,  11,  12,  13,  14,  15,
         16,  17,  18,  19, 157, 133,   8, 135,  24,  25, 146, 143,  28,  29,  30,  31,
        128, 129, 130, 131, 132,  10,  23,  27, 136, 137, 138, 139, 140,   5,   6,   7,
        144, 145,  22, 147, 148, 149, 150,   4, 152, 153, 154, 155,  20,  21, 158,  26,
        (byte)' ', 160, 161, 162, 163, 164, 165, 166, 167, 168, 213, (byte)'.', (byte)'<', (byte)'(', (byte)'+', (byte)'|',
        (byte)'&', 169, 170, 171, 172, 173, 174, 175, 176, 177, (byte)'!', (byte)'$', (byte)'*', (byte)')', (byte)';', (byte)'~',
        (byte)'-', (byte)'/', 178, 179, 180, 181, 182, 183, 184, 185, 203, (byte)',', (byte)'%', (byte)'_', (byte)'>', (byte)'?',
        186, 187, 188, 189, 190, 191, 192, 193, 194, (byte)'`', (byte)':', (byte)'#', (byte)'@', (byte)'\'', (byte)'=', (byte)'"',
        195, (byte)'a', (byte)'b', (byte)'c', (byte)'d', (byte)'e', (byte)'f', (byte)'g', (byte)'h', (byte)'i', 196, 197, 198, 199, 200, 201,
        202, (byte)'j', (byte)'k', (byte)'l', (byte)'m', (byte)'n', (byte)'o', (byte)'p', (byte)'q', (byte)'r', (byte)'^', 204, 205, 206, 207, 208,
        209, 229, (byte)'s', (byte)'t', (byte)'u', (byte)'v', (byte)'w', (byte)'x', (byte)'y', (byte)'z', 210, 211, 212, (byte)'[', 214, 215,
        216, 217, 218, 219, 220, 221, 222, 223, 224, 225, 226, 227, 228, (byte)']', 230, 231,
        (byte)'{', (byte)'A', (byte)'B', (byte)'C', (byte)'D', (byte)'E', (byte)'F', (byte)'G', (byte)'H', (byte)'I', 232, 233, 234, 235, 236, 237,
        (byte)'}', (byte)'J', (byte)'K', (byte)'L', (byte)'M', (byte)'N', (byte)'O', (byte)'P', (byte)'Q', (byte)'R', 238, 239, 240, 241, 242, 243,
        (byte)'\\', 159, (byte)'S', (byte)'T', (byte)'U', (byte)'V', (byte)'W', (byte)'X', (byte)'Y', (byte)'Z', 244, 245, 246, 247, 248, 249,
        (byte)'0', (byte)'1', (byte)'2', (byte)'3', (byte)'4', (byte)'5', (byte)'6', (byte)'7', (byte)'8', (byte)'9', 250, 251, 252, 253, 254, 255,
    ];

    /// <summary>
    /// Port of <c>file_encoding()</c> (<c>src/encoding.c:76-176</c>).
    /// </summary>
    public static EncodingResult Detect(ReadOnlySpan<byte> buffer, int encodingMax, bool decodeUnicode)
    {
        int nbytes = encodingMax <= 0 ? 0 : Math.Min(buffer.Length, encodingMax);
        ReadOnlySpan<byte> slice = buffer[..nbytes];

        uint[]? ubuf = decodeUnicode && nbytes > 0 ? new uint[nbytes + 1] : null;
        int ulen = 0;

        if (LooksAscii(slice, ubuf, out ulen))
        {
            if (LooksUtf7(slice) > 0)
            {
                ulen = 0;
                return new EncodingResult(true, "Unicode text, UTF-7", "utf-7", "text", ubuf, ulen);
            }

            return new EncodingResult(true, "ASCII", "us-ascii", "text", ubuf, ulen);
        }

        if (LooksUtf8WithBom(slice, ubuf, out ulen) > 0)
        {
            return new EncodingResult(true, "Unicode text, UTF-8 (with BOM)", "utf-8", "text", ubuf, ulen);
        }

        if (FileLooksUtf8(slice, ubuf, out ulen) > 1)
        {
            return new EncodingResult(true, "Unicode text, UTF-8", "utf-8", "text", ubuf, ulen);
        }

        int ucs32Type = LooksUcs32(slice, ubuf, out ulen);
        if (ucs32Type != 0)
        {
            return ucs32Type == 1
                ? new EncodingResult(true, "Unicode text, UTF-32, little-endian", "utf-32le", "text", ubuf, ulen)
                : new EncodingResult(true, "Unicode text, UTF-32, big-endian", "utf-32be", "text", ubuf, ulen);
        }

        int ucs16Type = LooksUcs16(slice, ubuf, out ulen);
        if (ucs16Type != 0)
        {
            return ucs16Type == 1
                ? new EncodingResult(true, "Unicode text, UTF-16, little-endian", "utf-16le", "text", ubuf, ulen)
                : new EncodingResult(true, "Unicode text, UTF-16, big-endian", "utf-16be", "text", ubuf, ulen);
        }

        if (LooksLatin1(slice, ubuf, out ulen))
        {
            return new EncodingResult(true, "ISO-8859", "iso-8859-1", "text", ubuf, ulen);
        }

        if (LooksExtended(slice, ubuf, out ulen))
        {
            return new EncodingResult(true, "Non-ISO extended-ASCII", "unknown-8bit", "text", ubuf, ulen);
        }

        byte[] ebcdicDecoded = new byte[nbytes];
        FromEbcdic(slice, ebcdicDecoded);

        if (LooksAscii(ebcdicDecoded, ubuf, out ulen))
        {
            return new EncodingResult(true, "EBCDIC", "ebcdic", "text", ubuf, ulen);
        }

        if (LooksLatin1(ebcdicDecoded, ubuf, out ulen))
        {
            return new EncodingResult(true, "International EBCDIC", "ebcdic", "text", ubuf, ulen);
        }

        return new EncodingResult(false, "unknown", "binary", "binary", null, 0);
    }

    private static bool LooksAscii(ReadOnlySpan<byte> buf, uint[]? ubuf, out int ulen)
    {
        ulen = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            byte t = TextChars[buf[i]];
            if (t != T)
            {
                return false;
            }

            if (ubuf is not null)
            {
                ubuf[ulen] = buf[i];
            }

            ulen++;
        }

        return true;
    }

    private static bool LooksLatin1(ReadOnlySpan<byte> buf, uint[]? ubuf, out int ulen)
    {
        ulen = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            byte t = TextChars[buf[i]];
            if (t != T && t != I)
            {
                return false;
            }

            if (ubuf is not null)
            {
                ubuf[ulen] = buf[i];
            }

            ulen++;
        }

        return true;
    }

    private static bool LooksExtended(ReadOnlySpan<byte> buf, uint[]? ubuf, out int ulen)
    {
        ulen = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            byte t = TextChars[buf[i]];
            if (t != T && t != I && t != X)
            {
                return false;
            }

            if (ubuf is not null)
            {
                ubuf[ulen] = buf[i];
            }

            ulen++;
        }

        return true;
    }

    private static int LooksUtf7(ReadOnlySpan<byte> buf)
    {
        if (buf.Length > 4 && buf[0] == (byte)'+' && buf[1] == (byte)'/' && buf[2] == (byte)'v')
        {
            return buf[3] switch
            {
                (byte)'8' or (byte)'9' or (byte)'+' or (byte)'/' => 1,
                _ => -1,
            };
        }

        return -1;
    }

    private static int LooksUtf8WithBom(ReadOnlySpan<byte> buf, uint[]? ubuf, out int ulen)
    {
        if (buf.Length > 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF)
        {
            return FileLooksUtf8(buf[3..], ubuf, out ulen);
        }

        ulen = 0;
        return -1;
    }

    private static int FileLooksUtf8(ReadOnlySpan<byte> buf, uint[]? ubuf, out int ulen)
    {
        ulen = 0;
        bool gotOne = false;
        bool ctrl = false;

        for (int i = 0; i < buf.Length; i++)
        {
            byte b = buf[i];
            if ((b & 0x80) == 0)
            {
                if (TextChars[b] != T)
                {
                    ctrl = true;
                }

                if (ubuf is not null)
                {
                    ubuf[ulen] = b;
                }

                ulen++;
            }
            else if ((b & 0x40) == 0)
            {
                return Utf8Invalid;
            }
            else
            {
                byte x = FirstByteClass(b);
                if (x == Xx)
                {
                    return Utf8Invalid;
                }

                uint c;
                int following;
                if ((b & 0x20) == 0)
                {
                    c = (uint)(b & 0x1F);
                    following = 1;
                }
                else if ((b & 0x10) == 0)
                {
                    c = (uint)(b & 0x0F);
                    following = 2;
                }
                else if ((b & 0x08) == 0)
                {
                    c = (uint)(b & 0x07);
                    following = 3;
                }
                else if ((b & 0x04) == 0)
                {
                    c = (uint)(b & 0x03);
                    following = 4;
                }
                else if ((b & 0x02) == 0)
                {
                    c = (uint)(b & 0x01);
                    following = 5;
                }
                else
                {
                    return Utf8Invalid;
                }

                (byte lo, byte hi) = AcceptRange(x >> 4);
                for (int n = 0; n < following; n++)
                {
                    i++;
                    if (i >= buf.Length)
                    {
                        return ctrl ? Utf8Control : (gotOne ? Utf8MultiByte : Utf8Ascii);
                    }

                    byte next = buf[i];
                    if (n == 0 && (next < lo || next > hi))
                    {
                        return Utf8Invalid;
                    }

                    if ((next & 0x80) == 0 || (next & 0x40) != 0)
                    {
                        return Utf8Invalid;
                    }

                    c = (c << 6) + (uint)(next & 0x3F);
                }

                if (ubuf is not null)
                {
                    ubuf[ulen] = c;
                }

                ulen++;
                gotOne = true;
            }
        }

        return ctrl ? Utf8Control : (gotOne ? Utf8MultiByte : Utf8Ascii);
    }

    private static int LooksUcs16(ReadOnlySpan<byte> bf, uint[]? ubf, out int ulen)
    {
        ulen = 0;
        if (bf.Length < 2)
        {
            return 0;
        }

        int bigend;
        if (bf[0] == 0xFF && bf[1] == 0xFE)
        {
            bigend = 0;
        }
        else if (bf[0] == 0xFE && bf[1] == 0xFF)
        {
            bigend = 1;
        }
        else
        {
            return 0;
        }

        uint hi = 0;
        for (int i = 2; i + 1 < bf.Length; i += 2)
        {
            uint uc = bigend != 0
                ? ((uint)bf[i + 1] | ((uint)bf[i] << 8))
                : ((uint)bf[i] | ((uint)bf[i + 1] << 8));

            uc &= 0xFFFF;
            if (uc is 0xFFFE or 0xFFFF || (uc >= 0xFDD0 && uc <= 0xFDEF))
            {
                return 0;
            }

            if (hi != 0)
            {
                if (uc < 0xDC00 || uc > 0xDFFF)
                {
                    return 0;
                }

                uc = 0x10000 + 0x400 * (hi - 1) + (uc - 0xDC00);
                hi = 0;
            }

            if (uc < 128 && TextChars[(int)uc] != T)
            {
                return 0;
            }

            if (ubf is not null)
            {
                ubf[ulen] = uc;
            }

            ulen++;
            if (uc >= 0xD800 && uc <= 0xDBFF)
            {
                hi = uc - 0xD800 + 1;
            }

            if (uc >= 0xDC00 && uc <= 0xDFFF)
            {
                return 0;
            }
        }

        return 1 + bigend;
    }

    private static int LooksUcs32(ReadOnlySpan<byte> bf, uint[]? ubf, out int ulen)
    {
        ulen = 0;
        if (bf.Length < 4)
        {
            return 0;
        }

        int bigend;
        if (bf[0] == 0xFF && bf[1] == 0xFE && bf[2] == 0 && bf[3] == 0)
        {
            bigend = 0;
        }
        else if (bf[0] == 0 && bf[1] == 0 && bf[2] == 0xFE && bf[3] == 0xFF)
        {
            bigend = 1;
        }
        else
        {
            return 0;
        }

        for (int i = 4; i + 3 < bf.Length; i += 4)
        {
            uint uc = bigend != 0
                ? ((uint)bf[i + 3] | ((uint)bf[i + 2] << 8) | ((uint)bf[i + 1] << 16) | ((uint)bf[i] << 24))
                : ((uint)bf[i] | ((uint)bf[i + 1] << 8) | ((uint)bf[i + 2] << 16) | ((uint)bf[i + 3] << 24));

            if (ubf is not null)
            {
                ubf[ulen] = uc;
            }

            ulen++;
            if (uc == 0xFFFE)
            {
                return 0;
            }

            if (uc < 128 && TextChars[(int)uc] != T)
            {
                return 0;
            }
        }

        return 1 + bigend;
    }

    private static void FromEbcdic(ReadOnlySpan<byte> buf, Span<byte> output)
    {
        for (int i = 0; i < buf.Length; i++)
        {
            output[i] = EbcdicToAscii[buf[i]];
        }
    }

    private static byte FirstByteClass(byte b)
    {
        if (b < 0x80)
        {
            return As;
        }

        if (b < 0xC2)
        {
            return Xx;
        }

        if (b < 0xE0)
        {
            return S1;
        }

        return b switch
        {
            0xE0 => S2,
            0xED => S4,
            < 0xF0 => S3,
            0xF0 => S5,
            < 0xF4 => S6,
            0xF4 => S7,
            _ => Xx,
        };
    }

    private static (byte Lo, byte Hi) AcceptRange(int index) => index switch
    {
        1 => (0xA0, 0xBF),
        2 => (0x80, 0x9F),
        3 => (0x90, 0xBF),
        4 => (0x80, 0x8F),
        _ => (0x80, 0xBF),
    };
}
