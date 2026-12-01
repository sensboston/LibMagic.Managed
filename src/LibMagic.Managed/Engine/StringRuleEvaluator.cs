// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Composition of the string pipeline of mget() (src/softmagic.c:1651-2056) with the
// magiccheck() call from match() (src/softmagic.c:289-300) and the string arm of
// moffset() (src/softmagic.c:899-925). Line numbers in comments refer to
// src/softmagic.c at tag FILE5_48.

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Evaluates one string rule (FILE_STRING, FILE_PSTRING, FILE_OCTAL, FILE_BESTRING16,
/// FILE_LESTRING16) against a byte buffer: extraction, bounds check, conversion, and
/// comparison, in upstream order.
/// </summary>
internal static class StringRuleEvaluator
{
    /// <summary>
    /// Evaluates <paramref name="rule"/> at <paramref name="offset"/>.
    /// Port of the string path of <c>mget()</c> (src/softmagic.c:1651-2056) composed
    /// with the <c>magiccheck()</c> call from <c>match()</c> (src/softmagic.c:289-300)
    /// and the length computation of <c>moffset()</c> (src/softmagic.c:899-925).
    /// </summary>
    /// <param name="rule">The rule to evaluate.</param>
    /// <param name="buffer">The input bytes (upstream: <c>bb-&gt;fbuf</c>, with <c>bb-&gt;flen == nbytes</c>).</param>
    /// <param name="offset">
    /// The rule offset (<c>ms-&gt;offset</c>); resolved by <see cref="OffsetCalculator.SetOffset"/>
    /// first, as for <see cref="NumericRuleEvaluator"/>.
    /// </param>
    /// <param name="value">
    /// The extracted (and converted) value, as in <c>ms-&gt;ms_value</c>; fully overwritten
    /// on every call except for the bytes after the NUL that FILE_BESTRING16/
    /// FILE_LESTRING16 leave in place (see <see cref="ValueExtractor.Extract"/>).
    /// </param>
    /// <param name="matchedStringLength">
    /// What <c>moffset()</c> adds to the rule offset, i.e. the continuation offset delta
    /// (src/softmagic.c:899-925): <c>m-&gt;vallen</c> for the <c>'='</c> and <c>'!'</c>
    /// relations, otherwise <c>strlen(p-&gt;s)</c> after the newline cut plus the
    /// FILE_PSTRING length prefix. <c>-1</c> when <c>moffset()</c> would return
    /// <c>-1</c> (an invalid FILE_PSTRING length size); upstream then drops the
    /// continuations but the rule still matched (src/softmagic.c:354-361). Zero when
    /// the rule did not match. Feed it to
    /// <see cref="OffsetCalculator.ComputeNextOffset"/> directly.
    /// </param>
    /// <returns>
    /// <see cref="MatchResult.Matched"/>, <see cref="MatchResult.NotMatched"/> (bounds check
    /// failed, mconvert() failed, or magiccheck() returned 0) or <see cref="MatchResult.Error"/>.
    /// </returns>
    public static MatchResult Evaluate(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint offset,
        ExtractedValue value,
        out int matchedStringLength) =>
        Evaluate(rule, buffer, offset, value, out matchedStringLength, out _);

    /// <summary>
    /// Evaluates a string rule and reports whether <c>mget()</c> reached
    /// <c>magiccheck()</c>, allowing the caller to distinguish an unavailable value
    /// from a failed comparison for relation <c>!</c>.
    /// </summary>
    /// <param name="rule">The rule to evaluate.</param>
    /// <param name="buffer">The input bytes.</param>
    /// <param name="offset">The resolved offset of the rule.</param>
    /// <param name="value">Reusable storage for the extracted value.</param>
    /// <param name="matchedStringLength">Length used by <c>moffset()</c> after a match.</param>
    /// <param name="valueAvailable">Whether extraction and conversion succeeded and comparison was reached.</param>
    /// <returns>The comparison result.</returns>
    public static MatchResult Evaluate(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint offset,
        ExtractedValue value,
        out int matchedStringLength,
        out bool valueAvailable)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);
        matchedStringLength = 0;
        valueAvailable = false;

        // mcopy() (src/softmagic.c:1680-1683 and 1378-1520)
        ValueExtractor.Extract(rule, buffer, offset, value);

        // "Verify we have enough data to match magic type" (src/softmagic.c:1930-1934).
        // A failed check makes mget() return 0, i.e. "no match" (src/softmagic.c:1893).
        if (ValueExtractor.IsOutOfBounds(rule, buffer.Length, offset))
        {
            return MatchResult.NotMatched;
        }

        // if (!mconvert(ms, m, flip)) return 0; (src/softmagic.c:2053-2055). For the '!'
        // relation match() turns this 0 into a match (src/softmagic.c:334-338); that is
        // the caller's business, exactly as for NumericRuleEvaluator.
        if (!ValueConverter.Convert(rule, value))
        {
            return MatchResult.NotMatched;
        }

        valueAvailable = true;
        MatchResult result = MagicChecker.Check(rule, value);
        if (result != MatchResult.Matched)
        {
            return result;
        }

        // if (m->reln == '=' || m->reln == '!') o = ms->offset + m->vallen;
        // (src/softmagic.c:902-903) - m->vallen already includes the FILE_PSTRING
        // length prefix (src/apprentice.c:3186-3188).
        if (rule.Relation is (byte)'=' or (byte)'!')
        {
            matchedStringLength = rule.ValueLength;
        }
        else if (!OffsetCalculator.ComputeStringMatchLength(rule, value, out matchedStringLength))
        {
            // moffset() returned -1: the value has no valid FILE_PSTRING length size.
            matchedStringLength = -1;
        }

        return result;
    }
}
