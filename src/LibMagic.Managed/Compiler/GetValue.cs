// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of getvalue() (src/apprentice.c:2878-3010). Supporting pieces ported alongside:
// typesize() (src/apprentice.c:854-929), file_parse_guid()/getxvalue()/atox()
// (src/funcs.c:890-957), REGEX_ICASE() (src/file.h:432), the type_tbl[] name rows
// used for MAGIC_CHECK warnings (src/apprentice.c:216-282). Line numbers in comments
// refer to src/apprentice.c (or src/funcs.c) at tag FILE5_48.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Outcome of <see cref="GetValue.RuleValue"/> (upstream <c>getvalue()</c> return code).
/// </summary>
internal readonly struct GetValueResult
{
    private GetValueResult(bool success, int newIndex, string? errorMessage, List<string>? warnings)
    {
        Success = success;
        NewIndex = newIndex;
        ErrorMessage = errorMessage;
        Warnings = warnings?.ToArray() ?? Array.Empty<string>();
    }

    /// <summary>True when getvalue() would return 0; false for -1.</summary>
    public bool Success { get; }

    /// <summary>
    /// Index into the source span where scanning should continue (upstream: the updated
    /// <c>*p</c>). On -1 paths the value is meaningless (upstream leaves <c>*p</c> in an
    /// arbitrary state and the caller bails out) and is set to the start index.
    /// </summary>
    public int NewIndex { get; }

    /// <summary><c>file_magwarn()</c>/<c>file_magerror()</c> text when the rule was rejected (Success == false); null otherwise.</summary>
    public string? ErrorMessage { get; }

    /// <summary>Diagnostic messages collected from <c>file_magwarn()</c> calls (non-fatal paths included).</summary>
    public string[] Warnings { get; }

    internal static GetValueResult Ok(int index, List<string>? warnings) =>
        new GetValueResult(true, index, null, warnings);

    internal static GetValueResult Fail(int index, string errorMessage, List<string>? warnings) =>
        new GetValueResult(false, index, errorMessage, warnings);
}

/// <summary>
/// Signature of the future <c>file_regcomp()</c> port (src/apprentice.c:2904-2909,
/// src/funcs.c:746-777). Receives the unescaped pattern bytes and whether
/// <c>STRING_IGNORE_CASE</c> is set (upstream: <c>REG_EXTENDED | REGEX_ICASE(m)</c>).
/// Must return 0 on success and non-zero on failure, exactly like <c>regcomp()</c>.
/// </summary>
internal delegate int RegexCompile(ReadOnlySpan<byte> pattern, bool ignoreCase);

/// <summary>
/// Port of <c>getvalue()</c> (src/apprentice.c:2878-3010): read a single token from the
/// source span and store it in the rule under construction.
/// </summary>
internal static class GetValue
{
    // C locale space characters used by isspace() in the numeric overflow check
    // (src/apprentice.c:2972-2974).
    private static bool IsSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r' or (byte)'\v' or (byte)'\f';

    /// <summary>
    /// Reads the token at <paramref name="index"/> into <paramref name="rule"/>.
    /// <paramref name="warn"/> mirrors the <c>action == FILE_COMPILE</c> flag passed by
    /// <c>parse()</c> (src/apprentice.c:2414), which enables <c>getstr()</c>'s warning
    /// output; the upstream <c>MAGIC_CHECK</c>-gated warnings on the string path are
    /// emitted under the same flag because the compile path always sets MAGIC_CHECK
    /// (src/apprentice.c:1539). Non-string-path warnings (guid, overflow) are not gated.
    /// <paramref name="regexCompile"/> is required for FILE_REGEX rules and is the seam
    /// where the regex engine lands in a later milestone (docs/REGEX.md).
    /// </summary>
    public static GetValueResult RuleValue(
        ReadOnlySpan<byte> source,
        int index,
        MagicRule rule,
        bool warn,
        RegexCompile? regexCompile = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, source.Length);

        List<string>? warnings = warn ? new List<string>() : null;

        // String-like types (src/apprentice.c:2884-2913)
        switch (rule.Type)
        {
            case MagicFileType.BeString16:
            case MagicFileType.LeString16:
            case MagicFileType.String:
            case MagicFileType.PString:
            case MagicFileType.Regex:
            case MagicFileType.Search:
            case MagicFileType.Name:
            case MagicFileType.Use:
            case MagicFileType.Der:
            case MagicFileType.Octal:
                GetStrResult str = GetStr.Parse(source[index..], rule.Type, rule.StringFlags, warn);
                if (!str.Success)
                {
                    // getstr() returned NULL (src/apprentice.c:2887-2893). Upstream prints
                    // the partially-filled m->value.s in the warning; the partial pattern is
                    // not exposed by GetStrResult, so the message text is shortened here
                    // (byte output unaffected).
                    if (warnings != null)
                    {
                        warnings.Add("cannot get string from `" +
                            Encoding.Latin1.GetString(source[index..]) + "'");
                    }

                    return GetValueResult.Fail(index, str.ErrorMessage ?? "cannot get string", warnings);
                }

                rule.Value.Clear();
                rule.Value.WriteBytes(str.Pattern, 0);
                rule.ValueLength = checked((byte)str.ValueLength);

                if (rule.Type == MagicFileType.Regex)
                {
                    if (regexCompile == null)
                    {
                        // The regex engine has not landed yet (docs/REGEX.md); the seam
                        // without an implementation is a programming error, not an upstream
                        // condition.
                        throw new InvalidOperationException(
                            "FILE_REGEX requires a RegexCompile implementation; none was supplied.");
                    }

                    // file_regcomp(ms, &rx, m->value.s, REG_EXTENDED | REGEX_ICASE(m))
                    // (src/apprentice.c:2904-2909); file_regfree() is a no-op for the port.
                    bool ignoreCase = (rule.StringFlags & StringModifierFlags.StringIgnoreCase) != 0;
                    int rc = regexCompile(rule.Value.ReadBytes(0, str.Pattern.Length), ignoreCase);
                    return rc != 0
                        ? GetValueResult.Fail(index, "regex compile failed", warnings)
                        : GetValueResult.Ok(index + str.EndIndex, warnings);
                }

                return GetValueResult.Ok(index + str.EndIndex, warnings);

            default:
                // 'x' (no comparison relation): value is irrelevant (src/apprentice.c:2915-2918)
                if (rule.Relation == (byte)'x')
                {
                    return GetValueResult.Ok(index, warnings);
                }

                break;
        }

        switch (rule.Type)
        {
            // FILE_FLOAT/FILE_BEFLOAT/FILE_LEFLOAT and FILE_DOUBLE/FILE_BEDOUBLE/FILE_LEDOUBLE
            // (src/apprentice.c:2921-2938): strtof/strtod into m->value.f / m->value.d;
            // *p advances only when errno == 0; always returns 0.
            case MagicFileType.Float:
            case MagicFileType.BeFloat:
            case MagicFileType.LeFloat:
                return ParseFloatValue(source, index, rule, isFloat: true, warnings);

            case MagicFileType.Double:
            case MagicFileType.BeDouble:
            case MagicFileType.LeDouble:
                return ParseFloatValue(source, index, rule, isFloat: false, warnings);

            // FILE_GUID/FILE_LEGUID/FILE_BEGUID (src/apprentice.c:2939-2947):
            // file_parse_guid(*p, m->value.guid); *p += FILE_GUID_SIZE - 1 on success.
            case MagicFileType.Guid:
            case MagicFileType.LeGuid:
            case MagicFileType.BeGuid:
                if (!TryParseGuid(source, index, out int guidEnd, out byte[] guid))
                {
                    string rest = Encoding.Latin1.GetString(source[index..]);
                    warnings ??= new List<string>();
                    warnings.Add("Error parsing guid `" + rest + "'");
                    return GetValueResult.Fail(index, "Error parsing guid `" + rest + "'", warnings);
                }

                rule.Value.Clear();
                rule.Value.WriteBytes(guid, 0);
                return GetValueResult.Ok(index + guidEnd, warnings);

            // Numeric default case (src/apprentice.c:2948-3009):
            // strtoull(*p, &ep, 0) + file_signextend() for m->value.q, then the
            // typesize()-based overflow check.
            default:
                return ParseNumericValue(source, index, rule, warnings);
        }
    }

    // FILE_GUID_SIZE - 1 (src/file.h:185): the guid text is exactly 36 bytes
    // ("XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX").
    private const int GuidLength = 36;

    // typesize() (src/apprentice.c:854-929). FILE_BADSIZE maps to
    // MagicLimits.FileBadSize (src/file.h:175).
    private static ulong TypeSize(MagicFileType type) => type switch
    {
        MagicFileType.Byte => 1,
        MagicFileType.Short or MagicFileType.LeShort or MagicFileType.BeShort
            or MagicFileType.MsDosDate or MagicFileType.BeMsDosDate or MagicFileType.LeMsDosDate
            or MagicFileType.MsDosTime or MagicFileType.BeMsDosTime or MagicFileType.LeMsDosTime => 2,
        MagicFileType.Long or MagicFileType.LeLong or MagicFileType.BeLong or MagicFileType.MeLong
            or MagicFileType.Date or MagicFileType.LeDate or MagicFileType.BeDate or MagicFileType.MeDate
            or MagicFileType.LDate or MagicFileType.LeLDate or MagicFileType.BeLDate or MagicFileType.MeLDate
            or MagicFileType.Float or MagicFileType.BeFloat or MagicFileType.LeFloat
            or MagicFileType.BeId3 or MagicFileType.LeId3 => 4,
        MagicFileType.Quad or MagicFileType.BeQuad or MagicFileType.LeQuad
            or MagicFileType.QDate or MagicFileType.LeQDate or MagicFileType.BeQDate
            or MagicFileType.QLDate or MagicFileType.LeQLDate or MagicFileType.BeQLDate
            or MagicFileType.QWDDate or MagicFileType.LeQWDDate or MagicFileType.BeQWDDate
            or MagicFileType.Double or MagicFileType.BeDouble or MagicFileType.LeDouble
            or MagicFileType.Offset or MagicFileType.BeVarInt or MagicFileType.LeVarInt => 8,
        MagicFileType.Guid or MagicFileType.LeGuid or MagicFileType.BeGuid => 16,
        _ => MagicLimits.FileBadSize,
    };

    // type_tbl[] name rows (src/apprentice.c:216-282) used for MAGIC_CHECK warnings.
    // Row order matches the table exactly, including the upstream quirk that row 39
    // ("leid3") and row 40 ("beid3") are swapped relative to FILE_BEID3/FILE_LEID3
    // (src/apprentice.c:258-259, src/file.h:284-285).
    private static string TypeTableName(MagicFileType type) => type switch
    {
        MagicFileType.Invalid => "invalid",
        MagicFileType.Byte => "byte",
        MagicFileType.Short => "short",
        MagicFileType.Default => "default",
        MagicFileType.Long => "long",
        MagicFileType.String => "string",
        MagicFileType.Date => "date",
        MagicFileType.BeShort => "beshort",
        MagicFileType.BeLong => "belong",
        MagicFileType.BeDate => "bedate",
        MagicFileType.LeShort => "leshort",
        MagicFileType.LeLong => "lelong",
        MagicFileType.LeDate => "ledate",
        MagicFileType.PString => "pstring",
        MagicFileType.LDate => "ldate",
        MagicFileType.BeLDate => "beldate",
        MagicFileType.LeLDate => "leldate",
        MagicFileType.Regex => "regex",
        MagicFileType.BeString16 => "bestring16",
        MagicFileType.LeString16 => "lestring16",
        MagicFileType.Search => "search",
        MagicFileType.MeDate => "medate",
        MagicFileType.MeLDate => "meldate",
        MagicFileType.MeLong => "melong",
        MagicFileType.Quad => "quad",
        MagicFileType.LeQuad => "lequad",
        MagicFileType.BeQuad => "bequad",
        MagicFileType.QDate => "qdate",
        MagicFileType.LeQDate => "leqdate",
        MagicFileType.BeQDate => "beqdate",
        MagicFileType.QLDate => "qldate",
        MagicFileType.LeQLDate => "leqldate",
        MagicFileType.BeQLDate => "beqldate",
        MagicFileType.Float => "float",
        MagicFileType.BeFloat => "befloat",
        MagicFileType.LeFloat => "lefloat",
        MagicFileType.Double => "double",
        MagicFileType.BeDouble => "bedouble",
        MagicFileType.LeDouble => "ledouble",
        MagicFileType.BeId3 => "leid3",   // swapped in type_tbl rows (src/apprentice.c:258-259)
        MagicFileType.LeId3 => "beid3",   // swapped in type_tbl rows (src/apprentice.c:258-259)
        MagicFileType.Indirect => "indirect",
        MagicFileType.QWDDate => "qwdate",
        MagicFileType.LeQWDDate => "leqwdate",
        MagicFileType.BeQWDDate => "beqwdate",
        MagicFileType.Name => "name",
        MagicFileType.Use => "use",
        MagicFileType.Clear => "clear",
        MagicFileType.Der => "der",
        MagicFileType.Guid => "guid",
        MagicFileType.LeGuid => "leguid",
        MagicFileType.BeGuid => "beguid",
        MagicFileType.Offset => "offset",
        MagicFileType.BeVarInt => "bevarint",
        MagicFileType.LeVarInt => "levarint",
        MagicFileType.MsDosDate => "msdosdate",
        MagicFileType.LeMsDosDate => "lemsdosdate",
        MagicFileType.BeMsDosDate => "bemsdosdate",
        MagicFileType.MsDosTime => "msdostime",
        MagicFileType.LeMsDosTime => "lemsdostime",
        MagicFileType.BeMsDosTime => "bemsdostime",
        MagicFileType.Octal => "octal",
        _ => "unknown",
    };

    // atox() (src/funcs.c:890-897): single hex digit, -1 when not hex (ASCII case-insensitive).
    private static int HexDigit(byte c) => c switch
    {
        >= (byte)'0' and <= (byte)'9' => c - (byte)'0',
        >= (byte)'a' and <= (byte)'f' => c - (byte)'a' + 10,
        >= (byte)'A' and <= (byte)'F' => c - (byte)'A' + 10,
        _ => -1,
    };

    // getxvalue() (src/funcs.c:900-917): read 'count' hex digits at 'start' into a value.
    private static bool TryHexValue(ReadOnlySpan<byte> s, int start, int count, out ulong value)
    {
        value = 0;
        for (int i = 0; i < count; i++)
        {
            int d = HexDigit(s[start + i]);
            if (d < 0)
            {
                return false;
            }

            value = (value << 4) | (uint)d;
        }

        return true;
    }

    // file_parse_guid() (src/funcs.c:925-957), pinned to the little-endian in-memory
    // layout used by the rest of the port (upstream swaps data1/2/3 under
    // file_bigendian(); that path is not reachable here because ExtractedValue is
    // fixed little-endian). "XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX" == 36 bytes.
    private static bool TryParseGuid(ReadOnlySpan<byte> source, int index, out int length, out byte[] guid)
    {
        guid = new byte[16];
        length = 0;

        static bool ByteAt(ReadOnlySpan<byte> s, int i, byte b) => i < s.Length && s[i] == b;

        // data1: 8 hex chars -> uint32 stored little-endian
        if (index + GuidLength > source.Length
            || !TryHexValue(source, index, 8, out ulong d1) || !ByteAt(source, index + 8, (byte)'-'))
        {
            return false;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(guid.AsSpan(0, 4), (uint)d1);

        // data2: 4 hex chars -> uint16 little-endian
        if (!TryHexValue(source, index + 9, 4, out ulong d2) || !ByteAt(source, index + 13, (byte)'-'))
        {
            return false;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(guid.AsSpan(4, 2), (ushort)d2);

        // data3: 4 hex chars -> uint16 little-endian
        if (!TryHexValue(source, index + 14, 4, out ulong d3) || !ByteAt(source, index + 18, (byte)'-'))
        {
            return false;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(guid.AsSpan(6, 2), (ushort)d3);

        // data4[0..1]: 2 + 2 hex chars, then '-'
        if (!TryHexValue(source, index + 19, 2, out ulong d40)
            || !TryHexValue(source, index + 21, 2, out ulong d41)
            || !ByteAt(source, index + 23, (byte)'-'))
        {
            return false;
        }

        guid[8] = (byte)d40;
        guid[9] = (byte)d41;

        // data4[2..7]: six 2-char groups
        for (int g = 0; g < 6; g++)
        {
            if (!TryHexValue(source, index + 24 + (g * 2), 2, out ulong d4))
            {
                return false;
            }

            guid[10 + g] = (byte)d4;
        }

        length = GuidLength;
        return true;
    }

    // FLOAT/DOUBLE path (src/apprentice.c:2921-2938).
    private static GetValueResult ParseFloatValue(
        ReadOnlySpan<byte> source,
        int index,
        MagicRule rule,
        bool isFloat,
        List<string>? warnings)
    {
        if (!TryParseCFloat(source, index, isFloat, out double value, out int endIndex, out bool rangeError))
        {
            // strtod() found nothing (ep == *p): value is 0, errno stays 0, so upstream
            // still advances *p = ep (= *p) and returns 0 (src/apprentice.c:2926-2934).
            if (isFloat)
            {
                rule.Value.F = 0f;
            }
            else
            {
                rule.Value.D = 0.0;
            }

            return GetValueResult.Ok(index, warnings);
        }

        // errno != 0 (ERANGE): upstream does not advance *p (src/apprentice.c:2930-2936).
        if (!rangeError)
        {
            // errno == 0: *p = ep
            if (isFloat)
            {
                rule.Value.F = (float)value;
            }
            else
            {
                rule.Value.D = value;
            }

            return GetValueResult.Ok(endIndex, warnings);
        }

        if (isFloat)
        {
            rule.Value.F = (float)value;
        }
        else
        {
            rule.Value.D = value;
        }

        return GetValueResult.Ok(index, warnings);
    }

    // Scans a C99-style floating constant starting at index (leading whitespace and
    // sign allowed). Decimal only: upstream strtod() also accepts hex floats such as
    // "0x1.8p1"; Magdir contains none, and that deviation is documented in the PR.
    // Sets 'rangeError' to mirror errno == ERANGE (glibc clamps the result to
    // HUGE_VAL/INFINITY and leaves denormal results to raise ERANGE).
    private static bool TryParseCFloat(
        ReadOnlySpan<byte> s,
        int index,
        bool isFloat,
        out double value,
        out int endIndex,
        out bool rangeError)
    {
        value = 0.0;
        endIndex = index;
        rangeError = false;

        int i = index;
        while (i < s.Length && IsSpace(s[i]))
        {
            i++;
        }

        bool neg = false;
        if (i < s.Length && (s[i] == (byte)'+' || s[i] == (byte)'-'))
        {
            neg = s[i] == (byte)'-';
            i++;
        }

        // inf / infinity / nan (C99, case-insensitive)
        if (TryMatchWord(s, i, "infinity", out int wi))
        {
            value = neg ? double.NegativeInfinity : double.PositiveInfinity;
            endIndex = wi;
            return true;
        }

        if (TryMatchWord(s, i, "inf", out wi))
        {
            value = neg ? double.NegativeInfinity : double.PositiveInfinity;
            endIndex = wi;
            return true;
        }

        if (TryMatchWord(s, i, "nan", out wi))
        {
            // optional parenthesized n-char sequence: nan(chars)
            if (wi < s.Length && s[wi] == (byte)'(')
            {
                int close = wi + 1;
                while (close < s.Length && s[close] != (byte)')')
                {
                    close++;
                }

                if (close < s.Length)
                {
                    wi = close + 1;
                }
            }

            value = double.NaN;
            endIndex = wi;
            return true;
        }

        // mantissa: digits [. digits*] | . digits
        int intStart = i;
        while (i < s.Length && IsAsciiDigit(s[i]))
        {
            i++;
        }

        int intEnd = i;
        int fracStart = -1;

        if (i < s.Length && s[i] == (byte)'.')
        {
            i++;
            fracStart = i;
            while (i < s.Length && IsAsciiDigit(s[i]))
            {
                i++;
            }
        }

        int fracEnd = i;
        if (intStart == intEnd && (fracStart == -1 || fracStart == fracEnd))
        {
            return false; // no mantissa digits at all
        }

        // exponent: [eE][+-]?digits (optional; unconsumed when missing digits)
        int explicitExp = 0;
        if (i < s.Length && (s[i] == (byte)'e' || s[i] == (byte)'E'))
        {
            int save = i;
            i++;
            bool expNeg = false;
            if (i < s.Length && (s[i] == (byte)'+' || s[i] == (byte)'-'))
            {
                expNeg = s[i] == (byte)'-';
                i++;
            }

            int eStart = i;
            int exp = 0;
            while (i < s.Length && IsAsciiDigit(s[i]))
            {
                int digit = s[i] - (byte)'0';
                exp = exp > 100_000_000 ? 100_000_000 : (exp * 10) + digit; // clamp; way past range
                i++;
            }

            if (i == eStart)
            {
                i = save; // no digits after e: 'e' is not part of the token
            }
            else
            {
                explicitExp = expNeg ? -exp : exp;
            }
        }

        // Adjusted exponent: position of the highest-order digit relative to the
        // decimal point, counting from 10^0.
        int intSigStart = intStart;
        while (intSigStart < intEnd && s[intSigStart] == (byte)'0')
        {
            intSigStart++;
        }

        int intSig = intEnd - intSigStart;
        int adjusted;
        bool hadNonZero;
        if (intSig > 0)
        {
            adjusted = intSig - 1 + explicitExp;
            hadNonZero = true;
        }
        else if (fracStart == -1)
        {
            adjusted = 0; // the token is zero ("0", "000", "-0.0")
            hadNonZero = false;
        }
        else
        {
            int j = fracStart;
            while (j < fracEnd && s[j] == (byte)'0')
            {
                j++;
            }

            if (j == fracEnd)
            {
                adjusted = 0;
                hadNonZero = false;
            }
            else
            {
                adjusted = -(j - fracStart) - 1 + explicitExp;
                hadNonZero = true;
            }
        }

        // Range check against double/float limits (glibc ERANGE). In-range tokens are
        // parsed exactly by .NET below; out-of-range tokens clamp like glibc does.
        int maxExp = isFloat ? 38 : 308;
        int minExp = isFloat ? -149 : -324;

        if (adjusted > maxExp && hadNonZero)
        {
            rangeError = true;
            value = neg ? double.NegativeInfinity : double.PositiveInfinity;
            endIndex = i;
            return true;
        }

        if (adjusted < minExp && hadNonZero)
        {
            rangeError = true;
            value = neg ? -0.0 : 0.0;
            endIndex = i;
            return true;
        }

        string token = Encoding.Latin1.GetString(s[index..i]);
        if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
        {
            // Defensive: in-range tokens never fail to parse. Treat as ERANGE so the
            // caller does not advance (errno != 0 in upstream).
            rangeError = true;
            value = neg ? double.NegativeInfinity : double.PositiveInfinity;
            endIndex = i;
            return true;
        }

        if (isFloat)
        {
            float f = (float)d;
            if (float.IsInfinity(f) || (f == 0f && d != 0.0) ||
                (Math.Abs(d) < 1.1754943508222875e-38 && d != 0.0))
            {
                rangeError = true;
            }

            value = f;
        }
        else
        {
            if (double.IsInfinity(d) || (d == 0.0 && hadNonZero) ||
                (Math.Abs(d) < 2.2250738585072014e-308 && d != 0.0))
            {
                rangeError = true;
            }

            value = d;
        }

        endIndex = i;
        return true;
    }

    private static bool TryMatchWord(ReadOnlySpan<byte> s, int index, string lowerCaseWord, out int end)
    {
        end = index + lowerCaseWord.Length;
        if (end > s.Length)
        {
            return false;
        }

        for (int i = 0; i < lowerCaseWord.Length; i++)
        {
            char c = (char)s[index + i];
            if (char.ToLowerInvariant(c) != lowerCaseWord[i])
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiDigit(byte c) => c is >= (byte)'0' and <= (byte)'9';

    // Numeric default case (src/apprentice.c:2948-3009).
    private static GetValueResult ParseNumericValue(
        ReadOnlySpan<byte> source,
        int index,
        MagicRule rule,
        List<string>? warnings)
    {
        ReadOnlySpan<byte> token = source[index..];
        CIntegerParseResult parsed = CIntegerParser.ParseUnsignedBase0(token);
        ulong ull = parsed.UnsignedValue;

        // m->value.q = file_signextend(ms, m, ull) (src/apprentice.c:2950)
        rule.Value.Q = SignExtend.Extend(rule.Type, rule.Flags, ull);

        if (!parsed.HasValue)
        {
            // *p == ep: "Unparsable number `%s'" (src/apprentice.c:2951-2955)
            string rest = Encoding.Latin1.GetString(token);
            return Fail2(index, "Unparsable number `" + rest + "'", warnings);
        }

        int endIndex = index + parsed.ConsumedBytes;
        ulong ts = TypeSize(rule.Type);

        if (ts == MagicLimits.FileBadSize)
        {
            // "Expected numeric type got `%s'" (src/apprentice.c:2961-2968)
            return Fail2(index, "Expected numeric type got `" + TypeTableName(rule.Type) + "'", warnings);
        }

        // q = *p, skipping isspace() (src/apprentice.c:2971-2974)
        int q = index;
        while (q < source.Length && IsSpace(source[q]))
        {
            q++;
        }

        // if (*q == '-' && ull != UINT64_MAX) ull = -CAST(int64_t, ull) (src/apprentice.c:2975-2976)
        if (q < source.Length && source[q] == (byte)'-' && ull != ulong.MaxValue)
        {
            ull = unchecked((ulong)-(long)ull);
        }

        // Overflow check, allowing both plain values and their sign extensions
        // (src/apprentice.c:2977-3002)
        ulong x;
        bool y;
        switch (ts)
        {
            case 1:
                x = ull & ~0xffUL;
                y = (x & ~0xffUL) != ~0xffUL;
                break;
            case 2:
                x = ull & ~0xffffUL;
                y = (x & ~0xffffUL) != ~0xffffUL;
                break;
            case 4:
                x = ull & ~0xffffffffUL;
                y = (x & ~0xffffffffUL) != ~0xffffffffUL;
                break;
            case 8:
                x = 0;
                y = false;
                break;
            default:
                // typesize() never returns anything else; upstream aborts() here.
                return Fail2(index, "Bad width " + ts.ToString(CultureInfo.InvariantCulture), warnings);
        }

        if (x != 0 && y)
        {
            // "Overflow for numeric type `%s' value %#" PRIx64 (src/apprentice.c:2994-2999)
            string valueHex = "0x" + ull.ToString("x", CultureInfo.InvariantCulture);
            return Fail2(index,
                "Overflow for numeric type `" + TypeTableName(rule.Type) + "' value " + valueHex,
                warnings);
        }

        // errno == 0: *p = ep, then eatsize(p) (src/apprentice.c:3004-3008)
        if (!parsed.RangeError)
        {
            endIndex = CIntegerParser.EatSize(source, endIndex);
        }

        // On ERANGE upstream leaves *p unadvanced but still returns 0
        // (src/apprentice.c:3004-3009).
        return GetValueResult.Ok(parsed.RangeError ? index : endIndex, warnings);

        static GetValueResult Fail2(int i, string message, List<string>? w) =>
            GetValueResult.Fail(i, message, w);
    }
}
