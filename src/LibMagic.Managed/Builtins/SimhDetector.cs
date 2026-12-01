// Upstream: src/is_simh.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_is_simh(), simh_parse(), and getlen().

using System.Buffers.Binary;

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Builtins;

/// <summary>
/// Port of upstream <c>src/is_simh.c</c>: identifies SIMH magnetic tape image files
/// from little-endian 32-bit record length headers/trailers and tape marks.
/// </summary>
internal static class SimhDetector
{
    private const int MaxTapemarks = 10; // SIMH_TAPEMARKS (src/is_simh.c:58)

    /// <summary>
    /// Port of <c>file_is_simh()</c> (<c>src/is_simh.c:150-175</c>).
    /// Returns <c>1</c> if SIMH tape data matched, or <c>0</c> otherwise.
    /// </summary>
    public static int Detect(ReadOnlySpan<byte> input, SoftMagicEngine.MatchState state)
    {
        if ((state.Flags & (MagicFlags.Apple | MagicFlags.Extension)) != 0)
        {
            return 0;
        }

        if (!SimhParse(input))
        {
            return 0;
        }

        const string mimeType = "application/SIMH-tape-data";
        state.Metadata.MimeType ??= mimeType;

        MagicFlags mime = state.Flags & MagicFlags.Mime;
        if (mime == MagicFlags.MimeEncoding)
        {
            return 1;
        }

        state.Output.Append(mime != 0 ? mimeType : "SIMH tape data");
        return 1;
    }

    // Port of getlen() (src/is_simh.c:89-108).
    private static uint GetLength(ReadOnlySpan<byte> buf, ref long pos, out bool err)
    {
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(buf.Slice((int)pos, 4));
        pos += 4;

        if (n == uint.MaxValue)
        {
            err = false;
            return n;
        }

        // Bits 24..27 (1-indexed 25..28) must be zero (src/is_simh.c:101).
        err = (n & 0x00FFFFFFu) != (n & 0x0FFFFFFFu);
        n &= 0x00FFFFFFu;
        if ((n & 1u) != 0)
        {
            n++;
        }

        return n;
    }

    // Port of simh_parse() (src/is_simh.c:110-147).
    private static bool SimhParse(ReadOnlySpan<byte> buf)
    {
        long pos = 0;
        long len = buf.Length;
        int nt = 0;
        int nr = 0;

        while (len - pos >= 4)
        {
            uint nbytes = GetLength(buf, ref pos, out bool err);
            if (err)
            {
                return false;
            }

            if ((nt > 0 || nr > 0) && nbytes == uint.MaxValue)
            {
                // End of Medium after at least one record or tapemark.
                break;
            }

            if (nbytes == 0)
            {
                nt++;
                if (nt == MaxTapemarks)
                {
                    break;
                }

                continue;
            }

            // Data record: advance across even-padded payload and verify matching trailer length.
            if (nbytes > (ulong)(len - pos) || (len - (pos + nbytes)) < 4)
            {
                break;
            }

            pos += nbytes;
            uint cbytes = GetLength(buf, ref pos, out err);
            if (err || nbytes != cbytes)
            {
                return false;
            }

            nr++;
        }

        if (nr == 0)
        {
            return false;
        }

        return true;
    }
}
