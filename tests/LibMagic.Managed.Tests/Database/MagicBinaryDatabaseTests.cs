using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Database;
using LibMagic.Managed.Internal;
using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Database;

public sealed class MagicBinaryDatabaseTests
{
    [Fact]
    public void EmbeddedResourceRoundTripsAllPreparedMagdirRulesAndIndexes()
    {
        string directory = MagdirFiles.FindMagdir() ?? throw new DirectoryNotFoundException("Magdir not found.");
        var files = Directory.GetFiles(directory).OrderBy(static f => Path.GetFileName(f), StringComparer.Ordinal).ToArray();
        Assert.Equal(357, files.Length);
        var parser = new MagicTextParser();
        foreach (string file in files) { parser.ParseFile(Path.GetFileName(file), File.ReadAllBytes(file)); }
        Assert.Equal(0, parser.ErrorCount);
        parser.PrepareEntries();
        Assert.Equal(25_013, parser.Rules.Count);

        MagicDatabase database = MagicDatabase.Default;
        Assert.Equal(parser.Rules.Count, database.Rules.Count);
        for (int i = 0; i < parser.Rules.Count; i++) { AssertSameRule(parser.Rules[i], database.Rules[i]); }

        foreach (var mode in new[] { RuleFlags.BinTest, RuleFlags.TextTest })
        {
            var expected = parser.Entries.Where(e => parser.Rules[e.Start].Type != MagicFileType.Name &&
                (parser.Rules[e.Start].Flags & mode) != 0).ToArray();
            Assert.Equal(expected, database.GetEntries(mode).ToArray());
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in parser.Entries)
        {
            MagicRule root = parser.Rules[entry.Start];
            if (root.Type == MagicFileType.Name && seen.Add(root.ReadValueCString()))
            {
                Assert.True(database.TryGetNamedEntry(root.ReadValueCString(), out var found));
                Assert.Equal(entry, found);
            }
        }

        // Same logical filenames and prepared rules produce the very same file. This
        // also checks that MSBuild embedded the requested corpus, not a stale resource.
        using var rebuilt = new MemoryStream();
        MagicBinaryWriter.Write(parser, rebuilt);
        using Stream resource = EmbeddedDatabase.OpenRead();
        byte[] embedded = new byte[resource.Length];
        resource.ReadExactly(embedded);
        Assert.Equal(embedded, rebuilt.ToArray());
    }

    [Fact]
    public void BrowserStoredBodyIsIdenticalToTheDesktopPayload()
    {
        string path = MagdirFiles.FindMagdir() ?? throw new DirectoryNotFoundException("Magdir not found.");
        using var stored = new MemoryStream();
        MagicBinaryWriter.Write(MagicTextLoader.Load([path]), stored, compress: false);
        byte[] bytes = stored.ToArray();
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6)));
        using Stream embedded = EmbeddedDatabase.OpenRead();
        byte[] desktop = new byte[embedded.Length];
        embedded.ReadExactly(desktop);
        int length = BinaryPrimitives.ReadInt32LittleEndian(desktop.AsSpan(16));
        var decoded = new byte[length];
        Assert.True(BrotliDecoder.TryDecompress(desktop.AsSpan(52), decoded, out int written));
        Assert.Equal(length, written);
        Assert.Equal(decoded, bytes[52..]);
        stored.Position = 0;
        var browser = MagicDatabase.LoadCompiled(stored);
        Assert.Equal(MagicDatabase.Default.Rules.Count, browser.Rules.Count);
    }

    private static void AssertSameRule(MagicRule text, MagicRule binary)
    {
        Assert.Equal(text.SourceFile, binary.SourceFile);
        Assert.Equal(text.LineNumber, binary.LineNumber);
        Assert.Equal(text.Flags, binary.Flags);
        Assert.Equal(text.ContinuationLevel, binary.ContinuationLevel);
        Assert.Equal(text.StrengthFactor, binary.StrengthFactor);
        Assert.Equal(text.Relation, binary.Relation);
        Assert.Equal(text.ValueLength, binary.ValueLength);
        Assert.Equal(text.Type, binary.Type);
        Assert.Equal(text.IndirectType, binary.IndirectType);
        Assert.Equal(text.IndirectOp, binary.IndirectOp);
        Assert.Equal(text.MaskOp, binary.MaskOp);
        Assert.Equal(text.Condition, binary.Condition);
        Assert.Equal(text.StrengthFactorOp, binary.StrengthFactorOp);
        Assert.Equal(text.Offset, binary.Offset);
        Assert.Equal(text.IndirectOffset, binary.IndirectOffset);
        Assert.Equal(text.NextSiblingIndex, binary.NextSiblingIndex);
        Assert.Equal(text.NumericMask, binary.NumericMask);
        Assert.Equal(text.StringRange, binary.StringRange);
        Assert.Equal(text.StringFlags, binary.StringFlags);
        Assert.True(text.Value.ReadBytes(0, ExtractedValue.MaxBytes).SequenceEqual(binary.Value.ReadBytes(0, ExtractedValue.MaxBytes)),
            $"Different VALUETYPE at {text.SourceFile}:{text.LineNumber}");
        Assert.Equal(text.Description, binary.Description); // including bytes after NUL
        Assert.Equal(text.MimeType, binary.MimeType);
        Assert.Equal(text.AppleType, binary.AppleType);
        Assert.Equal(text.Extensions, binary.Extensions);
        Assert.Equal(text.CompiledRegex?.StateCount,
            text.CompiledRegex is null ? binary.CompiledRegex?.StateCount : binary.GetOrCompileRegex()?.StateCount);
    }

    [Fact]
    public void TruncationAtHeaderAndBodyBoundariesIsReported()
    {
        byte[] bytes = Compile("0 string SAMPLE sample\n");
        foreach (int length in new[] { 0, 3, 5, 19, 51, 52, bytes.Length - 1 })
        {
            using var stream = new MemoryStream(bytes, 0, length, writable: false);
            var error = Assert.Throws<InvalidDataException>(() => MagicDatabase.LoadCompiled(stream));
            Assert.Contains("LMDB", error.Message, StringComparison.Ordinal);
            Assert.True(stream.CanRead);
        }
    }

    [Theory]
    [InlineData(0, "signature")]
    [InlineData(4, "format version")]
    [InlineData(6, "flags")]
    [InlineData(8, "upstream version")]
    [InlineData(20, "checksum")]
    [InlineData(52, "checksum")]
    public void InvalidHeaderOrBodyIsReported(int offset, string reason)
    {
        byte[] bytes = Compile("0 string SAMPLE sample\n");
        bytes[offset] ^= 0x80;
        AssertInvalid(bytes, reason);
    }

    [Fact]
    public void LengthAndIndexChecksDoNotRelyOnTheChecksum()
    {
        byte[] bytes = Compile("0 string SAMPLE sample\n");
        int length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16));
        byte[] stored = new byte[52 + length];
        bytes.AsSpan(0, 52).CopyTo(stored);
        Span<byte> body = stored.AsSpan(52);
        Assert.True(BrotliDecoder.TryDecompress(bytes.AsSpan(52), body, out int written));
        Assert.Equal(length, written);
        BinaryPrimitives.WriteUInt16LittleEndian(stored.AsSpan(6), 0); // stored, not compressed
        BinaryPrimitives.WriteInt32LittleEndian(stored.AsSpan(12), length);
        SHA256.HashData(body, stored.AsSpan(20, 32));
        using (var valid = new MemoryStream(stored))
        {
            Assert.Equal("sample", new Magic(MagicDatabase.LoadCompiled(valid)).Identify("SAMPLE"u8).Description);
        }

        // Final three words: sole BINTEST root index, empty TEXTTEST and name counts.
        BinaryPrimitives.WriteInt32LittleEndian(body[^12..], int.MaxValue);
        SHA256.HashData(body, stored.AsSpan(20, 32));
        AssertInvalid(stored, "entry reference");
        BinaryPrimitives.WriteInt32LittleEndian(body, int.MaxValue); // string count
        SHA256.HashData(body, stored.AsSpan(20, 32));
        AssertInvalid(stored, "table count");
    }

    [Fact]
    public void InvalidRegexInChecksummedRecordIsReportedAsDatabaseError()
    {
        using var text = new MemoryStream("0 regex ABC example\n"u8.ToArray());
        MagicTextParser parser = MagicTextLoader.Load(text);
        parser.Rules[0].Value.B = 0xff;
        using var binary = new MemoryStream();
        MagicBinaryWriter.Write(parser, binary);
        AssertInvalid(binary.ToArray(), "bad regex pattern");
    }

    [Fact]
    public void BinaryIndexKeepsDualPassRulesAndFirstOfDuplicateNames()
    {
        const string magic = "0 name part\n>0 byte 1 FIRST\n0 name part\n>0 byte 1 SECOND\n0 string/bt A both\n";
        using var stream = new MemoryStream(Compile(magic));
        MagicDatabase db = MagicDatabase.LoadCompiled(stream);
        Assert.Equal(db.GetEntries(RuleFlags.BinTest).ToArray(), db.GetEntries(RuleFlags.TextTest).ToArray());
        Assert.Equal(1, db.GetEntries(RuleFlags.BinTest).Length);
        Assert.True(db.TryGetNamedEntry("part", out var entry));
        Assert.Equal("FIRST", db.Rules[entry.Start + 1].Description);
        Assert.False(db.TryGetNamedEntry("PART", out _));
        Assert.True(stream.CanRead);
    }

    private static byte[] Compile(string rules)
    {
        using var text = new MemoryStream(Encoding.UTF8.GetBytes(rules));
        using var binary = new MemoryStream();
        MagicBinaryWriter.Write(MagicTextLoader.Load(text), binary);
        return binary.ToArray();
    }

    private static void AssertInvalid(byte[] bytes, string reason)
    {
        using var stream = new MemoryStream(bytes);
        var error = Assert.Throws<InvalidDataException>(() => MagicDatabase.LoadCompiled(stream));
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }
}
