// Upstream: src/compress.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace LibMagic.Managed.Tests.Builtins;

public sealed class CompressionOracleTests
{
    private const MagicFlags Transparent = MagicFlags.Compress | MagicFlags.CompressTransp;

    [Fact]
    public void MatchesPinnedNativeCompressionMatrix()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Builtins", "TestData", "CompressionOracle.tsv");
        var failures = new List<string>();
        int exact = 0;
        foreach (string row in File.ReadLines(path))
        {
            if (row.StartsWith('#')) { continue; }
            string[] fields = row.Split('\t');
            Assert.Equal(5, fields.Length);
            var flags = (MagicFlags)int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var options = new MagicOptions { BytesMax = int.Parse(fields[2], CultureInfo.InvariantCulture), TimeZone = TimeZoneInfo.Utc };
            var magic = new Magic(MagicDatabase.Default, flags, options);
            string expected = fields[4].Replace("\\n", "\n", StringComparison.Ordinal);
            byte[] input = Convert.FromBase64String(fields[3]);
            string actual = magic.Identify(input).Description;
            if (string.Equals(expected, actual, StringComparison.Ordinal))
            {
                exact++;
            }
            else
            {
                failures.Add($"{fields[0]} {flags} bytes={options.BytesMax}: expected [{expected}], got [{actual}]");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.Equal(119, exact);
    }

    [Theory]
    [InlineData(MagicCompressionFormat.Gzip)]
    [InlineData(MagicCompressionFormat.Zlib)]
    [InlineData(MagicCompressionFormat.RawDeflate)]
    [InlineData(MagicCompressionFormat.Brotli)]
    public void BuiltinCodecsPreservePayloadMetadataAndFlags(MagicCompressionFormat format)
    {
        using var rules = new MemoryStream("0 string PAYLOAD inner rule\n!:mime application/x-inner\n!:ext ex1/ex2\n!:apple ABCDabcd\n"u8.ToArray());
        MagicDatabase db = MagicDatabase.Load(rules);
        byte[] plain = "PAYLOAD-abcdefghijklmno"u8.ToArray();
        byte[] compressed = Encode(plain, format);
        bool explicitHint = format is MagicCompressionFormat.RawDeflate or MagicCompressionFormat.Brotli;
        var options = new MagicOptions { CompressionFormat = explicitHint ? format : MagicCompressionFormat.Auto };
        var magic = new Magic(db, Transparent, options);
        MagicResult expected = new Magic(db).Identify(plain);
        MagicResult actual = magic.Identify(compressed);
        Assert.Equal("inner rule", actual.Description);
        Assert.Equal(expected.MimeType, actual.MimeType);
        Assert.Equal(expected.MimeEncoding, actual.MimeEncoding);
        Assert.Equal(expected.AppleType, actual.AppleType);
        Assert.Equal(expected.Extensions, actual.Extensions);
        Assert.Equal(expected.MatchedRules, actual.MatchedRules);
        Assert.Equal(Transparent, magic.Flags);

        string wrapper = new Magic(db).Identify(compressed).Description;
        if (explicitHint)
        {
            Assert.Equal(wrapper, new Magic(db, Transparent).Identify(compressed).Description);
        }

        Assert.Equal(wrapper, magic.WithFlags(MagicFlags.CompressTransp).Identify(compressed).Description);
        Assert.Equal(wrapper, magic.WithFlags(Transparent | MagicFlags.NoCheckCompress).Identify(compressed).Description);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CompressedStreamReadsOnlyTheWindowAndLeavesCallerStreamOpen(bool seekable)
    {
        // The compressed prefix fits, but its decoded content does not. Leave unrelated
        // bytes both before the current position and beyond the compressed input window.
        byte[] member = Encode(Enumerable.Repeat((byte)'A', 8192).ToArray(), MagicCompressionFormat.Gzip);
        const int limit = 100;
        Assert.True(member.Length < limit);
        byte[] input = new byte[1 + limit + 10];
        member.CopyTo(input, 1);
        using var stream = new ShortReadStream(input, seekable);
        Assert.Equal(0, stream.ReadByte());
        var options = new MagicOptions { BytesMax = limit };
        var magic = new Magic(MagicDatabase.Default, Transparent, options);
        Assert.Equal("ASCII text, with no line terminators", magic.Identify(stream).Description);
        Assert.Equal(seekable ? 1 : limit + 1, stream.Position);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void InnerAndWrapperOffsetsUseSeparatePrefixesNotTheOriginalFileTailOrMode()
    {
        using var rules = new MemoryStream(Encoding.ASCII.GetBytes("0 string START ${x?executable:inner}\n>-3 string END tail\n" +
            "0 string \\037\\213 ${x?executable:wrapper}\n>-4 ulelong x size %u\n"));
        byte[] member = Encode("START-END"u8, MagicCompressionFormat.Gzip);
        byte[] withTail = [.. member, 1, 2, 3, 4];
        var magic = new Magic(MagicDatabase.Load(rules), MagicFlags.Compress, new MagicOptions { BytesMax = member.Length });
        // file_zmagic calls file_buffer twice with fd=-1 and st=NULL, including from magic_file.
        const string expected = "inner tail (wrapper size 9)";
        Assert.Equal(expected, magic.Identify(withTail).Description);
        using var seekable = new ShortReadStream(withTail, seekable: true);
        Assert.Equal(expected, magic.Identify(seekable).Description);
        Assert.Equal(0, seekable.Position);

        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            File.WriteAllBytes(path, withTail);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            Assert.Equal(expected, magic.IdentifyFile(path).Description);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BrokenZlibChecksumProducesAStableErrorNotALocalizedException()
    {
        byte[] data = Encode("text"u8, MagicCompressionFormat.Zlib);
        data[^1] ^= 0xff;
        var magic = new Magic(MagicDatabase.Default, Transparent | MagicFlags.Mime);
        var result = magic.Identify(data);
        Assert.Equal("application/x-decompression-error-zlib-data-error", result.Description);
        Assert.Equal(result.Description, result.MimeType);
        Assert.Null(result.MimeEncoding);
    }

    private static byte[] Encode(ReadOnlySpan<byte> bytes, MagicCompressionFormat format)
    {
        using var output = new MemoryStream();
        using (Stream encoder = format switch
        {
            MagicCompressionFormat.Gzip => new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true),
            MagicCompressionFormat.Zlib => new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true),
            MagicCompressionFormat.RawDeflate => new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true),
            MagicCompressionFormat.Brotli => new BrotliStream(output, CompressionLevel.Optimal, leaveOpen: true),
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        })
        {
            encoder.Write(bytes);
        }

        return output.ToArray();
    }

    private sealed class ShortReadStream(byte[] bytes, bool seekable) : MemoryStream(bytes)
    {
        public override bool CanSeek => seekable;
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 3));
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 3)]);
    }
}
