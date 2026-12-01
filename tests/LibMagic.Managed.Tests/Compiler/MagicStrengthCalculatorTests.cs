using System.Text;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Compiler;

public sealed class MagicStrengthCalculatorTests
{
    [Fact]
    public void StrengthUsesUpstreamWeightsRelationsFactorsAndDescriptionBonus()
    {
        var number = new MagicRule { Type = MagicFileType.Byte, Relation = (byte)'=', Description = "one" };
        Assert.Equal(40, MagicStrengthCalculator.FileMagicStrength(number));

        var text = new MagicRule { Type = MagicFileType.String, Relation = (byte)'=', ValueLength = 3 };
        text.Value.WriteBytes("abc"u8, 0);
        Assert.Equal(61, MagicStrengthCalculator.FileMagicStrength(text));

        var string16 = new MagicRule { Type = MagicFileType.BeString16, Relation = (byte)'=', ValueLength = 4, Description = "x" };
        Assert.Equal(50, MagicStrengthCalculator.FileMagicStrength(string16));

        var search = new MagicRule { Type = MagicFileType.Search, Relation = (byte)'=', ValueLength = 8, Description = "x" };
        Assert.Equal(38, MagicStrengthCalculator.FileMagicStrength(search));

        var adjusted = new MagicRule
        {
            Type = MagicFileType.Byte,
            Relation = (byte)'=',
            Description = "x",
            StrengthFactor = 3,
            StrengthFactorOp = MagicChars.FactorOpTimes,
        };
        Assert.Equal(120, MagicStrengthCalculator.FileMagicStrength(adjusted));

        var emptyCStringDescription = new MagicRule { Type = MagicFileType.Byte, Relation = (byte)'=', Description = "\0biosig" };
        Assert.Equal(41, MagicStrengthCalculator.FileMagicStrength(emptyCStringDescription));
        Assert.True(MagicStrengthCalculator.IsEmptyDescription(emptyCStringDescription.Description));

        var defaultRule = new MagicRule { Type = MagicFileType.Default, Relation = (byte)'x', Description = "fallback" };
        Assert.Equal(1, MagicStrengthCalculator.FileMagicStrength(defaultRule));
    }

    [Fact]
    public void RelationsApplyTheUpstreamStrengthPenalties()
    {
        Assert.Equal(1, Strength((byte)'!'));
        Assert.Equal(1, Strength((byte)'x'));
        Assert.Equal(10, Strength((byte)'<'));
        Assert.Equal(10, Strength((byte)'>'));
        Assert.Equal(20, Strength((byte)'&'));
        Assert.Equal(20, Strength((byte)'^'));

        static int Strength(byte relation) => MagicStrengthCalculator.FileMagicStrength(
            new MagicRule { Type = MagicFileType.Byte, Relation = relation, Description = "x" });
    }

    // Regex strength is nonmagic(value.s) scaled by MAX(10 / v, 1) (src/apprentice.c:1012-1015).
    // The corpus cases below are easy to get wrong: `cad:317`
    // (native 40, un-scaled 34), `troff:23`/`troff:26` (native 50/51, un-scaled 46/45),
    // `bioinformatics:156`, `algol68:16` and `windows:650` (native 41, un-scaled 36).
    [Theory]
    [InlineData("a.*[0-9]\\?", 0, 39)]   // nonmagic = 3
    [InlineData("^[ \t]*0\r?", 0, 39)]  // nonmagic = 3
    [InlineData("ab", 0, 40)]             // nonmagic = 2
    [InlineData("a.*[0-9]\\?", 3, 42)]   // nonmagic = 3, :strength +3
    public void RegexStrengthScalesNonmagicLikeUpstream(string pattern, byte factor, int expected)
    {
        var regex = new MagicRule
        {
            Type = MagicFileType.Regex,
            Relation = (byte)'=',
            ValueLength = (byte)Encoding.Latin1.GetByteCount(pattern),
            StrengthFactor = factor,
            StrengthFactorOp = factor == 0 ? MagicChars.FactorOpNone : MagicChars.FactorOpPlus,
            Description = "x",
        };
        regex.Value.WriteBytes(Encoding.Latin1.GetBytes(pattern), 0);
        Assert.Equal(expected, MagicStrengthCalculator.FileMagicStrength(regex));
    }

    // The exact `cad:317` value (an escaped NUL inside the regex) with the empty
    // description the corpus rule has: native file -l prints 40.
    [Fact]
    public void RegexStrengthOfCadRuleMatchesNativeFileList()
    {
        var cad = new MagicRule
        {
            Type = MagicFileType.Regex,
            Relation = (byte)'=',
            ValueLength = 11,
            Description = "\0cad",
        };
        cad.Value.WriteBytes("^[ \t]*0\r?\0$"u8, 0);
        Assert.Equal(40, MagicStrengthCalculator.FileMagicStrength(cad));
    }

    // nonmagic() walks the C string in value.s, so an escaped NUL (or any zero byte the
    // parser stored) ends the pattern even when vallen is larger.
    [Fact]
    public void RegexStrengthStopsAtTheFirstNulByteInTheValue()
    {
        var regex = new MagicRule
        {
            Type = MagicFileType.Regex,
            Relation = (byte)'=',
            ValueLength = 8,
            Description = "x",
        };
        regex.Value.WriteBytes("ab\0cdef"u8, 0);
        Assert.Equal(40, MagicStrengthCalculator.FileMagicStrength(regex));

        var noDescription = new MagicRule
        {
            Type = MagicFileType.Regex,
            Relation = (byte)'=',
            ValueLength = 8,
        };
        noDescription.Value.WriteBytes("ab\0cdef"u8, 0);
        Assert.Equal(41, MagicStrengthCalculator.FileMagicStrength(noDescription));
    }

    [Fact]
    public void ProcessClassifiesSortsAndComputesContinuationSkipIndexes()
    {
        var rules = new List<MagicRule>
        {
            new() { Type = MagicFileType.Byte, Relation = (byte)'=', Offset = 0, ContinuationLevel = 0, LineNumber = 1, Description = "weak" },
            new() { Type = MagicFileType.Byte, Relation = (byte)'=', Offset = 1, ContinuationLevel = 1, LineNumber = 2, Description = "child" },
            new() { Type = MagicFileType.String, Relation = (byte)'=', ValueLength = 3, ContinuationLevel = 0, LineNumber = 3, Description = "strong" },
            new() { Type = MagicFileType.Byte, Relation = (byte)'=', Offset = 0, ContinuationLevel = 0, LineNumber = 4, Description = "other" },
        };
        rules[2].Value.WriteBytes("abc"u8, 0);
        var entries = new List<(int Start, int Count)> { (0, 2), (2, 1), (3, 1) };

        MagicStrengthCalculator.Process(rules, entries);

        Assert.Equal("strong", rules[0].Description);
        Assert.Equal("weak", rules[1].Description);
        Assert.Equal("child", rules[2].Description);
        Assert.Equal("other", rules[3].Description);
        Assert.Equal(new[] { (0, 1), (1, 2), (3, 1) }, entries);
        Assert.Equal(RuleFlags.BinTest, rules[0].Flags & RuleFlags.BinTest);
        Assert.Equal(3, rules[1].NextSiblingIndex);
        Assert.Equal(3, rules[2].NextSiblingIndex);
        Assert.Equal(-1, rules[3].NextSiblingIndex);
    }

    // set_text_binary() only ever reaches the entry root: the me[] array it walks holds one
    // struct magic_entry per top-level line, so me[i].mp->cont_level is always 0 and the
    // do/while stops after set_test_type(me[starttest].mp, me[starttest].mp)
    // (src/apprentice.c:1423-1451). Continuation rules therefore never set the root flags,
    // which matters for e.g. `pdf:45` (search root with
    // byte continuations, native TEXTTEST only) and `msdos:2340`.
    [Fact]
    public void EntryClassificationUsesTheRootTypeOnly()
    {
        var pdfRoot = new MagicRule { Type = MagicFileType.Search, Relation = (byte)'=', ValueLength = 5, ContinuationLevel = 0, LineNumber = 1 };
        pdfRoot.Value.WriteBytes("%PDF-"u8, 0);
        var pdfChild = new MagicRule { Type = MagicFileType.Byte, Relation = (byte)'x', ContinuationLevel = 1, LineNumber = 2 };
        var calcRoot = new MagicRule { Type = MagicFileType.Regex, Relation = (byte)'=', ValueLength = 3, ContinuationLevel = 0, LineNumber = 3 };
        calcRoot.Value.WriteBytes("a\0b"u8, 0);
        var calcChild = new MagicRule { Type = MagicFileType.Search, Relation = (byte)'=', ContinuationLevel = 1, LineNumber = 4 };
        calcChild.Value.WriteBytes("text"u8, 0);

        var rules = new List<MagicRule> { pdfRoot, pdfChild, calcRoot, calcChild };
        var entries = new List<(int Start, int Count)> { (0, 2), (2, 2) };

        MagicStrengthCalculator.Process(rules, entries);

        Assert.Equal(RuleFlags.TextTest, pdfRoot.Flags);
        Assert.Equal(RuleFlags.BinTest, calcRoot.Flags);
        Assert.Equal(RuleFlags.None, pdfChild.Flags);
        Assert.Equal(RuleFlags.None, calcChild.Flags);
    }

    // set_test_type() honours the /b and /t string modifiers before looking at the pattern
    // (src/apprentice.c:1315-1327) and keeps FILE_DEFAULT unclassified.
    [Fact]
    public void StringModifiersAndDefaultsDriveClassification()
    {
        var forcedBinary = new MagicRule
        {
            Type = MagicFileType.String,
            Relation = (byte)'=',
            ValueLength = 4,
            StringFlags = StringModifierFlags.StringBinTest,
            ContinuationLevel = 0,
            LineNumber = 1,
        };
        forcedBinary.Value.WriteBytes("text"u8, 0);

        var forcedText = new MagicRule
        {
            Type = MagicFileType.String,
            Relation = (byte)'=',
            ValueLength = 4,
            StringFlags = StringModifierFlags.StringTextTest,
            ContinuationLevel = 0,
            LineNumber = 2,
        };
        forcedText.Value.WriteBytes(new byte[] { 0, 1, 2, 3 }, 0);

        var plainString = new MagicRule { Type = MagicFileType.String, Relation = (byte)'=', ContinuationLevel = 0, LineNumber = 3 };
        var defaultRule = new MagicRule { Type = MagicFileType.Default, Relation = (byte)'x', ContinuationLevel = 0, LineNumber = 4 };
        defaultRule.Description = "fallback";

        var rules = new List<MagicRule> { forcedBinary, forcedText, plainString, defaultRule };
        var entries = new List<(int Start, int Count)> { (0, 1), (1, 1), (2, 1), (3, 1) };

        MagicStrengthCalculator.Process(rules, entries);

        Assert.Equal(RuleFlags.BinTest, forcedBinary.Flags);
        Assert.Equal(RuleFlags.TextTest, forcedText.Flags);
        Assert.Equal(RuleFlags.BinTest, plainString.Flags);
        Assert.Equal(RuleFlags.None, defaultRule.Flags);
    }

    // glibc's qsort() is a stable merge sort, so structurally identical entries keep their
    // parse order instead of being reordered by an unstable in-place sort.
    [Fact]
    public void StructurallyIdenticalEntriesKeepTheirParseOrder()
    {
        var rules = new List<MagicRule>
        {
            new() { Type = MagicFileType.Byte, Relation = (byte)'=', ContinuationLevel = 0, LineNumber = 10, Description = "same" },
            new() { Type = MagicFileType.Byte, Relation = (byte)'=', ContinuationLevel = 0, LineNumber = 20, Description = "same" },
            new() { Type = MagicFileType.Byte, Relation = (byte)'=', ContinuationLevel = 0, LineNumber = 30, Description = "same" },
        };
        var entries = new List<(int Start, int Count)> { (0, 1), (1, 1), (2, 1) };

        MagicStrengthCalculator.Process(rules, entries);

        Assert.Equal(new uint[] { 10, 20, 30 }, rules.Select(static rule => rule.LineNumber));
    }
}
