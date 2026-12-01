// Upstream: src/is_tar.c, src/tar.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_is_tar(), is_tar(), and from_oct().

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Builtins;

/// <summary>
/// Port of upstream <c>src/is_tar.c</c> and <c>src/tar.h</c>: identifies old UNIX V7,
/// POSIX ustar, and GNU tar archives by header checksum and magic field while excluding
/// Gentoo GLEP 78 <c>/gpkg-1</c> archives.
/// </summary>
internal static class TarDetector
{
    private const int RecordSize = 512;    // RECORDSIZE (src/tar.h:42)
    private const int NameSize = 100;      // NAMSIZ (src/tar.h:43)
    private const int ChecksumOffset = 148;
    private const int ChecksumSize = 8;
    private const int MagicOffset = 257;

    private static ReadOnlySpan<byte> GpkgMatch => "/gpkg-1\0"u8;
    private static ReadOnlySpan<byte> TMagic => "ustar\0"u8;
    private static ReadOnlySpan<byte> GnuTMagic => "ustar  \0"u8;

    private static readonly string[] TarTypes =
    [
        "tar archive",
        "POSIX tar archive",
        "POSIX tar archive (GNU)",
    ];

    /// <summary>
    /// Port of <c>file_is_tar()</c> (<c>src/is_tar.c:66-92</c>).
    /// Returns <c>1</c> if a tar header matched, or <c>0</c> otherwise.
    /// </summary>
    public static int Detect(ReadOnlySpan<byte> input, SoftMagicEngine.MatchState state)
    {
        if ((state.Flags & (MagicFlags.Apple | MagicFlags.Extension)) != 0)
        {
            return 0;
        }

        int tar = IsTar(input);
        if (tar < 1 || tar > 3)
        {
            return 0;
        }

        const string mimeType = "application/x-tar";
        state.Metadata.MimeType ??= mimeType;

        MagicFlags mime = state.Flags & MagicFlags.Mime;
        if (mime == MagicFlags.MimeEncoding)
        {
            return 1;
        }

        state.Output.Append(mime != 0 ? mimeType : TarTypes[tar - 1]);
        return 1;
    }

    // Port of is_tar() (src/is_tar.c:101-147).
    private static int IsTar(ReadOnlySpan<byte> buf)
    {
        if (buf.Length < RecordSize)
        {
            return 0;
        }

        ReadOnlySpan<byte> header = buf[..RecordSize];
        ReadOnlySpan<byte> name = header[..NameSize];

        // Exclude Gentoo GLEP 78 binary packages (<prefix>/gpkg-1\0) so Magdir rules match them
        // (src/is_tar.c:115-120). Note: sizeof(gpkg_match) == 8 requires at least 1 byte before "/gpkg-1".
        int nulIndex = name.IndexOf((byte)0);
        if (nulIndex >= GpkgMatch.Length &&
            name.Slice(nulIndex - GpkgMatch.Length + 1, GpkgMatch.Length).SequenceEqual(GpkgMatch))
        {
            return 0;
        }

        int recordedSum = FromOct(header.Slice(ChecksumOffset, ChecksumSize));

        int sum = 0;
        for (int i = 0; i < RecordSize; i++)
        {
            sum += header[i];
        }

        // Count the 8-byte checksum field as ASCII spaces (src/is_tar.c:130-132).
        for (int i = 0; i < ChecksumSize; i++)
        {
            sum -= header[ChecksumOffset + i];
        }

        sum += ' ' * ChecksumSize;

        if (sum != recordedSum)
        {
            return 0;
        }

        if (header.Slice(MagicOffset, GnuTMagic.Length).SequenceEqual(GnuTMagic))
        {
            return 3;
        }

        if (header.Slice(MagicOffset, TMagic.Length).SequenceEqual(TMagic))
        {
            return 2;
        }

        return 1;
    }

    // Port of from_oct() (src/is_tar.c:156-177).
    private static int FromOct(ReadOnlySpan<byte> field)
    {
        int i = 0;
        while (i < field.Length && IsAsciiSpace(field[i]))
        {
            i++;
        }

        if (i == field.Length)
        {
            return -1;
        }

        int value = 0;
        while (i < field.Length && IsOctalDigit(field[i]))
        {
            value = (value << 3) | (field[i] - (byte)'0');
            i++;
        }

        if (i < field.Length && field[i] != 0 && !IsAsciiSpace(field[i]))
        {
            return -1;
        }

        return value;
    }

    private static bool IsAsciiSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r';

    private static bool IsOctalDigit(byte c) => c >= (byte)'0' && c <= (byte)'7';
}
