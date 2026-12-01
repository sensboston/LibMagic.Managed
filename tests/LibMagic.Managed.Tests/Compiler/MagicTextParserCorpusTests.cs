// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Full-corpus test for load_1() and parse() (src/apprentice.c:1326-1454, 2039-2463).
//
// The counts asserted here are the ones documented in docs/INVENTORY.md for the
// vendored corpus, and they match the upstream parser's own output: the FILE5_48 tree
// was compiled with an instrumented load_1() that dumps every struct magic in file
// order, which produced 25,013 rule lines and the per-directive counts below.

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

public sealed class MagicTextParserCorpusTests
{
    [Fact]
    public void WholeCorpusParsesWithoutErrors()
    {
        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        if (magdir is null) { throw new InvalidOperationException("Magdir corpus not found."); }

        string[] files = Directory.GetFiles(magdir, "*").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal).ToArray();
        Assert.Equal(357, files.Length);

        var parser = new MagicTextParser();
        foreach (string file in files)
        {
            parser.ParseFile(Path.GetFileName(file), File.ReadAllBytes(file));
        }

        // A parse error makes apprentice_load() fail the whole load
        // (src/apprentice.c:1621).
        Assert.Equal(0, parser.ErrorCount);

        // The corpus contains no construct that warns; upstream prints nothing for it
        // either (the "Duplicate magic entry" warnings come from apprentice_load(), a
        // later milestone).
        Assert.Equal(0, parser.WarningCount);

        Assert.Equal(25013, parser.Rules.Count);
        Assert.Equal(25013, parser.RuleLineCount);

        // 1,776 mime + 1,134 ext + 190 strength + 76 apple annotations.
        Assert.Equal(3176, parser.DirectiveLineCount);

        // The rule counts by continuation level documented in docs/INVENTORY.md.
        Assert.Equal(4214, parser.Rules.Count(r => r.ContinuationLevel == 0));
        Assert.Equal(20799, parser.Rules.Count(r => r.ContinuationLevel != 0));
    }

    [Fact]
    public void CorpusRuleCountsPerFileMatchUpstream()
    {
        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        if (magdir is null) { throw new InvalidOperationException("Magdir corpus not found."); }

        // (file, rules) for a few files, read from the upstream file-order dump.
        (string File, int Rules)[] expected =
        [
            ("bgcode", 4),
            ("keyman", 3),
            ("pcjr", 3),
            ("rpm", 45),
            ("rtf", 34),
            ("uf2", 80),
            ("android", 117),
            ("compress", 223),
            ("apple", 429),
            ("windows", 641),
        ];

        foreach ((string file, int count) in expected)
        {
            MagicTextParser parser = MagdirFiles.Parse(file);
            Assert.Equal(count, parser.Rules.Count);
            Assert.Equal(0, parser.ErrorCount);
        }
    }

    [Fact]
    public void CorpusUsesTheDocumentedDirectiveKinds()
    {
        string? magdir = MagdirFiles.FindMagdir();
        Assert.NotNull(magdir);
        if (magdir is null) { throw new InvalidOperationException("Magdir corpus not found."); }

        var parser = new MagicTextParser();
        foreach (string file in Directory.GetFiles(magdir, "*").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal))
        {
            parser.ParseFile(Path.GetFileName(file), File.ReadAllBytes(file));
        }

        Assert.Equal(1776, parser.Rules.Count(r => r.MimeType.Length > 0));
        Assert.Equal(1134, parser.Rules.Count(r => r.Extensions.Length > 0));
        Assert.Equal(76, parser.Rules.Count(r => r.AppleType.Length > 0));
        Assert.Equal(190, parser.Rules.Count(r => r.StrengthFactorOp != MagicChars.FactorOpNone));
    }
}
