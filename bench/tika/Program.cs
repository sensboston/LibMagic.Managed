using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using LibMagic.Managed;

const string prefilterSwitch = "LibMagic.Managed.UseStandardRegexPrefilter";
if (args is [.., "--standard-regex"])
{
    AppContext.SetSwitch(prefilterSwitch, true);
    args = args[..^1];
}
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
if (args is ["startup"])
{
    PublicProbe.Startup();
    return;
}
var magic = new Magic(MagicDatabase.Default, options: new MagicOptions { TimeZone = TimeZoneInfo.Utc });
var mime = magic.WithFlags(MagicFlags.MimeType);
string[] paths = File.ReadAllLines(args[0]);
byte[][] buffers = PublicProbe.ReadBuffers(paths, magic.Options.BytesMax);
if (args is [_, "snapshot", var api, var mode, var destination])
{
    using var output = File.CreateText(destination);
    PublicProbe.Snapshot(mode == "mime" ? mime : magic, paths, buffers, api == "file", output);
    return;
}
if (args is [_, "fresh" or "fresh-once"])
{
    // Separate fresh-process diagnostic. Never collect GC or print inside the timed loop.
    // The DB and byte corpus are already loaded; don't call this time-to-start-the-process.
    long initial = GC.GetTotalMemory(forceFullCollection: true);
    int passes = args[1] == "fresh-once" ? 1 : 3;
    for (int pass = 0; pass < passes; pass++)
    {
        long checksum = 0, allocated = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
        foreach (byte[] buffer in buffers) { checksum += magic.Identify(buffer).Description.Length; }
        long ns = (long)Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"{ns}\t{allocated}\t{checksum}");
    }
    long retained = GC.GetTotalMemory(forceFullCollection: true);
    Console.WriteLine($"{initial}\t{retained}");
    GC.KeepAlive(buffers);
    GC.KeepAlive(magic);
    return;
}
if (args is [_, "profile-text"])
{
    // Separate diagnostic, not a timing worker. Repeat one whole cohort for stack sampling.
    long characters = 0;
    for (int pass = 0; pass < 40; pass++)
    {
        foreach (byte[] buffer in buffers) { characters += magic.Identify(buffer).Description.Length; }
    }
    Console.WriteLine($"profile: {buffers.Length} inputs x 40 passes; {characters} output characters");
    return;
}
var ticks = new long[paths.Length];
var ok = new bool[paths.Length];
bool enabled = AppContext.TryGetSwitch(prefilterSwitch, out bool switchValue) && switchValue;
Console.WriteLine($"ready\t{Stopwatch.Frequency}\t{RuntimeInformation.FrameworkDescription} standardRegexPrefilter={enabled}");
while (Console.ReadLine() is { } line)
{
    string[] request = line.Split(' ');
    bool path = request[0] == "1", reverse = request[2] == "1", verify = request[3] == "1";
    var identifier = request[1] == "1" ? mime : magic;
    long allocated = GC.GetAllocatedBytesForCurrentThread();
    long start = Stopwatch.GetTimestamp();
    for (int j = 0; j < paths.Length; j++)
    {
        int i = reverse ? paths.Length - 1 - j : j;
        string? result = null;
        Exception? error = null;
        long t = Stopwatch.GetTimestamp();
        try
        {
            result = (path ? identifier.IdentifyFile(paths[i]) : identifier.Identify(buffers[i])).Description;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Preserve a per-input failure as data, never as a successful empty answer.
            error = ex;
        }
        ticks[i] = Stopwatch.GetTimestamp() - t;
        ok[i] = error is null;
        if (verify)
        {
            string value = result ?? $"{error!.GetType().Name}: {error.Message}";
            Console.WriteLine($"{(ok[i] ? "ok" : "error")}\t{Convert.ToHexString(Encoding.UTF8.GetBytes(value))}");
        }
    }
    long elapsed = Stopwatch.GetTimestamp() - start;
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    if (!verify)
    {
        Console.WriteLine($"time\t{elapsed}\t{allocated}");
        for (int i = 0; i < ticks.Length; i++) { Console.WriteLine($"{ticks[i]}\t{(ok[i] ? 1 : 0)}"); }
    }
    Console.WriteLine("end");
}
