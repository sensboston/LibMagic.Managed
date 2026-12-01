using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Tests.Engine;

public sealed class InputBufferTests
{
    [Fact]
    public void InMemoryBufferFillEndBufferSucceeds()
    {
        byte[] data = [1, 2, 3, 4];
        var buf = new InputBuffer(data);

        Assert.False(buf.HasStream);
        Assert.True(buf.FillEndBuffer());
        Assert.Equal(4, buf.FrontBuffer.Length);
        Assert.True(buf.EndBuffer.IsEmpty);
    }

    [Fact]
    public void StreamBufferFillEndBufferReadsTailAndPreservesPosition()
    {
        byte[] all = [10, 20, 30, 40, 50, 60, 70, 80];
        using var ms = new MemoryStream(all);
        ms.Position = 2;

        var buf = new InputBuffer(all.AsMemory(0, 4), ms);
        Assert.True(buf.HasStream);
        Assert.True(buf.FillEndBuffer());
        Assert.Equal(2, ms.Position);
        Assert.Equal(4, buf.EndOffset);
        Assert.Equal(new byte[] { 50, 60, 70, 80 }, buf.EndBuffer.ToArray());

        // Calling again uses cached result
        Assert.True(buf.FillEndBuffer());
    }

    [Fact]
    public void StreamBufferShorterThanFrontReadsEntireStream()
    {
        byte[] all = [1, 2, 3];
        using var ms = new MemoryStream(all);
        var buf = new InputBuffer(new byte[10], ms);

        Assert.True(buf.FillEndBuffer());
        Assert.Equal(0, buf.EndOffset);
        Assert.Equal(new byte[] { 1, 2, 3 }, buf.EndBuffer.ToArray());
    }

    [Fact]
    public void NonSeekableStreamFillEndBufferReturnsFalse()
    {
        using var s = new NonSeekableStream();
        var buf = new InputBuffer(new byte[4], s);

        Assert.False(buf.FillEndBuffer());
        Assert.False(buf.FillEndBuffer());
    }

    [Theory]
    [InlineData(10, 0, 10, false)]
    [InlineData(10, 5, 5, false)]
    [InlineData(10, 10, 0, false)]
    [InlineData(10, -1, 1, true)]
    [InlineData(10, 11, 0, true)]
    [InlineData(10, 5, 6, true)]
    [InlineData(10, 0, -1, true)]
    public void OffsetOutOfBoundsChecksBoundaries(long n, long o, long i, bool expected)
    {
        Assert.Equal(expected, InputBuffer.OffsetOutOfBounds(n, o, i));
    }

    private sealed class NonSeekableStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
