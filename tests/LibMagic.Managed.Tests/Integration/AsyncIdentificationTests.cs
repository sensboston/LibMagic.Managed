namespace LibMagic.Managed.Tests.Integration;

public sealed class AsyncIdentificationTests
{
    private static Magic Inspector(int bytesMax)
    {
        using var rules = new MemoryStream("0 string HEAD header\n!:mime application/x-head\n>-4 string TAIL trailer\n"u8.ToArray());
        return new Magic(MagicDatabase.Load(rules), options: new MagicOptions { BytesMax = bytesMax });
    }

    [Theory]
    [InlineData(false, 4)] // Do not probe the next byte, even to check for EOF.
    [InlineData(true, 32)] // EOF observed, the complete seekable input is buffered.
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    public async Task BoundedPrefixUsesAsyncReadsAndLeavesInputOpen(bool seekable, int limit)
    {
        byte[] data = "HEAD-body-TAIL"u8.ToArray();
        var magic = Inspector(limit);
        int budget = limit;
        using var input = new AsyncOnlyStream(data, seekable)
        {
            BeforeRead = (buffer, _) =>
            {
                Assert.InRange(buffer.Length, 1, budget--);
                return ValueTask.CompletedTask;
            },
        };
        using var reference = new MemoryStream(data, writable: false);
        var expected = seekable ? magic.Identify(reference) : magic.Identify(data.AsSpan(0, limit));
        var actual = await magic.IdentifyAsync(input);
        Assert.Equal(expected.Description, actual.Description);
        Assert.Equal(expected.MimeType, actual.MimeType);
        Assert.Equal(expected.MimeEncoding, actual.MimeEncoding);
        Assert.Equal(expected.MatchedRules, actual.MatchedRules);
        Assert.Equal(seekable ? 0 : limit, input.Position);
        Assert.True(input.CanRead);
        Assert.Equal(seekable && limit != 0 ? data.Length + 1 : limit, input.ReadCalls);
    }

    [Fact]
    public async Task GrowingPrefixStopsAtTheByteLimit()
    {
        const int limit = 4097;
        byte[] bytes = new byte[limit + 1];
        Array.Fill(bytes, (byte)'-');
        "HEAD"u8.CopyTo(bytes);
        "TAIL"u8.CopyTo(bytes.AsSpan(limit - 4));
        using var input = new AsyncOnlyStream(bytes, seekable: false);
        var result = await Inspector(limit).IdentifyAsync(input);
        Assert.Equal("header trailer", result.Description);
        Assert.Equal(limit, input.Position);
    }

    [Fact]
    public async Task SeekableStreamUsesRealTailOutsidePrefixFromNonzeroPosition()
    {
        var magic = Inspector(4);
        using var input = new MemoryStream("_HEAD-body-TAIL"u8.ToArray(), writable: false) { Position = 1 };
        string expected = magic.Identify(input).Description;
        Assert.Equal("header trailer", expected);
        Assert.Equal(expected, (await magic.IdentifyAsync(input)).Description);
        Assert.Equal(1L, input.Position);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationDuringAReadPreservesStreamContract(bool seekable)
    {
        using var source = new CancellationTokenSource();
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        using var input = new AsyncOnlyStream("_HEAD"u8.ToArray(), seekable)
        {
            Position = 1,
            BeforeRead = async (_, token) =>
            {
                Assert.Equal(source.Token, token);
                if (++calls == 2)
                {
                    waiting.SetResult();
                    await Task.Delay(Timeout.Infinite, token);
                }
            },
        };
        Task<MagicResult> identification = Inspector(4).IdentifyAsync(input, source.Token);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await source.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => identification);
        Assert.Equal(seekable ? 1L : 2L, input.Position);
        Assert.True(input.CanRead);
    }

    [Fact]
    public async Task FailureRestoresPositionAndPreCancelledCallDoesNotRead()
    {
        int calls = 0;
        using var input = new AsyncOnlyStream("_HEAD"u8.ToArray(), seekable: true)
        {
            Position = 1,
            BeforeRead = (_, _) => ++calls == 2 ? ValueTask.FromException(new IOException("read failed")) : ValueTask.CompletedTask,
        };
        var magic = Inspector(4);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => magic.IdentifyAsync(input, new CancellationToken(canceled: true)));
        Assert.Equal(0, input.ReadCalls);
        await Assert.ThrowsAsync<IOException>(() => magic.IdentifyAsync(input));
        Assert.Equal(1L, input.Position);
        Assert.True(input.CanRead);
    }

    // The caller stream cannot be read synchronously. Return at most one byte per async read.
    private sealed class AsyncOnlyStream(byte[] data, bool seekable) : MemoryStream(data, writable: false)
    {
        public override bool CanSeek => seekable;
        public int ReadCalls { get; private set; }
        public Func<Memory<byte>, CancellationToken, ValueTask>? BeforeRead { get; init; }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(Span<byte> buffer) => throw new NotSupportedException();
        public override int ReadByte() => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadCalls++;
            if (BeforeRead is not null) { await BeforeRead(buffer, cancellationToken); }
            int value = base.ReadByte();
            if (value < 0) { return 0; }
            buffer.Span[0] = (byte)value;
            return 1;
        }
    }
}
