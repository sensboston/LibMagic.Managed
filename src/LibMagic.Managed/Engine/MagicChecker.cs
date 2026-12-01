// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of magiccheck() (src/softmagic.c:2170-2459). Line numbers in comments refer to
// src/softmagic.c at tag FILE5_48. The FILE_SEARCH/FILE_REGEX, FILE_DER and
// FILE_GUID paths are intentionally not handled here.

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>Result of a single-rule comparison; upstream "matched" (src/softmagic.c:2170).</summary>
internal enum MatchResult
{
    /// <summary>Upstream returns 0: the rule does not match.</summary>
    NotMatched = 0,

    /// <summary>Upstream returns 1: the rule matches.</summary>
    Matched = 1,

    /// <summary>
    /// Upstream returns -1 after file_magerror() (e.g. an impossible relation for the
    /// type). Callers treat this as an identification error, not as "no match".
    /// </summary>
    Error = -1,
}

/// <summary>
/// Compares the (already extracted and mask-converted) value against the rule constant.
/// Port of <c>magiccheck()</c> (src/softmagic.c:2170-2459), numeric and string types.
/// </summary>
internal static class MagicChecker
{
    /// <summary>
    /// Performs the comparison. Port of <c>magiccheck()</c>.
    /// </summary>
    /// <param name="rule">The rule being evaluated.</param>
    /// <param name="value">The extracted and converted value (<c>ms-&gt;ms_value</c>).</param>
    public static MatchResult Check(MagicRule rule, ExtractedValue value)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);

        switch (rule.Type)
        {
            // FILE_FLOAT, FILE_BEFLOAT, FILE_LEFLOAT (src/softmagic.c:2214-2249)
            case MagicFileType.Float:
            case MagicFileType.BeFloat:
            case MagicFileType.LeFloat:
                return CheckFloat(rule, value.F);

            // FILE_DOUBLE, FILE_BEDOUBLE, FILE_LEDOUBLE (src/softmagic.c:2251-2285)
            case MagicFileType.Double:
            case MagicFileType.BeDouble:
            case MagicFileType.LeDouble:
                return CheckDouble(rule, value.D);

            // FILE_DEFAULT, FILE_CLEAR (src/softmagic.c:2356-2360): l = 0; v = 0.
            case MagicFileType.Default:
            case MagicFileType.Clear:
                return Compare(rule, 0, 0);

            // FILE_BYTE (src/softmagic.c:2180-2183)
            case MagicFileType.Byte:
                return Compare(rule, rule.Value.Q, value.B);

            // FILE_SHORT, FILE_BESHORT, FILE_LESHORT, FILE_MSDOSDATE, FILE_LEMSDOSDATE,
            // FILE_BEMSDOSDATE, FILE_MSDOSTIME, FILE_LEMSDOSTIME, FILE_BEMSDOSTIME
            // (src/softmagic.c:2185-2197)
            case MagicFileType.Short:
            case MagicFileType.BeShort:
            case MagicFileType.LeShort:
            case MagicFileType.MsDosDate:
            case MagicFileType.LeMsDosDate:
            case MagicFileType.BeMsDosDate:
            case MagicFileType.MsDosTime:
            case MagicFileType.LeMsDosTime:
            case MagicFileType.BeMsDosTime:
                return Compare(rule, rule.Value.Q, value.H);

            // FILE_LONG, FILE_BELONG, FILE_LELONG, FILE_MELONG, FILE_DATE, FILE_BEDATE,
            // FILE_LEDATE, FILE_MEDATE, FILE_LDATE, FILE_BELDATE, FILE_LELDATE, FILE_MELDATE
            // (src/softmagic.c:2199-2216)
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
                return Compare(rule, rule.Value.Q, value.L);

            // FILE_QUAD, FILE_BEQUAD, FILE_LEQUAD, FILE_QDATE, FILE_BEQDATE, FILE_LEQDATE,
            // FILE_QLDATE, FILE_BEQLDATE, FILE_LEQLDATE, FILE_QWDATE, FILE_BEQWDATE,
            // FILE_LEQWDATE, FILE_OFFSET (src/softmagic.c:2218-2234)
            case MagicFileType.Quad:
            case MagicFileType.BeQuad:
            case MagicFileType.LeQuad:
            case MagicFileType.QDate:
            case MagicFileType.BeQDate:
            case MagicFileType.LeQDate:
            case MagicFileType.QLDate:
            case MagicFileType.BeQLDate:
            case MagicFileType.LeQLDate:
            case MagicFileType.QWDDate:
            case MagicFileType.BeQWDDate:
            case MagicFileType.LeQWDDate:
            case MagicFileType.Offset:
                return Compare(rule, rule.Value.Q, value.Q);

            // FILE_STRING, FILE_PSTRING, FILE_OCTAL: l = 0; v = file_strncmp(...)
            // (src/softmagic.c:2299-2309). ValueConverter left the converted value in
            // the union; vallen counts the FILE_PSTRING length prefix, which is why the
            // comparison continues into the NULs after the pattern.
            case MagicFileType.String:
            case MagicFileType.PString:
            case MagicFileType.Octal:
                return Compare(rule, 0, FileStrncmp.Compare(
                    rule.Value.ReadBytes(0, rule.ValueLength),
                    value.ReadBytes(0, ExtractedValue.MaxBytes),
                    rule.ValueLength,
                    ExtractedValue.MaxBytes,
                    rule.StringFlags));

            // FILE_BESTRING16, FILE_LESTRING16 (src/softmagic.c:2311-2318): the 16-bit
            // wrapper forces flags = 0, so no modifier applies (see FileStrncmp.Compare16).
            case MagicFileType.BeString16:
            case MagicFileType.LeString16:
                return Compare(rule, 0, FileStrncmp.Compare16(
                    rule.Value.ReadBytes(0, rule.ValueLength),
                    value.ReadBytes(0, ExtractedValue.MaxBytes),
                    rule.ValueLength,
                    ExtractedValue.MaxBytes,
                    rule.StringFlags));

            // FILE_USE (src/softmagic.c:2429-2430): returns directly without switch(m->reln).
            case MagicFileType.Use:
                return value.Q != 0 ? MatchResult.Matched : MatchResult.NotMatched;

            // FILE_NAME, FILE_INDIRECT (src/softmagic.c:2431-2433): always return 1 directly.
            case MagicFileType.Name:
            case MagicFileType.Indirect:
                return MatchResult.Matched;

            // FILE_GUID, FILE_LEGUID, FILE_BEGUID: l = 0; v = memcmp(m->value.guid, p->guid, 16)
            // (src/softmagic.c:2444-2449). Note that file_parse_guid() stores data1/data2/data3
            // in little-endian host order for all three types and magiccheck() compares raw 16
            // bytes with memcmp() without endian swapping BEGUID.
            case MagicFileType.Guid:
            case MagicFileType.LeGuid:
            case MagicFileType.BeGuid:
            {
                int cmp = rule.Value.ReadBytes(0, 16).SequenceCompareTo(value.ReadBytes(0, 16));
                return Compare(rule, 0UL, unchecked((ulong)(long)cmp));
            }

            // FILE_SEARCH/FILE_REGEX are handled by SearchRegexEvaluator and FILE_DER by
            // DerEvaluator; FILE_BEID3/FILE_LEID3/FILE_BEVARINT/FILE_LEVARINT as rule types
            // hit upstream's default too (src/softmagic.c:2450-2453).
            default:
                return MatchResult.Error;
        }
    }

    // Float comparison (src/softmagic.c:2214-2249). C99 isunordered/isgreater/isless:
    // .NET's <, > operators on float are false when either operand is NaN, which is
    // exactly isgreater/isless; only '!' and '=' need the explicit unordered test.
    private static MatchResult CheckFloat(MagicRule m, float fv)
    {
        float fl = m.Value.F; // l = m->value.f (src/softmagic.c:2216)
        bool unordered = float.IsNaN(fl) || float.IsNaN(fv); // isunordered(fl, fv)

        return m.Relation switch
        {
            (byte)'x' => MatchResult.Matched, // (src/softmagic.c:2219-2222)
            (byte)'!' => unordered || fv != fl ? MatchResult.Matched : MatchResult.NotMatched, // (src/softmagic.c:2224-2226)
            (byte)'=' => !unordered && fv == fl ? MatchResult.Matched : MatchResult.NotMatched, // (src/softmagic.c:2228-2230)
            (byte)'>' => fv > fl ? MatchResult.Matched : MatchResult.NotMatched, // isgreater(fv, fl) (src/softmagic.c:2232-2234)
            (byte)'<' => fv < fl ? MatchResult.Matched : MatchResult.NotMatched, // isless(fv, fl) (src/softmagic.c:2236-2238)
            // default: cannot happen with float (src/softmagic.c:2240-2247)
            _ => MatchResult.Error,
        };
    }

    // Double comparison (src/softmagic.c:2251-2285).
    private static MatchResult CheckDouble(MagicRule m, double dv)
    {
        double dl = m.Value.D; // l = m->value.d (src/softmagic.c:2254)
        bool isunordered = double.IsNaN(dv) || double.IsNaN(dl); // isunordered(dv, dl)

        return m.Relation switch
        {
            (byte)'x' => MatchResult.Matched, // (src/softmagic.c:2257-2260)
            (byte)'!' => isunordered || dv != dl ? MatchResult.Matched : MatchResult.NotMatched, // (src/softmagic.c:2262-2264)
            (byte)'=' => !isunordered && dv == dl ? MatchResult.Matched : MatchResult.NotMatched, // (src/softmagic.c:2266-2268)
            (byte)'>' => dv > dl ? MatchResult.Matched : MatchResult.NotMatched, // isgreater(dv, dl) (src/softmagic.c:2270-2272)
            (byte)'<' => dv < dl ? MatchResult.Matched : MatchResult.NotMatched, // isless(dv, dl) (src/softmagic.c:2274-2276)
            // default: cannot happen with double (src/softmagic.c:2278-2285)
            _ => MatchResult.Error,
        };
    }

    // The shared tail of magiccheck() for integer-like types: file_signextend() then
    // the reln switch (src/softmagic.c:2457-2549).
    private static MatchResult Compare(MagicRule rule, ulong l, ulong v0)
    {
        // v = file_signextend(ms, m, v) (src/softmagic.c:2457). l was already sign
        // extended when the rule constant was parsed (getvalue() calls
        // file_signextend() on m->value.q, src/apprentice.c:2950).
        ulong v = SignExtend.Extend(rule.Type, rule.Flags, v0);

        switch (rule.Relation)
        {
            case (byte)'x': // (src/softmagic.c:2462-2467)
                return MatchResult.Matched;

            case (byte)'!': // (src/softmagic.c:2469-2474)
                return v != l ? MatchResult.Matched : MatchResult.NotMatched;

            case (byte)'=': // (src/softmagic.c:2476-2481)
                return v == l ? MatchResult.Matched : MatchResult.NotMatched;

            case (byte)'>': // (src/softmagic.c:2483-2499)
                if ((rule.Flags & RuleFlags.Unsigned) != 0)
                {
                    return v > l ? MatchResult.Matched : MatchResult.NotMatched;
                }

                return unchecked((long)v) > unchecked((long)l) ? MatchResult.Matched : MatchResult.NotMatched;

            case (byte)'<': // (src/softmagic.c:2501-2517)
                if ((rule.Flags & RuleFlags.Unsigned) != 0)
                {
                    return v < l ? MatchResult.Matched : MatchResult.NotMatched;
                }

                return unchecked((long)v) < unchecked((long)l) ? MatchResult.Matched : MatchResult.NotMatched;

            case (byte)'&': // (v & l) == l (src/softmagic.c:2519-2527)
                return (v & l) == l ? MatchResult.Matched : MatchResult.NotMatched;

            case (byte)'^': // (v & l) != l (src/softmagic.c:2529-2537)
                return (v & l) != l ? MatchResult.Matched : MatchResult.NotMatched;

            // default: cannot happen: invalid relation (src/softmagic.c:2539-2545)
            default:
                return MatchResult.Error;
        }
    }
}
