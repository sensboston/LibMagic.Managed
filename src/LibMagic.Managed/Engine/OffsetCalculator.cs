// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of msetoffset (lines 1569-1618), moffset (lines 863-1000),
// do_ops (lines 1516-1567), and indirect offset resolution in mget (lines 1699-1870).

using System.Buffers.Binary;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Computes rule evaluation offsets, end-of-match offsets, and indirect pointer offsets.
/// Port of <c>msetoffset</c>, <c>moffset</c>, <c>do_ops</c>, and <c>INDIR</c> handling
/// from <c>src/softmagic.c</c>.
/// </summary>
internal static class OffsetCalculator
{
    /// <summary>
    /// Sets the active buffer span and starting offset for evaluating <paramref name="rule"/>.
    /// Port of <c>msetoffset</c> (src/softmagic.c:1569-1618).
    /// </summary>
    public static bool SetOffset(
        MagicRule rule,
        InputBuffer source,
        ref InputBuffer activeBuffer,
        uint baseOffset,
        uint contLevel,
        ref uint msOffset,
        ref uint msEndOffset)
    {
        if ((rule.Flags & RuleFlags.OffNegative) != 0)
        {
            if (contLevel > 0 && (rule.Flags & (RuleFlags.OffAdd | RuleFlags.IndirOffAdd)) != 0)
            {
                activeBuffer = new InputBuffer(source.FrontBuffer);
                msOffset = unchecked((uint)(-rule.Offset));
                msEndOffset = 0;
                return true;
            }

            if (!source.FillEndBuffer())
            {
                return false;
            }

            if (baseOffset != 0)
            {
                return false;
            }

            uint mag = unchecked((uint)rule.Offset);
            if (!source.HasStream)
            {
                if (mag > (ulong)source.FrontBuffer.Length)
                {
                    return false;
                }

                msEndOffset = msOffset = unchecked((uint)(source.FrontBuffer.Length - (int)mag));
            }
            else
            {
                if (mag > (ulong)source.EndBuffer.Length)
                {
                    return false;
                }

                activeBuffer = new InputBuffer(source.EndBuffer);
                msEndOffset = msOffset = unchecked((uint)(source.EndBuffer.Length - (int)mag));
            }

            return true;
        }

        if ((rule.Flags & RuleFlags.OffPositive) != 0 || contLevel == 0)
        {
            activeBuffer = new InputBuffer(source.FrontBuffer);
            msOffset = unchecked((uint)rule.Offset);
            msEndOffset = 0;
        }
        else
        {
            msOffset = unchecked(msEndOffset + (uint)rule.Offset);
        }

        return true;
    }

    /// <summary>
    /// Applies an indirect offset arithmetic/bitwise operation with upstream overflow checks.
    /// Port of <c>do_ops</c> (src/softmagic.c:1516-1567).
    /// </summary>
    /// <returns><see langword="true"/> on success; <see langword="false"/> on overflow.</returns>
    public static bool DoOps(MagicRule rule, out uint result, long lhs, long off)
    {
        result = 0;

        // Upstream: if (lhs >= UINT_MAX || lhs <= INT_MIN || off >= UINT_MAX || off <= INT_MIN) return 1;
        if (lhs >= uint.MaxValue || lhs <= int.MinValue ||
            off >= uint.MaxValue || off <= int.MinValue)
        {
            return false;
        }

        long offset;
        if (off != 0)
        {
            switch (rule.IndirectOp & MagicOperator.OpsMask)
            {
                case MagicOperator.OpAnd:
                    offset = lhs & off;
                    break;
                case MagicOperator.OpOr:
                    offset = lhs | off;
                    break;
                case MagicOperator.OpXor:
                    offset = lhs ^ off;
                    break;
                case MagicOperator.OpAdd:
                    offset = lhs + off;
                    break;
                case MagicOperator.OpMinus:
                    offset = lhs - off;
                    break;
                case MagicOperator.OpMultiply:
                    offset = lhs * off;
                    break;
                case MagicOperator.OpDivide:
                    offset = lhs / off;
                    break;
                case MagicOperator.OpModulo:
                    offset = lhs % off;
                    break;
                default:
                    offset = lhs;
                    break;
            }
        }
        else
        {
            offset = lhs;
        }

        if ((rule.IndirectOp & MagicOperator.OpInverse) != 0)
        {
            offset = ~offset;
        }

        if (offset >= uint.MaxValue)
        {
            return false;
        }

        result = unchecked((uint)offset);
        return true;
    }

    /// <summary>
    /// Resolves an indirect (<c>INDIR</c>) and optional nested indirect (<c>FILE_OPINDIRECT</c>)
    /// pointer offset against <paramref name="buffer"/>.
    /// Port of <c>INDIR</c> handling in <c>mget</c> (src/softmagic.c:1699-1870).
    /// </summary>
    public static bool ResolveIndirectOffset(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint contLevel,
        uint msEndOffset,
        ref uint offset)
    {
        if ((rule.Flags & RuleFlags.Indir) == 0)
        {
            return true;
        }

        var extracted = new ExtractedValue();
        ValueExtractor.Extract(rule, buffer, offset, extracted, indir: true);
        return ResolveIndirectOffset(rule, buffer, extracted, contLevel, msEndOffset, flip: false, ref offset);
    }

    /// <summary>
    /// Resolves an indirect (<c>INDIR</c>) and optional nested indirect (<c>FILE_OPINDIRECT</c>)
    /// pointer offset using the pre-copied <paramref name="extracted"/> union (copied at
    /// <c>offset + baseOffset</c> by the initial <c>mcopy()</c>) and <c>cvt_flip()</c> endian
    /// flipping. Port of <c>INDIR</c> handling in <c>mget</c> (src/softmagic.c:1699-1870).
    /// </summary>
    public static bool ResolveIndirectOffset(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        ExtractedValue extracted,
        uint contLevel,
        uint parentLevelOffset,
        bool flip,
        ref uint offset)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(extracted);

        if ((rule.Flags & RuleFlags.Indir) == 0)
        {
            return true;
        }

        // mget checks the relative offset, even when mcopy added a use base.
        MagicFileType inType = ValueConverter.CvtFlip(rule.IndirectType, flip);
        long off = rule.IndirectOffset;
        bool signed = (rule.IndirectOp & MagicOperator.OpSigned) != 0;

        if ((rule.IndirectOp & MagicOperator.OpIndirect) != 0)
        {
            long nestedPos = (long)offset + off;
            if (InputBuffer.OffsetOutOfBounds(buffer.Length, nestedPos, 0))
            {
                return false;
            }

            if (inType == MagicFileType.Octal)
            {
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, offset, rule.ValueLength))
                {
                    return false;
                }

                off = unchecked((long)ParseOctal(extracted.ReadBytes(0, ExtractedValue.MaxBytes)));
            }
            else if (!TryReadIndirectScalar(buffer, nestedPos, inType, rule.ValueLength, signed, applyId3: false, out off))
            {
                return false;
            }
        }

        if (!TryReadIndirectScalarFromExtracted(extracted, buffer.Length, offset, inType, rule.ValueLength, signed, out long lhs))
        {
            return false;
        }

        if (!DoOps(rule, out offset, lhs, off))
        {
            return false;
        }

        if ((rule.Flags & RuleFlags.IndirOffAdd) != 0)
        {
            if (contLevel == 0)
            {
                return false;
            }

            offset = unchecked(offset + parentLevelOffset);
            if (offset == 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Computes the length <c>moffset()</c> adds to the rule offset for a string rule
    /// whose relation is neither <c>'='</c> nor <c>'!'</c>: the C <c>strlen(p-&gt;s)</c>
    /// after the optional newline cut plus the FILE_PSTRING length prefix
    /// (src/softmagic.c:904-921).
    /// </summary>
    /// <remarks>
    /// The cut applies when the rule pattern starts with a NUL byte
    /// (<c>*m-&gt;value.s == '\0'</c>), i.e. for patterns whose first byte is
    /// <c>\0</c>: everything from the first <c>\r</c> or <c>\n</c> is treated as the
    /// end of the line, so the length ends there. Upstream performs the cut in place on
    /// <c>ms-&gt;ms_value</c>, and the same mangled value is what <c>mprint()</c> later
    /// prints ("eat *trailing* return"), so <paramref name="value"/> is modified the same
    /// way here. <c>mconvert()</c> guarantees a NUL inside the union, so the scan can
    /// never run past its 128 bytes.
    /// </remarks>
    /// <returns><see langword="false"/> when the FILE_PSTRING length prefix is invalid (moffset() returns -1).</returns>
    public static bool ComputeStringMatchLength(MagicRule rule, ExtractedValue value, out int matchLength)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);
        matchLength = 0;

        if (rule.Type == MagicFileType.PString && GetPStringLengthSize(rule) < 0)
        {
            return false; // file_pstring_length_size() == FILE_BADSIZE -> return -1
        }

        ReadOnlySpan<byte> p = value.ReadBytes(0, ExtractedValue.MaxBytes);

        // if (*m->value.s == '\0') p->s[strcspn(p->s, "\r\n")] = '\0';
        // (src/softmagic.c:912-914). True for an empty pattern and for the 'x' relation
        // (getvalue() is not called, so m->value.s stays all NUL).
        if (rule.Value.ReadBytes(0, 1)[0] == 0)
        {
            for (int i = 0; i < p.Length; i++)
            {
                if (p[i] is (byte)'\r' or (byte)'\n')
                {
                    value.WriteBytes([0], i);
                    break;
                }
            }
        }

        // o = ms->offset + strlen(p->s) (src/softmagic.c:915); NUL-terminated by
        // mconvert(), so the first NUL inside the union ends the scan.
        int length = 0;
        while (length < ExtractedValue.MaxBytes && value.ReadBytes(length, 1)[0] != 0)
        {
            length++;
        }

        // if (m->type == FILE_PSTRING) o += file_pstring_length_size(ms, m);
        // (src/softmagic.c:917-921)
        if (rule.Type == MagicFileType.PString)
        {
            length += GetPStringLengthSize(rule);
        }

        matchLength = length;
        return true;
    }

    /// <summary>
    /// Computes the end offset after a matched rule for continuation rules.
    /// Port of <c>moffset</c> (src/softmagic.c:863-1000). The
    /// <paramref name="matchedStringLength"/> argument for string rules is produced by
    /// <see cref="ComputeStringMatchLength"/>.
    /// </summary>
    public static bool ComputeNextOffset(
        MagicRule rule,
        uint msOffset,
        int matchedStringLength,
        int searchOffset,
        int searchMatchLength,
        uint baseOffset,
        out int nextOffset)
    {
        nextOffset = 0;

        switch (rule.Type)
        {
            case MagicFileType.Byte:
                nextOffset = unchecked((int)(msOffset + 1));
                return true;

            case MagicFileType.Short:
            case MagicFileType.BeShort:
            case MagicFileType.LeShort:
            case MagicFileType.MsDosDate:
            case MagicFileType.LeMsDosDate:
            case MagicFileType.BeMsDosDate:
            case MagicFileType.MsDosTime:
            case MagicFileType.LeMsDosTime:
            case MagicFileType.BeMsDosTime:
                nextOffset = unchecked((int)(msOffset + 2));
                return true;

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
                nextOffset = unchecked((int)(msOffset + 4));
                return true;

            case MagicFileType.Quad:
            case MagicFileType.BeQuad:
            case MagicFileType.LeQuad:
            case MagicFileType.QDate:
            case MagicFileType.BeQDate:
            case MagicFileType.LeQDate:
            case MagicFileType.QLDate:
            case MagicFileType.BeQLDate:
            case MagicFileType.LeQLDate:
            case MagicFileType.Double:
            case MagicFileType.BeDouble:
            case MagicFileType.LeDouble:
                nextOffset = unchecked((int)(msOffset + 8));
                return true;

            case MagicFileType.String:
            case MagicFileType.PString:
            case MagicFileType.BeString16:
            case MagicFileType.LeString16:
            case MagicFileType.Octal:
                // o = ms->offset + <delta>; a negative delta is moffset() having
                // returned -1 (invalid FILE_PSTRING length size), which drops the
                // continuations (src/softmagic.c:922-925).
                if (matchedStringLength < 0)
                {
                    return false;
                }

                nextOffset = unchecked((int)(msOffset + (uint)matchedStringLength));
                return true;

            case MagicFileType.Regex:
                int regexLen = (rule.StringFlags & StringModifierFlags.RegexOffsetStart) == 0 ? searchMatchLength : 0;
                nextOffset = unchecked(searchOffset + regexLen - (int)baseOffset);
                return true;

            case MagicFileType.Search:
                int searchLen = (rule.StringFlags & StringModifierFlags.RegexOffsetStart) == 0 ? rule.ValueLength : 0;
                nextOffset = unchecked(searchOffset + searchLen - (int)baseOffset);
                return true;

            case MagicFileType.Clear:
            case MagicFileType.Default:
            case MagicFileType.Indirect:
            case MagicFileType.Offset:
            case MagicFileType.Use:
                nextOffset = unchecked((int)msOffset);
                return true;

            case MagicFileType.Name:
            case MagicFileType.QWDDate:
            case MagicFileType.BeQWDDate:
            case MagicFileType.LeQWDDate:
                // FILE_NAME and FILE_QWDATE/BEQWDATE/LEQWDATE hit `default: o = 0; break;`
                // in moffset() (src/softmagic.c:999-1012).
                nextOffset = 0;
                return true;

            case MagicFileType.BeGuid:
            case MagicFileType.LeGuid:
            case MagicFileType.Guid:
                nextOffset = unchecked((int)(msOffset + 16));
                return true;

            default:
                nextOffset = 0;
                return false;
        }
    }

    /// <summary>file_pstring_length_size() (src/apprentice.c:3629-3645) for a rule's flags.</summary>
    internal static int GetPStringLengthSize(MagicRule rule)
    {
        if ((rule.StringFlags & StringModifierFlags.PString1Be) != 0 ||
            (rule.StringFlags & StringModifierFlags.PString1Le) != 0)
        {
            return 1;
        }

        if ((rule.StringFlags & StringModifierFlags.PString2Be) != 0 ||
            (rule.StringFlags & StringModifierFlags.PString2Le) != 0)
        {
            return 2;
        }

        if ((rule.StringFlags & StringModifierFlags.PString4Be) != 0 ||
            (rule.StringFlags & StringModifierFlags.PString4Le) != 0)
        {
            return 4;
        }

        return 1;
    }

    private static bool TryReadIndirectScalarFromExtracted(
        ExtractedValue extracted,
        int bufferLength,
        long offset,
        MagicFileType inType,
        byte valueLength,
        bool signed,
        out long value)
    {
        value = 0;

        switch (inType)
        {
            case MagicFileType.Byte:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, 1))
                {
                    return false;
                }
                byte b = extracted.B;
                value = signed ? (sbyte)b : b;
                return true;

            case MagicFileType.Short:
            case MagicFileType.LeShort:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, 2))
                {
                    return false;
                }
                ushort les = BinaryPrimitives.ReadUInt16LittleEndian(extracted.ReadBytes(0, 2));
                value = signed ? (short)les : les;
                return true;

            case MagicFileType.BeShort:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, 2))
                {
                    return false;
                }
                ushort bes = BinaryPrimitives.ReadUInt16BigEndian(extracted.ReadBytes(0, 2));
                value = signed ? (short)bes : bes;
                return true;

            case MagicFileType.Long:
            case MagicFileType.LeLong:
            case MagicFileType.LeId3:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, 4))
                {
                    return false;
                }
                uint lel = BinaryPrimitives.ReadUInt32LittleEndian(extracted.ReadBytes(0, 4));
                if (inType == MagicFileType.LeId3)
                {
                    lel = ConvertId3(lel);
                }
                value = signed ? (int)lel : lel;
                return true;

            case MagicFileType.BeLong:
            case MagicFileType.BeId3:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, 4))
                {
                    return false;
                }
                uint bel = BinaryPrimitives.ReadUInt32BigEndian(extracted.ReadBytes(0, 4));
                if (inType == MagicFileType.BeId3)
                {
                    bel = ConvertId3(bel);
                }
                value = signed ? (int)bel : bel;
                return true;

            case MagicFileType.MeLong:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, 4))
                {
                    return false;
                }
                ReadOnlySpan<byte> meSpan = extracted.ReadBytes(0, 4);
                uint mel = ((uint)meSpan[1] << 24) | ((uint)meSpan[0] << 16) | ((uint)meSpan[3] << 8) | meSpan[2];
                value = signed ? (int)mel : mel;
                return true;

            case MagicFileType.LeQuad:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, 8))
                {
                    return false;
                }
                ulong leq = BinaryPrimitives.ReadUInt64LittleEndian(extracted.ReadBytes(0, 8));
                value = unchecked((long)leq);
                return true;

            case MagicFileType.BeQuad:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, 8))
                {
                    return false;
                }
                ulong beq = BinaryPrimitives.ReadUInt64BigEndian(extracted.ReadBytes(0, 8));
                value = unchecked((long)beq);
                return true;

            case MagicFileType.Octal:
                if (InputBuffer.OffsetOutOfBounds(bufferLength, offset, valueLength))
                {
                    return false;
                }
                ulong oct = ParseOctal(extracted.ReadBytes(0, ExtractedValue.MaxBytes));
                value = unchecked((long)oct);
                return true;

            default:
                return false;
        }
    }

    private static bool TryReadIndirectScalar(
        ReadOnlySpan<byte> buffer,
        long pos,
        MagicFileType inType,
        byte valueLength,
        bool signed,
        bool applyId3,
        out long value)
    {
        value = 0;

        switch (inType)
        {
            case MagicFileType.Byte:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, 1))
                {
                    return false;
                }
                byte b = buffer[(int)pos];
                value = signed ? (sbyte)b : b;
                return true;

            case MagicFileType.Short:
            case MagicFileType.LeShort:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, 2))
                {
                    return false;
                }
                ushort les = BinaryPrimitives.ReadUInt16LittleEndian(buffer.Slice((int)pos, 2));
                value = signed ? (short)les : les;
                return true;

            case MagicFileType.BeShort:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, 2))
                {
                    return false;
                }
                ushort bes = BinaryPrimitives.ReadUInt16BigEndian(buffer.Slice((int)pos, 2));
                value = signed ? (short)bes : bes;
                return true;

            case MagicFileType.Long:
            case MagicFileType.LeLong:
            case MagicFileType.LeId3:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, 4))
                {
                    return false;
                }
                uint lel = BinaryPrimitives.ReadUInt32LittleEndian(buffer.Slice((int)pos, 4));
                if (applyId3 && inType == MagicFileType.LeId3)
                {
                    lel = ConvertId3(lel);
                }
                value = signed ? (int)lel : lel;
                return true;

            case MagicFileType.BeLong:
            case MagicFileType.BeId3:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, 4))
                {
                    return false;
                }
                uint bel = BinaryPrimitives.ReadUInt32BigEndian(buffer.Slice((int)pos, 4));
                if (applyId3 && inType == MagicFileType.BeId3)
                {
                    bel = ConvertId3(bel);
                }
                value = signed ? (int)bel : bel;
                return true;

            case MagicFileType.MeLong:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, 4))
                {
                    return false;
                }
                ReadOnlySpan<byte> meSpan = buffer.Slice((int)pos, 4);
                uint mel = ((uint)meSpan[1] << 24) | ((uint)meSpan[0] << 16) | ((uint)meSpan[3] << 8) | meSpan[2];
                value = signed ? (int)mel : mel;
                return true;

            case MagicFileType.LeQuad:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, 8))
                {
                    return false;
                }
                ulong leq = BinaryPrimitives.ReadUInt64LittleEndian(buffer.Slice((int)pos, 8));
                value = unchecked((long)leq);
                return true;

            case MagicFileType.BeQuad:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, 8))
                {
                    return false;
                }
                ulong beq = BinaryPrimitives.ReadUInt64BigEndian(buffer.Slice((int)pos, 8));
                value = unchecked((long)beq);
                return true;

            case MagicFileType.Octal:
                if (InputBuffer.OffsetOutOfBounds(buffer.Length, pos, valueLength))
                {
                    return false;
                }
                int octLen = Math.Min((int)(buffer.Length - pos), ExtractedValue.MaxBytes);
                ulong oct = ParseOctal(buffer.Slice((int)pos, octLen));
                value = unchecked((long)oct);
                return true;

            default:
                return false;
        }
    }

    private static uint ConvertId3(uint value)
    {
        return ((value & 0x7f000000u) >> 3) |
               ((value & 0x007f0000u) >> 2) |
               ((value & 0x00007f00u) >> 1) |
               (value & 0x0000007fu);
    }

    private static ulong ParseOctal(ReadOnlySpan<byte> span)
    {
        int i = 0;
        while (i < span.Length && (span[i] == (byte)' ' || span[i] == (byte)'\t'))
        {
            i++;
        }

        ulong result = 0;
        while (i < span.Length)
        {
            byte c = span[i++];
            if (c < (byte)'0' || c > (byte)'7')
            {
                break;
            }
            result = (result << 3) | (uint)(c - (byte)'0');
        }

        return result;
    }
}
