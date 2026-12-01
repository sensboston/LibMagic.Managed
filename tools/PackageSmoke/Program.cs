using System;
using System.Buffers.Binary;
using System.IO;
using LibMagic.Managed;
using LibMagic.Managed.Database;

using (var resource = EmbeddedDatabase.OpenRead())
{
    byte[] header = new byte[8];
    resource.ReadExactly(header);
    int codec = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(6));
    if (codec != (OperatingSystem.IsBrowser() ? 0 : 1))
    {
        throw new InvalidOperationException("Unexpected LMDB package asset, codec: " + codec);
    }
}

var magic = new Magic().WithFlags(MagicFlags.MimeType);
byte[] gif = Convert.FromHexString("47494638396101000100800000000000FFFFFF21F90400000000002C00000000010001000002024401003B");
MagicResult result = magic.Identify(gif);
if (result.Description != "image/gif" || result.MimeType != "image/gif" || result.MatchedRules.Count == 0)
{
    throw new InvalidOperationException("Unexpected embedded database result: " + result.Description);
}
using var stream = new MemoryStream(gif, writable: false);
if ((await magic.IdentifyAsync(stream)).Description != result.Description || stream.Position != 0)
{
    throw new InvalidOperationException("Unexpected async identification result or stream position.");
}
// Force both the cold byte matcher and the reused bounded Regex filter in every
// package consumer (also NativeAOT/trimmed/WASM). The relative child observes group 0.
AppContext.SetSwitch("LibMagic.Managed.UseStandardRegexPrefilter", true);
using var rules = new MemoryStream("0\tbyte\tx\troot\n>0\tregex\ta|ab\thit=%s\n>>&0\toffset\tx\tend=%llu\n"u8.ToArray());
var custom = new Magic(MagicDatabase.Load(rules));
for (int i = 0; i < 3; i++)
{
    if (custom.Identify("-ab!\n"u8.ToArray()).Description != "root hit=ab end=3" ||
        custom.Identify("-xx!\n"u8.ToArray()).Description != "root")
    {
        throw new InvalidOperationException("Regex hit, miss or match end changed.");
    }
}
Console.WriteLine("package-smoke: " + result.Description);
return 0;
