// Upstream: src/compress.c:getdecompressor (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
namespace LibMagic.Managed;

/// <summary>Opens a managed, streaming reader for an optional compressed input format.</summary>
/// <remarks>
/// Attach by format with <see cref="MagicOptions.WithDecompressor"/>. The caller owns
/// the registered instance. The engine owns and disposes both streams for each identification;
/// it never passes the caller's original stream. Implementations must not use external programs.
/// </remarks>
public interface IDecompressor
{
    /// <summary>Opens a readable stream that decodes on demand, without expanding the entire input.</summary>
    /// <param name="compressedInput">Read-only, bounded input prefix, positioned at its wrapper header.</param>
    /// <param name="maxOutputBytes">Maximum number of decoded bytes that will be requested.</param>
    /// <returns>A reader for this call. Disposal must not drain the rest of the payload.</returns>
    /// <exception cref="InvalidDataException">The prefix contains invalid compressed data. This can also be reported while reading.</exception>
    Stream OpenRead(Stream compressedInput, int maxOutputBytes);
}
