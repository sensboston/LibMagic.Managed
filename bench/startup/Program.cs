using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using LibMagic.Managed;
using LibMagic.Managed.Database;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

byte[] gif = "GIF89a\x01\0\x01\0\0\0\0"u8.ToArray();

string mode = args.Length > 0 ? args[0] : "e2e";

switch (mode)
{
    case "e2e":
        RunEndToEnd(gif);
        break;
    case "breakdown":
        RunBreakdown(gif);
        break;
    case "uncompressed":
        RunUncompressed(gif, args.Length > 1 ? args[1] : throw new ArgumentException("Missing path"));
        break;
    case "write-uncompressed":
        WriteUncompressed(args.Length > 1 ? args[1] : throw new ArgumentException("Missing path"));
        break;
    default:
        throw new ArgumentException($"Unknown mode: {mode}");
}

static void RunEndToEnd(byte[] input)
{
    long initialLive = GC.GetTotalMemory(forceFullCollection: true);
    long allocBefore = GC.GetAllocatedBytesForCurrentThread();

    long t0 = Stopwatch.GetTimestamp();
    var db = MagicDatabase.Default;
    long t1 = Stopwatch.GetTimestamp();
    var magic = new Magic(db);
    var result1 = magic.Identify(input);
    long t2 = Stopwatch.GetTimestamp();
    var result2 = magic.Identify(input);
    long t3 = Stopwatch.GetTimestamp();

    long allocTotal = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
    long liveAfter = GC.GetTotalMemory(forceFullCollection: true) - initialLive;

    double loadMs = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
    double firstMs = Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds;
    double secondMs = Stopwatch.GetElapsedTime(t2, t3).TotalMilliseconds;
    double totalMs = Stopwatch.GetElapsedTime(t0, t3).TotalMilliseconds;
    double coldMs = Stopwatch.GetElapsedTime(t0, t2).TotalMilliseconds;

    if (result1.Description != result2.Description || !result1.Description.StartsWith("GIF image data", StringComparison.Ordinal))
    {
        throw new InvalidOperationException($"Unexpected result: {result1.Description}");
    }

    Console.WriteLine($"e2e\t{loadMs:F3}\t{firstMs:F3}\t{coldMs:F3}\t{secondMs:F3}\t{allocTotal}\t{liveAfter}\t{RuntimeInformation.FrameworkDescription}");
    GC.KeepAlive(db);
}

static void RunUncompressed(byte[] input, string path)
{
    byte[] raw = File.ReadAllBytes(path);
    long t0 = Stopwatch.GetTimestamp();
    using var ms = new MemoryStream(raw, writable: false);
    var db = MagicDatabase.LoadCompiled(ms);
    long t1 = Stopwatch.GetTimestamp();
    var result = new Magic(db).Identify(input);
    long t2 = Stopwatch.GetTimestamp();

    double loadMs = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
    double firstMs = Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds;
    double coldMs = Stopwatch.GetElapsedTime(t0, t2).TotalMilliseconds;
    Console.WriteLine($"uncompressed\t{loadMs:F3}\t{firstMs:F3}\t{coldMs:F3}\t{raw.Length}\t{result.Description}");
    GC.KeepAlive(db);
}

static void WriteUncompressed(string path)
{
    using Stream s = EmbeddedDatabase.OpenRead();
    byte[] all = new byte[s.Length];
    s.ReadExactly(all);

    ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(all.AsSpan(6));
    int storedLen = BinaryPrimitives.ReadInt32LittleEndian(all.AsSpan(12));
    int bodyLen = BinaryPrimitives.ReadInt32LittleEndian(all.AsSpan(16));
    ReadOnlySpan<byte> payload = all.AsSpan(52, storedLen);

    byte[] body;
    if (flags == 1)
    {
        body = new byte[bodyLen];
        using var dec = new BrotliDecoder();
        var status = dec.Decompress(payload, body, out int consumed, out int written);
        if (status != OperationStatus.Done || consumed != payload.Length || written != body.Length)
        {
            throw new InvalidDataException("Brotli decode failed");
        }
    }
    else
    {
        body = payload.ToArray();
    }

    byte[] output = new byte[52 + body.Length];
    all.AsSpan(0, 52).CopyTo(output);
    BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(6), 0); // stored
    BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(12), body.Length);
    BinaryPrimitives.WriteInt32LittleEndian(output.AsSpan(16), body.Length);
    SHA256.HashData(body, output.AsSpan(20, 32));
    body.CopyTo(output.AsSpan(52));
    File.WriteAllBytes(path, output);
    Console.WriteLine($"wrote\t{all.Length}\t{output.Length}");
}

static void RunBreakdown(byte[] input)
{
    // 1. Open & read embedded resource
    long t0 = Stopwatch.GetTimestamp();
    byte[] raw;
    using (Stream s = EmbeddedDatabase.OpenRead())
    {
        raw = new byte[s.Length];
        s.ReadExactly(raw);
    }
    long t1 = Stopwatch.GetTimestamp();

    ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(6));
    int storedLen = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(12));
    int bodyLen = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(16));
    ReadOnlySpan<byte> payload = raw.AsSpan(52, storedLen);

    // 2. SHA-256
    long t2 = Stopwatch.GetTimestamp();
    byte[] hash = SHA256.HashData(payload);
    if (!hash.AsSpan().SequenceEqual(raw.AsSpan(20, 32)))
    {
        throw new InvalidDataException("SHA-256 mismatch");
    }
    long t3 = Stopwatch.GetTimestamp();

    // 3. Brotli decompress
    long t4 = Stopwatch.GetTimestamp();
    byte[] body;
    if (flags == 1)
    {
        body = new byte[bodyLen];
        using var dec = new BrotliDecoder();
        var status = dec.Decompress(payload, body, out int consumed, out int written);
        if (status != OperationStatus.Done || consumed != payload.Length || written != body.Length)
        {
            throw new InvalidDataException("Brotli failed");
        }
    }
    else
    {
        body = payload.ToArray();
    }
    long t5 = Stopwatch.GetTimestamp();

    // 4. Parse LMDB tables (strings, annotations, rules scan, passes, names + FrozenDictionary)
    var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
    int pos = 0;
    int ReadInt() { int v = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(pos)); pos += 4; return v; }

    long t6 = Stopwatch.GetTimestamp();
    int strCount = ReadInt();
    var strings = new string[strCount];
    for (int i = 0; i < strCount; i++)
    {
        int len = ReadInt();
        strings[i] = utf8.GetString(body, pos, len);
        pos += len;
    }
    long t7 = Stopwatch.GetTimestamp();

    int annCount = ReadInt();
    var anns = new (string, string, string)[annCount];
    for (int i = 0; i < annCount; i++)
    {
        anns[i] = (strings[ReadInt()], strings[ReadInt()], strings[ReadInt()]);
    }
    long t8 = Stopwatch.GetTimestamp();

    int ruleCount = ReadInt();
    int regexCount = 0;
    int searchCount = 0;
    for (int i = 0; i < ruleCount; i++)
    {
        byte reln = body[pos + 4];
        byte type = body[pos + 6];
        byte valSize = body[pos + 48];
        if (type == 40 && reln != (byte)'x') regexCount++; // FILE_REGEX = 40
        if (type == 41) searchCount++; // FILE_SEARCH = 41
        pos += 49 + valSize;
    }
    long t9 = Stopwatch.GetTimestamp();

    int binCount = ReadInt();
    pos += binCount * 4;
    int txtCount = ReadInt();
    pos += txtCount * 4;
    int nameCount = ReadInt();
    var names = new Dictionary<string, int>(nameCount, StringComparer.Ordinal);
    for (int i = 0; i < nameCount; i++)
    {
        int start = ReadInt();
        string name = strings[ReadInt()];
        names.TryAdd(name, start);
    }
    var frozen = names.ToFrozenDictionary(StringComparer.Ordinal);
    long t10 = Stopwatch.GetTimestamp();

    // 5. Full MagicDatabase.Default (for comparison in same process - note JIT already warmed for BCL)
    double resourceMs = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
    double sha256Ms = Stopwatch.GetElapsedTime(t2, t3).TotalMilliseconds;
    double brotliMs = Stopwatch.GetElapsedTime(t4, t5).TotalMilliseconds;
    double stringsMs = Stopwatch.GetElapsedTime(t6, t7).TotalMilliseconds;
    double annsMs = Stopwatch.GetElapsedTime(t7, t8).TotalMilliseconds;
    double rulesScanMs = Stopwatch.GetElapsedTime(t8, t9).TotalMilliseconds;
    double namesFrozenMs = Stopwatch.GetElapsedTime(t9, t10).TotalMilliseconds;

    Console.WriteLine(
        $"breakdown\t{resourceMs:F3}\t{sha256Ms:F3}\t{brotliMs:F3}\t{stringsMs:F3}\t{annsMs:F3}\t{rulesScanMs:F3}\t{namesFrozenMs:F3}\t" +
        $"stored={raw.Length}\tbody={body.Length}\tstrings={strCount}\trules={ruleCount}\tregex={regexCount}\tsearch={searchCount}\tnames={frozen.Count}");
}
