// Upstream: src/compress.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
namespace LibMagic.Managed;

/// <summary>Selects the input wrapper to inspect when <see cref="MagicFlags.Compress"/> is set.</summary>
public enum MagicCompressionFormat
{
    /// <summary>Select by a recognized byte signature. Never guess raw DEFLATE or Brotli.</summary>
    Auto,
    /// <summary>RFC 1952 gzip (first member).</summary>
    Gzip,
    /// <summary>RFC 1950 zlib-wrapped DEFLATE.</summary>
    Zlib,
    /// <summary>RFC 1951 DEFLATE without a wrapper. Requires an explicit hint.</summary>
    RawDeflate,
    /// <summary>RFC 7932 Brotli. Requires an explicit hint.</summary>
    Brotli,
    /// <summary>bzip2, using a registered decoder.</summary>
    Bzip2,
    /// <summary>Lzip, using a registered decoder.</summary>
    Lzip,
    /// <summary>XZ, using a registered decoder.</summary>
    Xz,
    /// <summary>Zstandard, using a registered decoder.</summary>
    Zstd,
    /// <summary>LZMA-alone, using a registered decoder.</summary>
    Lzma,
}
