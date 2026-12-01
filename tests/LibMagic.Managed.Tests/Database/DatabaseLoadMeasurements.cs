using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

using LibMagic.Managed.Database;
using LibMagic.Managed.Tests.Compiler;

using Xunit.Abstractions;

namespace LibMagic.Managed.Tests.Database;

[CollectionDefinition(nameof(IsolatedDatabaseTimings), DisableParallelization = true)]
public sealed class IsolatedDatabaseTimings { }

[Collection(nameof(IsolatedDatabaseTimings))]
public sealed class DatabaseLoadMeasurements(ITestOutputHelper output)
{
    [Fact]
    public void ReportFreshLoadMedians()
    {
        string magdir = MagdirFiles.FindMagdir() ?? throw new DirectoryNotFoundException("Magdir not found.");
        using Stream resource = EmbeddedDatabase.OpenRead();
        long size = resource.Length;
        MagicDatabase LoadText() => MagicDatabase.Load(magdir);
        static MagicDatabase LoadBinary()
        {
            using Stream stream = EmbeddedDatabase.OpenRead();
            return MagicDatabase.LoadCompiled(stream);
        }

        // Warm the code and the filesystem. Each timed call still constructs a whole
        // new database; this does not measure the Lazy<T> accessor or identification.
        Assert.Equal(LoadText().Rules.Count, LoadBinary().Rules.Count);
        const int samples = 5;
        var text = new double[samples];
        var binary = new double[samples];
        for (int i = 0; i < samples; i++)
        {
            text[i] = Measure(LoadText);
            binary[i] = Measure(LoadBinary);
        }

        Array.Sort(text);
        Array.Sort(binary);
        string report = string.Create(CultureInfo.InvariantCulture,
            $"Magdir load ({RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}, median of {samples}): text {text[samples / 2]:F2} ms; LMDB {binary[samples / 2]:F2} ms; embedded resource {size} bytes.");
        output.WriteLine(report);
        if (Environment.GetEnvironmentVariable("LIBMAGIC_LOAD_REPORT") is { Length: > 0 } path)
        {
            File.WriteAllText(path, report + Environment.NewLine);
        }
    }

    private static double Measure(Func<MagicDatabase> load)
    {
        long start = Stopwatch.GetTimestamp();
        MagicDatabase db = load();
        TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
        GC.KeepAlive(db);
        return elapsed.TotalMilliseconds;
    }
}
