// Shared helpers for the rule-level tests: parse one rule line with the real
// parser (as in the Magdir corpus), then extract/convert/check it against a byte
// buffer, exactly as mget()/match() would for one rule.
//
// Every expected value in these tests was derived from the FILE5_48 sources
// (src/softmagic.c); tricky ones were double-checked with the upstream C binary
// built from the FILE5_48 tag. Line numbers in comments refer to src/softmagic.c
// at that tag.

using System.Text;
using LibMagic.Managed.Compiler;
using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

internal static class RuleTestHelper
{
    /// <summary>
    /// Parses a single rule line (ASCII, like a Magdir line without the newline)
    /// and returns the one rule it produced. Asserts zero parse errors.
    /// </summary>
    public static MagicRule ParseRule(string ruleLine)
    {
        var parser = new MagicTextParser();
        parser.ParseFile("test.magic", Encoding.ASCII.GetBytes(ruleLine + "\n"));
        Assert.Equal(0, parser.ErrorCount);
        return Assert.Single(parser.Rules);
    }

    /// <summary>
    /// Runs mcopy()+mconvert() (src/softmagic.c:1378-1520, 1204-1368) on the buffer
    /// at <paramref name="offset"/> and asserts conversion succeeded.
    /// </summary>
    public static ExtractedValue ConvertRule(MagicRule rule, byte[] buffer, uint offset)
    {
        var value = new ExtractedValue();
        ValueExtractor.Extract(rule, buffer, offset, value);
        Assert.True(ValueConverter.Convert(rule, value));
        return value;
    }

    /// <summary>
    /// Evaluates a rule line against the buffer with the rule's own (absolute) offset.
    /// Returns both the match result and the converted value for inspection.
    /// </summary>
    public static MatchResult Evaluate(string ruleLine, byte[] buffer, out ExtractedValue value)
    {
        MagicRule rule = ParseRule(ruleLine);
        value = new ExtractedValue();
        return NumericRuleEvaluator.Evaluate(rule, buffer, unchecked((uint)rule.Offset), value);
    }

    /// <summary>Evaluates a rule line against the buffer; returns only the match result.</summary>
    public static MatchResult Evaluate(string ruleLine, byte[] buffer) =>
        Evaluate(ruleLine, buffer, out _);

    /// <summary>
    /// Evaluates a string rule line against the buffer with the rule's own (absolute)
    /// offset, through the string pipeline (mcopy + bounds check + mconvert +
    /// magiccheck + the moffset() length used by continuations).
    /// </summary>
    public static MatchResult EvaluateString(string ruleLine, byte[] buffer, out ExtractedValue value, out int matchedStringLength)
    {
        MagicRule rule = ParseRule(ruleLine);
        value = new ExtractedValue();
        return StringRuleEvaluator.Evaluate(rule, buffer, unchecked((uint)rule.Offset), value, out matchedStringLength);
    }

    /// <summary>Evaluates a string rule line against the buffer; returns only the match result.</summary>
    public static MatchResult EvaluateString(string ruleLine, byte[] buffer) =>
        EvaluateString(ruleLine, buffer, out _, out _);
}
