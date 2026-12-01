// Upstream: src/softmagic.c and src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
using System.Text;

namespace LibMagic.Managed.Tests.Integration;

public sealed class DiffFuzzOracleTests
{
    [Fact]
    public void TruncatedAndCorruptBuffersMatchNativeDescriptionAndMime()
    {
        var magic = new Magic(MagicDatabase.Default, options: new MagicOptions { TimeZone = TimeZoneInfo.Utc });
        string path = Path.Combine(AppContext.BaseDirectory, "Integration", "TestData", "DiffFuzzOracle.tsv");
        foreach (string row in File.ReadLines(path))
        {
            if (row.StartsWith('#')) { continue; }
            string[] fields = row.Split('\t');
            byte[] input = Convert.FromHexString(fields[1]);
            string description = Encoding.Latin1.GetString(Convert.FromHexString(fields[2]));
            string mime = Encoding.Latin1.GetString(Convert.FromHexString(fields[3]));
            Assert.Equal(description, magic.Identify(input).Description);
            Assert.Equal(mime, magic.WithFlags(MagicFlags.MimeType).Identify(input).MimeType);
        }
    }
    [Fact]
    public async Task MinimalNativeRegressionsCoverAllTypesAndApiBoundaries()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Integration", "TestData", "DiffFuzzMinimal.tsv");
        int count = 0;
        foreach (string row in File.ReadLines(path))
        {
            if (row.StartsWith('#')) { continue; }
            string[] fields = row.Split('\t');
            using var rules = new MemoryStream(fields[1] == "MAGDIR" ? [] : Convert.FromHexString(fields[1]));
            MagicDatabase database = fields[1] == "MAGDIR" ? MagicDatabase.Default : MagicDatabase.Load(rules);
            var magic = new Magic(database, options: new MagicOptions { TimeZone = TimeZoneInfo.Utc });
            byte[] input = Convert.FromHexString(fields[2]);
            string bufferExpected = Encoding.Latin1.GetString(Convert.FromHexString(fields[3]));
            string descriptorExpected = Encoding.Latin1.GetString(Convert.FromHexString(fields[4]));
            string mime = Encoding.Latin1.GetString(Convert.FromHexString(fields[5]));
            Assert.Equal(bufferExpected, magic.Identify(input).Description);
            Assert.Equal(bufferExpected, magic.Identify(input.AsSpan()).Description);
            Assert.Equal(mime, magic.WithFlags(MagicFlags.MimeType).Identify(input).MimeType);
            using var stream = new MemoryStream(input, writable: false);
            Assert.Equal(descriptorExpected, magic.Identify(stream).Description);
            Assert.Equal(descriptorExpected, (await magic.IdentifyAsync(stream)).Description);
            if (fields[0] == "elf-one-program-header")
            {
                Assert.NotEqual(bufferExpected, descriptorExpected);
                string file = Path.GetTempFileName();
                try
                {
                    File.WriteAllBytes(file, input);
                    Assert.Equal(descriptorExpected, magic.IdentifyFile(file).Description);
                }
                finally { File.Delete(file); }
            }
            count++;
        }
        Assert.Equal(58, count);
    }
}
