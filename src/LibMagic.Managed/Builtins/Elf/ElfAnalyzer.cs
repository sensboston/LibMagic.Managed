// Upstream: src/readelf.c, src/elfclass.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_tryelf(), dophn_core(), dophn_exec(), doshn(), donote(), dodynamic(),
// do_os_note(), do_bid_note(), do_pax_note(), do_memtag_note(), do_core_note(), do_auxv_note().

using System.Globalization;
using System.Text;

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Builtins.Elf;

/// <summary>
/// Port of upstream <c>src/readelf.c</c> and <c>src/elfclass.h</c>: inspects 32/64-bit
/// LE/BE ELF headers, program headers (linking, interpreter, dynamic <c>DF_1_PIE</c>),
/// section headers (stripped/debug_info, notes, SunOS capabilities), and core notes.
/// </summary>
internal static class ElfAnalyzer
{
    private static readonly string[] OsStyleNames = ["SVR4", "FreeBSD", "NetBSD"];

    private static readonly int[] PrpsOffsets32 = [100, 84, 44, 28, 48, 32, 8];
    private static readonly int[] PrpsOffsets64 = [136, 120, 56, 40, 16];

    private static readonly string[] PaxFlags =
    [
        "+mprotect",
        "-mprotect",
        "+segvguard",
        "-segvguard",
        "+ASLR",
        "-ASLR",
    ];

    private static readonly string[] MemtagFlags =
    [
        "none",
        "async",
        "sync",
        "heap",
        "stack",
    ];

    private static readonly (ulong Mask, string Name)[] CapDescSparc =
    [
        (0x0001, "MUL32"),
        (0x0002, "DIV32"),
        (0x0004, "FSMULD"),
        (0x0008, "V8PLUS"),
        (0x0010, "POPC"),
        (0x0020, "VIS"),
        (0x0040, "VIS2"),
        (0x0080, "ASI_BLK_INIT"),
        (0x0100, "FMAF"),
        (0x4000, "FJFMAU"),
        (0x8000, "IMA"),
    ];

    private static readonly (ulong Mask, string Name)[] CapDesc386 =
    [
        (0x00000001, "FPU"),
        (0x00000002, "TSC"),
        (0x00000004, "CX8"),
        (0x00000008, "SEP"),
        (0x00000010, "AMD_SYSC"),
        (0x00000020, "CMOV"),
        (0x00000040, "MMX"),
        (0x00000080, "AMD_MMX"),
        (0x00000100, "AMD_3DNow"),
        (0x00000200, "AMD_3DNowx"),
        (0x00000400, "FXSR"),
        (0x00000800, "SSE"),
        (0x00001000, "SSE2"),
        (0x00002000, "PAUSE"),
        (0x00004000, "SSE3"),
        (0x00008000, "MON"),
        (0x00010000, "CX16"),
        (0x00020000, "AHF"),
        (0x00040000, "TSCP"),
        (0x00080000, "AMD_SSE4A"),
        (0x00100000, "POPCNT"),
        (0x00200000, "AMD_LZCNT"),
        (0x00400000, "SSSE3"),
        (0x00800000, "SSE4.1"),
        (0x01000000, "SSE4.2"),
    ];

    /// <summary>
    /// Port of <c>file_tryelf()</c> (<c>src/readelf.c:1908-1979</c>).
    /// Returns <c>1</c> if ELF details were processed, <c>0</c> if not ELF / early stop,
    /// or <c>-1</c> on fatal limit/read error.
    /// </summary>
    public static int TryElf(
        ReadOnlySpan<byte> frontInput,
        ElfDataReader reader,
        SoftMagicEngine.MatchState state,
        int elfPhNumMax,
        int elfShNumMax,
        int elfNotesMax,
        long elfShSizeMax)
    {
        if ((state.Flags & (MagicFlags.Apple | MagicFlags.Extension)) != 0)
        {
            return 0;
        }

        if (frontInput.Length < 6 ||
            frontInput[ElfConstants.EiMag0] != ElfConstants.ElfMag0 ||
            (frontInput[ElfConstants.EiMag1] != ElfConstants.ElfMag1 &&
             frontInput[ElfConstants.EiMag1] != ElfConstants.OlfMag1) ||
            frontInput[ElfConstants.EiMag2] != ElfConstants.ElfMag2 ||
            frontInput[ElfConstants.EiMag3] != ElfConstants.ElfMag3)
        {
            return 0;
        }

        int elfClass = frontInput[ElfConstants.EiClass];
        if (elfClass != ElfConstants.ElfClass32 && elfClass != ElfConstants.ElfClass64)
        {
            return ElfPrintf(state, ", unknown class %d", elfClass) ? 0 : -1;
        }

        return ProcessClass(
            frontInput,
            reader,
            elfClass,
            state,
            elfPhNumMax,
            elfShNumMax,
            elfNotesMax,
            elfShSizeMax);
    }

    // Port of src/elfclass.h.
    private static int ProcessClass(
        ReadOnlySpan<byte> buf,
        ElfDataReader reader,
        int elfClass,
        SoftMagicEngine.MatchState state,
        int elfPhNumMax,
        int elfShNumMax,
        int elfNotesMax,
        long elfShSizeMax)
    {
        int ehdrSize = elfClass == ElfConstants.ElfClass32
            ? ElfConstants.Elf32EhdrSize
            : ElfConstants.Elf64EhdrSize;
        if (buf.Length <= ehdrSize)
        {
            return 0;
        }

        bool bigEndian = buf[ElfConstants.EiData] != ElfConstants.ElfData2Lsb;
        ElfHeaderFields hdr = ElfHeaderFields.Read(buf, elfClass, bigEndian);
        ushort noteCount = (ushort)Math.Clamp(elfNotesMax, 0, ushort.MaxValue);
        int flags = 0;

        switch (hdr.Type)
        {
            case ElfConstants.EtCore:
                if (hdr.PhNum > elfPhNumMax)
                {
                    return TooMany(state, "program headers", hdr.PhNum);
                }

                flags |= ElfConstants.FlagsIsCore;
                if (DoPhnCore(
                        state,
                        elfClass,
                        bigEndian,
                        reader,
                        unchecked((long)hdr.PhOff),
                        hdr.PhNum,
                        hdr.PhEntSize,
                        ref flags,
                        ref noteCount) == -1)
                {
                    return -1;
                }

                break;

            case ElfConstants.EtExec:
            case ElfConstants.EtDyn:
                if (hdr.PhNum > elfPhNumMax)
                {
                    return TooMany(state, "program", hdr.PhNum);
                }

                if (hdr.ShNum > elfShNumMax)
                {
                    return TooMany(state, "section", hdr.ShNum);
                }

                if (DoPhnExec(
                        state,
                        elfClass,
                        bigEndian,
                        reader,
                        unchecked((long)hdr.PhOff),
                        hdr.PhNum,
                        hdr.PhEntSize,
                        hdr.ShNum,
                        ref flags,
                        ref noteCount) == -1)
                {
                    return -1;
                }

                goto case ElfConstants.EtRel;

            case ElfConstants.EtRel:
                if (hdr.ShNum > elfShNumMax)
                {
                    return TooMany(state, "section headers", hdr.ShNum);
                }

                if (DoShn(
                        state,
                        elfClass,
                        bigEndian,
                        reader,
                        unchecked((long)hdr.ShOff),
                        hdr.ShNum,
                        hdr.ShEntSize,
                        hdr.Machine,
                        hdr.ShStrNdx,
                        elfShSizeMax,
                        ref flags,
                        ref noteCount) == -1)
                {
                    return -1;
                }

                break;

            default:
                break;
        }

        if (noteCount == 0)
        {
            return TooMany(state, "notes", (ushort)Math.Clamp(elfNotesMax, 0, ushort.MaxValue));
        }

        return 1;
    }

    // Port of dophn_core() (src/readelf.c:368-441).
    private static int DoPhnCore(
        SoftMagicEngine.MatchState state,
        int elfClass,
        bool bigEndian,
        ElfDataReader reader,
        long off,
        int num,
        int size,
        ref int flags,
        ref ushort noteCount)
    {
        if ((state.Flags & MagicFlags.Mime) != 0)
        {
            return 0;
        }

        if (num == 0)
        {
            return ElfPrintf(state, ", no program header") ? 0 : -1;
        }

        int phSize = elfClass == ElfConstants.ElfClass32
            ? ElfConstants.Elf32PhdrSize
            : ElfConstants.Elf64PhdrSize;
        if (size != phSize)
        {
            return ElfPrintf(state, ", corrupted program header size") ? 0 : -1;
        }

        long phOff = off;
        int phNum = num;
        Span<byte> phBuf = stackalloc byte[ElfConstants.Elf64PhdrSize];
        byte[] nbuf = new byte[ElfConstants.NoteBufSize];

        for (; num > 0; num--)
        {
            if (reader.ReadAt(off, phBuf[..phSize]) < phSize)
            {
                return ElfPrintf(state, ", can't read elf program headers at %jd", off) ? 0 : -1;
            }

            off = unchecked(off + size);
            ElfPhdrFields ph = ElfPhdrFields.Read(phBuf[..phSize], elfClass, bigEndian);

            if (ph.Offset > (ulong)reader.FileSize)
            {
                continue;
            }

            if (ph.Type != ElfConstants.PtNote)
            {
                continue;
            }

            int len = (int)Math.Min(ph.FileSize, (ulong)nbuf.Length);
            long offs = unchecked((long)ph.Offset);
            int bufSize = reader.ReadAt(offs, nbuf.AsSpan(0, len));
            if (bufSize < 0)
            {
                return ElfPrintf(state, " can't read note section at %jd", offs) ? 0 : -1;
            }

            int offset = 0;
            while (offset < bufSize)
            {
                int next = DoNote(
                    state,
                    nbuf.AsSpan(0, bufSize),
                    offset,
                    elfClass,
                    bigEndian,
                    4,
                    ref flags,
                    ref noteCount,
                    reader,
                    phOff,
                    phNum);
                if (next < 0)
                {
                    return -1;
                }

                if (next == 0)
                {
                    break;
                }

                offset = next;
            }
        }

        return 0;
    }

    // Port of dophn_exec() (src/readelf.c:1778-1904).
    private static int DoPhnExec(
        SoftMagicEngine.MatchState state,
        int elfClass,
        bool bigEndian,
        ElfDataReader reader,
        long off,
        int num,
        int size,
        int shNum,
        ref int flags,
        ref ushort noteCount)
    {
        if (num == 0)
        {
            return ElfPrintf(state, ", no program header") ? 0 : -1;
        }

        int phSize = elfClass == ElfConstants.ElfClass32
            ? ElfConstants.Elf32PhdrSize
            : ElfConstants.Elf64PhdrSize;
        if (size != phSize)
        {
            return ElfPrintf(state, ", corrupted program header size") ? 0 : -1;
        }

        Span<byte> phBuf = stackalloc byte[ElfConstants.Elf64PhdrSize];
        byte[] nbuf = new byte[ElfConstants.NoteBufSize];
        byte[]? interpBytes = null;
        int need = 0;
        bool pie = false;
        bool dynamic = false;

        for (; num > 0; num--)
        {
            if (reader.ReadAt(off, phBuf[..phSize]) < phSize)
            {
                return ElfPrintf(state, ", can't read elf program headers at %jd", off) ? 0 : -1;
            }

            off = unchecked(off + size);
            ElfPhdrFields ph = ElfPhdrFields.Read(phBuf[..phSize], elfClass, bigEndian);
            int bufSize = 0;
            ulong align = 4;
            bool doRead;

            switch (ph.Type)
            {
                case ElfConstants.PtDynamic:
                    doRead = true;
                    break;
                case ElfConstants.PtNote:
                    if (shNum != 0)
                    {
                        continue;
                    }

                    align = ph.Align;
                    if ((align & 0x80000000UL) != 0 || align < 4)
                    {
                        if (!ElfPrintf(state, ", invalid note alignment %#lx", align))
                        {
                            return -1;
                        }

                        align = 4;
                    }

                    doRead = true;
                    break;
                case ElfConstants.PtInterp:
                    doRead = true;
                    break;
                default:
                    if (ph.Offset > (ulong)reader.FileSize)
                    {
                        continue;
                    }

                    doRead = false;
                    break;
            }

            if (doRead)
            {
                int len = (int)Math.Min(ph.FileSize, (ulong)nbuf.Length);
                long offs = unchecked((long)ph.Offset);
                bufSize = reader.ReadAt(offs, nbuf.AsSpan(0, len));
                if (bufSize < 0)
                {
                    return ElfPrintf(state, ", can't read section at %jd", offs) ? 0 : -1;
                }
            }

            switch (ph.Type)
            {
                case ElfConstants.PtDynamic:
                    dynamic = true;
                    // Clear executable bits until DF_1_PIE is inspected (src/readelf.c:1864).
                    state.Executable = false;
                    int dynOff = 0;
                    while (dynOff < bufSize)
                    {
                        int next = DoDynamic(
                            nbuf.AsSpan(0, bufSize),
                            dynOff,
                            elfClass,
                            bigEndian,
                            state,
                            ref pie,
                            ref need);
                        if (next == 0)
                        {
                            break;
                        }

                        dynOff = next;
                    }

                    break;

                case ElfConstants.PtInterp:
                    need++;
                    if ((state.Flags & MagicFlags.Mime) != 0)
                    {
                        continue;
                    }

                    if (bufSize > 0 && nbuf[0] != 0)
                    {
                        nbuf[bufSize - 1] = 0;
                        int nul = nbuf.AsSpan(0, bufSize).IndexOf((byte)0);
                        int copyLen = nul >= 0 ? nul : bufSize;
                        interpBytes = nbuf.AsSpan(0, copyLen).ToArray();
                    }
                    else
                    {
                        interpBytes = "*empty*"u8.ToArray();
                    }

                    break;

                case ElfConstants.PtNote:
                    if ((state.Flags & MagicFlags.Mime) != 0)
                    {
                        return 0;
                    }

                    int noteOff = 0;
                    while (noteOff < bufSize)
                    {
                        int next = DoNote(
                            state,
                            nbuf.AsSpan(0, bufSize),
                            noteOff,
                            elfClass,
                            bigEndian,
                            align,
                            ref flags,
                            ref noteCount,
                            reader,
                            0,
                            0);
                        if (next < 0)
                        {
                            return -1;
                        }

                        if (next == 0)
                        {
                            break;
                        }

                        noteOff = next;
                    }

                    break;

                default:
                    if ((state.Flags & MagicFlags.Mime) != 0)
                    {
                        continue;
                    }

                    break;
            }
        }

        if ((state.Flags & MagicFlags.Mime) != 0)
        {
            return 0;
        }

        string linkType = dynamic
            ? (pie && need == 0 ? "static-pie" : "dynamically")
            : "statically";

        if (!ElfPrintf(state, ", %s linked", linkType))
        {
            return -1;
        }

        if (interpBytes is not null)
        {
            string printableInterp = OutputBuffer.FilePrintable(interpBytes, state.Raw);
            if (!ElfPrintf(state, ", interpreter %s", printableInterp))
            {
                return -1;
            }
        }

        return 0;
    }

    // Port of doshn() (src/readelf.c:1592-1776).
    private static int DoShn(
        SoftMagicEngine.MatchState state,
        int elfClass,
        bool bigEndian,
        ElfDataReader reader,
        long off,
        int num,
        int size,
        ushort mach,
        int strTab,
        long elfShSizeMax,
        ref int flags,
        ref ushort noteCount)
    {
        if ((state.Flags & MagicFlags.Mime) != 0)
        {
            return 0;
        }

        if (num == 0)
        {
            return ElfPrintf(state, ", no section header") ? 0 : -1;
        }

        int shSize = elfClass == ElfConstants.ElfClass32
            ? ElfConstants.Elf32ShdrSize
            : ElfConstants.Elf64ShdrSize;
        if (size != shSize)
        {
            return ElfPrintf(state, ", corrupted section header size") ? 0 : -1;
        }

        Span<byte> shBuf = stackalloc byte[ElfConstants.Elf64ShdrSize];
        long strTabShOff = unchecked(off + ((long)size * strTab));
        if (reader.ReadAt(strTabShOff, shBuf[..shSize]) < shSize)
        {
            return ElfPrintf(state, ", missing section headers at %jd", strTabShOff) ? 0 : -1;
        }

        ElfShdrFields strSh = ElfShdrFields.Read(shBuf[..shSize], elfClass, bigEndian);
        long nameOff = unchecked((long)strSh.Offset);
        if (reader.FileSize < nameOff)
        {
            return ElfPrintf(state, ", too large section header offset %jd", nameOff) ? 0 : -1;
        }

        bool stripped = true;
        bool hasDebugInfo = false;
        int nBadCap = 0;
        ulong capHw1 = 0;
        ulong capSf1 = 0;
        Span<byte> nameBuf = stackalloc byte[49];
        Span<byte> capBuf = stackalloc byte[ElfConstants.Elf64CapSize];

        for (; num > 0; num--)
        {
            // Read current section header first in C? Wait: upstream reads name_off + xsh_name using
            // the previously populated sh32/sh64 BEFORE reading the next section header (first iteration
            // inspects strtab header's sh_name, matching src/readelf.c:1623-1639).
            ElfShdrFields prevSh = ElfShdrFields.Read(shBuf[..shSize], elfClass, bigEndian);
            long nameSectionOff = unchecked(nameOff + prevSh.Name);
            int nameRead = reader.ReadAt(nameSectionOff, nameBuf);
            if (nameRead < 0)
            {
                return ElfPrintf(state, ", can't read name of elf section at %jd", nameSectionOff) ? 0 : -1;
            }

            if (ReadCStringLatin1(nameBuf[..nameRead], 49) == ".debug_info")
            {
                hasDebugInfo = true;
                stripped = false;
            }

            if (reader.ReadAt(off, shBuf[..shSize]) < shSize)
            {
                return ElfPrintf(state, ", can't read elf section at %jd", off) ? 0 : -1;
            }

            off = unchecked(off + size);
            ElfShdrFields sh = ElfShdrFields.Read(shBuf[..shSize], elfClass, bigEndian);

            if (sh.Type == ElfConstants.ShtSymtab)
            {
                stripped = false;
            }
            else if (sh.Offset > (ulong)reader.FileSize)
            {
                continue;
            }

            switch (sh.Type)
            {
                case ElfConstants.ShtNote:
                    if (sh.Size > (ulong)reader.FileSize - sh.Offset)
                    {
                        return ElfPrintf(
                            state,
                            ", note offset/size %#jx+%#jx exceeds file size %#jx",
                            sh.Offset,
                            sh.Size,
                            (ulong)reader.FileSize)
                            ? 0
                            : -1;
                    }

                    if (sh.Size > (ulong)elfShSizeMax || sh.Size > int.MaxValue)
                    {
                        state.ErrorMessage = string.Create(
                            CultureInfo.InvariantCulture,
                            $"Note section size too big ({sh.Size} > {elfShSizeMax})");
                        return -1;
                    }

                    byte[] nbuf = new byte[(int)sh.Size];
                    long noteSecOff = unchecked((long)sh.Offset);
                    if (nbuf.Length > 0 && reader.ReadAt(noteSecOff, nbuf) < nbuf.Length)
                    {
                        return ElfPrintf(state, ", can't read elf note at %jd", noteSecOff) ? 0 : -1;
                    }

                    int noff = 0;
                    while (noff < nbuf.Length)
                    {
                        int next = DoNote(
                            state,
                            nbuf,
                            noff,
                            elfClass,
                            bigEndian,
                            4,
                            ref flags,
                            ref noteCount,
                            reader,
                            0,
                            0);
                        if (next < 0)
                        {
                            return -1;
                        }

                        if (next == 0)
                        {
                            break;
                        }

                        noff = next;
                    }

                    break;

                case ElfConstants.ShtSunwCap:
                    if (mach is not (ElfConstants.EmSparc or ElfConstants.EmSparcV9 or ElfConstants.EmIa64
                        or ElfConstants.Em386 or ElfConstants.EmAmd64))
                    {
                        break;
                    }

                    if (nBadCap > 5)
                    {
                        break;
                    }

                    int capSize = elfClass == ElfConstants.ElfClass32
                        ? ElfConstants.Elf32CapSize
                        : ElfConstants.Elf64CapSize;
                    long capBase = unchecked((long)sh.Offset);
                    if (capBase < 0)
                    {
                        state.ErrorMessage = "Cannot seek to ELF capability section.";
                        return -1;
                    }

                    ulong coff = 0;
                    bool skipCap = false;
                    while (!skipCap)
                    {
                        if (sh.Size - coff < (ulong)capSize)
                        {
                            break;
                        }

                        long capEntryOff = unchecked(capBase + (long)coff);
                        coff += (ulong)capSize;
                        if (reader.ReadAt(capEntryOff, capBuf[..capSize]) != capSize)
                        {
                            state.ErrorMessage = "Cannot read ELF capability section.";
                            return -1;
                        }

                        if (capBuf[0] == (byte)'A')
                        {
                            break;
                        }

                        ulong capTag = elfClass == ElfConstants.ElfClass32
                            ? ElfBinary.ReadU32(capBuf.Slice(0, 4), bigEndian)
                            : ElfBinary.ReadU64(capBuf.Slice(0, 8), bigEndian);
                        ulong capVal = elfClass == ElfConstants.ElfClass32
                            ? ElfBinary.ReadU32(capBuf.Slice(4, 4), bigEndian)
                            : ElfBinary.ReadU64(capBuf.Slice(8, 8), bigEndian);

                        switch (capTag)
                        {
                            case ElfConstants.CaSunwNull:
                                break;
                            case ElfConstants.CaSunwHw1:
                                capHw1 |= capVal;
                                break;
                            case ElfConstants.CaSunwSf1:
                                capSf1 |= capVal;
                                break;
                            default:
                                if (!ElfPrintf(state, ", with unknown capability %#jx = %#jx", capTag, capVal))
                                {
                                    return -1;
                                }

                                if (nBadCap++ > 2)
                                {
                                    skipCap = true;
                                }

                                break;
                        }
                    }

                    break;
            }
        }

        if (hasDebugInfo && !ElfPrintf(state, ", with debug_info"))
        {
            return -1;
        }

        if (!ElfPrintf(state, ", %sstripped", stripped ? "" : "not "))
        {
            return -1;
        }

        if (capHw1 != 0)
        {
            (ulong Mask, string Name)[]? cdp = mach switch
            {
                ElfConstants.EmSparc or ElfConstants.EmSparc32Plus or ElfConstants.EmSparcV9 => CapDescSparc,
                ElfConstants.Em386 or ElfConstants.EmIa64 or ElfConstants.EmAmd64 => CapDesc386,
                _ => null,
            };

            if (!ElfPrintf(state, ", uses"))
            {
                return -1;
            }

            if (cdp is not null)
            {
                for (int i = 0; i < cdp.Length; i++)
                {
                    if ((capHw1 & cdp[i].Mask) != 0)
                    {
                        if (!ElfPrintf(state, " %s", cdp[i].Name))
                        {
                            return -1;
                        }

                        capHw1 &= ~cdp[i].Mask;
                    }
                }

                if (capHw1 != 0 && !ElfPrintf(state, " unknown hardware capability %#jx", capHw1))
                {
                    return -1;
                }
            }
            else if (!ElfPrintf(state, " hardware capability %#jx", capHw1))
            {
                return -1;
            }
        }

        if (capSf1 != 0)
        {
            if ((capSf1 & ElfConstants.Sf1SunwFpUsed) != 0)
            {
                string fpMsg = (capSf1 & ElfConstants.Sf1SunwFpKnwn) != 0
                    ? ", uses frame pointer"
                    : ", not known to use frame pointer";
                if (!ElfPrintf(state, "%s", fpMsg))
                {
                    return -1;
                }
            }

            capSf1 &= ~ElfConstants.Sf1SunwMask;
            if (capSf1 != 0 && !ElfPrintf(state, ", with unknown software capability %#jx", capSf1))
            {
                return -1;
            }
        }

        return 0;
    }

    // Port of dodynamic() (src/readelf.c:1167-1197).
    private static int DoDynamic(
        ReadOnlySpan<byte> dbuf,
        int offset,
        int elfClass,
        bool bigEndian,
        SoftMagicEngine.MatchState state,
        ref bool pie,
        ref int need)
    {
        int dhSize = elfClass == ElfConstants.ElfClass32
            ? ElfConstants.Elf32DynSize
            : ElfConstants.Elf64DynSize;
        if (dhSize + offset > dbuf.Length)
        {
            return dhSize + offset;
        }

        ReadOnlySpan<byte> entry = dbuf.Slice(offset, dhSize);
        ulong tag = elfClass == ElfConstants.ElfClass32
            ? ElfBinary.ReadU32(entry.Slice(0, 4), bigEndian)
            : ElfBinary.ReadU64(entry.Slice(0, 8), bigEndian);
        ulong val = elfClass == ElfConstants.ElfClass32
            ? ElfBinary.ReadU32(entry.Slice(4, 4), bigEndian)
            : ElfBinary.ReadU64(entry.Slice(8, 8), bigEndian);

        switch (tag)
        {
            case ElfConstants.DtFlags1:
                if ((val & ElfConstants.Df1Pie) != 0)
                {
                    pie = true;
                    state.Executable = true;
                }
                else
                {
                    state.Executable = false;
                }

                break;
            case ElfConstants.DtNeeded:
                need++;
                break;
        }

        return offset + dhSize;
    }

    // Port of donote() (src/readelf.c:1200-1370).
    private static int DoNote(
        SoftMagicEngine.MatchState state,
        ReadOnlySpan<byte> nbuf,
        int offset,
        int elfClass,
        bool bigEndian,
        ulong align,
        ref int flags,
        ref ushort noteCount,
        ElfDataReader reader,
        long phOff,
        int phNum)
    {
        if (noteCount == 0)
        {
            return 0;
        }

        noteCount--;

        if (ElfConstants.ElfNhdrSize + offset > nbuf.Length)
        {
            return ElfConstants.ElfNhdrSize + offset;
        }

        ReadOnlySpan<byte> nh = nbuf.Slice(offset, ElfConstants.ElfNhdrSize);
        uint namesz = ElfBinary.ReadU32(nh.Slice(0, 4), bigEndian);
        uint descsz = ElfBinary.ReadU32(nh.Slice(4, 4), bigEndian);
        uint noteType = ElfBinary.ReadU32(nh.Slice(8, 4), bigEndian);
        offset += ElfConstants.ElfNhdrSize;

        if (namesz == 0 && descsz == 0)
        {
            return offset >= nbuf.Length ? offset : nbuf.Length;
        }

        if ((namesz & 0x80000000u) != 0)
        {
            ElfPrintf(state, ", bad note name size %#lx", (ulong)namesz);
            return 0;
        }

        if ((descsz & 0x80000000u) != 0)
        {
            ElfPrintf(state, ", bad note description size %#lx", (ulong)descsz);
            return 0;
        }

        int noff = offset;
        ulong doffU = Align((ulong)offset + namesz, align);
        if ((ulong)offset + namesz > (ulong)nbuf.Length)
        {
            return doffU > int.MaxValue ? nbuf.Length : (int)doffU;
        }

        ulong nextU = Align(doffU + descsz, align);
        if (doffU + descsz > (ulong)nbuf.Length)
        {
            if (nextU > int.MaxValue || (int)nextU < nbuf.Length)
            {
                return nbuf.Length;
            }

            return (int)nextU;
        }

        int doff = (int)doffU;
        int nextOffset = nextU > int.MaxValue ? nbuf.Length : (int)nextU;
        ReadOnlySpan<byte> nameBytes = nbuf.Slice(noff, (int)namesz);
        ReadOnlySpan<byte> descBytes = nbuf.Slice(doff, (int)descsz);

        if ((flags & ElfConstants.FlagsDidOsNote) == 0)
        {
            int rv = DoOsNote(state, nameBytes, descBytes, noteType, bigEndian, ref flags);
            if (rv < 0)
            {
                return -1;
            }

            if (rv > 0)
            {
                return nextOffset;
            }
        }

        if ((flags & ElfConstants.FlagsDidBuildId) == 0)
        {
            int rv = DoBidNote(state, nameBytes, descBytes, noteType, ref flags);
            if (rv < 0)
            {
                return -1;
            }

            if (rv > 0)
            {
                return nextOffset;
            }
        }

        if ((flags & ElfConstants.FlagsDidNetBsdPax) == 0)
        {
            int rv = DoPaxNote(state, nameBytes, descBytes, noteType, bigEndian, ref flags);
            if (rv < 0)
            {
                return -1;
            }

            if (rv > 0)
            {
                return nextOffset;
            }
        }

        if ((flags & ElfConstants.FlagsDidAndroidMemtag) == 0)
        {
            int rv = DoMemtagNote(state, nameBytes, descBytes, noteType, bigEndian, ref flags);
            if (rv < 0)
            {
                return -1;
            }

            if (rv > 0)
            {
                return nextOffset;
            }
        }

        if ((flags & ElfConstants.FlagsDidCore) == 0)
        {
            int rv = DoCoreNote(state, nbuf, nameBytes, noteType, bigEndian, doff, (int)descsz, elfClass, ref flags);
            if (rv < 0)
            {
                return -1;
            }

            if (rv > 0)
            {
                return nextOffset;
            }
        }

        if ((flags & ElfConstants.FlagsDidAuxv) == 0)
        {
            int rv = DoAuxvNote(
                state,
                descBytes,
                noteType,
                bigEndian,
                elfClass,
                ref flags,
                reader,
                phOff,
                phNum);
            if (rv < 0)
            {
                return -1;
            }

            if (rv > 0)
            {
                return nextOffset;
            }
        }

        if (NameEquals(nameBytes, "NetBSD\0"u8))
        {
            uint clampedDescSz = Math.Min(descsz, 100u);
            int flag;
            string tag;
            switch (noteType)
            {
                case ElfConstants.NtNetBsdVersion:
                    return nextOffset;
                case ElfConstants.NtNetBsdMarch:
                    flag = ElfConstants.FlagsDidNetBsdMarch;
                    tag = "compiled for";
                    break;
                case ElfConstants.NtNetBsdCModel:
                    flag = ElfConstants.FlagsDidNetBsdCModel;
                    tag = "compiler model";
                    break;
                case ElfConstants.NtNetBsdEmulation:
                    flag = ElfConstants.FlagsDidNetBsdEmulation;
                    tag = "emulation:";
                    break;
                default:
                    if ((flags & ElfConstants.FlagsDidNetBsdUnknown) != 0)
                    {
                        return nextOffset;
                    }

                    flags |= ElfConstants.FlagsDidNetBsdUnknown;
                    ElfPrintf(state, ", note=%u", noteType);
                    return nextOffset;
            }

            if ((flags & flag) != 0)
            {
                return nextOffset;
            }

            flags |= flag;
            string valueStr = ReadCStringLatin1(descBytes, (int)clampedDescSz);
            ElfPrintf(state, ", %s: %s", tag, valueStr);
            return nextOffset;
        }

        return nextOffset;
    }

    // Port of do_os_note() (src/readelf.c:651-752).
    private static int DoOsNote(
        SoftMagicEngine.MatchState state,
        ReadOnlySpan<byte> name,
        ReadOnlySpan<byte> desc,
        uint type,
        bool bigEndian,
        ref int flags)
    {
        if (NameEquals(name, "SuSE\0"u8) && type == ElfConstants.NtGnuVersion && desc.Length == 2)
        {
            flags |= ElfConstants.FlagsDidOsNote;
            return ElfPrintf(state, ", for SuSE %d.%d", (int)desc[0], (int)desc[1]) ? 1 : -1;
        }

        if (NameEquals(name, "GNU\0"u8) && type == ElfConstants.NtGnuVersion && desc.Length == 16)
        {
            flags |= ElfConstants.FlagsDidOsNote;
            if (!ElfPrintf(state, ", for GNU/"))
            {
                return -1;
            }

            uint os = ElfBinary.ReadU32(desc.Slice(0, 4), bigEndian);
            string osName = os switch
            {
                ElfConstants.GnuOsLinux => "Linux",
                ElfConstants.GnuOsHurd => "Hurd",
                ElfConstants.GnuOsSolaris => "Solaris",
                ElfConstants.GnuOsKFreeBsd => "kFreeBSD",
                ElfConstants.GnuOsKNetBsd => "kNetBSD",
                _ => "<unknown>",
            };
            if (!ElfPrintf(state, "%s", osName))
            {
                return -1;
            }

            uint maj = ElfBinary.ReadU32(desc.Slice(4, 4), bigEndian);
            uint min = ElfBinary.ReadU32(desc.Slice(8, 4), bigEndian);
            uint tiny = ElfBinary.ReadU32(desc.Slice(12, 4), bigEndian);
            return ElfPrintf(state, " %d.%d.%d", (int)maj, (int)min, (int)tiny) ? 1 : -1;
        }

        if (NameEquals(name, "NetBSD\0"u8) && type == ElfConstants.NtNetBsdVersion && desc.Length == 4)
        {
            flags |= ElfConstants.FlagsDidOsNote;
            return DoNoteNetBsdVersion(state, ElfBinary.ReadU32(desc, bigEndian)) ? 1 : -1;
        }

        if (NameEquals(name, "FreeBSD\0"u8) && type == ElfConstants.NtFreeBsdVersion && desc.Length == 4)
        {
            flags |= ElfConstants.FlagsDidOsNote;
            return DoNoteFreeBsdVersion(state, ElfBinary.ReadU32(desc, bigEndian)) ? 1 : -1;
        }

        if (NameEquals(name, "OpenBSD\0"u8) && type == ElfConstants.NtOpenBsdVersion && desc.Length == 4)
        {
            flags |= ElfConstants.FlagsDidOsNote;
            return ElfPrintf(state, ", for OpenBSD") ? 1 : -1;
        }

        if (NameEquals(name, "DragonFly\0"u8) && type == ElfConstants.NtDragonFlyVersion && desc.Length == 4)
        {
            flags |= ElfConstants.FlagsDidOsNote;
            if (!ElfPrintf(state, ", for DragonFly"))
            {
                return -1;
            }

            uint v = ElfBinary.ReadU32(desc, bigEndian);
            return ElfPrintf(state, " %d.%d.%d", (int)(v / 100000), (int)(v / 10000 % 10), (int)(v % 10000)) ? 1 : -1;
        }

        if (NameEquals(name, "Android\0"u8) && type == ElfConstants.NtAndroidVersion && desc.Length >= 4)
        {
            flags |= ElfConstants.FlagsDidOsNote;
            uint apiLevel = ElfBinary.ReadU32(desc.Slice(0, 4), bigEndian);
            if (!ElfPrintf(state, ", for Android %d", (int)apiLevel))
            {
                return -1;
            }

            if (desc.Length >= 4 + 64 + 64)
            {
                string ndk = ReadCStringLatin1(desc.Slice(4, 64), 64);
                string build = ReadCStringLatin1(desc.Slice(4 + 64, 64), 64);
                if (!ElfPrintf(state, ", built by NDK %.64s (%.64s)", ndk, build))
                {
                    return -1;
                }
            }
            // Note: upstream falls through returning 0 after Android version note (src/readelf.c:747-751).
        }

        return 0;
    }

    // Port of do_note_netbsd_version() (src/readelf.c:443-490).
    private static bool DoNoteNetBsdVersion(SoftMagicEngine.MatchState state, uint desc)
    {
        if (!ElfPrintf(state, ", for NetBSD"))
        {
            return false;
        }

        if (desc > 100000000u)
        {
            uint verPatch = (desc / 100) % 100;
            uint verRel = (desc / 10000) % 100;
            uint verMin = (desc / 1000000) % 100;
            uint verMaj = desc / 100000000;

            if (!ElfPrintf(state, " %u.%u", verMaj, verMin))
            {
                return false;
            }

            if (verMaj >= 9)
            {
                verPatch += 100 * verRel;
                verRel = 0;
            }

            if (verRel == 0 && verPatch != 0)
            {
                if (!ElfPrintf(state, ".%u", verPatch))
                {
                    return false;
                }
            }
            else if (verRel != 0)
            {
                while (verRel > 26)
                {
                    if (!ElfPrintf(state, "Z"))
                    {
                        return false;
                    }

                    verRel -= 26;
                }

                if (!ElfPrintf(state, "%c", (char)('A' + verRel - 1)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // Port of do_note_freebsd_version() (src/readelf.c:492-575).
    private static bool DoNoteFreeBsdVersion(SoftMagicEngine.MatchState state, uint desc)
    {
        if (!ElfPrintf(state, ", for FreeBSD"))
        {
            return false;
        }

        int d = unchecked((int)desc);
        if (desc == 460002)
        {
            return ElfPrintf(state, " 4.6.2");
        }

        if (desc < 460100)
        {
            if (!ElfPrintf(state, " %d.%d", d / 100000, d / 10000 % 10))
            {
                return false;
            }

            if (d / 1000 % 10 > 0 && !ElfPrintf(state, ".%d", d / 1000 % 10))
            {
                return false;
            }

            if (((d % 1000 > 0) || (d % 100000 == 0)) && !ElfPrintf(state, " (%d)", d))
            {
                return false;
            }
        }
        else if (desc < 500000)
        {
            if (!ElfPrintf(state, " %d.%d", d / 100000, (d / 10000 % 10) + (d / 1000 % 10)))
            {
                return false;
            }

            if (d / 100 % 10 > 0)
            {
                if (!ElfPrintf(state, " (%d)", d))
                {
                    return false;
                }
            }
            else if (d / 10 % 10 > 0 && !ElfPrintf(state, ".%d", d / 10 % 10))
            {
                return false;
            }
        }
        else
        {
            if (!ElfPrintf(state, " %d.%d", d / 100000, d / 1000 % 100))
            {
                return false;
            }

            if ((d / 100 % 10 > 0) || (d % 100000 / 100 == 0))
            {
                if (!ElfPrintf(state, " (%d)", d))
                {
                    return false;
                }
            }
            else if (d / 10 % 10 > 0 && !ElfPrintf(state, ".%d", d / 10 % 10))
            {
                return false;
            }
        }

        return true;
    }

    // Port of do_bid_note() (src/readelf.c:605-649).
    private static int DoBidNote(
        SoftMagicEngine.MatchState state,
        ReadOnlySpan<byte> name,
        ReadOnlySpan<byte> desc,
        uint type,
        ref int flags)
    {
        if (NameEquals(name, "GNU\0"u8) && type == ElfConstants.NtGnuBuildId && desc.Length >= 4 && desc.Length <= 20)
        {
            flags |= ElfConstants.FlagsDidBuildId;
            string btype = desc.Length switch
            {
                8 => "xxHash",
                16 => "md5/uuid",
                20 => "sha1",
                _ => "unknown",
            };
            if (!ElfPrintf(state, ", BuildID[%s]=", btype))
            {
                return -1;
            }

            for (int i = 0; i < desc.Length; i++)
            {
                if (!ElfPrintf(state, "%02x", (uint)desc[i]))
                {
                    return -1;
                }
            }

            return 1;
        }

        if (name.Length == 4 && name[..3].SequenceEqual("Go\0"u8) &&
            type == ElfConstants.NtGoBuildId && desc.Length < 128)
        {
            string buildId = ReadCStringLatin1(desc, desc.Length);
            return ElfPrintf(state, ", Go BuildID=%s", buildId) ? 1 : -1;
        }

        return 0;
    }

    // Port of do_pax_note() (src/readelf.c:754-792).
    private static int DoPaxNote(
        SoftMagicEngine.MatchState state,
        ReadOnlySpan<byte> name,
        ReadOnlySpan<byte> desc,
        uint type,
        bool bigEndian,
        ref int flags)
    {
        if (NameEquals(name, "PaX\0"u8) && type == ElfConstants.NtNetBsdPax && desc.Length == 4)
        {
            flags |= ElfConstants.FlagsDidNetBsdPax;
            uint mask = ElfBinary.ReadU32(desc, bigEndian);
            if (mask != 0 && !ElfPrintf(state, ", PaX: "))
            {
                return -1;
            }

            int did = 0;
            for (int i = 0; i < PaxFlags.Length; i++)
            {
                if (((1u << i) & mask) == 0)
                {
                    continue;
                }

                if (!ElfPrintf(state, "%s%s", did++ != 0 ? "," : "", PaxFlags[i]))
                {
                    return -1;
                }
            }

            return 1;
        }

        return 0;
    }

    // Port of do_memtag_note() (src/readelf.c:794-832).
    private static int DoMemtagNote(
        SoftMagicEngine.MatchState state,
        ReadOnlySpan<byte> name,
        ReadOnlySpan<byte> desc,
        uint type,
        bool bigEndian,
        ref int flags)
    {
        if (NameEquals(name, "Android\0"u8) && type == ElfConstants.NtAndroidMemtag && desc.Length == 4)
        {
            flags |= ElfConstants.FlagsDidAndroidMemtag;
            uint mask = ElfBinary.ReadU32(desc, bigEndian);
            if (mask != 0 && !ElfPrintf(state, ", Android Memtag: "))
            {
                return -1;
            }

            int did = 0;
            for (int i = 0; i < MemtagFlags.Length; i++)
            {
                if (((1u << i) & mask) == 0)
                {
                    continue;
                }

                if (!ElfPrintf(state, "%s%s", did++ != 0 ? "," : "", MemtagFlags[i]))
                {
                    return -1;
                }
            }

            return 1;
        }

        return 0;
    }

    // Port of do_core_note() (src/readelf.c:834-1012).
    private static int DoCoreNote(
        SoftMagicEngine.MatchState state,
        ReadOnlySpan<byte> nbuf,
        ReadOnlySpan<byte> name,
        uint type,
        bool bigEndian,
        int doff,
        int descsz,
        int elfClass,
        ref int flags)
    {
        int osStyle = -1;
        if ((name.Length == 4 && name.SequenceEqual("CORE"u8)) || NameEquals(name, "CORE\0"u8))
        {
            osStyle = ElfConstants.OsStyleSvr4;
        }

        if (NameEquals(name, "FreeBSD\0"u8))
        {
            osStyle = ElfConstants.OsStyleFreeBsd;
        }

        if (name.Length >= 11 && name[..11].SequenceEqual("NetBSD-CORE"u8))
        {
            osStyle = ElfConstants.OsStyleNetBsd;
        }

        if (osStyle != -1 && (flags & ElfConstants.FlagsDidCoreStyle) == 0)
        {
            if (!ElfPrintf(state, ", %s-style", OsStyleNames[osStyle]))
            {
                return -1;
            }

            flags |= ElfConstants.FlagsDidCoreStyle;
            flags |= osStyle;
        }

        switch (osStyle)
        {
            case ElfConstants.OsStyleNetBsd:
                if (type == ElfConstants.NtNetBsdCoreProcInfo)
                {
                    byte[] pi = new byte[160];
                    int copyLen = Math.Min(descsz, pi.Length);
                    nbuf.Slice(doff, copyLen).CopyTo(pi);

                    uint signo = ElfBinary.ReadU32(pi.AsSpan(8, 4), bigEndian);
                    uint sigcode = ElfBinary.ReadU32(pi.AsSpan(12, 4), bigEndian);
                    uint pid = ElfBinary.ReadU32(pi.AsSpan(80, 4), bigEndian);
                    uint euid = ElfBinary.ReadU32(pi.AsSpan(100, 4), bigEndian);
                    uint egid = ElfBinary.ReadU32(pi.AsSpan(112, 4), bigEndian);
                    uint nlwps = ElfBinary.ReadU32(pi.AsSpan(120, 4), bigEndian);
                    string procName = OutputBuffer.FilePrintable(pi.AsSpan(124, 32), state.Raw);
                    uint siglwp = ElfBinary.ReadU32(pi.AsSpan(156, 4), bigEndian);

                    if (!ElfPrintf(
                        state,
                        ", from '%.31s', pid=%u, uid=%u, gid=%u, nlwps=%u, lwp=%u (signal %u/code %u)",
                        procName,
                        pid,
                        euid,
                        egid,
                        nlwps,
                        siglwp,
                        signo,
                        sigcode))
                    {
                        return -1;
                    }

                    flags |= ElfConstants.FlagsDidCore;
                    return 1;
                }

                break;

            case ElfConstants.OsStyleFreeBsd:
                if (type == ElfConstants.NtPrPsInfo && (flags & ElfConstants.FlagsIsCore) != 0)
                {
                    int argOff = elfClass == ElfConstants.ElfClass32 ? 25 : 33;
                    if (doff + argOff + 81 <= nbuf.Length)
                    {
                        string fromStr = ReadCStringLatin1(nbuf.Slice(doff + argOff), 80);
                        if (!ElfPrintf(state, ", from '%.80s'", fromStr))
                        {
                            return -1;
                        }
                    }

                    int pidOff = argOff + 81 + 2;
                    if (doff + pidOff + 4 <= nbuf.Length)
                    {
                        uint pid = ElfBinary.ReadU32(nbuf.Slice(doff + pidOff, 4), bigEndian);
                        if (!ElfPrintf(state, ", pid=%u", pid))
                        {
                            return -1;
                        }
                    }

                    flags |= ElfConstants.FlagsDidCore;
                }

                break;

            default:
                if (type == ElfConstants.NtPrPsInfo && (flags & ElfConstants.FlagsIsCore) != 0)
                {
                    int[] offsets = elfClass == ElfConstants.ElfClass32 ? PrpsOffsets32 : PrpsOffsets64;
                    for (int i = 0; i < offsets.Length; i++)
                    {
                        int relOff = offsets[i];
                        int nOff = doff + relOff;
                        int j;
                        bool matched = true;

                        for (j = 0; j < 16; j++, nOff++, relOff++)
                        {
                            if (nOff >= nbuf.Length || relOff >= descsz)
                            {
                                matched = false;
                                break;
                            }

                            byte c = nbuf[nOff];
                            if (c == 0)
                            {
                                if (j == 0)
                                {
                                    matched = false;
                                }

                                break;
                            }

                            if (!IsAsciiPrint(c) || IsQuote(c))
                            {
                                matched = false;
                                break;
                            }
                        }

                        if (!matched)
                        {
                            continue;
                        }

                        for (int k = i + 1; k < offsets.Length; k++)
                        {
                            if (offsets[k] >= offsets[i])
                            {
                                continue;
                            }

                            if (offsets[k] == offsets[i] - 16 && j == 16)
                            {
                                continue;
                            }

                            bool adjust = true;
                            for (int no = doff + offsets[k]; no < doff + offsets[i]; no++)
                            {
                                if (no >= nbuf.Length || !IsAsciiPrint(nbuf[no]))
                                {
                                    adjust = false;
                                    break;
                                }
                            }

                            if (adjust)
                            {
                                i = k;
                            }
                        }

                        int cname = doff + offsets[i];
                        int cp = cname;
                        while (cp < nbuf.Length && nbuf[cp] != 0 && IsAsciiPrint(nbuf[cp]))
                        {
                            cp++;
                        }

                        while (cp > cname && IsAsciiSpace(nbuf[cp - 1]))
                        {
                            cp--;
                        }

                        string cmd = ReadCStringLatin1(nbuf[cname..cp], 255);
                        if (!ElfPrintf(state, ", from '%s'", cmd))
                        {
                            return -1;
                        }

                        flags |= ElfConstants.FlagsDidCore;
                        return 1;
                    }
                }

                break;
        }

        return 0;
    }

    // Port of do_auxv_note() (src/readelf.c:1076-1164).
    private static int DoAuxvNote(
        SoftMagicEngine.MatchState state,
        ReadOnlySpan<byte> desc,
        uint type,
        bool bigEndian,
        int elfClass,
        ref int flags,
        ElfDataReader reader,
        long phOff,
        int phNum)
    {
        if ((flags & (ElfConstants.FlagsIsCore | ElfConstants.FlagsDidCoreStyle)) !=
            (ElfConstants.FlagsIsCore | ElfConstants.FlagsDidCoreStyle))
        {
            return 0;
        }

        if ((flags & ElfConstants.FlagsCoreStyleMask) != ElfConstants.OsStyleSvr4 ||
            type != ElfConstants.NtAuxv)
        {
            return 0;
        }

        flags |= ElfConstants.FlagsDidAuxv;

        int elSize = elfClass == ElfConstants.ElfClass32
            ? ElfConstants.Elf32AuxvSize
            : ElfConstants.Elf64AuxvSize;
        int nval = 0;

        for (int off = 0; off + elSize <= desc.Length; off += elSize)
        {
            if (nval++ >= 50)
            {
                state.ErrorMessage = "Too many ELF Auxv elements";
                return -1;
            }

            ReadOnlySpan<byte> aux = desc.Slice(off, elSize);
            ulong aType = elfClass == ElfConstants.ElfClass32
                ? ElfBinary.ReadU32(aux.Slice(0, 4), bigEndian)
                : ElfBinary.ReadU64(aux.Slice(0, 8), bigEndian);
            ulong aVal = elfClass == ElfConstants.ElfClass32
                ? ElfBinary.ReadU32(aux.Slice(4, 4), bigEndian)
                : ElfBinary.ReadU64(aux.Slice(8, 8), bigEndian);

            bool isString = false;
            string? tag;
            switch (aType)
            {
                case ElfConstants.AtLinuxExecfn:
                    isString = true;
                    tag = "execfn";
                    break;
                case ElfConstants.AtLinuxPlatform:
                    isString = true;
                    tag = "platform";
                    break;
                case ElfConstants.AtLinuxUid:
                    tag = "real uid";
                    break;
                case ElfConstants.AtLinuxGid:
                    tag = "real gid";
                    break;
                case ElfConstants.AtLinuxEuid:
                    tag = "effective uid";
                    break;
                case ElfConstants.AtLinuxEgid:
                    tag = "effective gid";
                    break;
                default:
                    continue;
            }

            if (isString)
            {
                string? valueStr = GetStringOnVirtAddr(state, bigEndian, elfClass, reader, phOff, phNum, aVal);
                if (valueStr is null)
                {
                    continue;
                }

                if (!ElfPrintf(state, ", %s: '%s'", tag, valueStr))
                {
                    return -1;
                }
            }
            else if (!ElfPrintf(state, ", %s: %d", tag, unchecked((int)aVal)))
            {
                return -1;
            }
        }

        return 1;
    }

    // Port of get_offset_from_virtaddr() + get_string_on_virtaddr() (src/readelf.c:1014-1071).
    private static string? GetStringOnVirtAddr(
        SoftMagicEngine.MatchState state,
        bool bigEndian,
        int elfClass,
        ElfDataReader reader,
        long phOff,
        int phNum,
        ulong virtAddr)
    {
        int phSize = elfClass == ElfConstants.ElfClass32
            ? ElfConstants.Elf32PhdrSize
            : ElfConstants.Elf64PhdrSize;
        Span<byte> phBuf = stackalloc byte[ElfConstants.Elf64PhdrSize];
        long foundOffset = 0;

        for (int i = phNum; i > 0; i--)
        {
            if (reader.ReadAt(phOff, phBuf[..phSize]) < phSize)
            {
                ElfPrintf(state, ", can't read elf program header at %jd", phOff);
                foundOffset = 0;
                break;
            }

            phOff = unchecked(phOff + phSize);
            ElfPhdrFields ph = ElfPhdrFields.Read(phBuf[..phSize], elfClass, bigEndian);
            if (ph.Offset > (ulong)reader.FileSize)
            {
                continue;
            }

            if (virtAddr >= ph.VAddr && virtAddr - ph.VAddr < ph.FileSize)
            {
                foundOffset = unchecked((long)(ph.Offset + (virtAddr - ph.VAddr)));
                break;
            }
        }

        Span<byte> buf = stackalloc byte[256];
        int readLen = reader.ReadAt(foundOffset, buf);
        if (foundOffset < 0 || readLen <= 0)
        {
            ElfPrintf(state, ", can't read elf string at %jd", foundOffset);
            return null;
        }

        buf[readLen - 1] = 0;
        int len = 0;
        while (len < readLen && buf[len] != 0)
        {
            if (!IsAsciiPrint(buf[len]))
            {
                return null;
            }

            len++;
        }

        return len == 0 ? null : Encoding.Latin1.GetString(buf[..len]);
    }

    private static int TooMany(SoftMagicEngine.MatchState state, string name, ushort num)
    {
        return ElfPrintf(state, ", too many %s (%u)", name, num) ? 1 : -1;
    }

    private static bool ElfPrintf(SoftMagicEngine.MatchState state, string format, params object?[] args)
    {
        if ((state.Flags & MagicFlags.Mime) != 0)
        {
            return true;
        }

        return state.Output.FilePrintf(format, args);
    }

    private static ulong Align(ulong value, ulong align)
    {
        if (align <= 1)
        {
            return value;
        }

        ulong rem = value % align;
        return rem == 0 ? value : unchecked(value + (align - rem));
    }

    private static bool NameEquals(ReadOnlySpan<byte> name, ReadOnlySpan<byte> expected) =>
        name.Length == expected.Length && name.SequenceEqual(expected);

    private static string ReadCStringLatin1(ReadOnlySpan<byte> bytes, int maxLen)
    {
        int cap = Math.Min(bytes.Length, maxLen);
        ReadOnlySpan<byte> slice = bytes[..cap];
        int nul = slice.IndexOf((byte)0);
        if (nul >= 0)
        {
            slice = slice[..nul];
        }

        return Encoding.Latin1.GetString(slice);
    }

    private static bool IsAsciiPrint(byte c) => c is >= 0x20 and <= 0x7E;

    private static bool IsAsciiSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r';

    private static bool IsQuote(byte c) => c is (byte)'\'' or (byte)'"' or (byte)'`';
}
