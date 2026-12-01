using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Integration;

public sealed class ConcurrentIdentificationTests
{
    [Fact]
    public void FixedConfigurationKeepsResultsAndStreamsIndependent()
    {
        string upstream = Path.GetFullPath(Path.Combine(MagdirFiles.FindMagdir()!, "..", "..", "tests"));
        MagicDatabase db = MagicDatabase.Default;
        MagicDatabase custom = MagicDatabase.Load(Path.Combine(upstream, "regex-eol.magic"));
        var options = new MagicOptions { TimeZone = TimeZoneInfo.Utc };
        var description = new Magic(db, options: options);
        var mime = description.WithFlags(MagicFlags.Mime);
        var keep = description.WithFlags(MagicFlags.Raw | MagicFlags.Continue);
        var compressed = description.WithFlags(MagicFlags.Compress | MagicFlags.CompressTransp);
        var regex = new Magic(custom, options: options);
        byte[] apng = File.ReadAllBytes(Path.Combine(upstream, "apng-ffmpeg.testfile"));
        byte[] vault = File.ReadAllBytes(Path.Combine(upstream, "regex-eol.testfile"));
        byte[] gzip = Convert.FromBase64String("H4sIAAAAAAAA/6tWKkstKs7Mz1OyMqzlAgAfV3aNDgAAAA==");
        Assert.Equal("JSON text data", compressed.Identify(gzip).Description);
        Assert.Equal("Ansible Vault text, version 1.1, using AES256 encryption", regex.Identify(vault).Description);
        (Magic Identifier, byte[] Bytes)[] cases = [(description, apng), (description, vault), (mime, apng),
            (mime, vault), (keep, apng), (compressed, gzip), (regex, vault), (regex, "other\n"u8.ToArray())];
        // File-backed and buffer calls can have different EOF semantics. Compare like with like.
        var serial = cases.Select(c => (Buffer: c.Identifier.Identify(c.Bytes), Stream: ReadStream(c.Identifier, c.Bytes))).ToArray();
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 4 }, worker =>
        {
            for (int i = 0; i < cases.Length * 3; i++)
            {
                int index = (i + worker) % cases.Length;
                var (identifier, bytes) = cases[index];
                EqualResult(serial[index].Buffer, identifier.Identify(bytes));
                EqualResult(serial[index].Stream, ReadStream(identifier, bytes));
            }
        });
    }

    [Fact]
    public void ConcurrentFirstCallsOnFreshCompiledDatabaseAreThreadSafe()
    {
        using Stream stream = LibMagic.Managed.Database.EmbeddedDatabase.OpenRead();
        MagicDatabase fresh = LibMagic.Managed.Database.MagicBinaryReader.Read(stream, trustedEmbedded: true);
        var options = new MagicOptions { TimeZone = TimeZoneInfo.Utc };
        var magic = new Magic(fresh, options: options);

        byte[] gif = "GIF89a\x01\0\x01\0\0\0\0"u8.ToArray();
        byte[] text = "#!/usr/bin/env python3\nprint('hello')\n"u8.ToArray();
        byte[] json = "{\"hello\":\"world\"}\n"u8.ToArray();
        byte[][] inputs = [gif, text, json];

        var baseline = new Magic(MagicDatabase.Default, options: options);
        MagicResult[] expected = inputs.Select(b => baseline.Identify(b)).ToArray();

        const int workers = 16;
        using var barrier = new Barrier(workers);
        var actual = new MagicResult[workers];
        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers }, i =>
        {
            barrier.SignalAndWait();
            actual[i] = magic.Identify(inputs[i % inputs.Length]);
        });

        for (int i = 0; i < workers; i++)
        {
            EqualResult(expected[i % inputs.Length], actual[i]);
        }
    }

    private static MagicResult ReadStream(Magic magic, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        MagicResult result = magic.Identify(stream);
        Assert.Equal(0L, stream.Position);
        return result;
    }

    private static void EqualResult(MagicResult serial, MagicResult concurrent)
    {
        Assert.Equal(serial.Description, concurrent.Description);
        Assert.Equal(serial.MimeType, concurrent.MimeType);
        Assert.Equal(serial.MimeEncoding, concurrent.MimeEncoding);
        Assert.Equal(serial.AppleType, concurrent.AppleType);
        Assert.Equal<string>(serial.Extensions, concurrent.Extensions);
        Assert.Equal<string>(serial.MatchedRules, concurrent.MatchedRules);
    }
}
