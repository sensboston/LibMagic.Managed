// Upstream: src/compress.c:compr, lzmacmp, methodname (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
namespace LibMagic.Managed.Tests.Builtins;

public sealed class OptionalCompressionTests
{
    private const MagicFlags Compress = MagicFlags.Compress;
    private const MagicFlags Transparent = Compress | MagicFlags.CompressTransp;

    [Theory]
    [InlineData(MagicCompressionFormat.Bzip2, "425a6839", "bzlib")]
    [InlineData(MagicCompressionFormat.Lzip, "4c5a4950", "lzlib")]
    [InlineData(MagicCompressionFormat.Xz, "fd377a585a00", "xzlib")]
    [InlineData(MagicCompressionFormat.Zstd, "28b52ffd", "zstd")]
    [InlineData(MagicCompressionFormat.Lzma, "5d00008000ffffffffffffffff", "xzlib")]
    [InlineData(MagicCompressionFormat.Lzma, "5d000080001000000000000000", "xzlib")]
    public void OptionalWrappersUseSameFlagMatrixWithAndWithoutAnAdapter(MagicCompressionFormat format, string hex, string method)
    {
        byte[] signature = Convert.FromHexString(hex);
        byte[] plain = "{\"k\":5}\n"u8.ToArray();
        var adapter = new Stub((source, _) =>
        {
            Assert.False(source.CanWrite);
            Assert.Equal(0, source.Position);
            byte[] header = new byte[signature.Length];
            source.ReadExactly(header);
            Assert.Equal(signature, header);
            return new MemoryStream(plain, writable: false);
        });
        var options = MagicOptions.Default.WithDecompressor(format, adapter);
        var registered = new Magic(MagicDatabase.Default, options: options);
        var unregistered = new Magic(MagicDatabase.Default);

        string Outer(MagicFlags flags) => new Magic(MagicDatabase.Default, flags & ~Compress).Identify(signature).Description;
        void Check(MagicFlags flags, string expected, bool shouldDecode)
        {
            int before = adapter.Calls;
            Assert.Equal(expected, registered.WithFlags(flags).Identify(signature).Description);
            Assert.Equal(Outer(flags), unregistered.WithFlags(flags).Identify(signature).Description);
            Assert.Equal(before + (shouldDecode ? 1 : 0), adapter.Calls);
        }

        string wrapper = Outer(MagicFlags.None);
        Check(MagicFlags.None, wrapper, false);
        Check(MagicFlags.CompressTransp, wrapper, false);
        Check(Transparent | MagicFlags.NoCheckCompress, wrapper, false);
        Check(Compress | MagicFlags.NoCheckCompress | MagicFlags.Mime, Outer(MagicFlags.Mime), false);
        Check(Compress, "JSON text data (" + wrapper + ")", true);
        Check(Transparent, "JSON text data", true);
        Check(Compress | MagicFlags.MimeType, "application/json", true);
        Check(Compress | MagicFlags.MimeEncoding, "us-ascii", true);
        Check(Compress | MagicFlags.Mime, "application/json; charset=us-ascii compressed-encoding=" + Outer(MagicFlags.Mime), true);
        Check(Transparent | MagicFlags.Mime, "application/json; charset=us-ascii", true);
        Check(Compress | MagicFlags.Extension, "??? (" + Outer(MagicFlags.Extension) + ")", true);
        Check(Compress | MagicFlags.Apple, "UNKNUNKN (" + Outer(MagicFlags.Apple) + ")", true);
        const MagicFlags keep = MagicFlags.Continue | MagicFlags.Raw;
        Check(Compress | keep, "JSON text data\n- , ASCII text (" + Outer(keep) + ")", true);
        Check(Compress | MagicFlags.NoCompressFork, "ERROR:[" + method + ": Fork is required to uncompress, but disabled] (" + wrapper + ")", false);
        Check(Transparent | MagicFlags.NoCompressFork | MagicFlags.MimeType,
            "application/x-decompression-error-" + method + "-Fork-is-required-to-uncompress--but-disabled", false);
    }

    [Fact]
    public void RegistrationRejectsDuplicatesAndDoesNotOverrideBuiltins()
    {
        var options = new MagicOptions();
        var adapter = new Stub((_, _) => throw new InvalidOperationException("unexpected decode"));
        Assert.Throws<ArgumentNullException>(() => options.WithDecompressor(MagicCompressionFormat.Bzip2, null!));
        options = options.WithDecompressor(MagicCompressionFormat.Bzip2, adapter);
        Assert.Throws<ArgumentException>(() => options.WithDecompressor(MagicCompressionFormat.Bzip2, adapter));
        foreach (var format in new[] { MagicCompressionFormat.Auto, MagicCompressionFormat.Gzip, MagicCompressionFormat.Zlib,
            MagicCompressionFormat.RawDeflate, MagicCompressionFormat.Brotli, (MagicCompressionFormat)100 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => options.WithDecompressor(format, adapter));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new MagicOptions { CompressionFormat = (MagicCompressionFormat)(-1) });
    }

    [Fact]
    public void DerivingAnotherDecoderRegistrationLeavesEarlierIdentifiersAlone()
    {
        var adapter = new Stub((_, _) => new MemoryStream("{\"k\":5}\n"u8.ToArray()));
        var first = new Magic(MagicDatabase.Default, Transparent, MagicOptions.Default.WithDecompressor(MagicCompressionFormat.Xz, adapter));
        var second = new Magic(first.Database, first.Flags, first.Options.WithDecompressor(MagicCompressionFormat.Bzip2, adapter));
        var wrapper = new Magic().Identify("BZh9"u8).Description;
        Assert.Equal("JSON text data", second.Identify("BZh9"u8).Description);
        Assert.Equal(wrapper, first.Identify("BZh9"u8).Description);
        Assert.Equal(1, adapter.Calls);
    }

    [Fact]
    public void SelectionIsBySignatureOrExplicitHintNotTrialOrRegistrationOrder()
    {
        var bzip = new Stub((_, _) => new MemoryStream("bzip"u8.ToArray()));
        var lzma = new Stub((_, _) => new MemoryStream("{\"x\":1}"u8.ToArray()));
        var options = MagicOptions.Default.WithDecompressor(MagicCompressionFormat.Lzma, lzma)
            .WithDecompressor(MagicCompressionFormat.Bzip2, bzip);
        var magic = new Magic(MagicDatabase.Default, Transparent, options);
        Assert.Equal("ASCII text, with no line terminators", magic.Identify("BZh"u8).Description);
        Assert.Equal(1, bzip.Calls);
        Assert.Equal(0, lzma.Calls);

        // Truncated and near-miss LZMA signatures, and unknown/plain data, do not select a provider.
        _ = magic.Identify(Convert.FromHexString("5d00008000ffffffffffffff"));
        _ = magic.Identify(Convert.FromHexString("5d00008000ffffffffffffff01"));
        _ = magic.Identify("BZ"u8);
        _ = magic.Identify("plain text\n"u8);
        Assert.Equal(1, bzip.Calls);
        Assert.Equal(0, lzma.Calls);

        var hinted = new Magic(magic.Database, magic.Flags, options with { CompressionFormat = MagicCompressionFormat.Lzma });
        Assert.Equal("JSON text data", hinted.Identify("BZh"u8).Description);
        Assert.Equal(1, bzip.Calls);
        Assert.Equal(1, lzma.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdapterReadsAreBoundedAndStreamsAreDisposedEvenOnDecodeError(bool fail)
    {
        const int limit = 24;
        Stream? seenInput = null;
        using var decoded = new GuardedOutput(limit, fail);
        var options = new MagicOptions { BytesMax = limit }.WithDecompressor(MagicCompressionFormat.Bzip2, new Stub((source, maxOutput) =>
        {
            seenInput = source;
            Assert.Equal(limit, source.Length);
            Assert.Equal(limit, maxOutput);
            return decoded;
        }));
        var magic = new Magic(MagicDatabase.Default, Transparent, options);
        using var caller = new MemoryStream("xBZh9 followed by lots of unconsumed data and a trailer"u8.ToArray());
        caller.Position = 1;
        MagicResult result = magic.Identify(caller);
        Assert.Equal(fail ? "ERROR:[bzlib: data error]" : "ASCII text, with no line terminators", result.Description);
        Assert.Equal(fail ? 0 : limit, decoded.BytesRead);
        Assert.False(decoded.CanRead);
        Assert.NotNull(seenInput);
        Assert.False(seenInput.CanRead);
        Assert.True(caller.CanRead);
        Assert.Equal(1, caller.Position);
    }

    [Fact]
    public void MisreportedReadCountCannotExceedTheBudget()
    {
        var options = new MagicOptions { BytesMax = 3 }.WithDecompressor(MagicCompressionFormat.Bzip2, new Stub((_, _) => new OverreportingReader()));
        var magic = new Magic(MagicDatabase.Default, Transparent, options);
        Assert.Throws<IOException>(() => magic.Identify("BZh"u8));
    }

    private sealed class OverreportingReader : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => count + 1;
    }

    private sealed class Stub(Func<Stream, int, Stream> open) : IDecompressor
    {
        public int Calls { get; private set; }
        public Stream OpenRead(Stream compressedInput, int maxOutputBytes)
        {
            Calls++;
            return open(compressedInput, maxOutputBytes);
        }
    }

    // Produces a byte on every read. Asking for even one byte past the budget fails the test.
    private sealed class GuardedOutput(int limit, bool fail) : MemoryStream
    {
        public int BytesRead { get; private set; }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            if (fail) { throw new InvalidDataException("codec-specific message"); }
            Assert.InRange(buffer.Length, 1, limit - BytesRead);
            buffer[0] = (byte)'X';
            BytesRead++;
            return 1;
        }
    }
}
