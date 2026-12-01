using System.Runtime.InteropServices;
using BenchmarkDotNet.Attributes;
using MimeDetective;
using MimeDetective.Definitions;
using NativeMagic = HeyRed.Mime.Magic;

namespace LibMagic.Managed.Benchmarks;

[MemoryDiagnoser]
public class MimeComparison : IDisposable
{
    private Magic _managed = null!;
    private NativeMagic? _native;
    private IContentInspector _inspector = null!;
    private byte[] _bytes = null!;

    [Params("Gif", "Text", "Fallback", "Bgcode", "Json1MiB")]
    public string Input { get; set; } = null!;

    [GlobalSetup]
    public void Setup()
    {
        Corpus data = Corpus.Get(Input);
        _bytes = data.Bytes;
        _managed = new Magic(MagicDatabase.Default, MagicFlags.MimeType, new MagicOptions { TimeZone = TimeZoneInfo.Utc });
        data.Verify(_managed, data.MimeType);
        string dir = Path.GetDirectoryName(typeof(NativeMagic).Assembly.Location)!;
        string database = Path.Combine(dir, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", "magic.mgc");
        if (!File.Exists(database)) { database = Path.Combine(dir, "magic.mgc"); }
        if (!File.Exists(database)) { throw new FileNotFoundException("Missing HeyRed package database.", database); }
        _native = new NativeMagic(global::HeyRed.Mime.MagicOpenFlags.MAGIC_MIME_TYPE, database);
        _inspector = new ContentInspectorBuilder { Definitions = DefaultDefinitions.All(), Parallel = false }.Build();
        Console.WriteLine($"MIME {Input} ({_bytes.Length} B): managed={Managed()}; HeyRed/{NativeMagic.Version}={HeyRed()}; Mime-Detective={Detective() ?? "<none>"}");
    }

    [Benchmark]
    public string Managed() => _managed.Identify(_bytes).Description;

    [Benchmark]
    public string HeyRed() => _native!.Read(_bytes, _bytes.Length);

    [Benchmark]
    public string? Detective()
    {
        var types = _inspector.Inspect(_bytes.AsSpan()).ByMimeType();
        return types.IsEmpty ? null : types[0].MimeType;
    }

    [GlobalCleanup]
    public void Dispose()
    {
        _native?.Dispose();
        _native = null;
        GC.SuppressFinalize(this);
    }
}
