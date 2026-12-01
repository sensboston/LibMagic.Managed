// Upstream: src/cdf.h, src/cdf.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Composite Document File (CDF / OLE2) structure definitions and constants.

namespace LibMagic.Managed.Builtins.Cdf;

internal static class CdfConstants
{
    public const int LoopLimit = 10000;
    public const int ElementLimit = 100000;

    public const int SecIdNull = 0;
    public const int SecIdFree = -1;
    public const int SecIdEndOfChain = -2;
    public const int SecIdSat = -3;
    public const int SecIdMsat = -4;

    public const ulong Magic = 0xE11AB1A1E011CFD0UL;
    public const int DirectorySize = 128;

    public const byte DirTypeEmpty = 0;
    public const byte DirTypeUserStorage = 1;
    public const byte DirTypeUserStream = 2;
    public const byte DirTypeLockBytes = 3;
    public const byte DirTypeProperty = 4;
    public const byte DirTypeRootStorage = 5;

    public const int SectionDeclarationOffset = 0x1C;
    public const int MaxSatBytes = 16 * 1024 * 1024;
    public const uint ShLenLimit = uint.MaxValue / 64u;
    public const uint PropLimit = uint.MaxValue / (64u * 32u); // ~sizeof(cdf_property_info_t) on 64-bit

    public const uint TypeMask = 0x00000FFF;
    public const uint VectorFlag = 0x00001000;
    public const uint ArrayFlag = 0x00002000;
    public const uint ByRefFlag = 0x00004000;
    public const uint ReservedFlag = 0x00008000;

    public const uint PropEmpty = 0x00000000;
    public const uint PropNull = 0x00000001;
    public const uint PropSigned16 = 0x00000002;
    public const uint PropSigned32 = 0x00000003;
    public const uint PropFloat = 0x00000004;
    public const uint PropDouble = 0x00000005;
    public const uint PropBool = 0x0000000B;
    public const uint PropUnsigned32 = 0x00000013;
    public const uint PropSigned64 = 0x00000014;
    public const uint PropUnsigned64 = 0x00000015;
    public const uint PropLength32String = 0x0000001E;
    public const uint PropLength32WString = 0x0000001F;
    public const uint PropFileTime = 0x00000040;
    public const uint PropClipboard = 0x00000047;

    public const uint PropIdCodePage = 0x00000001;
    public const uint PropIdTitle = 0x00000002;
    public const uint PropIdSubject = 0x00000003;
    public const uint PropIdAuthor = 0x00000004;
    public const uint PropIdKeywords = 0x00000005;
    public const uint PropIdComments = 0x00000006;
    public const uint PropIdTemplate = 0x00000007;
    public const uint PropIdLastSavedBy = 0x00000008;
    public const uint PropIdRevisionNumber = 0x00000009;
    public const uint PropIdTotalEditingTime = 0x0000000A;
    public const uint PropIdLastPrinted = 0x0000000B;
    public const uint PropIdCreateTime = 0x0000000C;
    public const uint PropIdLastSavedTime = 0x0000000D;
    public const uint PropIdNumberOfPages = 0x0000000E;
    public const uint PropIdNumberOfWords = 0x0000000F;
    public const uint PropIdNumberOfCharacters = 0x00000010;
    public const uint PropIdThumbnail = 0x00000011;
    public const uint PropIdNameOfApplication = 0x00000012;
    public const uint PropIdSecurity = 0x00000013;
    public const uint PropIdLocaleId = 0x80000000;
}

internal sealed class CdfHeader
{
    public ulong Magic { get; init; }
    public ushort Revision { get; init; }
    public ushort Version { get; init; }
    public ushort ByteOrder { get; init; }
    public ushort SecSizeP2 { get; init; }
    public ushort ShortSecSizeP2 { get; init; }
    public uint NumSectorsInSat { get; init; }
    public int SecIdFirstDirectory { get; init; }
    public uint MinSizeStandardStream { get; init; }
    public int SecIdFirstSectorInShortSat { get; init; }
    public uint NumSectorsInShortSat { get; init; }
    public int SecIdFirstSectorInMasterSat { get; init; }
    public uint NumSectorsInMasterSat { get; init; }
    public int[] MasterSat { get; } = new int[436 / 4];

    public int SectorSize => 1 << SecSizeP2;
    public int ShortSectorSize => 1 << ShortSecSizeP2;
}

internal sealed class CdfDirectoryEntry
{
    public ushort[] Name { get; } = new ushort[32];
    public ushort NameLen { get; init; }
    public byte Type { get; init; }
    public byte Color { get; init; }
    public int LeftChild { get; init; }
    public int RightChild { get; init; }
    public int Storage { get; init; }
    public ulong StorageUuid0 { get; init; }
    public ulong StorageUuid1 { get; init; }
    public uint Flags { get; init; }
    public long Created { get; init; }
    public long Modified { get; init; }
    public int StreamFirstSector { get; init; }
    public uint Size { get; init; }
}

internal sealed class CdfStream
{
    public byte[]? Data { get; set; }
    public int SectorCount { get; set; }
    public uint DirLength { get; set; }
    public int SectorSize { get; set; }

    public int TotalBytes => SectorCount * SectorSize;

    public void Zero()
    {
        SectorCount = 0;
        DirLength = 0;
        SectorSize = 0;
        Data = null;
    }
}

internal sealed class CdfSummaryInfoHeader
{
    public ushort ByteOrder { get; init; }
    public ushort OsVersion { get; init; }
    public ushort Os { get; init; }
    public uint Count { get; init; }
}

internal struct CdfPropertyInfo
{
    public uint Id;
    public uint Type;
    public short S16;
    public ushort U16;
    public int S32;
    public uint U32;
    public long S64;
    public ulong U64;
    public long Tp;
    public float F;
    public double D;
    public uint StrLen;
    public int StrOffset;
}

internal sealed class CdfCatalogEntry
{
    public ushort NameLen { get; set; }
    public ushort Num { get; set; }
    public ulong Timestamp { get; set; }
    public ushort[] Name { get; } = new ushort[256];
}
