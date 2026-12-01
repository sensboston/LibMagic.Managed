// Upstream: src/magic.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)

namespace LibMagic.Managed;

/// <summary>
/// Result of identifying a buffer, stream, or file using <see cref="Magic"/>.
/// </summary>
public sealed class MagicResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MagicResult"/> class.
    /// </summary>
    /// <param name="description">The formatted identification output.</param>
    /// <param name="mimeType">Detected MIME type, if any.</param>
    /// <param name="mimeEncoding">Detected MIME charset/encoding, if any.</param>
    /// <param name="extensions">File extensions associated with the matched rules.</param>
    /// <param name="appleType">Detected 8-character Apple creator/type code, if any.</param>
    /// <param name="matchedRules">Debug trace of the rules that matched.</param>
    public MagicResult(
        string description,
        string? mimeType,
        string? mimeEncoding,
        IReadOnlyList<string> extensions,
        string? appleType,
        IReadOnlyList<string> matchedRules)
    {
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(extensions);
        ArgumentNullException.ThrowIfNull(matchedRules);

        Description = description;
        MimeType = mimeType;
        MimeEncoding = mimeEncoding;
        Extensions = Array.AsReadOnly(extensions.ToArray());
        AppleType = appleType;
        MatchedRules = Array.AsReadOnly(matchedRules.ToArray());
    }

    // Both collections already belong to the immutable source; changing only the
    // presentation must not copy the matched-rule trace or change any metadata.
    private MagicResult(string description, MagicResult source)
    {
        Description = description;
        MimeType = source.MimeType;
        MimeEncoding = source.MimeEncoding;
        Extensions = source.Extensions;
        AppleType = source.AppleType;
        MatchedRules = source.MatchedRules;
    }

    internal MagicResult WithDescription(string description) =>
        ReferenceEquals(description, Description) ? this : new MagicResult(description, this);

    /// <summary>Gets the exact output for the selected flags: a description by default, or e.g. the MIME string in MIME mode.</summary>
    public string Description { get; }

    /// <summary>Gets the detected MIME type (for example, <c>application/pdf</c>), if available.</summary>
    public string? MimeType { get; }

    /// <summary>Gets the detected MIME charset/encoding (for example, <c>utf-8</c> or <c>binary</c>), if available.</summary>
    public string? MimeEncoding { get; }

    /// <summary>Gets the list of file extensions associated with the matched rule.</summary>
    public IReadOnlyList<string> Extensions { get; }

    /// <summary>Gets the 8-character Apple creator/type code, if available.</summary>
    public string? AppleType { get; }

    /// <summary>Gets the chain of matched rules for debugging.</summary>
    public IReadOnlyList<string> MatchedRules { get; }
}
