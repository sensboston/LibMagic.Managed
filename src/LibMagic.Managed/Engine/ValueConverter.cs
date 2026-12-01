// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of mconvert() (src/softmagic.c:1204-1368) with cvt_8/cvt_16/cvt_32/cvt_64
// (src/softmagic.c:1138-1167), cvt_float/cvt_double (src/softmagic.c:1185-1202),
// cvt_flip() (src/softmagic.c:1033-1078) and the DO_CVT/DO_CVT1/DO_CVT2/CHECKOVFL
// macros (src/softmagic.c:1097-1136). Line numbers in comments refer to
// src/softmagic.c at tag FILE5_48.

using System.Buffers.Binary;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Byte-order conversion and mask application for extracted values
/// (<c>mconvert()</c>). Runs after <see cref="ValueExtractor.Extract"/> and before
/// <see cref="MagicChecker.Check"/>.
/// </summary>
internal static class ValueConverter
{
    /// <summary>
    /// Converts the byte order of the extracted value and applies the rule's mask
    /// operation. Port of <c>mconvert()</c> (src/softmagic.c:1204-1368).
    /// </summary>
    /// <param name="rule">The rule being evaluated.</param>
    /// <param name="value">The extracted value; modified in place like upstream's <c>ms-&gt;ms_value</c>.</param>
    /// <param name="flip">
    /// Byte-swap toggle (<c>flip</c>, src/softmagic.c:1206): swaps the little/big endian
    /// spellings of the rule's type (<c>cvt_flip()</c>, src/softmagic.c:1033-1078). Set by
    /// <c>FILE_USE</c> with a leading <c>^</c>; false for a standalone rule.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when conversion succeeded (upstream returns 1);
    /// <see langword="false"/> on zero divide / overflow / underflow
    /// (upstream returns 0 and reports "zerodivide/overflow/underflow",
    /// src/softmagic.c:1361-1366) or when the type has no case in <c>mconvert()</c>
    /// (e.g. FILE_BEID3/FILE_LEID3/FILE_BEVARINT/FILE_LEVARINT as rule types,
    /// src/softmagic.c:1353-1357). A false result means "no match" to the caller.
    /// </returns>
    public static bool Convert(MagicRule rule, ExtractedValue value, bool flip = false)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);

        switch (CvtFlip(rule.Type, flip))
        {
            case MagicFileType.Byte: // (src/softmagic.c:1210-1213)
                return Cvt8(rule, value);

            // FILE_SHORT, FILE_MSDOSDATE, FILE_MSDOSTIME (src/softmagic.c:1215-1219).
            // FILE_SHORT and the MsDos types are native-endian; little-endian here
            // (the port stores the union little-endian, see ExtractedValue).
            case MagicFileType.Short:
            case MagicFileType.MsDosDate:
            case MagicFileType.MsDosTime:
                return Cvt16(rule, value);

            // FILE_LONG, FILE_DATE, FILE_LDATE (src/softmagic.c:1221-1225)
            case MagicFileType.Long:
            case MagicFileType.Date:
            case MagicFileType.LDate:
                return Cvt32(rule, value);

            // FILE_QUAD, FILE_QDATE, FILE_QLDATE, FILE_QWDATE, FILE_OFFSET
            // (src/softmagic.c:1227-1233)
            case MagicFileType.Quad:
            case MagicFileType.QDate:
            case MagicFileType.QLDate:
            case MagicFileType.QWDDate:
            case MagicFileType.Offset:
                return Cvt64(rule, value);

            // FILE_BESHORT, FILE_BEMSDOSDATE, FILE_BEMSDOSTIME
            // (src/softmagic.c:1268-1272): swap into the union first, then the 16-bit mask ops.
            case MagicFileType.BeShort:
            case MagicFileType.BeMsDosDate:
            case MagicFileType.BeMsDosTime:
                value.H = BinaryPrimitives.ReadUInt16BigEndian(value.ReadBytes(0, 2));
                return Cvt16(rule, value);

            // FILE_BELONG, FILE_BEDATE, FILE_BELDATE (src/softmagic.c:1274-1278)
            case MagicFileType.BeLong:
            case MagicFileType.BeDate:
            case MagicFileType.BeLDate:
                value.L = BinaryPrimitives.ReadUInt32BigEndian(value.ReadBytes(0, 4));
                return Cvt32(rule, value);

            // FILE_BEQUAD, FILE_BEQDATE, FILE_BEQLDATE, FILE_BEQWDATE
            // (src/softmagic.c:1280-1285)
            case MagicFileType.BeQuad:
            case MagicFileType.BeQDate:
            case MagicFileType.BeQLDate:
            case MagicFileType.BeQWDDate:
                value.Q = BinaryPrimitives.ReadUInt64BigEndian(value.ReadBytes(0, 8));
                return Cvt64(rule, value);

            // FILE_LESHORT, FILE_LEMSDOSDATE, FILE_LEMSDOSTIME
            // (src/softmagic.c:1287-1291): already little-endian in storage.
            case MagicFileType.LeShort:
            case MagicFileType.LeMsDosDate:
            case MagicFileType.LeMsDosTime:
                value.H = BinaryPrimitives.ReadUInt16LittleEndian(value.ReadBytes(0, 2));
                return Cvt16(rule, value);

            // FILE_LELONG, FILE_LEDATE, FILE_LELDATE (src/softmagic.c:1293-1297)
            case MagicFileType.LeLong:
            case MagicFileType.LeDate:
            case MagicFileType.LeLDate:
                value.L = BinaryPrimitives.ReadUInt32LittleEndian(value.ReadBytes(0, 4));
                return Cvt32(rule, value);

            // FILE_LEQUAD, FILE_LEQDATE, FILE_LEQLDATE, FILE_LEQWDATE
            // (src/softmagic.c:1299-1304)
            case MagicFileType.LeQuad:
            case MagicFileType.LeQDate:
            case MagicFileType.LeQLDate:
            case MagicFileType.LeQWDDate:
                value.Q = BinaryPrimitives.ReadUInt64LittleEndian(value.ReadBytes(0, 8));
                return Cvt64(rule, value);

            // FILE_MELONG, FILE_MEDATE, FILE_MELDATE (src/softmagic.c:1306-1310)
            case MagicFileType.MeLong:
            case MagicFileType.MeDate:
            case MagicFileType.MeLDate:
                value.L = Me32(value.ReadBytes(0, 4));
                return Cvt32(rule, value);

            // FILE_FLOAT (src/softmagic.c:1316-1319)
            case MagicFileType.Float:
                return CvtFloat(rule, value);

            // FILE_BEFLOAT (src/softmagic.c:1320-1323): swap the 32-bit word into the
            // union; value.F reinterprets the same storage.
            case MagicFileType.BeFloat:
                value.L = BinaryPrimitives.ReadUInt32BigEndian(value.ReadBytes(0, 4));
                return CvtFloat(rule, value);

            // FILE_LEFLOAT (src/softmagic.c:1324-1328)
            case MagicFileType.LeFloat:
                value.L = BinaryPrimitives.ReadUInt32LittleEndian(value.ReadBytes(0, 4));
                return CvtFloat(rule, value);

            // FILE_DOUBLE (src/softmagic.c:1329-1333)
            case MagicFileType.Double:
                return CvtDouble(rule, value);

            // FILE_BEDOUBLE (src/softmagic.c:1334-1338)
            case MagicFileType.BeDouble:
                value.Q = BinaryPrimitives.ReadUInt64BigEndian(value.ReadBytes(0, 8));
                return CvtDouble(rule, value);

            // FILE_LEDOUBLE (src/softmagic.c:1339-1343)
            case MagicFileType.LeDouble:
                value.Q = BinaryPrimitives.ReadUInt64LittleEndian(value.ReadBytes(0, 8));
                return CvtDouble(rule, value);

            // FILE_STRING, FILE_BESTRING16, FILE_LESTRING16, FILE_OCTAL: "Null terminate
            // and eat *trailing* return" - only the last byte of the union is forced to
            // NUL (src/softmagic.c:1233-1240).
            case MagicFileType.String:
            case MagicFileType.BeString16:
            case MagicFileType.LeString16:
            case MagicFileType.Octal:
                value.WriteBytes([0], ExtractedValue.MaxBytes - 1);
                return true;

            // FILE_PSTRING: shift the payload down over its length prefix
            // (src/softmagic.c:1241-1266).
            case MagicFileType.PString:
                return ConvertPString(rule, value);

            // FILE_DEFAULT, FILE_CLEAR, FILE_NAME, FILE_USE, FILE_REGEX, FILE_SEARCH,
            // FILE_DER, FILE_GUID, FILE_LEGUID, FILE_BEGUID return 1 unchanged
            // (src/softmagic.c:1345-1354).
            case MagicFileType.Default:
            case MagicFileType.Clear:
            case MagicFileType.Name:
            case MagicFileType.Use:
            case MagicFileType.Regex:
            case MagicFileType.Search:
            case MagicFileType.Der:
            case MagicFileType.Guid:
            case MagicFileType.LeGuid:
            case MagicFileType.BeGuid:
                return true;

            // default: invalid type (src/softmagic.c:1355-1357). This is the path
            // FILE_BEID3/FILE_LEID3 and the varint types take as rule types.
            default:
                return false;
        }
    }

    // case FILE_PSTRING of mconvert() (src/softmagic.c:1241-1266).
    private static bool ConvertPString(MagicRule m, ExtractedValue p)
    {
        // size_t sz = file_pstring_length_size(ms, m); if (sz == FILE_BADSIZE) return 0;
        int sz = PStringLengthSize(m.StringFlags);
        if (sz < 0)
        {
            // "corrupt magic file (bad pascal string length ...)" (src/apprentice.c:3638-3644)
            return false;
        }

        // len = file_pstring_get_length(ms, m, ptr1); if (len == FILE_BADSIZE) return 0;
        if (!TryPStringLength(m.StringFlags, p.ReadBytes(0, ExtractedValue.MaxBytes), out ulong len))
        {
            return false;
        }

        // sz = sizeof(p->s) - sz; /* maximum length of string */
        int maxLength = ExtractedValue.MaxBytes - sz;

        // if (len >= sz) len = sz; - at most 128 - lengthSize bytes are shifted, so the
        // NUL write below stays inside the union (src/softmagic.c:1253-1262).
        if (len >= (ulong)maxLength)
        {
            len = (ulong)maxLength;
        }

        // while (len--) *ptr1++ = *ptr2++; *ptr1 = '\0';
        // ptr1 = p->s, ptr2 = p->s + sz: the read is always ahead of the write.
        int n = (int)len;
        for (int i = 0; i < n; i++)
        {
            p.WriteBytes(p.ReadBytes(sz + i, 1), i);
        }

        p.WriteBytes([0], n);
        return true;
    }

    // file_pstring_length_size() (src/apprentice.c:3629-3645); -1 is FILE_BADSIZE.
    internal static int PStringLengthSize(StringModifierFlags flags)
    {
        StringModifierFlags length = flags & StringModifierFlags.PStringLen;
        if (length == StringModifierFlags.PString1Le) // == PString1Be
        {
            return 1;
        }

        if (length is StringModifierFlags.PString2Le or StringModifierFlags.PString2Be)
        {
            return 2;
        }

        if (length is StringModifierFlags.PString4Le or StringModifierFlags.PString4Be)
        {
            return 4;
        }

        return -1;
    }

    // file_pstring_get_length() (src/apprentice.c:3649-3690).
    private static bool TryPStringLength(StringModifierFlags flags, ReadOnlySpan<byte> s, out ulong len)
    {
        len = 0;
        switch (flags & StringModifierFlags.PStringLen)
        {
            case StringModifierFlags.PString1Le: // == PString1Be
                len = s[0];
                break;
            case StringModifierFlags.PString2Le:
                len = ((ulong)s[1] << 8) | s[0];
                break;
            case StringModifierFlags.PString2Be:
                len = ((ulong)s[0] << 8) | s[1];
                break;
            case StringModifierFlags.PString4Le:
                len = ((ulong)s[3] << 24) | ((ulong)s[2] << 16) | ((ulong)s[1] << 8) | s[0];
                break;
            case StringModifierFlags.PString4Be:
                len = ((ulong)s[0] << 24) | ((ulong)s[1] << 16) | ((ulong)s[2] << 8) | s[3];
                break;
            default:
                return false; // FILE_BADSIZE
        }

        if ((flags & StringModifierFlags.PStringLengthIncludesItself) != 0)
        {
            // size_t l = file_pstring_length_size(ms, m); if (l == FILE_BADSIZE) return l;
            int l = PStringLengthSize(flags);
            if (l < 0)
            {
                return false;
            }

            // len -= l; on size_t - a declared length shorter than the prefix
            // underflows to a huge value, which the >= sizeof(p->s) clamp then caps
            // (src/apprentice.c:3684-3688, src/softmagic.c:1254-1256).
            len = unchecked(len - (ulong)l);
        }

        return true;
    }

    /// <summary>
    /// Port of <c>cvt_flip()</c> (src/softmagic.c:1033-1078): when <paramref name="flip"/>
    /// is set, swap the big-endian and little-endian spellings of numeric/date/float types.
    /// Does not flip <c>FILE_BESTRING16</c>/<c>FILE_LESTRING16</c>, GUIDs, ID3, or middle-endian types.
    /// </summary>
    internal static MagicFileType CvtFlip(MagicFileType type, bool flip)
    {
        if (!flip)
        {
            return type;
        }

        return type switch
        {
            MagicFileType.BeShort => MagicFileType.LeShort,
            MagicFileType.BeLong => MagicFileType.LeLong,
            MagicFileType.BeDate => MagicFileType.LeDate,
            MagicFileType.BeLDate => MagicFileType.LeLDate,
            MagicFileType.BeQuad => MagicFileType.LeQuad,
            MagicFileType.BeQDate => MagicFileType.LeQDate,
            MagicFileType.BeQLDate => MagicFileType.LeQLDate,
            MagicFileType.BeQWDDate => MagicFileType.LeQWDDate,
            MagicFileType.LeShort => MagicFileType.BeShort,
            MagicFileType.LeLong => MagicFileType.BeLong,
            MagicFileType.LeDate => MagicFileType.BeDate,
            MagicFileType.LeLDate => MagicFileType.BeLDate,
            MagicFileType.LeQuad => MagicFileType.BeQuad,
            MagicFileType.LeQDate => MagicFileType.BeQDate,
            MagicFileType.LeQLDate => MagicFileType.BeQLDate,
            MagicFileType.LeQWDDate => MagicFileType.BeQWDDate,
            MagicFileType.BeFloat => MagicFileType.LeFloat,
            MagicFileType.LeFloat => MagicFileType.BeFloat,
            MagicFileType.BeDouble => MagicFileType.LeDouble,
            MagicFileType.LeDouble => MagicFileType.BeDouble,
            MagicFileType.BeMsDosDate => MagicFileType.LeMsDosDate,
            MagicFileType.LeMsDosDate => MagicFileType.BeMsDosDate,
            MagicFileType.BeMsDosTime => MagicFileType.LeMsDosTime,
            MagicFileType.LeMsDosTime => MagicFileType.BeMsDosTime,
            _ => type, // default: return type unchanged (src/softmagic.c:1071-1073)
        };
    }

    // ME32(p) (src/softmagic.c:100-104): middle-endian 32-bit load.
    private static uint Me32(ReadOnlySpan<byte> p) =>
        ((uint)p[1] << 24) | ((uint)p[0] << 16) | ((uint)p[3] << 8) | p[2];

    // cvt_8() (src/softmagic.c:1138-1143): DO_CVT(m, b, 8) (src/softmagic.c:1127-1131).
    // DO_CVT dispatches on UNSIGNED to DO_CVT1(fld, uint8_t, 8, 0) or
    // DO_CVT1(sfld, int8_t, 8, 1) (src/softmagic.c:1097-1101).
    private static bool Cvt8(MagicRule m, ExtractedValue p)
        => (m.Flags & RuleFlags.Unsigned) != 0 ? Mask8Unsigned(p, m) : Mask8Signed(p, m);

    private static bool Mask8Unsigned(ExtractedValue p, MagicRule m)
    {
        if (m.NumericMask != 0) // if (m->num_mask) (src/softmagic.c:1100)
        {
            // DO_CVT1(fld, type, size, sign) with size == 8: CHECKOVFL does nothing
            // (src/softmagic.c:1103-1110); the CAST(type, m->num_mask) == 0
            // divide guard still applies (src/softmagic.c:1119-1123).
            byte b = p.B;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd: b = unchecked((byte)(b & (byte)m.NumericMask)); break;
                case MagicOperator.OpOr: b = unchecked((byte)(b | (byte)m.NumericMask)); break;
                case MagicOperator.OpXor: b = unchecked((byte)(b ^ (byte)m.NumericMask)); break;
                case MagicOperator.OpAdd: b = unchecked((byte)(b + (byte)m.NumericMask)); break;
                case MagicOperator.OpMinus: b = unchecked((byte)(b - (byte)m.NumericMask)); break;
                case MagicOperator.OpMultiply: b = unchecked((byte)(b * (byte)m.NumericMask)); break;
                case MagicOperator.OpDivide:
                    if ((byte)m.NumericMask == 0) return false;
                    b = unchecked((byte)(b / (byte)m.NumericMask)); break;
                case MagicOperator.OpModulo:
                    if ((byte)m.NumericMask == 0) return false;
                    b = unchecked((byte)(b % (byte)m.NumericMask)); break;
            }

            p.B = b;
        }

        // if (m->mask_op & FILE_OPINVERSE) p->fld = ~p->fld (src/softmagic.c:1133-1136)
        if ((m.MaskOp & MagicOperator.OpInverse) != 0)
        {
            p.B = unchecked((byte)~p.B);
        }

        return true;
    }

    private static bool Mask8Signed(ExtractedValue p, MagicRule m)
    {
        if (m.NumericMask != 0)
        {
            // C promotes int8_t to int and truncates back on assignment;
            // unchecked casts reproduce that exactly.
            sbyte v = p.Sb;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd: v = unchecked((sbyte)(v & (sbyte)m.NumericMask)); break;
                case MagicOperator.OpOr: v = unchecked((sbyte)(v | (sbyte)m.NumericMask)); break;
                case MagicOperator.OpXor: v = unchecked((sbyte)(v ^ (sbyte)m.NumericMask)); break;
                case MagicOperator.OpAdd: v = unchecked((sbyte)(v + (sbyte)m.NumericMask)); break;
                case MagicOperator.OpMinus: v = unchecked((sbyte)(v - (sbyte)m.NumericMask)); break;
                case MagicOperator.OpMultiply: v = unchecked((sbyte)(v * (sbyte)m.NumericMask)); break;
                case MagicOperator.OpDivide:
                    if ((sbyte)m.NumericMask == 0) return false;
                    v = unchecked((sbyte)(v / (sbyte)m.NumericMask)); break;
                case MagicOperator.OpModulo:
                    if ((sbyte)m.NumericMask == 0) return false;
                    v = unchecked((sbyte)(v % (sbyte)m.NumericMask)); break;
            }

            p.Sb = v;
        }

        if ((m.MaskOp & MagicOperator.OpInverse) != 0)
        {
            p.Sb = unchecked((sbyte)~p.Sb);
        }

        return true;
    }

    // cvt_16() (src/softmagic.c:1145-1150): DO_CVT(m, h, 16).
    private static bool Cvt16(MagicRule m, ExtractedValue p)
        => (m.Flags & RuleFlags.Unsigned) != 0 ? Mask16Unsigned(p, m) : Mask16Signed(p, m);

    private static bool Mask16Unsigned(ExtractedValue p, MagicRule m)
    {
        if (m.NumericMask != 0)
        {
            // size == 16: CHECKOVFL does nothing; the CAST(type, m->num_mask) == 0
            // divide guard applies (src/softmagic.c:1119-1123).
            ushort v = p.H;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd: v = unchecked((ushort)(v & (ushort)m.NumericMask)); break;
                case MagicOperator.OpOr: v = unchecked((ushort)(v | (ushort)m.NumericMask)); break;
                case MagicOperator.OpXor: v = unchecked((ushort)(v ^ (ushort)m.NumericMask)); break;
                case MagicOperator.OpAdd: v = unchecked((ushort)(v + (ushort)m.NumericMask)); break;
                case MagicOperator.OpMinus: v = unchecked((ushort)(v - (ushort)m.NumericMask)); break;
                case MagicOperator.OpMultiply: v = unchecked((ushort)(v * (ushort)m.NumericMask)); break;
                case MagicOperator.OpDivide:
                    if ((ushort)m.NumericMask == 0) return false;
                    v = unchecked((ushort)(v / (ushort)m.NumericMask)); break;
                case MagicOperator.OpModulo:
                    if ((ushort)m.NumericMask == 0) return false;
                    v = unchecked((ushort)(v % (ushort)m.NumericMask)); break;
            }

            p.H = v;
        }

        if ((m.MaskOp & MagicOperator.OpInverse) != 0)
        {
            p.H = unchecked((ushort)~p.H);
        }

        return true;
    }

    private static bool Mask16Signed(ExtractedValue p, MagicRule m)
    {
        if (m.NumericMask != 0)
        {
            short v = p.Sh;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd: v = unchecked((short)(v & (short)m.NumericMask)); break;
                case MagicOperator.OpOr: v = unchecked((short)(v | (short)m.NumericMask)); break;
                case MagicOperator.OpXor: v = unchecked((short)(v ^ (short)m.NumericMask)); break;
                case MagicOperator.OpAdd: v = unchecked((short)(v + (short)m.NumericMask)); break;
                case MagicOperator.OpMinus: v = unchecked((short)(v - (short)m.NumericMask)); break;
                case MagicOperator.OpMultiply: v = unchecked((short)(v * (short)m.NumericMask)); break;
                case MagicOperator.OpDivide:
                    if ((short)m.NumericMask == 0) return false;
                    v = unchecked((short)(v / (short)m.NumericMask)); break;
                case MagicOperator.OpModulo:
                    if ((short)m.NumericMask == 0) return false;
                    v = unchecked((short)(v % (short)m.NumericMask)); break;
            }

            p.Sh = v;
        }

        if ((m.MaskOp & MagicOperator.OpInverse) != 0)
        {
            p.Sh = unchecked((short)~p.Sh);
        }

        return true;
    }

    // cvt_32() (src/softmagic.c:1152-1157): DO_CVT(m, l, 32).
    private static bool Cvt32(MagicRule m, ExtractedValue p)
        => (m.Flags & RuleFlags.Unsigned) != 0 ? Mask32Unsigned(p, m) : Mask32Signed(p, m);

    private static bool Mask32Unsigned(ExtractedValue p, MagicRule m)
    {
        if (m.NumericMask != 0)
        {
            uint v = p.L;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd: v = unchecked(v & (uint)m.NumericMask); break;
                case MagicOperator.OpOr: v = unchecked(v | (uint)m.NumericMask); break;
                case MagicOperator.OpXor: v = unchecked(v ^ (uint)m.NumericMask); break;
                case MagicOperator.OpAdd: v = unchecked(v + (uint)m.NumericMask); break;
                case MagicOperator.OpMinus: v = unchecked(v - (uint)m.NumericMask); break;
                case MagicOperator.OpMultiply: v = unchecked(v * (uint)m.NumericMask); break;
                case MagicOperator.OpDivide:
                    if ((uint)m.NumericMask == 0) return false;
                    v /= (uint)m.NumericMask; break;
                case MagicOperator.OpModulo:
                    if ((uint)m.NumericMask == 0) return false;
                    v %= (uint)m.NumericMask; break;
            }

            p.L = v;
        }

        if ((m.MaskOp & MagicOperator.OpInverse) != 0)
        {
            p.L = unchecked(~p.L);
        }

        return true;
    }

    private static bool Mask32Signed(ExtractedValue p, MagicRule m)
    {
        if (m.NumericMask != 0)
        {
            int v = p.Sl;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd: v = unchecked(v & (int)m.NumericMask); break;
                case MagicOperator.OpOr: v = unchecked(v | (int)m.NumericMask); break;
                case MagicOperator.OpXor: v = unchecked(v ^ (int)m.NumericMask); break;
                case MagicOperator.OpAdd: v = unchecked(v + (int)m.NumericMask); break;
                case MagicOperator.OpMinus: v = unchecked(v - (int)m.NumericMask); break;
                case MagicOperator.OpMultiply: v = unchecked(v * (int)m.NumericMask); break;
                case MagicOperator.OpDivide:
                    // CHECKOVFL(type, a, b, 32, 1) (src/softmagic.c:1103-1107)
                    if (v == int.MinValue && (int)m.NumericMask == -1) return false;
                    if ((int)m.NumericMask == 0) return false; // (src/softmagic.c:1119-1121)
                    v /= (int)m.NumericMask; break;
                case MagicOperator.OpModulo:
                    if (v == int.MinValue && (int)m.NumericMask == -1) return false; // CHECKOVFL
                    if ((int)m.NumericMask == 0) return false;
                    v %= (int)m.NumericMask; break;
            }

            p.Sl = v;
        }

        if ((m.MaskOp & MagicOperator.OpInverse) != 0)
        {
            p.Sl = unchecked(~p.Sl);
        }

        return true;
    }

    // cvt_64() (src/softmagic.c:1159-1164): DO_CVT(m, q, 64).
    private static bool Cvt64(MagicRule m, ExtractedValue p)
        => (m.Flags & RuleFlags.Unsigned) != 0 ? Mask64Unsigned(p, m) : Mask64Signed(p, m);

    private static bool Mask64Unsigned(ExtractedValue p, MagicRule m)
    {
        if (m.NumericMask != 0)
        {
            ulong v = p.Q;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd: v &= m.NumericMask; break;
                case MagicOperator.OpOr: v |= m.NumericMask; break;
                case MagicOperator.OpXor: v ^= m.NumericMask; break;
                case MagicOperator.OpAdd: v = unchecked(v + m.NumericMask); break;
                case MagicOperator.OpMinus: v = unchecked(v - m.NumericMask); break;
                case MagicOperator.OpMultiply: v = unchecked(v * m.NumericMask); break;
                case MagicOperator.OpDivide:
                    if (m.NumericMask == 0) return false;
                    v /= m.NumericMask; break;
                case MagicOperator.OpModulo:
                    if (m.NumericMask == 0) return false;
                    v %= m.NumericMask; break;
            }

            p.Q = v;
        }

        if ((m.MaskOp & MagicOperator.OpInverse) != 0)
        {
            p.Q = ~p.Q;
        }

        return true;
    }

    private static bool Mask64Signed(ExtractedValue p, MagicRule m)
    {
        if (m.NumericMask != 0)
        {
            long v = p.Sq;
            long mask = unchecked((long)m.NumericMask);
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd: v &= mask; break;
                case MagicOperator.OpOr: v |= mask; break;
                case MagicOperator.OpXor: v ^= mask; break;
                case MagicOperator.OpAdd: v = unchecked(v + mask); break;
                case MagicOperator.OpMinus: v = unchecked(v - mask); break;
                case MagicOperator.OpMultiply: v = unchecked(v * mask); break;
                case MagicOperator.OpDivide:
                    // CHECKOVFL(type, a, b, 64, 1) (src/softmagic.c:1108-1110)
                    if (v == long.MinValue && mask == -1) return false;
                    if (mask == 0) return false; // (src/softmagic.c:1119-1121)
                    v /= mask; break;
                case MagicOperator.OpModulo:
                    if (v == long.MinValue && mask == -1) return false; // CHECKOVFL
                    if (mask == 0) return false; // (subset of the outer guard; CAST(int64_t, v) == 0 needs num_mask == 0)
                    v %= mask; break;
            }

            p.Sq = v;
        }

        if ((m.MaskOp & MagicOperator.OpInverse) != 0)
        {
            p.Sq = unchecked(~p.Sq);
        }

        return true;
    }

    // cvt_float() (src/softmagic.c:1185-1190): DO_CVT2(f, float).
    // Only ADD, MINUS, MULTIPLY and DIVIDE mask operations are supported
    // (src/softmagic.c:1169-1184); FILE_OPINVERSE is not applied to floats.
    private static bool CvtFloat(MagicRule m, ExtractedValue p)
    {
        if (m.NumericMask != 0)
        {
            float f = p.F;
            float mask = (float)m.NumericMask;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAdd: f += mask; break;
                case MagicOperator.OpMinus: f -= mask; break;
                case MagicOperator.OpMultiply: f *= mask; break;
                case MagicOperator.OpDivide:
                    if (mask == 0) return false; // (src/softmagic.c:1177-1179)
                    f /= mask; break;
            }

            p.F = f;
        }

        return true;
    }

    // cvt_double() (src/softmagic.c:1192-1197): DO_CVT2(d, double).
    private static bool CvtDouble(MagicRule m, ExtractedValue p)
    {
        if (m.NumericMask != 0)
        {
            double d = p.D;
            double mask = m.NumericMask;
            switch (m.MaskOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAdd: d += mask; break;
                case MagicOperator.OpMinus: d -= mask; break;
                case MagicOperator.OpMultiply: d *= mask; break;
                case MagicOperator.OpDivide:
                    if (mask == 0) return false; // (src/softmagic.c:1177-1179)
                    d /= mask; break;
            }

            p.D = d;
        }

        return true;
    }
}
