// Upstream: src/readelf.c, src/elfclass.h, src/readelf.h, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Oracle and API tests for ELF 32/64 LE/BE header/phdr/shdr/note/core/AUXV/SUNW_cap inspection.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Tests.Compiler;

namespace LibMagic.Managed.Tests.Builtins;

public sealed class ElfOracleTests
{
    private const string OracleRelativePath = "Builtins/TestData/ElfOracle.tsv.gz";

    [Fact]
    public void AllElfCasesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        MagicDatabase db = MagicDatabase.Load(magdir!);

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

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
            Assert.Equal(9, parts.Length);

            string label = parts[0];
            var flags = (MagicFlags)int.Parse(parts[1], CultureInfo.InvariantCulture);
            int phMax = int.Parse(parts[2], CultureInfo.InvariantCulture);
            int shMax = int.Parse(parts[3], CultureInfo.InvariantCulture);
            int notesMax = int.Parse(parts[4], CultureInfo.InvariantCulture);
            long shSizeMax = long.Parse(parts[5], CultureInfo.InvariantCulture);
            byte[] inputBytes = Convert.FromHexString(parts[6]);
            string status = parts[7];

            var defaults = MagicOptions.Default;
            var magic = new Magic(db, flags, defaults with
            {
                ElfPhNumMax = phMax >= 0 ? phMax : defaults.ElfPhNumMax,
                ElfShNumMax = shMax >= 0 ? shMax : defaults.ElfShNumMax,
                ElfNotesMax = notesMax >= 0 ? notesMax : defaults.ElfNotesMax,
                ElfShSizeMax = shSizeMax > 0 ? shSizeMax : defaults.ElfShSizeMax,
            });

            totalCases++;

            if (string.Equals(status, "ERR", StringComparison.Ordinal))
            {
                Exception? caught = Record.Exception(() => magic.Identify(new MemoryStream(inputBytes, writable: false)));
                if (caught is not InvalidOperationException && failures.Count < 25)
                {
                    failures.Add($"{label}: expected InvalidOperationException, got {caught?.GetType().Name ?? "success"}");
                }

                continue;
            }

            Assert.Equal("OK", status);
            string expected = Encoding.Latin1.GetString(Convert.FromHexString(parts[8]));


            MagicResult result = magic.Identify(new MemoryStream(inputBytes, writable: false));
            string actual = result.Description;

            if (!string.Equals(actual, expected, StringComparison.Ordinal) && failures.Count < 25)
            {
                failures.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{label} (flags=0x{(uint)flags:X}): expected '{expected}', actual '{actual}'"));
            }
        }

        Assert.True(totalCases >= 600, $"Expected at least 600 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public async Task LargeElfUsesDescriptorDetailsOnlyForStreamAndFile()
    {
        (byte[] largeElf, string expected) = LoadOracleCase("large_sh_past_8k_0x0000000");

        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        MagicDatabase db = MagicDatabase.Load(magdir!);

        var magic = new Magic(db, options: new MagicOptions { BytesMax = 4096 });
        Assert.True(largeElf.Length > magic.Options.BytesMax);

        MagicResult fromSpan = magic.Identify(largeElf);
        Assert.Equal(magic.WithFlags(MagicFlags.NoCheckElf).Identify(largeElf).Description, fromSpan.Description);
        Assert.NotEqual(expected, fromSpan.Description);

        using var ms = new MemoryStream(largeElf, writable: false);
        ms.Position = 0;
        MagicResult fromStream = magic.Identify(ms);
        Assert.Equal(expected, fromStream.Description);
        Assert.Equal(0, ms.Position);
        Assert.Equal(expected, (await magic.IdentifyAsync(ms)).Description);
        Assert.Equal(0, ms.Position);

        string tempFile = Path.Combine(Path.GetTempPath(), $"libmagic-elf-large-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(tempFile, largeElf);
            MagicResult fromFile = magic.IdentifyFile(tempFile);
            Assert.Equal(expected, fromFile.Description);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public void PieAndSharedObjectDetermineExecutableTypeIndependentlyOfFilePermissions()
    {
        (byte[] pieBytes, string expectedPie) = LoadOracleCase("dyn64_pie_0x0000000");
        (byte[] soBytes, string expectedSo) = LoadOracleCase("dyn64_shared_so_0x0000000");

        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        MagicDatabase db = MagicDatabase.Load(magdir!);

        string piePath = Path.Combine(Path.GetTempPath(), $"libmagic-pie-{Guid.NewGuid():N}.bin");
        string soPath = Path.Combine(Path.GetTempPath(), $"libmagic-so-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(piePath, pieBytes);
            File.WriteAllBytes(soPath, soBytes);

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    piePath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
                File.SetUnixFileMode(
                    soPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            var defaultMagic = new Magic(db);
            Assert.Equal(expectedPie, defaultMagic.IdentifyFile(piePath).Description);
            Assert.Equal(expectedSo, defaultMagic.IdentifyFile(soPath).Description);

            var mimeMagic = new Magic(db, MagicFlags.Mime);
            MagicResult pieMime = mimeMagic.IdentifyFile(piePath);
            Assert.Equal("application/x-pie-executable", pieMime.MimeType);
            Assert.Equal("binary", pieMime.MimeEncoding);
            Assert.Equal("application/x-pie-executable; charset=binary", pieMime.Description);

            MagicResult soMime = mimeMagic.IdentifyFile(soPath);
            Assert.Equal("application/x-sharedlib", soMime.MimeType);
            Assert.Equal("binary", soMime.MimeEncoding);
            Assert.Equal("application/x-sharedlib; charset=binary", soMime.Description);
        }
        finally
        {
            if (File.Exists(piePath))
            {
                File.Delete(piePath);
            }

            if (File.Exists(soPath))
            {
                File.Delete(soPath);
            }
        }
    }

    private static (byte[] Payload, string Expected) LoadOracleCase(string targetLabel)
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split('\t');
            if (parts.Length == 9 && string.Equals(parts[0], targetLabel, StringComparison.Ordinal))
            {
                return (
                    Convert.FromHexString(parts[6]),
                    Encoding.Latin1.GetString(Convert.FromHexString(parts[8])));
            }
        }

        throw new InvalidOperationException($"Oracle case '{targetLabel}' not found in {oraclePath}.");
    }
}
