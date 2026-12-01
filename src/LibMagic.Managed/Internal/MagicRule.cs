// Upstream: src/file.h (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of struct magic (src/file.h:223-392).

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace LibMagic.Managed.Internal;

/// <summary>
/// Port of upstream <c>struct magic</c> (src/file.h:223-392). Fields are get/internal-set
/// properties so the compiler can fill a rule line by line like upstream
/// <c>parse()</c> fills <c>struct magic</c>, without exposing mutation outside the assembly.
///
/// The character array members <c>desc[MAXDESC]</c>, <c>mimetype[MAXMIME]</c>,
/// <c>apple[8]</c> and <c>ext[MAXEXT]</c> are carried as Latin-1 strings: Latin-1 maps
/// bytes 1:1 to code points, so bytes round-trip exactly (upstream stored raw bytes and
/// printed them unescaped). The compiler truncates them to the limits in
/// <see cref="MagicLimits"/> when parsing.
///
/// <c>value</c> is <see cref="ExtractedValue"/> (union VALUETYPE). <c>num_mask</c> and the
/// <c>str_range</c>/<c>str_flags</c> pair share one 8-byte storage (union <c>_u</c>,
/// src/file.h:371-379), exposed via <see cref="NumericMask"/>, <see cref="StringRange"/>
/// and <see cref="StringFlags"/>.
///
/// Upstream's computed skip pointer (continuation-tree jump target) is not part of
/// <c>struct magic</c>; it is precomputed by <see cref="NextSiblingIndex"/> after the
/// strength calculation and sorting.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
    Justification = "Instantiated by unit tests and by the rule parser.")]
internal sealed class MagicRule
{
    // Word 1 (src/file.h:224-238)
    public RuleFlags Flags { get; internal set; }          // flag        (src/file.h:224)
    public byte ContinuationLevel { get; internal set; }   // cont_level  (src/file.h:237)
    public byte StrengthFactor { get; internal set; }      // factor      (src/file.h:238)

    // Word 2 (src/file.h:239-243)
    public byte Relation { get; internal set; }            // reln        (src/file.h:240)
    public byte ValueLength { get; internal set; }         // vallen      (src/file.h:241)
    public MagicFileType Type { get; internal set; }       // type        (src/file.h:242)
    public MagicFileType IndirectType { get; internal set; } // in_type   (src/file.h:243)

    // Word 3 (src/file.h:333-342)
    public MagicOperator IndirectOp { get; internal set; } // in_op       (src/file.h:334)
    public MagicOperator MaskOp { get; internal set; }     // mask_op     (src/file.h:335)
    public RuleCondition Condition { get; internal set; }  // cond        (src/file.h:337, ENABLE_CONDITIONALS)
    public byte StrengthFactorOp { get; internal set; }    // factor_op   (src/file.h:340)

    // Word 4 / 5 (src/file.h:364-369)
    public int Offset { get; internal set; }               // offset      (src/file.h:366)
    public int IndirectOffset { get; internal set; }       // in_offset   (src/file.h:368)

    // Word 6 (src/file.h:370)
    public uint LineNumber { get; internal set; }          // lineno      (src/file.h:370)

    /// <summary>
    /// Index of the next rule at the same or a shallower continuation level, or -1 at the
    /// end of the list; precomputed after sorting. It mirrors walking <c>m[i].cont_level</c>
    /// in <c>match()</c> (src/softmagic.c) over the coalesced array.
    /// </summary>
    public int NextSiblingIndex { get; internal set; } = -1;

    // Word 7 / 8 (union _u, src/file.h:371-380)
    private ulong _u;

    /// <summary><c>num_mask</c> (src/file.h:374): mask / arithmetic operand for numeric and date types.</summary>
    public ulong NumericMask { get => _u; internal set => _u = value; }

    /// <summary><c>str_range</c> (src/file.h:376): repeat/line count for string types. Low 32 bits of the <c>_u</c> union.</summary>
    public uint StringRange { get => (uint)_u; internal set => _u = (_u & 0xFFFFFFFF00000000UL) | value; }

    /// <summary><c>str_flags</c> (src/file.h:377): modifier flags for string types. High 32 bits of the <c>_u</c> union.</summary>
    public StringModifierFlags StringFlags
    {
        get => (StringModifierFlags)(uint)(_u >> 32);
        internal set => _u = (_u & 0x00000000FFFFFFFFUL) | ((ulong)(uint)value << 32);
    }

    // Words 9-24 (union VALUETYPE, src/file.h:204-221,381-385)
    public ExtractedValue Value { get; }

    public MagicRule() => Value = new ExtractedValue();

    internal MagicRule(ExtractedValue value) => Value = value;

    // Words 25-62 (character arrays, src/file.h:386-392), carried as Latin-1 strings
    private LmdbStringTable? _strings;
    private int _descriptionId;
    private int _mimeTypeId;
    private int _appleTypeId;
    private int _extensionsId;
    private int _sourceFileId;
    private string? _description = string.Empty;
    private string? _mimeType = string.Empty;
    private string? _appleType = string.Empty;
    private string? _extensions = string.Empty;
    private string? _sourceFile = string.Empty;

    public string Description
    {
        get => _description ?? (_description = _strings!.Get(_descriptionId));
        internal set => _description = value;
    }

    public string MimeType
    {
        get => _mimeType ?? (_mimeType = _strings!.Get(_mimeTypeId));
        internal set => _mimeType = value;
    }

    public string AppleType
    {
        get => _appleType ?? (_appleType = _strings!.Get(_appleTypeId));
        internal set => _appleType = value;
    }

    public string Extensions
    {
        get => _extensions ?? (_extensions = _strings!.Get(_extensionsId));
        internal set => _extensions = value;
    }

    /// <summary>Source text file recorded by the managed parser for identification diagnostics.</summary>
    public string SourceFile
    {
        get => _sourceFile ?? (_sourceFile = _strings!.Get(_sourceFileId));
        internal set => _sourceFile = value;
    }

    internal void SetLazyStrings(
        LmdbStringTable strings,
        int descriptionId,
        int sourceFileId,
        int mimeTypeId,
        int extensionsId,
        int appleTypeId)
    {
        _strings = strings;
        _descriptionId = descriptionId;
        _sourceFileId = sourceFileId;
        _mimeTypeId = mimeTypeId;
        _extensionsId = extensionsId;
        _appleTypeId = appleTypeId;
        _description = descriptionId == 0 ? string.Empty : null;
        _sourceFile = sourceFileId == 0 ? string.Empty : null;
        _mimeType = mimeTypeId == 0 ? string.Empty : null;
        _extensions = extensionsId == 0 ? string.Empty : null;
        _appleType = appleTypeId == 0 ? string.Empty : null;
    }

    private LibMagic.Managed.Engine.PosixRegex? _compiledRegex;

    /// <summary>Cached compiled POSIX ERE for <see cref="MagicFileType.Regex"/> (<c>magic_rxcomp[magindex]</c>).</summary>
    internal LibMagic.Managed.Engine.PosixRegex? CompiledRegex
    {
        get => Volatile.Read(ref _compiledRegex);
        set => Volatile.Write(ref _compiledRegex, value);
    }

    internal LibMagic.Managed.Engine.PosixRegex? GetOrCompileRegex()
    {
        var regex = Volatile.Read(ref _compiledRegex);
        if (regex is not null)
        {
            return regex;
        }

        bool ignoreCase = (StringFlags & StringModifierFlags.StringIgnoreCase) != 0;
        ReadOnlySpan<byte> rawPattern = Value.ReadBytes(0, ValueLength);
        if (!LibMagic.Managed.Engine.PosixRegex.TryCompile(rawPattern, ignoreCase, parser: null, out var compiled) || compiled is null)
        {
            return null;
        }

        return Interlocked.CompareExchange(ref _compiledRegex, compiled, null) ?? compiled;
    }

    // FILE_NAME trees are called by FILE_USE, never visited in either regular pass.
    internal bool IsInPass(RuleFlags mode) => Type != MagicFileType.Name && (Flags & mode) == mode;

    internal string ReadValueCString()
    {
        ReadOnlySpan<byte> bytes = Value.ReadBytes(0, ExtractedValue.MaxBytes);
        int nul = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(nul < 0 ? bytes : bytes[..nul]);
    }
}
