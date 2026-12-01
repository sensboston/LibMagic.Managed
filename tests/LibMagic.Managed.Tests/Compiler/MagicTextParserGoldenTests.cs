// Golden-file test: the whole vendored Magdir corpus, parsed by this port, must render
// byte for byte identically to the upstream oracle.
//
// The oracle (TestData/oracle-fileorder.txt.gz) was produced from the FILE5_48 tree
// (eb754ace19fed5481d8142426543100a2d6bae4e) by compiling load_1() with a dump of every
// struct magic in file order - see docs/UPSTREAM.md. It has 25,013 lines, one per rule.
//
// This is the strongest check the milestone can make: it compares every field the parser
// writes (flags, strength factor, relation, type, indirect type/op/offset, mask op and
// value, condition, offset, line number, string range/flags, the value quad and its raw
// bytes, description, mime type, Apple type, extensions, and continuation level).

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Compiler;

namespace LibMagic.Managed.Tests.Compiler;

public sealed class MagicTextParserGoldenTests
{
    private const string OracleFile = "oracle-fileorder.txt.gz";

    [Fact]
    public void WholeCorpusMatchesUpstreamDumpByteForByte()
    {
        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        if (magdir is null) { throw new InvalidOperationException("Magdir corpus not found."); }

        string? oracle = ReadOracle();
        Assert.NotNull(oracle);
        if (oracle is null) { throw new InvalidOperationException("Oracle dump not found."); }
        string[] expected = oracle.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        var actual = new StringBuilder();
        string[] files = Directory.GetFiles(magdir)
            .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(357, files.Length);

        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            var parser = new MagicTextParser();
            parser.ParseFile(name, File.ReadAllBytes(file));
            Assert.Equal(0, parser.ErrorCount);
            actual.Append(RuleDumper.Dump(parser, name));
        }

        string[] lines = actual.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(25013, expected.Length);
        Assert.Equal(expected.Length, lines.Length);

        // Report the first divergence with enough context to fix it; comparing the whole
        // array at once would print 25k lines on failure.
        for (int i = 0; i < expected.Length; i++)
        {
            if (!string.Equals(expected[i], lines[i], StringComparison.Ordinal))
            {
                Assert.Fail(string.Create(CultureInfo.InvariantCulture,
                    $"First difference at rule #{i} (line {i + 1} of {expected.Length}).\n" +
                    $"  upstream: {expected[i]}\n  this port: {lines[i]}"));
            }
        }
    }

    private static string? ReadOracle()
    {
        string directory = Path.GetDirectoryName(typeof(MagicTextParserGoldenTests).Assembly.Location)!;
        // The corpus is resolved from the repository root, so the oracle sits next to the
        // source tree rather than the build output when the tests run out of tree.
        foreach (string candidate in Candidates(directory))
        {
            if (File.Exists(candidate))
            {
                using var gzip = new GZipStream(File.OpenRead(candidate), CompressionMode.Decompress);
                using var reader = new StreamReader(gzip, Encoding.UTF8);
                return reader.ReadToEnd();
            }
        }

        return null;
    }

    private static IEnumerable<string> Candidates(string start)
    {
        // Copied next to the test assembly by the build (see the csproj / test runner).
        yield return Path.Combine(start, "Compiler", "TestData", OracleFile);

        foreach (string root in new[] { Directory.GetCurrentDirectory(), start })
        {
            for (string? dir = root; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
            {
                yield return Path.Combine(dir, "tests", "LibMagic.Managed.Tests", "Compiler", "TestData", OracleFile);
            }
        }
    }
}
