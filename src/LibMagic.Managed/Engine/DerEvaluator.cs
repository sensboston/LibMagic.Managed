// Upstream: src/der.c, src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of gettag() (src/der.c:149-170), getlength() (src/der.c:182-222),
// der_tag() (src/der.c:225-232), der_data() (src/der.c:236-261),
// der_offs() (src/der.c:264-300), and der_cmp() (src/der.c:303-381), together with
// moffset() case FILE_DER (src/softmagic.c:979-990) and magiccheck() case FILE_DER
// (src/softmagic.c:2434-2443).
//
// Untrusted-input hardening vs C FILE5_48:
// - gettag(): guards base-128 multi-byte tag accumulation against uint32 wraparound
//   (returning DER_BAD instead of wrapping around to a low universal tag).
// - getlength(): checks multi-byte length accumulation inside the byte loop so >4 length
//   octets cannot overflow 64-bit size_t before the UINT32_MAX / buffer bound check.
// - der_offs(): rejects empty search windows (s_len == 0) instead of falling back to nbytes
//   past EOF, and uses 64-bit arithmetic before checking buffer bounds so offs + tlen
//   cannot wrap uint32/int32.
// - der_cmp(): pre-populates the 128-byte scratch buffer with the tag name (matching C's
//   shared stack buf[128] deterministically without uninitialized bytes when tlen == 0)
//   and validates offs + tlen <= b.Length before slicing payload bytes.

using System.Globalization;
using System.Text;

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Evaluates <c>FILE_DER</c> ASN.1 DER tag/length/value rules and computes nested and sibling
/// continuation offsets.
/// </summary>
internal static class DerEvaluator
{
    private const uint DerBad = uint.MaxValue;

    private const uint DerTagUtf8String = 0x0C;
    private const uint DerTagPrintableString = 0x13;
    private const uint DerTagIa5String = 0x16;
    private const uint DerTagUtcTime = 0x17;

    private const int ScratchBufferSize = ExtractedValue.MaxBytes; // sizeof(buf) == 128 (src/der.c:309)

    // der__tag[] (src/der.c:117-126), indexed 0x00..0x24 (DER_TAG_LAST = 0x25).
    private static readonly string[] TagNames =
    [
        "eoc", "bool", "int", "bit_str", "octet_str",
        "null", "obj_id", "obj_desc", "ext", "real",
        "enum", "embed", "utf8_str", "rel_oid", "time",
        "res2", "seq", "set", "num_str", "prt_str",
        "t61_str", "vid_str", "ia5_str", "utc_time", "gen_time",
        "gr_str", "vis_str", "gen_str", "univ_str", "char_str",
        "bmp_str", "date", "tod", "datetime", "duration",
        "oid-iri", "rel-oid-iri",
    ];

    /// <summary>
    /// Port of <c>der_cmp()</c> (src/der.c:303-381) and <c>magiccheck()</c> <c>case FILE_DER</c>
    /// (src/softmagic.c:2434-2443). Note that upstream returns <c>matched</c> directly from
    /// <c>magiccheck()</c> before the <c>switch (m-&gt;reln)</c> block ( returning 0 when
    /// <c>der_cmp</c> returns -1 or 0, and 1 when <c>der_cmp</c> returns 1).
    /// </summary>
    public static MatchResult Check(
        MagicRule rule,
        ReadOnlySpan<byte> activeBuffer,
        in SearchState searchState,
        ExtractedValue extractedValue)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(extractedValue);

        if (!TryGetSearchWindow(activeBuffer, in searchState, out ReadOnlySpan<byte> b))
        {
            return MatchResult.NotMatched;
        }

        int offs = 0;
        uint tag = GetTag(b, ref offs);
        if (tag == DerBad)
        {
            return MatchResult.NotMatched;
        }

        uint tlen = GetLength(b, ref offs);
        if (tlen == DerBad || (long)offs + tlen > b.Length)
        {
            return MatchResult.NotMatched;
        }

        Span<byte> buf = stackalloc byte[ScratchBufferSize];
        buf.Clear();
        int tagLen = WriteTagName(buf, tag);

        ReadOnlySpan<byte> ruleBytes = rule.Value.ReadBytes(0, ExtractedValue.MaxBytes);
        int ruleNul = ruleBytes.IndexOf((byte)0);
        ReadOnlySpan<byte> s = ruleNul < 0 ? ruleBytes : ruleBytes[..ruleNul];

        // if (strncmp(buf, s, slen) != 0) return 0; (src/der.c:334-337)
        if (s.Length < tagLen || !s[..tagLen].SequenceEqual(buf[..tagLen]))
        {
            return MatchResult.NotMatched;
        }

        int sPos = tagLen;

        // again: switch (*s) (src/der.c:341-367)
        while (true)
        {
            if (sPos == s.Length)
            {
                return MatchResult.Matched;
            }

            byte ch = s[sPos];
            if (ch == (byte)'=')
            {
                sPos++;
                break;
            }

            if (ch is < (byte)'0' or > (byte)'9')
            {
                return MatchResult.NotMatched;
            }

            ulong expectedLen = 0;
            do
            {
                expectedLen = expectedLen * 10UL + (ulong)(s[sPos] - (byte)'0');
                if (expectedLen > uint.MaxValue)
                {
                    return MatchResult.NotMatched;
                }

                sPos++;
            }
            while (sPos < s.Length && s[sPos] is >= (byte)'0' and <= (byte)'9');

            if (tlen != (uint)expectedLen)
            {
                return MatchResult.NotMatched;
            }
        }

        // val: der_data(buf, sizeof(buf), tag, b + offs, tlen); (src/der.c:368-380)
        // Note: buf still holds the NUL-terminated tag string written by WriteTagName(),
        // matching C's shared stack buf[128] when tlen == 0 on hex-formatted tags.
        FormatData(buf, tag, b.Slice(offs, (int)tlen));

        int dataNul = buf.IndexOf((byte)0);
        ReadOnlySpan<byte> dataStr = dataNul < 0 ? buf : buf[..dataNul];
        ReadOnlySpan<byte> expectedVal = s[sPos..];

        if (!dataStr.SequenceEqual(expectedVal) && !expectedVal.SequenceEqual("x"u8))
        {
            return MatchResult.NotMatched;
        }

        // strlcpy(ms->ms_value.s, buf, sizeof(ms->ms_value.s)); (src/der.c:378)
        extractedValue.Clear();
        int copyLen = Math.Min(dataStr.Length, ExtractedValue.MaxBytes - 1);
        extractedValue.WriteBytes(dataStr[..copyLen], 0);
        return MatchResult.Matched;
    }

    /// <summary>
    /// Port of <c>der_offs()</c> (src/der.c:264-300) and <c>moffset()</c> <c>case FILE_DER</c>
    /// (src/softmagic.c:979-990). Computes the child offset (<c>offs + ms-&gt;offset + m-&gt;offset</c>)
    /// for <c>c.li[cont_level].off</c> and, when <c>m-&gt;cont_level != 0</c>, updates the
    /// enclosing level's sibling offset (<c>c.li[cont_level - 1].off = offs + tlen</c>).
    /// </summary>
    public static bool TryComputeOffset(
        MagicRule rule,
        ReadOnlySpan<byte> activeBuffer,
        in SearchState searchState,
        uint msOffset,
        out int childOffset,
        out int? parentSiblingOffset)
    {
        ArgumentNullException.ThrowIfNull(rule);
        childOffset = 0;
        parentSiblingOffset = null;

        if (!TryGetSearchWindow(activeBuffer, in searchState, out ReadOnlySpan<byte> b))
        {
            return false;
        }

        int offs = 0;
        if (GetTag(b, ref offs) == DerBad)
        {
            return false;
        }

        uint tlen = GetLength(b, ref offs);
        if (tlen == DerBad)
        {
            return false;
        }

        // offs += ms->offset + m->offset; (src/der.c:284)
        long totalOffs = (long)offs + msOffset + rule.Offset;
        if (totalOffs < 0 || totalOffs > activeBuffer.Length)
        {
            return false;
        }

        if (rule.ContinuationLevel != 0)
        {
            long siblingOffs = totalOffs + tlen;
            if (siblingOffs < 0 || siblingOffs > activeBuffer.Length)
            {
                return false;
            }

            parentSiblingOffset = (int)siblingOffs;
        }

        childOffset = (int)totalOffs;
        return true;
    }

    private static bool TryGetSearchWindow(
        ReadOnlySpan<byte> activeBuffer,
        in SearchState searchState,
        out ReadOnlySpan<byte> window)
    {
        if (!searchState.HasBuffer ||
            searchState.BufferStart < 0 ||
            searchState.BufferLength <= 0 ||
            searchState.BufferStart > activeBuffer.Length - searchState.BufferLength)
        {
            window = default;
            return false;
        }

        window = activeBuffer.Slice(searchState.BufferStart, searchState.BufferLength);
        return true;
    }

    // gettag() (src/der.c:149-170), hardened against uint32 overflow on base-128 continuation octets.
    private static uint GetTag(ReadOnlySpan<byte> c, ref int p)
    {
        if ((uint)p >= (uint)c.Length)
        {
            return DerBad;
        }

        uint tag = (uint)(c[p++] & 0x1F);
        if (tag != 0x1F)
        {
            return tag;
        }

        if ((uint)p >= (uint)c.Length)
        {
            return DerBad;
        }

        while (c[p] >= 0x80)
        {
            ulong next = ((ulong)tag * 128UL) + c[p++] - 0x80UL;
            if (next >= DerBad || (uint)p >= (uint)c.Length)
            {
                return DerBad;
            }

            tag = (uint)next;
        }

        return tag;
    }

    // getlength() (src/der.c:182-222), hardened against multi-octet length overflow.
    private static uint GetLength(ReadOnlySpan<byte> c, ref int p)
    {
        if ((uint)p >= (uint)c.Length)
        {
            return DerBad;
        }

        bool isOneByteResult = (c[p] & 0x80) == 0;
        int digits = c[p++] & 0x7F;
        if ((long)p + digits >= c.Length)
        {
            return DerBad;
        }

        if (isOneByteResult)
        {
            return (uint)digits;
        }

        ulong len = 0;
        for (int i = 0; i < digits; i++)
        {
            len = (len << 8) | c[p++];
            if (len > uint.MaxValue)
            {
                return DerBad;
            }
        }

        if (len > uint.MaxValue - (uint)p || (ulong)p + len > (ulong)c.Length)
        {
            return DerBad;
        }

        return (uint)len;
    }

    // der_tag() (src/der.c:225-232).
    private static int WriteTagName(Span<byte> buf, uint tag)
    {
        string text = tag < (uint)TagNames.Length
            ? TagNames[tag]
            : string.Create(CultureInfo.InvariantCulture, $"0x{tag:x}");

        int written = Encoding.ASCII.GetBytes(text.AsSpan(), buf[..(buf.Length - 1)]);
        buf[written] = 0;
        return written;
    }

    // der_data() (src/der.c:236-261).
    private static void FormatData(Span<byte> buf, uint tag, ReadOnlySpan<byte> payload)
    {
        switch (tag)
        {
            case DerTagPrintableString:
            case DerTagUtf8String:
            case DerTagIa5String:
            {
                // snprintf(buf, blen, "%.*s", len, q) stops at NUL or min(len, blen - 1).
                int nul = payload.IndexOf((byte)0);
                ReadOnlySpan<byte> slice = nul < 0 ? payload : payload[..nul];
                int copyLen = Math.Min(slice.Length, buf.Length - 1);
                slice[..copyLen].CopyTo(buf);
                buf[copyLen] = 0;
                return;
            }

            case DerTagUtcTime:
            {
                if (payload.Length < 12)
                {
                    break;
                }

                // "20%c%c-%c%c-%c%c %c%c:%c%c:%c%c GMT" (23 bytes + NUL).
                buf[0] = (byte)'2';
                buf[1] = (byte)'0';
                buf[2] = payload[0];
                buf[3] = payload[1];
                buf[4] = (byte)'-';
                buf[5] = payload[2];
                buf[6] = payload[3];
                buf[7] = (byte)'-';
                buf[8] = payload[4];
                buf[9] = payload[5];
                buf[10] = (byte)' ';
                buf[11] = payload[6];
                buf[12] = payload[7];
                buf[13] = (byte)':';
                buf[14] = payload[8];
                buf[15] = payload[9];
                buf[16] = (byte)':';
                buf[17] = payload[10];
                buf[18] = payload[11];
                buf[19] = (byte)' ';
                buf[20] = (byte)'G';
                buf[21] = (byte)'M';
                buf[22] = (byte)'T';
                buf[23] = 0;
                return;
            }

            default:
                break;
        }

        // Hex fallback (src/der.c:255-260):
        // for (i = 0; i < len; i++) { z = i << 1; if (z < blen - 2) snprintf(buf + z, blen - z, "%.2x", d[i]); }
        ReadOnlySpan<byte> hexDigits = "0123456789abcdef"u8;
        int limit = buf.Length - 2;
        for (int i = 0; i < payload.Length; i++)
        {
            int z = i << 1;
            if (z >= limit)
            {
                break;
            }

            byte b = payload[i];
            buf[z] = hexDigits[b >> 4];
            buf[z + 1] = hexDigits[b & 0x0F];
            buf[z + 2] = 0;
        }
    }
}
