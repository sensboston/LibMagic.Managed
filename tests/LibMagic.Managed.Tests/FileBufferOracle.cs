// Upstream: src/funcs.c:file_buffer (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Tests;

internal static class FileBufferOracle
{
    // These fixtures record the internal output (literal FILE_SEPARATOR),
    // before file_getbuffer's octal escaping. Compare at that boundary without
    // changing flags: setting Raw would also change individual %s substitutions.
    internal static MagicResult IdentifyStageOutput(this Magic magic, ReadOnlySpan<byte> input) =>
        new IdentificationPipeline(magic.Database).Identify(input[..Math.Min(input.Length, magic.Options.BytesMax)],
            magic.Flags, executable: false, magic.Options, fullSpan: input);
}
