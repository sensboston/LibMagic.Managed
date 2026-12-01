// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of mcopy() (src/softmagic.c:1378-1520) plus the "Verify we have enough
// data to match magic type" offset_oob() switch from mget() (src/softmagic.c:1888-1952).
// Line numbers in comments refer to src/softmagic.c at tag FILE5_48.

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Extracts the raw bytes a rule compares against from the input buffer
/// (<c>mcopy()</c>) and verifies that the rule's type fits in the remaining
/// buffer (the bounds check switch in <c>mget()</c>).
/// </summary>
internal static class ValueExtractor
{
    /// <summary>
    /// Checks whether reading <paramref name="rule"/>'s type at <paramref name="offset"/>
    /// in a buffer of <paramref name="bufferLength"/> bytes is out of bounds.
    /// Port of the switch in <c>mget()</c> (src/softmagic.c:1888-1952).
    /// Types absent from that switch use the safely zero-padded mcopy value,
    /// including quad/date, MS-DOS date/time and 16-bit string types.
    /// </summary>
    /// <returns><see langword="true"/> when the rule must not be evaluated (no match).</returns>
    public static bool IsOutOfBounds(MagicRule rule, long bufferLength, long offset)
    {
        ArgumentNullException.ThrowIfNull(rule);

        switch (rule.Type)
        {
            // case FILE_BYTE (src/softmagic.c:1891-1894)
            case MagicFileType.Byte:
                return InputBuffer.OffsetOutOfBounds(bufferLength, offset, 1);

            // case FILE_SHORT, FILE_BESHORT, FILE_LESHORT
            case MagicFileType.Short:
            case MagicFileType.BeShort:
            case MagicFileType.LeShort:
                return InputBuffer.OffsetOutOfBounds(bufferLength, offset, 2);

            // case FILE_LONG .. FILE_MELDATE, FILE_FLOAT .. FILE_LEFLOAT
            // (src/softmagic.c:1903-1920)
            case MagicFileType.Long:
            case MagicFileType.BeLong:
            case MagicFileType.LeLong:
            case MagicFileType.MeLong:
            case MagicFileType.Date:
            case MagicFileType.BeDate:
            case MagicFileType.LeDate:
            case MagicFileType.MeDate:
            case MagicFileType.LDate:
            case MagicFileType.BeLDate:
            case MagicFileType.LeLDate:
            case MagicFileType.MeLDate:
            case MagicFileType.Float:
            case MagicFileType.BeFloat:
            case MagicFileType.LeFloat:
                return InputBuffer.OffsetOutOfBounds(bufferLength, offset, 4);

            // case FILE_DOUBLE, FILE_BEDOUBLE, FILE_LEDOUBLE
            case MagicFileType.Double:
            case MagicFileType.BeDouble:
            case MagicFileType.LeDouble:
                return InputBuffer.OffsetOutOfBounds(bufferLength, offset, 8);

            // case FILE_LEGUID, FILE_BEGUID, FILE_GUID (src/softmagic.c:1929-1934)
            case MagicFileType.LeGuid:
            case MagicFileType.BeGuid:
            case MagicFileType.Guid:
                return InputBuffer.OffsetOutOfBounds(bufferLength, offset, 16);

            // FILE_STRING, FILE_PSTRING, FILE_SEARCH, FILE_OCTAL check vallen,
            // not the length prefix or the size of the zero-padded union.
            case MagicFileType.PString:
            case MagicFileType.String:
            case MagicFileType.Search:
            case MagicFileType.Octal:
                return InputBuffer.OffsetOutOfBounds(bufferLength, offset, rule.ValueLength);

            // case FILE_REGEX (src/softmagic.c:1944-1947): nbytes < offset bails out.
            case MagicFileType.Regex:
                return offset < 0 || offset > bufferLength;

            default:
                return false;
        }
    }

    /// <summary>
    /// Copies the raw bytes of <paramref name="rule"/> out of <paramref name="buffer"/>
    /// into <paramref name="target"/>, zero padding the union when the buffer is short.
    /// Port of <c>mcopy()</c> (src/softmagic.c:1378-1520).
    ///
    /// The copy length is <c>sizeof(union VALUETYPE)</c> (128 bytes), not the type width:
    /// a truncated buffer zero-pads the tail (src/softmagic.c:1499-1519). An offset past
    /// the end of the buffer clears the union without reading; <c>FILE_OFFSET</c> is handled
    /// before that check because <c>mcopy()</c> stores the offset itself instead of
    /// file bytes (src/softmagic.c:1490-1497). When <paramref name="indir"/> is
    /// <see langword="true"/> (the initial <c>mcopy()</c> for an <c>INDIR</c> rule), the
    /// <c>if (indir == 0)</c> special paths (<c>FILE_BESTRING16</c>/<c>FILE_LESTRING16</c>
    /// unpacking and <c>FILE_STRING</c>/<c>FILE_PSTRING</c> <c>str_range</c> clamp) are skipped
    /// so the raw indirect pointer bytes are copied verbatim (src/softmagic.c:1386-1486).
    /// </summary>
    public static void Extract(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint offset,
        ExtractedValue target,
        bool indir = false)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(target);

        // size = sizeof(*p) (src/softmagic.c:1379); only the if (indir == 0) switch
        // handles FILE_BESTRING16/FILE_LESTRING16 or shrinks size for FILE_STRING/FILE_PSTRING.
        int size = ExtractedValue.MaxBytes;
        if (!indir)
        {
            // case FILE_BESTRING16 / FILE_LESTRING16 (src/softmagic.c:1448-1477):
            // runs inside if (indir == 0); when offset >= nbytes, upstream breaks out
            // of the switch and zero-fills p at lines 1495-1498.
            if (rule.Type is MagicFileType.BeString16 or MagicFileType.LeString16)
            {
                ExtractString16(rule.Type, buffer, offset, target);
                return;
            }

            if (rule.Type is MagicFileType.String or MagicFileType.PString &&
                rule.StringRange != 0 && rule.StringRange < ExtractedValue.MaxBytes)
            {
                size = (int)rule.StringRange;
            }
        }

        // FILE_OFFSET: memset(p, '\0', sizeof(*p)); p->q = offset; return 0
        // (src/softmagic.c:1490-1493), outside if (indir == 0). q is uint32_t zero-extended.
        if (rule.Type == MagicFileType.Offset)
        {
            target.Clear();
            target.Q = offset;
            return;
        }

        // if (offset >= nbytes) { memset(p, '\0', sizeof(*p)); return 0; }
        // (src/softmagic.c:1495-1498).
        if (offset >= (ulong)buffer.Length)
        {
            target.Clear();
            return;
        }

        int available = buffer.Length - (int)offset;
        int count = Math.Min(available, size);

        // memcpy(p, s + offset, nbytes); the tail is zero filled below
        // (src/softmagic.c:1499-1516)
        target.Clear();
        target.WriteBytes(buffer.Slice((int)offset, count), 0);
    }

    // case FILE_BESTRING16 / FILE_LESTRING16 (src/softmagic.c:1448-1477).
    private static void ExtractString16(MagicFileType type, ReadOnlySpan<byte> s, uint offset, ExtractedValue target)
    {
        target.Clear();

        // if (offset >= nbytes) break; (src/softmagic.c:1457-1459), falling through to
        // memset(p, '\0', sizeof(*p)) at lines 1495-1498.
        if (offset >= (ulong)s.Length)
        {
            return;
        }

        const int edst = ExtractedValue.MaxBytes - 1; // &p->s[sizeof(p->s) - 1]
        int esrc = s.Length;
        int src = (int)offset; // const unsigned char *src = s + offset;
        int dst = 0;

        if (type == MagicFileType.BeString16)
        {
            src++; // if (type == FILE_BESTRING16) src++;
        }

        for (; src < esrc; src += 2, dst++)
        {
            byte b = s[src];
            if (dst < edst)
            {
                target.WriteBytes([b], dst);
            }
            else
            {
                break;
            }

            if (b == 0)
            {
                // The paired byte decides whether the NUL is a separator: for
                // FILE_BESTRING16 the high byte (src - 1), for FILE_LESTRING16 the low
                // byte (src + 1), each only when it is not NUL itself.
                bool separated = type == MagicFileType.BeString16
                    ? s[src - 1] != 0
                    : src + 1 < esrc && s[src + 1] != 0;
                if (separated)
                {
                    target.WriteBytes([(byte)' '], dst);
                }
            }
        }

        // *edst = '\0'; *dst = '\0'; (src/softmagic.c:1475-1476). dst only reaches edst
        // when the loop broke there, so both stores are in range.
        target.WriteBytes([0], edst);
        target.WriteBytes([0], dst);
    }
}
