// Upstream: src/cdf.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of cdf_read_header, cdf_read_sat, cdf_read_ssat, cdf_read_dir, cdf_read_short_stream,
// cdf_read_long_sector_chain, cdf_read_short_sector_chain, cdf_read_sector_chain,
// cdf_read_user_stream, cdf_unpack_summary_info, cdf_read_property_info, cdf_unpack_catalog.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace LibMagic.Managed.Builtins.Cdf;

internal readonly ref struct CdfDataReader
{
    private readonly ReadOnlySpan<byte> _span;
    private readonly Stream? _stream;

    public CdfDataReader(ReadOnlySpan<byte> span, Stream? stream)
    {
        _span = span;
        _stream = stream is { CanSeek: true } ? stream : null;
    }

    public bool TryReadExact(long offset, Span<byte> destination)
    {
        if (offset < 0 || offset > long.MaxValue - destination.Length)
        {
            return false;
        }

        if (offset + destination.Length <= _span.Length)
        {
            _span.Slice((int)offset, destination.Length).CopyTo(destination);
            return true;
        }

        if (_stream is null)
        {
            return false;
        }

        long savedPos = _stream.Position;
        try
        {
            if (offset + destination.Length > _stream.Length)
            {
                return false;
            }

            _stream.Position = offset;
            int total = 0;
            while (total < destination.Length)
            {
                int n = _stream.Read(destination[total..]);
                if (n == 0)
                {
                    return false;
                }

                total += n;
            }

            return true;
        }
        catch (IOException)
        {
            return false;
        }
        finally
        {
            if (_stream.CanSeek)
            {
                _stream.Position = savedPos;
            }
        }
    }
}

internal static class CdfReader
{
    private static readonly (uint Id, string Name)[] PropertyNames =
    [
        (CdfConstants.PropIdCodePage, "Code page"),
        (CdfConstants.PropIdTitle, "Title"),
        (CdfConstants.PropIdSubject, "Subject"),
        (CdfConstants.PropIdAuthor, "Author"),
        (CdfConstants.PropIdKeywords, "Keywords"),
        (CdfConstants.PropIdComments, "Comments"),
        (CdfConstants.PropIdTemplate, "Template"),
        (CdfConstants.PropIdLastSavedBy, "Last Saved By"),
        (CdfConstants.PropIdRevisionNumber, "Revision Number"),
        (CdfConstants.PropIdTotalEditingTime, "Total Editing Time"),
        (CdfConstants.PropIdLastPrinted, "Last Printed"),
        (CdfConstants.PropIdCreateTime, "Create Time/Date"),
        (CdfConstants.PropIdLastSavedTime, "Last Saved Time/Date"),
        (CdfConstants.PropIdNumberOfPages, "Number of Pages"),
        (CdfConstants.PropIdNumberOfWords, "Number of Words"),
        (CdfConstants.PropIdNumberOfCharacters, "Number of Characters"),
        (CdfConstants.PropIdThumbnail, "Thumbnail"),
        (CdfConstants.PropIdNameOfApplication, "Name of Creating Application"),
        (CdfConstants.PropIdSecurity, "Security"),
        (CdfConstants.PropIdLocaleId, "Locale ID"),
    ];

    public static bool TryReadHeader(CdfDataReader reader, out CdfHeader? header)
    {
        Span<byte> buf = stackalloc byte[512];
        if (!reader.TryReadExact(0, buf))
        {
            header = null;
            return false;
        }

        ulong magic = BinaryPrimitives.ReadUInt64LittleEndian(buf.Slice(0, 8));
        if (magic != CdfConstants.Magic)
        {
            header = null;
            return false;
        }

        ushort secSizeP2 = BinaryPrimitives.ReadUInt16LittleEndian(buf.Slice(30, 2));
        ushort shortSecSizeP2 = BinaryPrimitives.ReadUInt16LittleEndian(buf.Slice(32, 2));
        if (secSizeP2 > 20 || shortSecSizeP2 > 20)
        {
            header = null;
            return false;
        }

        var h = new CdfHeader
        {
            Magic = magic,
            Revision = BinaryPrimitives.ReadUInt16LittleEndian(buf.Slice(24, 2)),
            Version = BinaryPrimitives.ReadUInt16LittleEndian(buf.Slice(26, 2)),
            ByteOrder = BinaryPrimitives.ReadUInt16LittleEndian(buf.Slice(28, 2)),
            SecSizeP2 = secSizeP2,
            ShortSecSizeP2 = shortSecSizeP2,
            NumSectorsInSat = BinaryPrimitives.ReadUInt32LittleEndian(buf.Slice(44, 4)),
            SecIdFirstDirectory = BinaryPrimitives.ReadInt32LittleEndian(buf.Slice(48, 4)),
            MinSizeStandardStream = BinaryPrimitives.ReadUInt32LittleEndian(buf.Slice(56, 4)),
            SecIdFirstSectorInShortSat = BinaryPrimitives.ReadInt32LittleEndian(buf.Slice(60, 4)),
            NumSectorsInShortSat = BinaryPrimitives.ReadUInt32LittleEndian(buf.Slice(64, 4)),
            SecIdFirstSectorInMasterSat = BinaryPrimitives.ReadInt32LittleEndian(buf.Slice(68, 4)),
            NumSectorsInMasterSat = BinaryPrimitives.ReadUInt32LittleEndian(buf.Slice(72, 4)),
        };

        for (int i = 0; i < h.MasterSat.Length; i++)
        {
            h.MasterSat[i] = BinaryPrimitives.ReadInt32LittleEndian(buf.Slice(76 + (i * 4), 4));
        }

        header = h;
        return true;
    }

    public static bool TryReadSector(
        CdfDataReader reader,
        Span<byte> dest,
        CdfHeader h,
        int secId)
    {
        int ss = h.SectorSize;
        if (secId < 0 || ss <= 0 || dest.Length != ss)
        {
            return false;
        }

        long pos = unchecked((long)ss + ((long)secId * ss));
        return reader.TryReadExact(pos, dest);
    }

    public static bool TryReadShortSector(
        CdfStream shortStream,
        Span<byte> dest,
        CdfHeader h,
        int secId)
    {
        if (shortStream.Data is null || secId < 0)
        {
            return false;
        }

        int shortSs = h.ShortSectorSize;
        if (dest.Length != shortSs)
        {
            return false;
        }

        long pos = (long)secId * shortSs;
        long maxBytes = (long)h.SectorSize * shortStream.SectorCount;
        if (pos < 0 || pos + shortSs > maxBytes || pos + shortSs > shortStream.Data.Length)
        {
            return false;
        }

        shortStream.Data.AsSpan((int)pos, shortSs).CopyTo(dest);
        return true;
    }

    public static bool TryReadSat(CdfDataReader reader, CdfHeader h, out int[]? sat, out int satLen)
    {
        sat = null;
        satLen = 0;
        int ss = h.SectorSize;
        if (ss < 4)
        {
            return false;
        }

        int nsatPerSec = (ss / 4) - 1;
        int freeIdx = 0;
        for (; freeIdx < h.MasterSat.Length; freeIdx++)
        {
            if (h.MasterSat[freeIdx] == CdfConstants.SecIdFree)
            {
                break;
            }
        }

        uint secLimit = uint.MaxValue / (64u * (uint)ss);
        if ((nsatPerSec > 0 && h.NumSectorsInMasterSat > secLimit / (uint)nsatPerSec) ||
            (uint)freeIdx > secLimit)
        {
            return false;
        }

        ulong totalSectorsU = ((ulong)h.NumSectorsInMasterSat * (uint)nsatPerSec) + (uint)freeIdx;
        if (totalSectorsU > (ulong)(CdfConstants.MaxSatBytes / ss) ||
            totalSectorsU * (ulong)(ss / 4) > int.MaxValue)
        {
            return false;
        }

        int allocSectors = (int)totalSectorsU;
        byte[] rawSat = new byte[allocSectors * ss];
        int entriesPerSec = ss / 4;

        int i;
        for (i = 0; i < h.MasterSat.Length; i++)
        {
            if (h.MasterSat[i] < 0)
            {
                break;
            }

            if (i >= allocSectors ||
                !TryReadSector(reader, rawSat.AsSpan(ss * i, ss), h, h.MasterSat[i]))
            {
                return false;
            }
        }

        byte[] msaBytes = new byte[ss];
        int mid = h.SecIdFirstSectorInMasterSat;
        for (uint j = 0; j < h.NumSectorsInMasterSat; j++)
        {
            if (mid < 0)
            {
                break;
            }

            if (j >= CdfConstants.LoopLimit)
            {
                return false;
            }

            if (!TryReadSector(reader, msaBytes, h, mid))
            {
                return false;
            }

            bool done = false;
            for (int k = 0; k < nsatPerSec; k++, i++)
            {
                int sec = BinaryPrimitives.ReadInt32LittleEndian(msaBytes.AsSpan(k * 4, 4));
                if (sec < 0)
                {
                    done = true;
                    break;
                }

                if (i >= allocSectors)
                {
                    return false;
                }

                if (!TryReadSector(reader, rawSat.AsSpan(ss * i, ss), h, sec))
                {
                    return false;
                }
            }

            if (done)
            {
                break;
            }

            mid = BinaryPrimitives.ReadInt32LittleEndian(msaBytes.AsSpan(nsatPerSec * 4, 4));
        }

        satLen = i;
        int totalEntries = i * entriesPerSec;
        sat = new int[totalEntries];
        for (int idx = 0; idx < totalEntries; idx++)
        {
            sat[idx] = BinaryPrimitives.ReadInt32LittleEndian(rawSat.AsSpan(idx * 4, 4));
        }

        return true;
    }

    public static int CountChain(int[] sat, int satLen, int sid, int sectorSize)
    {
        if (sid == CdfConstants.SecIdEndOfChain)
        {
            return 0;
        }

        int maxSector = (int)(((long)satLen * sectorSize) / 4);
        int i = 0;
        for (int j = 0; sid >= 0; i++, j++)
        {
            if (j >= CdfConstants.LoopLimit || sid >= maxSector || sid >= sat.Length)
            {
                return -1;
            }

            sid = sat[sid];
        }

        return i == 0 ? -1 : i;
    }

    public static bool TryReadLongSectorChain(
        CdfDataReader reader,
        CdfHeader h,
        int[] sat,
        int satLen,
        int sid,
        uint len,
        CdfStream scn)
    {
        int ss = h.SectorSize;
        scn.Zero();
        int chainLen = CountChain(sat, satLen, sid, ss);
        scn.SectorCount = chainLen;
        scn.DirLength = Math.Max(h.MinSizeStandardStream, len);
        scn.SectorSize = ss;

        if (sid == CdfConstants.SecIdEndOfChain || len == 0 || chainLen < 0)
        {
            scn.Zero();
            return false;
        }

        long totalBytesLong = (long)chainLen * ss;
        if (totalBytesLong > int.MaxValue)
        {
            scn.Zero();
            return false;
        }

        scn.Data = new byte[(int)totalBytesLong];
        for (int i = 0, j = 0; sid >= 0; i++, j++)
        {
            if (j >= CdfConstants.LoopLimit || i >= scn.SectorCount)
            {
                scn.Zero();
                return false;
            }

            if (!TryReadSector(reader, scn.Data.AsSpan(i * ss, ss), h, sid))
            {
                scn.Zero();
                return false;
            }

            sid = sat[sid];
        }

        return true;
    }

    public static bool TryReadShortSectorChain(
        CdfHeader h,
        int[] ssat,
        int ssatLen,
        CdfStream shortStream,
        int sid,
        uint len,
        CdfStream scn)
    {
        int shortSs = h.ShortSectorSize;
        scn.Zero();
        int chainLen = CountChain(ssat, ssatLen, sid, h.SectorSize);
        if (chainLen < 0)
        {
            scn.Zero();
            return false;
        }

        long totalBytesLong = (long)chainLen * shortSs;
        if (totalBytesLong > int.MaxValue)
        {
            scn.Zero();
            return false;
        }

        scn.SectorCount = chainLen;
        scn.DirLength = len;
        scn.SectorSize = shortSs;
        scn.Data = new byte[(int)totalBytesLong];

        for (int i = 0, j = 0; sid >= 0; i++, j++)
        {
            if (j >= CdfConstants.LoopLimit || i >= scn.SectorCount)
            {
                scn.Zero();
                return false;
            }

            if (!TryReadShortSector(shortStream, scn.Data.AsSpan(i * shortSs, shortSs), h, sid))
            {
                scn.Zero();
                return false;
            }

            sid = ssat[sid];
        }

        return true;
    }

    public static bool TryReadSectorChain(
        CdfDataReader reader,
        CdfHeader h,
        int[] sat,
        int satLen,
        int[] ssat,
        int ssatLen,
        CdfStream shortStream,
        int sid,
        uint len,
        CdfStream scn)
    {
        if (len < h.MinSizeStandardStream && shortStream.Data is not null)
        {
            return TryReadShortSectorChain(h, ssat, ssatLen, shortStream, sid, len, scn);
        }

        return TryReadLongSectorChain(reader, h, sat, satLen, sid, len, scn);
    }

    public static bool TryReadSsat(
        CdfDataReader reader,
        CdfHeader h,
        int[] sat,
        int satLen,
        out int[]? ssat,
        out int ssatLen)
    {
        ssat = null;
        int ss = h.SectorSize;
        int sid = h.SecIdFirstSectorInShortSat;
        ssatLen = CountChain(sat, satLen, sid, ss);
        if (ssatLen < 0)
        {
            ssatLen = 0;
            return false;
        }

        long totalBytesLong = (long)ssatLen * ss;
        if (totalBytesLong > int.MaxValue)
        {
            ssatLen = 0;
            return false;
        }

        byte[] rawSsat = new byte[(int)totalBytesLong];
        for (int i = 0, j = 0; sid >= 0; i++, j++)
        {
            if (j >= CdfConstants.LoopLimit || i >= ssatLen)
            {
                return false;
            }

            if (!TryReadSector(reader, rawSsat.AsSpan(i * ss, ss), h, sid))
            {
                return false;
            }

            sid = sat[sid];
        }

        int entryCount = (ssatLen * ss) / 4;
        ssat = new int[entryCount];
        for (int idx = 0; idx < entryCount; idx++)
        {
            ssat[idx] = BinaryPrimitives.ReadInt32LittleEndian(rawSsat.AsSpan(idx * 4, 4));
        }

        return true;
    }

    public static bool TryReadDir(
        CdfDataReader reader,
        CdfHeader h,
        int[] sat,
        int satLen,
        out CdfDirectoryEntry[]? dir)
    {
        dir = null;
        int ss = h.SectorSize;
        int sid = h.SecIdFirstDirectory;
        int ns = CountChain(sat, satLen, sid, ss);
        if (ns < 0)
        {
            return false;
        }

        int nd = ss / CdfConstants.DirectorySize;
        long totalEntriesLong = (long)ns * nd;
        if (totalEntriesLong > int.MaxValue)
        {
            return false;
        }

        var entries = new CdfDirectoryEntry[(int)totalEntriesLong];
        byte[] buf = new byte[ss];

        for (int i = 0, j = 0; i < ns; i++, j++)
        {
            if (j >= CdfConstants.LoopLimit)
            {
                return false;
            }

            if (!TryReadSector(reader, buf, h, sid))
            {
                return false;
            }

            for (j = 0; j < nd; j++)
            {
                entries[(i * nd) + j] = UnpackDirEntry(buf.AsSpan(j * CdfConstants.DirectorySize, CdfConstants.DirectorySize));
            }

            sid = sat[sid];
        }

        dir = entries;
        return true;
    }

    private static CdfDirectoryEntry UnpackDirEntry(ReadOnlySpan<byte> buf)
    {
        var entry = new CdfDirectoryEntry
        {
            NameLen = BinaryPrimitives.ReadUInt16LittleEndian(buf.Slice(64, 2)),
            Type = buf[66],
            Color = buf[67],
            LeftChild = BinaryPrimitives.ReadInt32LittleEndian(buf.Slice(68, 4)),
            RightChild = BinaryPrimitives.ReadInt32LittleEndian(buf.Slice(72, 4)),
            Storage = BinaryPrimitives.ReadInt32LittleEndian(buf.Slice(76, 4)),
            StorageUuid0 = BinaryPrimitives.ReadUInt64LittleEndian(buf.Slice(80, 8)),
            StorageUuid1 = BinaryPrimitives.ReadUInt64LittleEndian(buf.Slice(88, 8)),
            Flags = BinaryPrimitives.ReadUInt32LittleEndian(buf.Slice(96, 4)),
            Created = BinaryPrimitives.ReadInt64LittleEndian(buf.Slice(100, 8)),
            Modified = BinaryPrimitives.ReadInt64LittleEndian(buf.Slice(108, 8)),
            StreamFirstSector = BinaryPrimitives.ReadInt32LittleEndian(buf.Slice(116, 4)),
            Size = BinaryPrimitives.ReadUInt32LittleEndian(buf.Slice(120, 4)),
        };

        for (int i = 0; i < 32; i++)
        {
            entry.Name[i] = BinaryPrimitives.ReadUInt16LittleEndian(buf.Slice(i * 2, 2));
        }

        return entry;
    }

    public static bool TryReadShortStream(
        CdfDataReader reader,
        CdfHeader h,
        int[] sat,
        int satLen,
        CdfDirectoryEntry[] dir,
        CdfStream shortStream,
        out CdfDirectoryEntry? rootStorage)
    {
        rootStorage = null;
        int idx = 0;
        for (; idx < dir.Length; idx++)
        {
            if (dir[idx].Type == CdfConstants.DirTypeRootStorage)
            {
                break;
            }
        }

        if (idx == dir.Length)
        {
            shortStream.Zero();
            return true;
        }

        CdfDirectoryEntry root = dir[idx];
        rootStorage = root;
        if (root.StreamFirstSector < 0)
        {
            shortStream.Zero();
            return true;
        }

        return TryReadLongSectorChain(
            reader,
            h,
            sat,
            satLen,
            root.StreamFirstSector,
            root.Size,
            shortStream);
    }

    public static bool NameEquals(string asciiNameWithNul, ushort[] utf16Name)
    {
        if (asciiNameWithNul.Length > utf16Name.Length)
        {
            return false;
        }

        for (int i = 0; i < asciiNameWithNul.Length; i++)
        {
            if (asciiNameWithNul[i] != utf16Name[i])
            {
                return false;
            }
        }

        return true;
    }

    public static int FindStream(CdfDirectoryEntry[] dir, string name, byte type)
    {
        string target = name + "\0";
        for (int i = 0; i < dir.Length; i++)
        {
            if (dir[i].Type == type && NameEquals(target, dir[i].Name))
            {
                return i + 1;
            }
        }

        return 0;
    }

    public static bool TryReadUserStream(
        CdfDataReader reader,
        CdfHeader h,
        int[] sat,
        int satLen,
        int[] ssat,
        int ssatLen,
        CdfStream shortStream,
        CdfDirectoryEntry[] dir,
        string name,
        CdfStream scn,
        out bool notFound)
    {
        int found = FindStream(dir, name, CdfConstants.DirTypeUserStream);
        if (found <= 0)
        {
            scn.Zero();
            notFound = true;
            return false;
        }

        notFound = false;
        CdfDirectoryEntry entry = dir[found - 1];
        return TryReadSectorChain(
            reader,
            h,
            sat,
            satLen,
            ssat,
            ssatLen,
            shortStream,
            entry.StreamFirstSector,
            entry.Size,
            scn);
    }

    public static bool TryUnpackSummaryInfo(
        CdfStream sst,
        CdfHeader h,
        out CdfSummaryInfoHeader? header,
        out CdfPropertyInfo[]? properties)
    {
        header = null;
        properties = null;
        if (!CheckStreamOffset(sst, h, 0, 28) ||
            !CheckStreamOffset(sst, h, CdfConstants.SectionDeclarationOffset, 20) ||
            sst.Data is null)
        {
            return false;
        }

        ReadOnlySpan<byte> data = sst.Data;
        header = new CdfSummaryInfoHeader
        {
            ByteOrder = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(0, 2)),
            OsVersion = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4, 2)),
            Os = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6, 2)),
            Count = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(24, 4)),
        };

        uint secOffset = BinaryPrimitives.ReadUInt32LittleEndian(
            data.Slice(CdfConstants.SectionDeclarationOffset + 16, 4));
        return TryReadPropertyInfo(sst, h, secOffset, out properties);
    }

    private static bool TryReadPropertyInfo(
        CdfStream sst,
        CdfHeader h,
        uint offs,
        out CdfPropertyInfo[]? info)
    {
        info = null;
        if (offs > uint.MaxValue / 4u || sst.Data is null)
        {
            return false;
        }

        long offsLong = offs;
        if (!CheckStreamOffset(sst, h, offsLong, 8))
        {
            return false;
        }

        ReadOnlySpan<byte> data = sst.Data;
        uint shLen = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice((int)offsLong, 4));
        if (shLen > CdfConstants.ShLenLimit || !CheckStreamOffset(sst, h, offsLong, shLen))
        {
            return false;
        }

        uint shProps = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice((int)offsLong + 4, 4));
        if (shProps > CdfConstants.PropLimit)
        {
            return false;
        }

        int pOff = (int)offsLong + 8;
        int eOff = (int)offsLong + (int)shLen;
        if (pOff >= eOff || !CheckStreamOffset(sst, h, eOff, 0))
        {
            return false;
        }

        var list = new List<CdfPropertyInfo>((int)shProps);
        for (int idx = 0; idx < (int)shProps; idx++)
        {
            list.Add(default);
        }

        int propCount = (int)shProps;
        for (int i = 0; i < propCount; i++)
        {
            if (!TryGetPropertyInfoPos(sst, h, data, pOff, eOff, i, out int qOff))
            {
                return false;
            }

            CdfPropertyInfo prop = list[i];
            prop.Id = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pOff + ((i << 1) * 4), 4));
            int left = eOff - qOff;
            if (left < 4)
            {
                return false;
            }

            prop.Type = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(qOff, 4));
            uint nelements;
            int slen;
            if ((prop.Type & CdfConstants.VectorFlag) != 0)
            {
                if (left < 8)
                {
                    return false;
                }

                nelements = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(qOff + 4, 4));
                if (nelements == 0 || nelements > CdfConstants.ElementLimit)
                {
                    return false;
                }

                slen = 2;
            }
            else
            {
                nelements = 1;
                slen = 1;
            }

            int o4 = slen * 4;
            if ((prop.Type & (CdfConstants.ArrayFlag | CdfConstants.ByRefFlag | CdfConstants.ReservedFlag)) != 0)
            {
                list[i] = prop;
                continue;
            }

            switch (prop.Type & CdfConstants.TypeMask)
            {
                case CdfConstants.PropNull:
                case CdfConstants.PropEmpty:
                case CdfConstants.PropClipboard:
                    break;
                case CdfConstants.PropSigned16:
                    if ((prop.Type & CdfConstants.VectorFlag) == 0 && eOff - (qOff + o4) >= 2)
                    {
                        prop.U16 = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(qOff + o4, 2));
                        prop.S16 = unchecked((short)prop.U16);
                    }

                    break;
                case CdfConstants.PropSigned32:
                case CdfConstants.PropBool:
                case CdfConstants.PropUnsigned32:
                case CdfConstants.PropFloat:
                    if ((prop.Type & CdfConstants.VectorFlag) == 0 && eOff - (qOff + o4) >= 4)
                    {
                        prop.U32 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(qOff + o4, 4));
                        prop.S32 = unchecked((int)prop.U32);
                        prop.F = BitConverter.Int32BitsToSingle(prop.S32);
                    }

                    break;
                case CdfConstants.PropSigned64:
                case CdfConstants.PropUnsigned64:
                case CdfConstants.PropDouble:
                case CdfConstants.PropFileTime:
                    if ((prop.Type & CdfConstants.VectorFlag) == 0 && eOff - (qOff + o4) >= 8)
                    {
                        prop.U64 = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(qOff + o4, 8));
                        prop.S64 = unchecked((long)prop.U64);
                        prop.Tp = prop.S64;
                        prop.D = BitConverter.Int64BitsToDouble(prop.S64);
                    }

                    break;
                case CdfConstants.PropLength32String:
                case CdfConstants.PropLength32WString:
                    if (nelements > 1)
                    {
                        if ((ulong)list.Count + nelements > CdfConstants.PropLimit)
                        {
                            return false;
                        }

                        for (uint add = 0; add < nelements; add++)
                        {
                            list.Add(default);
                        }
                    }

                    int origIdx = i;
                    for (uint j = 0; j < nelements && i < propCount; j++, i++)
                    {
                        if (o4 + 4 > left || qOff + (slen * 4) + 4 > eOff)
                        {
                            return false;
                        }

                        uint l = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(qOff + (slen * 4), 4));
                        o4 += 4;
                        if (l > (uint)(left - o4))
                        {
                            return false;
                        }

                        CdfPropertyInfo elem = list[i];
                        if (i == origIdx)
                        {
                            elem = prop;
                        }

                        elem.StrLen = l;
                        elem.StrOffset = qOff + o4;
                        list[i] = elem;

                        if ((l & 1u) != 0)
                        {
                            l++;
                        }

                        slen += (int)(l >> 1);
                        o4 = slen * 4;
                    }

                    i--;
                    continue;
            }

            list[i] = prop;
        }

        info = list.GetRange(0, propCount).ToArray();
        return true;
    }

    private static bool TryGetPropertyInfoPos(
        CdfStream sst,
        CdfHeader h,
        ReadOnlySpan<byte> data,
        int pOff,
        int eOff,
        int index,
        out int qOff)
    {
        qOff = 0;
        if (pOff >= eOff)
        {
            return false;
        }

        long tail = ((long)index << 1) + 1;
        if (!CheckStreamOffset(sst, h, pOff, (tail + 1) * 4))
        {
            return false;
        }

        uint ofs = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pOff + ((int)tail * 4), 4));
        if (ofs < 8)
        {
            return false;
        }

        ofs -= 8;
        if (ofs > (uint)(eOff - pOff))
        {
            return false;
        }

        qOff = pOff + (int)ofs;
        return true;
    }

    private static bool CheckStreamOffset(CdfStream sst, CdfHeader h, long pos, long tail)
    {
        int ss = sst.DirLength < h.MinSizeStandardStream ? h.ShortSectorSize : h.SectorSize;
        long total = (long)ss * sst.SectorCount;
        return pos >= 0 && tail >= 0 && pos + tail <= total && (sst.Data is null || pos + tail <= sst.Data.Length);
    }

    public static bool TryUnpackCatalog(
        CdfHeader h,
        CdfStream sst,
        out CdfCatalogEntry[]? entries)
    {
        entries = null;
        if (sst.Data is null)
        {
            return false;
        }

        int ss = sst.DirLength < h.MinSizeStandardStream ? h.ShortSectorSize : h.SectorSize;
        int eb = Math.Min(ss * sst.SectorCount, sst.Data.Length);
        ReadOnlySpan<byte> data = sst.Data.AsSpan(0, eb);

        int b = 0;
        int nr = 0;
        while (true)
        {
            if (b + 2 > eb)
            {
                break;
            }

            ushort recLen = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(b, 2));
            if (recLen == 0)
            {
                break;
            }

            nr++;
            b += recLen;
            if (b > eb)
            {
                break;
            }
        }

        if (nr == 0)
        {
            return false;
        }

        nr--;
        var cat = new CdfCatalogEntry[nr];
        for (int idx = 0; idx < nr; idx++)
        {
            cat[idx] = new CdfCatalogEntry();
        }

        b = 0;
        int j = 0;
        int i = 0;
        ushort curRecLen = 0;
        for (; i < nr; b += curRecLen)
        {
            CdfCatalogEntry cep = cat[j];
            if (b + 2 > eb)
            {
                cep.NameLen = 0;
                break;
            }

            cep.NameLen = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(b, 2));
            cat[i].NameLen = cep.NameLen;

            if (b + 4 + 4 > eb)
            {
                cep.NameLen = 0;
                break;
            }

            cep.Num = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(b + 4, 2));
            cat[i].Num = cep.Num;

            if (b + 8 + 8 > eb)
            {
                cep.NameLen = 0;
                break;
            }

            cep.Timestamp = BinaryPrimitives.ReadUInt64LittleEndian(data.Slice(b + 8, 8));
            cat[i].Timestamp = cep.Timestamp;

            curRecLen = cep.NameLen;
            if (curRecLen < 14)
            {
                cep.NameLen = 0;
                continue;
            }

            cep.NameLen = 255;
            ushort rlen = (ushort)(curRecLen - 14);
            if (cep.NameLen > rlen)
            {
                cep.NameLen = rlen;
            }

            int np = b + 16;
            int nb = np + (cep.NameLen * 2);
            if (nb > eb)
            {
                cep.NameLen = 0;
                break;
            }

            for (int k = 0; k < cep.NameLen; k++)
            {
                cep.Name[k] = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(np + (k * 2), 2));
            }

            cep.Name[cep.NameLen] = 0;
            j = i;
            i++;
        }

        entries = new CdfCatalogEntry[j];
        Array.Copy(cat, entries, j);
        return true;
    }

    public static string PrintPropertyName(uint id)
    {
        for (int i = 0; i < PropertyNames.Length; i++)
        {
            if (PropertyNames[i].Id == id)
            {
                return PropertyNames[i].Name;
            }
        }

        return id == 0 ? "0" : string.Create(CultureInfo.InvariantCulture, $"0x{id:x}");
    }

    public static string U16ToLatin1(int maxLen, ushort[] name)
    {
        var sb = new StringBuilder(maxLen);
        for (int i = 0; i < maxLen && i < name.Length && name[i] != 0; i++)
        {
            sb.Append((char)(byte)name[i]);
        }

        return sb.ToString();
    }
}
