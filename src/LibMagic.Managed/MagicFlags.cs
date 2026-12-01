// Upstream: src/magic.h.in (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)

using System.Diagnostics.CodeAnalysis;

namespace LibMagic.Managed;

/// <summary>
/// Flags controlling <see cref="Magic"/> file identification behavior.
/// Values mirror <c>MAGIC_*</c> constants from upstream <c>src/magic.h.in</c>.
/// </summary>
[Flags]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "Matches upstream MAGIC_* flags naming specified in project brief.")]
[SuppressMessage("Design", "CA1069:Enums values should not be duplicated", Justification = "Matches upstream magic.h backwards-compatibility aliases.")]
public enum MagicFlags
{
    /// <summary>No flags (<c>MAGIC_NONE</c>).</summary>
    None = 0x0000000,

    /// <summary>Turn on debugging (<c>MAGIC_DEBUG</c>).</summary>
    Debug = 0x0000001,

    /// <summary>Follow symlinks (<c>MAGIC_SYMLINK</c>).</summary>
    Symlink = 0x0000002,

    /// <summary>Check inside compressed files (<c>MAGIC_COMPRESS</c>).</summary>
    Compress = 0x0000004,

    /// <summary>Look at the contents of devices (<c>MAGIC_DEVICES</c>).</summary>
    Devices = 0x0000008,

    /// <summary>Return the MIME type (<c>MAGIC_MIME_TYPE</c>).</summary>
    MimeType = 0x0000010,

    /// <summary>Return all matches (<c>MAGIC_CONTINUE</c>).</summary>
    Continue = 0x0000020,

    /// <summary>Print warnings to stderr (<c>MAGIC_CHECK</c>).</summary>
    Check = 0x0000040,

    /// <summary>Restore access time on exit (<c>MAGIC_PRESERVE_ATIME</c>).</summary>
    PreserveAtime = 0x0000080,

    /// <summary>Do not convert unprintable chars (<c>MAGIC_RAW</c>).</summary>
    Raw = 0x0000100,

    /// <summary>Handle ENOENT etc as real errors (<c>MAGIC_ERROR</c>).</summary>
    Error = 0x0000200,

    /// <summary>Return the MIME encoding (<c>MAGIC_MIME_ENCODING</c>).</summary>
    MimeEncoding = 0x0000400,

    /// <summary>Return the MIME type and encoding (<c>MAGIC_MIME</c>).</summary>
    Mime = MimeType | MimeEncoding,

    /// <summary>Return the Apple creator/type (<c>MAGIC_APPLE</c>).</summary>
    Apple = 0x0000800,

    /// <summary>Return a /-separated list of extensions (<c>MAGIC_EXTENSION</c>).</summary>
    Extension = 0x1000000,

    /// <summary>With <see cref="Compress"/>, report only the inner content (<c>MAGIC_COMPRESS_TRANSP</c>).</summary>
    CompressTransp = 0x2000000,

    /// <summary>Do not allow decompression that needs to fork (<c>MAGIC_NO_COMPRESS_FORK</c>).</summary>
    NoCompressFork = 0x4000000,

    /// <summary>Return metadata instead of a text description (<c>MAGIC_NODESC</c>).</summary>
    NoDesc = Extension | Mime | Apple,

    /// <summary>Do not check for compressed files (<c>MAGIC_NO_CHECK_COMPRESS</c>).</summary>
    NoCheckCompress = 0x0001000,

    /// <summary>Do not check for tar files (<c>MAGIC_NO_CHECK_TAR</c>).</summary>
    NoCheckTar = 0x0002000,

    /// <summary>Do not check magic entries (<c>MAGIC_NO_CHECK_SOFT</c>).</summary>
    NoCheckSoft = 0x0004000,

    /// <summary>Do not check application type (<c>MAGIC_NO_CHECK_APPTYPE</c>).</summary>
    NoCheckApptype = 0x0008000,

    /// <summary>Do not check for ELF details (<c>MAGIC_NO_CHECK_ELF</c>).</summary>
    NoCheckElf = 0x0010000,

    /// <summary>Do not check for text files (<c>MAGIC_NO_CHECK_TEXT</c>).</summary>
    NoCheckText = 0x0020000,

    /// <summary>Do not check for CDF files (<c>MAGIC_NO_CHECK_CDF</c>).</summary>
    NoCheckCdf = 0x0040000,

    /// <summary>Do not check for CSV files (<c>MAGIC_NO_CHECK_CSV</c>).</summary>
    NoCheckCsv = 0x0080000,

    /// <summary>Do not check tokens (<c>MAGIC_NO_CHECK_TOKENS</c>).</summary>
    NoCheckTokens = 0x0100000,

    /// <summary>Do not check text encodings (<c>MAGIC_NO_CHECK_ENCODING</c>).</summary>
    NoCheckEncoding = 0x0200000,

    /// <summary>Do not check for JSON files (<c>MAGIC_NO_CHECK_JSON</c>).</summary>
    NoCheckJson = 0x0400000,

    /// <summary>Do not check for SIMH tape files (<c>MAGIC_NO_CHECK_SIMH</c>).</summary>
    NoCheckSimh = 0x0800000,

    /// <summary>No built-in tests; only consult the magic file (<c>MAGIC_NO_CHECK_BUILTIN</c>).</summary>
    NoCheckBuiltin =
        NoCheckCompress |
        NoCheckTar |
        NoCheckApptype |
        NoCheckElf |
        NoCheckText |
        NoCheckCsv |
        NoCheckCdf |
        NoCheckTokens |
        NoCheckEncoding |
        NoCheckJson |
        NoCheckSimh,

    /// <summary>Backwards-compatibility alias for <see cref="NoCheckText"/> (<c>MAGIC_NO_CHECK_ASCII</c>).</summary>
    NoCheckAscii = NoCheckText,

    /// <summary>Backwards-compatibility no-op flag (<c>MAGIC_NO_CHECK_FORTRAN</c>).</summary>
    NoCheckFortran = None,

    /// <summary>Backwards-compatibility no-op flag (<c>MAGIC_NO_CHECK_TROFF</c>).</summary>
    NoCheckTroff = None,
}
