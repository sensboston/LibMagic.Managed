using System.Runtime.InteropServices;
using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Tests.Engine;

public sealed class FilePrefixTests
{
    [Theory]
    [InlineData(0, 32, 14)]              // virtual file: zero length hint, real bytes
    [InlineData(2, 32, 14)]              // more than hinted; grow through short reads
    [InlineData(80, 32, 14)]             // fewer than hinted; expose no unused capacity
    [InlineData(long.MaxValue, 4, 4)]    // clip before converting to int; never probe byte 5
    [InlineData(-1, 14, 14)]             // Length unavailable, exact cap
    [InlineData(-2, 32, 14)]             // Length I/O failure, reads still work
    [InlineData(-3, 4, 4)]               // non-seekable: must not ask for Length
    [InlineData(4, 0, 0)]                // neither a read nor a Length query
    public void HintDoesNotDetermineTheUsedSliceOrExtendTheBudget(long hint, int limit, int expected)
    {
        byte[] data = "HEAD-body-TAIL"u8.ToArray();
        using var input = new ShortReader(data, hint, limit);
        ReadOnlyMemory<byte> prefix = InputBuffer.ReadFilePrefix(input, limit);
        Assert.Equal(data[..expected], prefix.ToArray());
        Assert.Equal(expected, input.Position);
    }

    [Fact]
    public void StableShortFileReturnsTheReadBufferWithoutTrimmingIt()
    {
        byte[] data = "HEAD-body-TAIL"u8.ToArray();
        using var input = new ShortReader(data, data.Length, 32);
        ReadOnlyMemory<byte> prefix = InputBuffer.ReadFilePrefix(input, 32);
        Assert.True(MemoryMarshal.TryGetArray(prefix, out var used));
        Assert.Same(input.FirstDestination, used.Array);
        Assert.Equal(data.Length, used.Count);
    }

    [Fact]
    public void PathKeepsRealEofAndExecutableModeWithATruncatedPrefix()
    {
        using var rules = new MemoryStream("0 string HEAD ${x?program:regular}\n!:mime application/x-head\n!:ext head/hd\n!:apple HEADhead\n>-4 string TAIL trailer\n"u8.ToArray());
        var magic = new Magic(MagicDatabase.Load(rules), options: new MagicOptions { BytesMax = 4 });
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            File.WriteAllBytes(path, "HEAD-body-TAIL"u8.ToArray());
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
            var actual = magic.IdentifyFile(path);
            using (var reference = File.OpenRead(path))
            {
                var expected = magic.Identify(reference); // unchanged seekable-stream path
                Assert.Equal(expected.Description, actual.Description);
                Assert.Equal(expected.MimeType, actual.MimeType);
                Assert.Equal(expected.MimeEncoding, actual.MimeEncoding);
                Assert.Equal(expected.Extensions, actual.Extensions);
                Assert.Equal(expected.AppleType, actual.AppleType);
                Assert.Equal(expected.MatchedRules, actual.MatchedRules);
            }
            Assert.Equal("regular trailer", actual.Description);
            Assert.Equal("regular", magic.Identify("HEAD"u8).Description);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                Assert.Equal("program trailer", magic.IdentifyFile(path).Description);
            }
        }
        finally { File.Delete(path); }
    }

    private sealed class ShortReader(byte[] data, long hint, int limit) : MemoryStream(data, writable: false)
    {
        public byte[]? FirstDestination { get; private set; }
        public override bool CanSeek => hint != -3;
        public override long Length => (CanSeek && limit != 0) ? hint switch
        {
            -1 => throw new NotSupportedException(),
            -2 => throw new IOException(),
            _ => hint,
        } : throw new InvalidOperationException("Unexpected Length query");

        public override int Read(byte[] buffer, int offset, int count)
        {
            FirstDestination ??= buffer;
            Assert.InRange(count, 1, limit - (int)Position);
            return base.Read(buffer, offset, Math.Min(2, count));
        }
    }
}
