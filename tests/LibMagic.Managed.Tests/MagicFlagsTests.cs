// Upstream: src/magic.h.in (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)

namespace LibMagic.Managed.Tests;

public sealed class MagicFlagsTests
{
    [Fact]
    public void MagicFlagsValuesMatchUpstreamMagicHeader()
    {
        Assert.Equal(0x0000000, (int)MagicFlags.None);
        Assert.Equal(0x0000001, (int)MagicFlags.Debug);
        Assert.Equal(0x0000002, (int)MagicFlags.Symlink);
        Assert.Equal(0x0000004, (int)MagicFlags.Compress);
        Assert.Equal(0x0000008, (int)MagicFlags.Devices);
        Assert.Equal(0x0000010, (int)MagicFlags.MimeType);
        Assert.Equal(0x0000020, (int)MagicFlags.Continue);
        Assert.Equal(0x0000040, (int)MagicFlags.Check);
        Assert.Equal(0x0000080, (int)MagicFlags.PreserveAtime);
        Assert.Equal(0x0000100, (int)MagicFlags.Raw);
        Assert.Equal(0x0000200, (int)MagicFlags.Error);
        Assert.Equal(0x0000400, (int)MagicFlags.MimeEncoding);
        Assert.Equal(0x0000410, (int)MagicFlags.Mime);
        Assert.Equal(0x0000800, (int)MagicFlags.Apple);
        Assert.Equal(0x1000000, (int)MagicFlags.Extension);
        Assert.Equal(0x2000000, (int)MagicFlags.CompressTransp);
        Assert.Equal(0x4000000, (int)MagicFlags.NoCompressFork);
        Assert.Equal(0x1000C10, (int)MagicFlags.NoDesc);

        Assert.Equal(0x0001000, (int)MagicFlags.NoCheckCompress);
        Assert.Equal(0x0002000, (int)MagicFlags.NoCheckTar);
        Assert.Equal(0x0004000, (int)MagicFlags.NoCheckSoft);
        Assert.Equal(0x0008000, (int)MagicFlags.NoCheckApptype);
        Assert.Equal(0x0010000, (int)MagicFlags.NoCheckElf);
        Assert.Equal(0x0020000, (int)MagicFlags.NoCheckText);
        Assert.Equal(0x0040000, (int)MagicFlags.NoCheckCdf);
        Assert.Equal(0x0080000, (int)MagicFlags.NoCheckCsv);
        Assert.Equal(0x0100000, (int)MagicFlags.NoCheckTokens);
        Assert.Equal(0x0200000, (int)MagicFlags.NoCheckEncoding);
        Assert.Equal(0x0400000, (int)MagicFlags.NoCheckJson);
        Assert.Equal(0x0800000, (int)MagicFlags.NoCheckSimh);
        Assert.Equal(0x0FFB000, (int)MagicFlags.NoCheckBuiltin);

        Assert.Equal(0x0020000, (int)MagicFlags.NoCheckAscii);
        Assert.Equal(0x0000000, (int)MagicFlags.NoCheckFortran);
        Assert.Equal(0x0000000, (int)MagicFlags.NoCheckTroff);
    }
}
