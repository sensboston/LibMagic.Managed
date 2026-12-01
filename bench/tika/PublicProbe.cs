using System.Diagnostics;
using System.Text.Json;
using LibMagic.Managed;

// Untimed verification. Do not put serialization, counters or GC probes in a timing loop.
internal static class PublicProbe
{
    internal static void Startup()
    {
        byte[] input = "GIF89a\x01\0\x01\0\0\0\0"u8.ToArray();
        long initial = GC.GetTotalMemory(forceFullCollection: true);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var db = MagicDatabase.Default;
        long loadNs = (long)Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        long loadBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        long dbLive = GC.GetTotalMemory(forceFullCollection: true) - initial;
        start = Stopwatch.GetTimestamp();
        var result = new Magic(db).Identify(input);
        long firstNs = (long)Stopwatch.GetElapsedTime(start).TotalNanoseconds;
        Console.WriteLine($"{loadNs}\t{loadBytes}\t{dbLive}\t{firstNs}\t{result.Description}");
        GC.KeepAlive(db);
    }

    internal static byte[][] ReadBuffers(string[] paths, int bytesMax) => paths.Select(path =>
    {
        using var file = File.OpenRead(path);
        var bytes = new byte[(int)Math.Min(file.Length, bytesMax)];
        file.ReadExactly(bytes);
        return bytes;
    }).ToArray();

    internal static void Snapshot(Magic identifier, string[] paths, byte[][] buffers, bool file,
        TextWriter output, Action<int>? visiting = null)
    {
        for (int i = 0; i < paths.Length; i++)
        {
            visiting?.Invoke(i);
            string status = "ok", json;
            try
            {
                MagicResult result = file ? identifier.IdentifyFile(paths[i]) : identifier.Identify(buffers[i]);
                // All public properties, including nulls and the exact ordered trace.
                json = JsonSerializer.Serialize(result);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                status = "error";
                json = JsonSerializer.Serialize($"{ex.GetType().FullName}: {ex.Message}");
            }
            output.WriteLine($"{Path.GetFileName(paths[i])}\t{status}\t{json}");
        }
    }
}
