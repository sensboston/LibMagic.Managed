// Upstream: src/is_tar.c, src/tar.h, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Oracle and Magdir integration tests for TAR archive detection and /gpkg-1 exclusion.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Builtins;

public sealed class TarOracleTests
{
    private const string OracleRelativePath = "Builtins/TestData/TarOracle.tsv.gz";

    [Fact]
    public void AllTarCasesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        using var emptyMagic = new MemoryStream(Array.Empty<byte>(), writable: false);
        MagicDatabase db = MagicDatabase.Load(emptyMagic);

        int totalCases = 0;
        var failures = new List<string>();

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split('\t');
            Assert.Equal(4, parts.Length);

            string label = parts[0];
            var flags = (MagicFlags)int.Parse(parts[1], CultureInfo.InvariantCulture);
            byte[] inputBytes = Convert.FromHexString(parts[2]);
            string expected = Encoding.Latin1.GetString(Convert.FromHexString(parts[3]));

            MagicResult result = new Magic(db, flags).IdentifyStageOutput(inputBytes);
            string actual = result.Description;
            totalCases++;

            if (!string.Equals(actual, expected, StringComparison.Ordinal) && failures.Count < 25)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{label} (flags=0x{(uint)flags:X}): expected '{expected}', actual '{actual}'"));
            }
        }

        Assert.True(totalCases >= 35, $"Expected at least 35 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void TarPopulatesMimeTypeAndDelegatesExtensionChecksToMagdir()
    {
        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        MagicDatabase db = MagicDatabase.Load(magdir!);

        byte[] posixTar = CreateTarHeader("file.txt", "ustar\0" + "00");
        byte[] gnuTar = CreateTarHeader("file.txt", "ustar  \0");

        MagicResult posixDefault = new Magic(db).Identify(posixTar);
        Assert.Equal("POSIX tar archive", posixDefault.Description);
        Assert.Equal("application/x-tar", posixDefault.MimeType);
        Assert.Equal("binary", posixDefault.MimeEncoding);

        // Under MAGIC_EXTENSION, TarDetector yields to Magdir/archive so tar/ustar and tar/gtar are returned.
        MagicResult posixExt = new Magic(db, MagicFlags.Extension).Identify(posixTar);
        Assert.Equal("tar/ustar", posixExt.Description);

        MagicResult gnuExt = new Magic(db, MagicFlags.Extension).Identify(gnuTar);
        Assert.Equal("tar/gtar", gnuExt.Description);
    }

    private static byte[] CreateTarHeader(string name, string magicField)
    {
        byte[] block = new byte[512];
        Encoding.ASCII.GetBytes(name, block.AsSpan(0, name.Length));
        Encoding.ASCII.GetBytes("0000644\0", block.AsSpan(100, 8));
        block.AsSpan(148, 8).Fill((byte)' ');
        Encoding.ASCII.GetBytes(magicField, block.AsSpan(257, magicField.Length));

        int sum = 0;
        for (int i = 0; i < block.Length; i++)
        {
            sum += block[i];
        }

        string octal = Convert.ToString(sum, 8).PadLeft(6, '0') + "\0 ";
        Encoding.ASCII.GetBytes(octal, block.AsSpan(148, 8));
        return block;
    }
}
