// Upstream: src/magic.h.in, src/file.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)

using System.Collections.Immutable;

namespace LibMagic.Managed;

/// <summary>
/// Immutable identification settings, including upstream <c>MAGIC_PARAM_*</c> execution limits.
/// </summary>
public sealed record MagicOptions
{
    private int _indirMax = 50;
    private int _nameMax = 150;
    private int _elfPhNumMax = 2048;
    private int _elfShNumMax = 32768;
    private int _elfNotesMax = 256;
    private int _regexMax = 8192;
    private int _bytesMax = 7 * 1024 * 1024;
    private int _encodingMax = 64 * 1024;
    private long _elfShSizeMax = 128L * 1024 * 1024;
    private int _magWarnMax = 64;
    private MagicCompressionFormat _compressionFormat;
    private ImmutableDictionary<MagicCompressionFormat, IDecompressor> Decoders { get; init; } =
        ImmutableDictionary<MagicCompressionFormat, IDecompressor>.Empty;

    /// <summary>Gets the shared FILE5_48 defaults, with no optional decoders.</summary>
    public static MagicOptions Default { get; } = new();

    /// <summary>Initializes a new instance of the <see cref="MagicOptions"/> class with FILE5_48 defaults.</summary>
    public MagicOptions()
    {
    }

    /// <summary>Gets or initializes the maximum recursion depth for indirect offsets (<c>MAGIC_PARAM_INDIR_MAX</c>).</summary>
    public int IndirMax
    {
        get => _indirMax;
        init => _indirMax = ValidateUInt16(nameof(IndirMax), value);
    }

    /// <summary>Gets or initializes the maximum recursion depth for name/use rules (<c>MAGIC_PARAM_NAME_MAX</c>).</summary>
    public int NameMax
    {
        get => _nameMax;
        init => _nameMax = ValidateUInt16(nameof(NameMax), value);
    }

    /// <summary>Gets or initializes the maximum number of ELF program headers inspected (<c>MAGIC_PARAM_ELF_PHNUM_MAX</c>).</summary>
    public int ElfPhNumMax
    {
        get => _elfPhNumMax;
        init => _elfPhNumMax = ValidateUInt16(nameof(ElfPhNumMax), value);
    }

    /// <summary>Gets or initializes the maximum number of ELF section headers inspected (<c>MAGIC_PARAM_ELF_SHNUM_MAX</c>).</summary>
    public int ElfShNumMax
    {
        get => _elfShNumMax;
        init => _elfShNumMax = ValidateUInt16(nameof(ElfShNumMax), value);
    }

    /// <summary>Gets or initializes the maximum number of ELF notes processed (<c>MAGIC_PARAM_ELF_NOTES_MAX</c>).</summary>
    public int ElfNotesMax
    {
        get => _elfNotesMax;
        init => _elfNotesMax = ValidateUInt16(nameof(ElfNotesMax), value);
    }

    /// <summary>Gets or initializes the maximum byte length searched by a regex rule (<c>MAGIC_PARAM_REGEX_MAX</c>).</summary>
    public int RegexMax
    {
        get => _regexMax;
        init => _regexMax = ValidateUInt16(nameof(RegexMax), value);
    }

    /// <summary>
    /// Gets or initializes the compression format hint for the outer input. Defaults to signature-based
    /// detection. A hint does not enable <see cref="MagicFlags.Compress"/> or override
    /// <see cref="MagicFlags.NoCheckCompress"/>.
    /// </summary>
    public MagicCompressionFormat CompressionFormat
    {
        get => _compressionFormat;
        init => _compressionFormat = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>
    /// Returns a new configuration with a decoder for one optional format. Existing
    /// configurations are unchanged. Built-in codecs cannot be replaced.
    /// </summary>
    /// <param name="format">One of Bzip2, Lzip, Xz, Zstd or Lzma.</param>
    /// <param name="decompressor">Caller-owned decoder factory, shared across calls using these options.</param>
    /// <exception cref="ArgumentException">The format is not optional or has already been registered.</exception>
    public MagicOptions WithDecompressor(MagicCompressionFormat format, IDecompressor decompressor)
    {
        ArgumentNullException.ThrowIfNull(decompressor);
        if (!IsOptionalFormat(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "Only optional compression formats accept a decoder.");
        }

        if (Decoders.ContainsKey(format))
        {
            throw new ArgumentException("A decoder is already registered for this format.", nameof(format));
        }
        return this with { Decoders = Decoders.Add(format, decompressor) };
    }

    internal static bool IsOptionalFormat(MagicCompressionFormat format) => format is
        MagicCompressionFormat.Bzip2 or MagicCompressionFormat.Lzip or MagicCompressionFormat.Xz or
        MagicCompressionFormat.Zstd or MagicCompressionFormat.Lzma;

    internal IDecompressor? GetDecompressor(MagicCompressionFormat format) => Decoders.GetValueOrDefault(format);

    /// <summary>Gets or initializes the maximum input prefix and maximum decompressed prefix, in bytes (<c>MAGIC_PARAM_BYTES_MAX</c>).</summary>
    public int BytesMax
    {
        get => _bytesMax;
        init => _bytesMax = ValidateNonNegative(nameof(BytesMax), value);
    }

    /// <summary>Gets or initializes the maximum number of bytes scanned for text encoding detection (<c>MAGIC_PARAM_ENCODING_MAX</c>).</summary>
    public int EncodingMax
    {
        get => _encodingMax;
        init => _encodingMax = ValidateNonNegative(nameof(EncodingMax), value);
    }

    /// <summary>Gets or initializes the maximum ELF section size in bytes (<c>MAGIC_PARAM_ELF_SHSIZE_MAX</c>).</summary>
    public long ElfShSizeMax
    {
        get => _elfShSizeMax;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(ElfShSizeMax));
            _elfShSizeMax = value;
        }
    }

    /// <summary>Gets or initializes the maximum number of magic compiler warnings tolerated (<c>MAGIC_PARAM_MAGWARN_MAX</c>).</summary>
    public int MagWarnMax
    {
        get => _magWarnMax;
        init => _magWarnMax = ValidateNonNegative(nameof(MagWarnMax), value);
    }

    /// <summary>
    /// Gets or initializes the timezone used to format local-time date rules (<c>ldate</c>, <c>beldate</c>,
    /// <c>leldate</c>, <c>meldate</c>, <c>qldate</c>, <c>beqldate</c>, <c>leqldate</c>) and Windows
    /// FILETIME rules (<c>qwdate</c>, <c>beqwdate</c>, <c>leqwdate</c>). When <see langword="null"/>,
    /// the process <c>TZ</c> environment variable is consulted first (like <c>tzset()</c> in upstream
    /// <c>file</c>), falling back to <see cref="TimeZoneInfo.Local"/>.
    /// </summary>
    public TimeZoneInfo? TimeZone { get; init; }

    private static int ValidateUInt16(string propertyName, int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, propertyName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, (int)ushort.MaxValue, propertyName);
        return value;
    }

    private static int ValidateNonNegative(string propertyName, int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, propertyName);
        return value;
    }
}
