// Upstream: src/readelf.h, src/elfclass.h, src/readelf.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Binary reader and ELF structure constants/decoders.

using System.Buffers.Binary;

namespace LibMagic.Managed.Builtins.Elf;

internal readonly ref struct ElfDataReader
{
    private readonly ReadOnlySpan<byte> _span;
    private readonly Stream? _stream;

    public ElfDataReader(ReadOnlySpan<byte> span, Stream? stream)
    {
        _span = span;
        _stream = stream is { CanSeek: true } ? stream : null;
        FileSize = _stream is not null ? _stream.Length : span.Length;
    }

    public long FileSize { get; }

    public int ReadAt(long offset, Span<byte> destination)
    {
        if (offset < 0)
        {
            return -1;
        }

        if (_stream is not null)
        {
            if (offset >= FileSize)
            {
                return 0;
            }

            long savedPos = _stream.Position;
            try
            {
                _stream.Position = offset;
                int total = 0;
                while (total < destination.Length)
                {
                    int n = _stream.Read(destination[total..]);
                    if (n == 0)
                    {
                        break;
                    }

                    total += n;
                }

                return total;
            }
            catch (IOException)
            {
                return -1;
            }
            finally
            {
                if (_stream.CanSeek)
                {
                    _stream.Position = savedPos;
                }
            }
        }

        if (offset >= _span.Length)
        {
            return 0;
        }

        int available = (int)Math.Min(destination.Length, _span.Length - offset);
        _span.Slice((int)offset, available).CopyTo(destination);
        return available;
    }
}

internal static class ElfConstants
{
    public const int EiIdentSize = 16;
    public const int EiMag0 = 0;
    public const int EiMag1 = 1;
    public const int EiMag2 = 2;
    public const int EiMag3 = 3;
    public const int EiClass = 4;
    public const int EiData = 5;

    public const byte ElfMag0 = 0x7F;
    public const byte ElfMag1 = (byte)'E';
    public const byte OlfMag1 = (byte)'O';
    public const byte ElfMag2 = (byte)'L';
    public const byte ElfMag3 = (byte)'F';

    public const int ElfClass32 = 1;
    public const int ElfClass64 = 2;
    public const int ElfData2Lsb = 1;

    public const int Elf32EhdrSize = 52;
    public const int Elf64EhdrSize = 64;
    public const int Elf32PhdrSize = 32;
    public const int Elf64PhdrSize = 56;
    public const int Elf32ShdrSize = 40;
    public const int Elf64ShdrSize = 64;
    public const int ElfNhdrSize = 12;
    public const int Elf32DynSize = 8;
    public const int Elf64DynSize = 16;
    public const int Elf32CapSize = 8;
    public const int Elf64CapSize = 16;
    public const int Elf32AuxvSize = 8;
    public const int Elf64AuxvSize = 16;

    public const ushort EtRel = 1;
    public const ushort EtExec = 2;
    public const ushort EtDyn = 3;
    public const ushort EtCore = 4;

    public const ushort EmSparc = 2;
    public const ushort Em386 = 3;
    public const ushort EmSparc32Plus = 18;
    public const ushort EmSparcV9 = 43;
    public const ushort EmIa64 = 50;
    public const ushort EmAmd64 = 62;

    public const uint ShtSymtab = 2;
    public const uint ShtNote = 7;
    public const uint ShtSunwCap = 0x6FFFFFF5u;

    public const uint PtDynamic = 2;
    public const uint PtInterp = 3;
    public const uint PtNote = 4;

    public const uint NtPrPsInfo = 3;
    public const uint NtAuxv = 6;
    public const uint NtNetBsdCoreProcInfo = 1;

    public const uint NtNetBsdVersion = 1;
    public const uint NtNetBsdEmulation = 2;
    public const uint NtFreeBsdVersion = 1;
    public const uint NtOpenBsdVersion = 1;
    public const uint NtDragonFlyVersion = 1;
    public const uint NtGnuVersion = 1;
    public const uint NtGnuBuildId = 3;
    public const uint NtNetBsdPax = 3;
    public const uint NtNetBsdMarch = 5;
    public const uint NtNetBsdCModel = 6;
    public const uint NtGoBuildId = 4;
    public const uint NtAndroidVersion = 1;
    public const uint NtAndroidMemtag = 4;

    public const uint GnuOsLinux = 0;
    public const uint GnuOsHurd = 1;
    public const uint GnuOsSolaris = 2;
    public const uint GnuOsKFreeBsd = 3;
    public const uint GnuOsKNetBsd = 4;

    public const uint AtLinuxUid = 11;
    public const uint AtLinuxEuid = 12;
    public const uint AtLinuxGid = 13;
    public const uint AtLinuxEgid = 14;
    public const uint AtLinuxPlatform = 15;
    public const uint AtLinuxExecfn = 31;

    public const uint CaSunwNull = 0;
    public const uint CaSunwHw1 = 1;
    public const uint CaSunwSf1 = 2;

    public const ulong Sf1SunwFpKnwn = 0x01;
    public const ulong Sf1SunwFpUsed = 0x02;
    public const ulong Sf1SunwMask = 0x03;

    public const uint DtNeeded = 1;
    public const uint DtFlags1 = 0x6FFFFFFBu;
    public const uint Df1Pie = 0x08000000u;

    public const int OsStyleSvr4 = 0;
    public const int OsStyleFreeBsd = 1;
    public const int OsStyleNetBsd = 2;

    public const int FlagsCoreStyleMask = 0x0003;
    public const int FlagsDidCore = 0x0004;
    public const int FlagsDidOsNote = 0x0008;
    public const int FlagsDidBuildId = 0x0010;
    public const int FlagsDidCoreStyle = 0x0020;
    public const int FlagsDidNetBsdPax = 0x0040;
    public const int FlagsDidNetBsdMarch = 0x0080;
    public const int FlagsDidNetBsdCModel = 0x0100;
    public const int FlagsDidNetBsdEmulation = 0x0200;
    public const int FlagsDidNetBsdUnknown = 0x0400;
    public const int FlagsDidAndroidMemtag = 0x0800;
    public const int FlagsIsCore = 0x1000;
    public const int FlagsDidAuxv = 0x2000;

    public const int NoteBufSize = 2024; // NBUFSIZE (src/readelf.c:60)
}

internal readonly struct ElfHeaderFields
{
    public ushort Type { get; init; }
    public ushort Machine { get; init; }
    public ulong PhOff { get; init; }
    public ulong ShOff { get; init; }
    public ushort PhEntSize { get; init; }
    public ushort PhNum { get; init; }
    public ushort ShEntSize { get; init; }
    public ushort ShNum { get; init; }
    public ushort ShStrNdx { get; init; }

    public static ElfHeaderFields Read(ReadOnlySpan<byte> buf, int elfClass, bool bigEndian)
    {
        if (elfClass == ElfConstants.ElfClass32)
        {
            return new ElfHeaderFields
            {
                Type = ElfBinary.ReadU16(buf.Slice(16, 2), bigEndian),
                Machine = ElfBinary.ReadU16(buf.Slice(18, 2), bigEndian),
                PhOff = ElfBinary.ReadU32(buf.Slice(28, 4), bigEndian),
                ShOff = ElfBinary.ReadU32(buf.Slice(32, 4), bigEndian),
                PhEntSize = ElfBinary.ReadU16(buf.Slice(42, 2), bigEndian),
                PhNum = ElfBinary.ReadU16(buf.Slice(44, 2), bigEndian),
                ShEntSize = ElfBinary.ReadU16(buf.Slice(46, 2), bigEndian),
                ShNum = ElfBinary.ReadU16(buf.Slice(48, 2), bigEndian),
                ShStrNdx = ElfBinary.ReadU16(buf.Slice(50, 2), bigEndian),
            };
        }

        return new ElfHeaderFields
        {
            Type = ElfBinary.ReadU16(buf.Slice(16, 2), bigEndian),
            Machine = ElfBinary.ReadU16(buf.Slice(18, 2), bigEndian),
            PhOff = ElfBinary.ReadU64(buf.Slice(32, 8), bigEndian),
            ShOff = ElfBinary.ReadU64(buf.Slice(40, 8), bigEndian),
            PhEntSize = ElfBinary.ReadU16(buf.Slice(54, 2), bigEndian),
            PhNum = ElfBinary.ReadU16(buf.Slice(56, 2), bigEndian),
            ShEntSize = ElfBinary.ReadU16(buf.Slice(58, 2), bigEndian),
            ShNum = ElfBinary.ReadU16(buf.Slice(60, 2), bigEndian),
            ShStrNdx = ElfBinary.ReadU16(buf.Slice(62, 2), bigEndian),
        };
    }
}

internal readonly struct ElfPhdrFields
{
    public uint Type { get; init; }
    public ulong Offset { get; init; }
    public ulong VAddr { get; init; }
    public ulong FileSize { get; init; }
    public ulong Align { get; init; }

    public static ElfPhdrFields Read(ReadOnlySpan<byte> buf, int elfClass, bool bigEndian)
    {
        if (elfClass == ElfConstants.ElfClass32)
        {
            uint pVaddr = ElfBinary.ReadU32(buf.Slice(8, 4), bigEndian);
            uint pAlign = ElfBinary.ReadU32(buf.Slice(28, 4), bigEndian);
            return new ElfPhdrFields
            {
                Type = ElfBinary.ReadU32(buf.Slice(0, 4), bigEndian),
                Offset = ElfBinary.ReadU32(buf.Slice(4, 4), bigEndian),
                VAddr = pVaddr != 0 ? pVaddr : 4u,
                FileSize = ElfBinary.ReadU32(buf.Slice(16, 4), bigEndian),
                Align = pAlign != 0 ? pAlign : 4u,
            };
        }

        ulong pVaddr64 = ElfBinary.ReadU64(buf.Slice(16, 8), bigEndian);
        ulong pAlign64 = ElfBinary.ReadU64(buf.Slice(48, 8), bigEndian);
        return new ElfPhdrFields
        {
            Type = ElfBinary.ReadU32(buf.Slice(0, 4), bigEndian),
            Offset = ElfBinary.ReadU64(buf.Slice(8, 8), bigEndian),
            VAddr = pVaddr64 != 0 ? pVaddr64 : 4ul,
            FileSize = ElfBinary.ReadU64(buf.Slice(32, 8), bigEndian),
            Align = pAlign64 != 0 ? pAlign64 : 4ul,
        };
    }
}

internal readonly struct ElfShdrFields
{
    public uint Name { get; init; }
    public uint Type { get; init; }
    public ulong Offset { get; init; }
    public ulong Size { get; init; }

    public static ElfShdrFields Read(ReadOnlySpan<byte> buf, int elfClass, bool bigEndian)
    {
        if (elfClass == ElfConstants.ElfClass32)
        {
            return new ElfShdrFields
            {
                Name = ElfBinary.ReadU32(buf.Slice(0, 4), bigEndian),
                Type = ElfBinary.ReadU32(buf.Slice(4, 4), bigEndian),
                Offset = ElfBinary.ReadU32(buf.Slice(16, 4), bigEndian),
                Size = ElfBinary.ReadU32(buf.Slice(20, 4), bigEndian),
            };
        }

        return new ElfShdrFields
        {
            Name = ElfBinary.ReadU32(buf.Slice(0, 4), bigEndian),
            Type = ElfBinary.ReadU32(buf.Slice(4, 4), bigEndian),
            Offset = ElfBinary.ReadU64(buf.Slice(24, 8), bigEndian),
            Size = ElfBinary.ReadU64(buf.Slice(32, 8), bigEndian),
        };
    }
}

internal static class ElfBinary
{
    public static ushort ReadU16(ReadOnlySpan<byte> span, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(span) : BinaryPrimitives.ReadUInt16LittleEndian(span);

    public static uint ReadU32(ReadOnlySpan<byte> span, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(span) : BinaryPrimitives.ReadUInt32LittleEndian(span);

    public static ulong ReadU64(ReadOnlySpan<byte> span, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt64BigEndian(span) : BinaryPrimitives.ReadUInt64LittleEndian(span);
}
