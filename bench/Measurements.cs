using BenchmarkDotNet.Attributes;
using LibMagic.Managed.Database;

namespace LibMagic.Managed.Benchmarks;

[MemoryDiagnoser]
public class DatabaseLoads
{
    private string _directory = null!;

    [Params("Text", "LMDB")]
    public string Source { get; set; } = null!;

    [GlobalSetup]
    public void Setup()
    {
        _directory = Path.Combine(Corpus.FileRoot, "magic", "Magdir");
        var gif = Corpus.Get("Gif");
        gif.Verify(new Magic(FreshLoad()), gif.Description);
    }

    [Benchmark]
    public MagicDatabase FreshLoad()
    {
        if (Source == "Text") { return MagicDatabase.Load(_directory); }
        using var stream = EmbeddedDatabase.OpenRead();
        return MagicDatabase.LoadCompiled(stream);
    }
}

[MemoryDiagnoser]
public class Identification
{
    private Magic _magic = null!;
    private byte[] _input = null!;

    [Params("Gif", "Text", "Fallback", "Bgcode", "Json1MiB")]
    public string Input { get; set; } = null!;

    [GlobalSetup]
    public void Setup()
    {
        _magic = new Magic(MagicDatabase.Default, options: new MagicOptions { TimeZone = TimeZoneInfo.Utc });
        var data = Corpus.Get(Input);
        _input = data.Bytes;
        data.Verify(_magic, data.Description);
    }

    [Benchmark]
    public MagicResult Identify() => _magic.Identify(_input);
}
