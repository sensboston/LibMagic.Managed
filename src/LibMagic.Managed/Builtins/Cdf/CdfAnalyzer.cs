// Upstream: src/readcdf.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_trycdf() and summary/property/catalog/directory classifiers.

using System.Text;

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Builtins.Cdf;

/// <summary>
/// Port of upstream <c>src/readcdf.c</c>: detects Composite Document File V2 / OLE2
/// containers, Hancom HWP v5, Microsoft Office / MSI / Outlook / QuickBooks / Thumbs.db
/// documents, and prints SummaryInformation / DocumentSummaryInformation metadata.
/// </summary>
internal static class CdfAnalyzer
{
    private static readonly (string Pattern, string Mime)[] AppToMime =
    [
        ("Word", "msword"),
        ("Excel", "vnd.ms-excel"),
        ("Powerpoint", "vnd.ms-powerpoint"),
        ("Crystal Reports", "x-rpt"),
        ("Advanced Installer", "vnd.ms-msi"),
        ("InstallShield", "vnd.ms-msi"),
        ("Microsoft Patch Compiler", "vnd.ms-msi"),
        ("NAnt", "vnd.ms-msi"),
        ("Windows Installer", "vnd.ms-msi"),
    ];

    private static readonly (string Pattern, string Mime)[] NameToMime =
    [
        ("Book", "vnd.ms-excel"),
        ("Workbook", "vnd.ms-excel"),
        ("WordDocument", "msword"),
        ("PowerPoint", "vnd.ms-powerpoint"),
        ("DigitalSignature", "vnd.ms-msi"),
    ];

    private static readonly (string Pattern, string Desc)[] NameToDesc =
    [
        ("Book", "Microsoft Excel"),
        ("Workbook", "Microsoft Excel"),
        ("WordDocument", "Microsoft Word"),
        ("PowerPoint", "Microsoft PowerPoint"),
        ("DigitalSignature", "Microsoft Installer"),
    ];

    private static readonly (ulong Id0, ulong Id1, string Value)[] ClsidToMime =
    [
        (0x00000000000C1084UL, 0x46000000000000C0UL, "vnd.ms-msi"),
    ];

    private static readonly (ulong Id0, ulong Id1, string Value)[] ClsidToDesc =
    [
        (0x00000000000C1084UL, 0x46000000000000C0UL, "Microsoft Installer"),
    ];

    private sealed record SectionEntry(string Name, string Mime, string[] Sections, byte[] Types);

    private static readonly SectionEntry[] SectionInfo =
    [
        new(
            "Encrypted",
            "encrypted",
            ["EncryptedPackage", "EncryptedSummary"],
            [CdfConstants.DirTypeUserStream, CdfConstants.DirTypeUserStream]),
        new(
            "QuickBooks",
            "quickbooks",
            ["mfbu_header"],
            [CdfConstants.DirTypeUserStream]),
        new(
            "Microsoft Excel",
            "vnd.ms-excel",
            ["Book", "Workbook"],
            [CdfConstants.DirTypeUserStream, CdfConstants.DirTypeUserStream]),
        new(
            "Microsoft Word",
            "msword",
            ["WordDocument"],
            [CdfConstants.DirTypeUserStream]),
        new(
            "Microsoft PowerPoint",
            "vnd.ms-powerpoint",
            ["PowerPoint Document"],
            [CdfConstants.DirTypeUserStream]),
        new(
            "Microsoft Outlook Message",
            "vnd.ms-outlook",
            ["__properties_version1.0", "__recip_version1.0_#00000000"],
            [CdfConstants.DirTypeUserStream, CdfConstants.DirTypeUserStorage]),
    ];

    private static readonly byte[] Hwp5Signature = "HWP Document File"u8.ToArray();

    /// <summary>
    /// Port of <c>file_trycdf()</c> (<c>src/readcdf.c:474-702</c>).
    /// Returns <c>1</c> (or <c>-2</c>) if matched, <c>0</c> if not CDF / skipped,
    /// or <c>-1</c> on fatal output failure.
    /// </summary>
    public static int TryCdf(
        ReadOnlySpan<byte> frontInput,
        Stream? stream,
        SoftMagicEngine.MatchState state)
    {
        if ((state.Flags & (MagicFlags.Apple | MagicFlags.Extension)) != 0)
        {
            return 0;
        }

        var reader = new CdfDataReader(frontInput, stream);
        if (!CdfReader.TryReadHeader(reader, out CdfHeader? header) || header is null)
        {
            return 0;
        }

        int i = -1;
        string expn = string.Empty;
        var shortStream = new CdfStream();
        var scn = new CdfStream();

        if (!CdfReader.TryReadSat(reader, header, out int[]? sat, out int satLen) || sat is null)
        {
            expn = "Can't read SAT";
            goto DefaultOrDone;
        }

        if (!CdfReader.TryReadSsat(reader, header, sat, satLen, out int[]? ssat, out int ssatLen) || ssat is null)
        {
            expn = "Can't read SSAT";
            goto DefaultOrDone;
        }

        if (!CdfReader.TryReadDir(reader, header, sat, satLen, out CdfDirectoryEntry[]? dir) || dir is null)
        {
            expn = "Can't read directory";
            goto DefaultOrDone;
        }

        if (!CdfReader.TryReadShortStream(reader, header, sat, satLen, dir, shortStream, out CdfDirectoryEntry? rootStorage))
        {
            expn = "Cannot read short stream";
            goto DefaultOrDone;
        }

        if (CdfReader.TryReadUserStream(
                reader,
                header,
                sat,
                satLen,
                ssat,
                ssatLen,
                shortStream,
                dir,
                "FileHeader",
                scn,
                out _))
        {
            int available = Math.Min(scn.TotalBytes, scn.Data?.Length ?? 0);
            if (available >= Hwp5Signature.Length &&
                scn.Data.AsSpan(0, Hwp5Signature.Length).SequenceEqual(Hwp5Signature))
            {
                if (NotMime(state.Flags))
                {
                    state.Output.Append("Hancom HWP (Hangul Word Processor) file, version 5.0");
                }
                else if ((state.Flags & MagicFlags.MimeType) != 0)
                {
                    state.Output.Append("application/x-hwp");
                    state.Metadata.MimeType ??= "application/x-hwp";
                }

                return 1;
            }

            scn.Zero();
        }

        if (!CdfReader.TryReadUserStream(
                reader,
                header,
                sat,
                satLen,
                ssat,
                ssatLen,
                shortStream,
                dir,
                "\u0005SummaryInformation",
                scn,
                out bool sumNotFound))
        {
            i = -1;
            if (!sumNotFound)
            {
                expn = "Cannot read summary info";
            }
        }
        else
        {
            i = CheckSummaryInfo(state, reader, header, sat, satLen, ssat, ssatLen, shortStream, dir, scn, rootStorage, ref expn);
            scn.Zero();
        }

        if (i <= 0)
        {
            if (!CdfReader.TryReadUserStream(
                    reader,
                    header,
                    sat,
                    satLen,
                    ssat,
                    ssatLen,
                    shortStream,
                    dir,
                    "\u0005DocumentSummaryInformation",
                    scn,
                    out bool docNotFound))
            {
                i = -1;
                if (!docNotFound)
                {
                    expn = "Cannot read summary info";
                }
            }
            else
            {
                i = CheckSummaryInfo(state, reader, header, sat, satLen, ssat, ssatLen, shortStream, dir, scn, rootStorage, ref expn);
            }
        }

        if (i <= 0)
        {
            i = FileDirInfo(state, dir);
            if (i < 0)
            {
                expn = "Cannot read section info";
            }
        }

    DefaultOrDone:
        scn.Zero();
        shortStream.Zero();

        if (i != -1)
        {
            return i;
        }

        if (NotMime(state.Flags))
        {
            state.Output.Append("Composite Document File V2 Document");
            if (expn.Length > 0)
            {
                state.Output.FilePrintf(", %s", expn);
            }
        }
        else if ((state.Flags & MagicFlags.MimeType) != 0)
        {
            state.Output.Append("application/x-ole-storage");
            state.Metadata.MimeType ??= "application/x-ole-storage";
        }

        return 1;
    }

    private static int CheckSummaryInfo(
        SoftMagicEngine.MatchState state,
        CdfDataReader reader,
        CdfHeader h,
        int[] sat,
        int satLen,
        int[] ssat,
        int ssatLen,
        CdfStream shortStream,
        CdfDirectoryEntry[] dir,
        CdfStream scn,
        CdfDirectoryEntry? rootStorage,
        ref string expn)
    {
        int i = FileSummaryInfo(state, h, scn, rootStorage);
        if (i < 0)
        {
            expn = "Can't expand summary_info";
            return i;
        }

        if (i == 1)
        {
            return i;
        }

        string? str = null;
        for (int j = 0; str is null && j < dir.Length; j++)
        {
            string entryName = CdfReader.U16ToLatin1(32, dir[j].Name);
            str = LookupAppOrName(entryName, NotMime(state.Flags) ? NameToDesc : NameToMime);
        }

        if (NotMime(state.Flags))
        {
            if (str is not null)
            {
                state.Output.Append(str);
                i = 1;
            }
        }
        else if ((state.Flags & MagicFlags.MimeType) != 0)
        {
            str ??= "vnd.ms-office";
            string mime = $"application/{str}";
            state.Output.Append(mime);
            state.Metadata.MimeType ??= mime;
            i = 1;
        }

        if (i <= 0)
        {
            i = FileCatalogInfo(state, reader, h, sat, satLen, ssat, ssatLen, shortStream, dir, scn);
        }

        return i;
    }

    private static int FileSummaryInfo(
        SoftMagicEngine.MatchState state,
        CdfHeader h,
        CdfStream sst,
        CdfDirectoryEntry? rootStorage)
    {
        if (!CdfReader.TryUnpackSummaryInfo(sst, h, out CdfSummaryInfoHeader? si, out CdfPropertyInfo[]? props) ||
            si is null ||
            props is null)
        {
            return -1;
        }

        if (NotMime(state.Flags))
        {
            state.Output.Append("Composite Document File V2 Document");
            state.Output.FilePrintf(", %s Endian", si.ByteOrder == 0xFFFE ? "Little" : "Big");
            switch (si.Os)
            {
                case 2:
                    state.Output.FilePrintf(", Os: Windows, Version %d.%d", si.OsVersion & 0xFF, si.OsVersion >> 8);
                    break;
                case 1:
                    state.Output.FilePrintf(", Os: MacOS, Version %d.%d", si.OsVersion >> 8, si.OsVersion & 0xFF);
                    break;
                default:
                    state.Output.FilePrintf(", Os %d, Version: %d.%d", (int)si.Os, si.OsVersion & 0xFF, si.OsVersion >> 8);
                    break;
            }

            if (rootStorage is not null)
            {
                string? clsidDesc = LookupClsid(rootStorage.StorageUuid0, rootStorage.StorageUuid1, ClsidToDesc);
                if (clsidDesc is not null)
                {
                    state.Output.FilePrintf(", %s", clsidDesc);
                }
            }
        }

        int m = FilePropertyInfo(state, sst, props, rootStorage);
        return m == -1 ? -2 : m;
    }

    private static int FilePropertyInfo(
        SoftMagicEngine.MatchState state,
        CdfStream sst,
        CdfPropertyInfo[] info,
        CdfDirectoryEntry? rootStorage)
    {
        string? str = null;
        if (!NotMime(state.Flags) && rootStorage is not null)
        {
            str = LookupClsid(rootStorage.StorageUuid0, rootStorage.StorageUuid1, ClsidToMime);
        }

        for (int i = 0; i < info.Length; i++)
        {
            string propName = CdfReader.PrintPropertyName(info[i].Id);
            switch (info[i].Type)
            {
                case CdfConstants.PropNull:
                    break;
                case CdfConstants.PropSigned16:
                    if (NotMime(state.Flags))
                    {
                        state.Output.FilePrintf(", %s: %hd", propName, info[i].S16);
                    }

                    break;
                case CdfConstants.PropSigned32:
                    if (NotMime(state.Flags))
                    {
                        state.Output.FilePrintf(", %s: %d", propName, info[i].S32);
                    }

                    break;
                case CdfConstants.PropUnsigned32:
                    if (NotMime(state.Flags))
                    {
                        state.Output.FilePrintf(", %s: %u", propName, info[i].U32);
                    }

                    break;
                case CdfConstants.PropFloat:
                    if (NotMime(state.Flags))
                    {
                        state.Output.FilePrintf(", %s: %g", propName, info[i].F);
                    }

                    break;
                case CdfConstants.PropDouble:
                    if (NotMime(state.Flags))
                    {
                        state.Output.FilePrintf(", %s: %g", propName, info[i].D);
                    }

                    break;
                case CdfConstants.PropLength32String:
                case CdfConstants.PropLength32WString:
                    if (info[i].StrLen > 1 && sst.Data is not null)
                    {
                        uint len = info[i].StrLen;
                        int step = info[i].Type == CdfConstants.PropLength32WString ? 2 : 1;
                        int s = info[i].StrOffset;
                        int e = Math.Min(s + (int)len, sst.Data.Length);
                        var sb = new StringBuilder(64);
                        for (; s < e && sb.Length < 1024 && len-- > 0; s += step)
                        {
                            byte ch = sst.Data[s];
                            if (ch == 0)
                            {
                                break;
                            }

                            if (ch is >= 0x20 and <= 0x7E)
                            {
                                sb.Append((char)ch);
                            }
                        }

                        if (sb.Length >= 1024)
                        {
                            sb.Length = 1023;
                        }

                        string vbuf = sb.ToString();
                        if (NotMime(state.Flags))
                        {
                            if (vbuf.Length > 0)
                            {
                                state.Output.FilePrintf(", %s: %s", propName, vbuf);
                            }
                        }
                        else if (str is null && info[i].Id == CdfConstants.PropIdNameOfApplication)
                        {
                            str = LookupAppOrName(vbuf, AppToMime);
                        }
                    }

                    break;
                case CdfConstants.PropFileTime:
                    long tp = info[i].Tp;
                    if (tp != 0 && NotMime(state.Flags))
                    {
                        string tsText = tp < 1_000_000_000_000_000L
                            ? CdfTime.FormatElapsedTime(tp)
                            : CdfTime.FormatTimestamp(tp, state.TimeZone);
                        state.Output.FilePrintf(", %s: %s", propName, tsText);
                    }

                    break;
                case CdfConstants.PropClipboard:
                    break;
                default:
                    return -1;
            }
        }

        if ((state.Flags & MagicFlags.MimeType) != 0)
        {
            if (str is null)
            {
                return 0;
            }

            string mime = $"application/{str}";
            state.Output.Append(mime);
            state.Metadata.MimeType ??= mime;
        }

        return 1;
    }

    private static int FileCatalogInfo(
        SoftMagicEngine.MatchState state,
        CdfDataReader reader,
        CdfHeader h,
        int[] sat,
        int satLen,
        int[] ssat,
        int ssatLen,
        CdfStream shortStream,
        CdfDirectoryEntry[] dir,
        CdfStream scn)
    {
        if (!CdfReader.TryReadUserStream(
                reader,
                h,
                sat,
                satLen,
                ssat,
                ssatLen,
                shortStream,
                dir,
                "Catalog",
                scn,
                out _))
        {
            return -1;
        }

        return FileCatalog(state, h, scn);
    }

    private static int FileCatalog(
        SoftMagicEngine.MatchState state,
        CdfHeader h,
        CdfStream sst)
    {
        if (NotMime(state.Flags))
        {
            state.Output.Append("Microsoft Thumbs.db [");
            if (!CdfReader.TryUnpackCatalog(h, sst, out CdfCatalogEntry[]? cat) || cat is null)
            {
                return -1;
            }

            // Skip first entry since it has a comma or paren (src/readcdf.c:262).
            for (int i = 1; i < cat.Length; i++)
            {
                string name = CdfReader.U16ToLatin1(cat[i].NameLen, cat[i].Name);
                state.Output.FilePrintf("%s%s", name, i == cat.Length - 1 ? "]" : ", ");
            }
        }
        else if ((state.Flags & MagicFlags.MimeType) != 0)
        {
            state.Output.Append("application/CDFV2");
            state.Metadata.MimeType ??= "application/CDFV2";
        }

        return 1;
    }

    private static int FileDirInfo(SoftMagicEngine.MatchState state, CdfDirectoryEntry[] dir)
    {
        for (int i = 0; i < dir.Length; i++)
        {
            CdfDirectoryEntry entry = dir[i];
            for (int sd = 0; sd < SectionInfo.Length; sd++)
            {
                SectionEntry si = SectionInfo[sd];
                for (int j = 0; j < si.Sections.Length; j++)
                {
                    if (si.Types[j] != entry.Type ||
                        !CdfReader.NameEquals(si.Sections[j] + "\0", entry.Name))
                    {
                        continue;
                    }

                    if (NotMime(state.Flags))
                    {
                        state.Output.FilePrintf("CDFV2 %s", si.Name);
                    }
                    else if ((state.Flags & MagicFlags.MimeType) != 0)
                    {
                        string mime = $"application/{si.Mime}";
                        state.Output.Append(mime);
                        state.Metadata.MimeType ??= mime;
                    }

                    return 1;
                }
            }
        }

        return -1;
    }

    private static bool NotMime(MagicFlags flags) => (flags & MagicFlags.Mime) == 0;

    private static string? LookupClsid(ulong id0, ulong id1, (ulong Id0, ulong Id1, string Value)[] table)
    {
        for (int i = 0; i < table.Length; i++)
        {
            if (table[i].Id0 == id0 && table[i].Id1 == id1)
            {
                return table[i].Value;
            }
        }

        return null;
    }

    private static string? LookupAppOrName(string value, (string Pattern, string Result)[] table)
    {
        for (int i = 0; i < table.Length; i++)
        {
            if (value.Contains(table[i].Pattern, StringComparison.OrdinalIgnoreCase))
            {
                return table[i].Result;
            }
        }

        return null;
    }
}
