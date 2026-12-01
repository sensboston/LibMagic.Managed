namespace LibMagic.Managed.Benchmarks;

internal sealed record Corpus(byte[] Bytes, string Description, string MimeType)
{
    internal static string FileRoot => Path.Combine(Environment.GetEnvironmentVariable("LIBMAGIC_WORKTREE")
        ?? throw new InvalidOperationException("Run bench/run.sh or set LIBMAGIC_WORKTREE to the checkout."), "third_party", "file");

    internal static Corpus Get(string id) => id switch
    {
        "Gif" => new(Convert.FromHexString("47494638396101000100800000000000FFFFFF21F90400000000002C00000000010001000002024401003B"),
            "GIF image data, version 89a, 1 x 1", "image/gif"),
        "Text" => new("hello\n"u8.ToArray(), "ASCII text", "text/plain"),
        "Fallback" => new([0, 255, 5], "data", "application/octet-stream"),
        "Bgcode" => new(File.ReadAllBytes(Path.Combine(FileRoot, "tests", "bgcode.testfile")),
            "Binary G-code Version 1, CRC32 checksum", "application/octet-stream"),
        "Json1MiB" => new(Json(), "JSON text data", "application/json"),
        _ => throw new ArgumentOutOfRangeException(nameof(id)),
    };

    private static byte[] Json()
    {
        byte[] bytes = new byte[1024 * 1024];
        Array.Fill(bytes, (byte)'x');
        "{\"k\":\""u8.CopyTo(bytes);
        "\"}"u8.CopyTo(bytes.AsSpan(bytes.Length - 2));
        return bytes;
    }

    internal void Verify(Magic identifier, string expected)
    {
        string actual = identifier.Identify(Bytes).Description;
        if (expected != actual) { throw new InvalidOperationException($"Expected [{expected}], got [{actual}]."); }
    }
}
