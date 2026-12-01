// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Composition of the numeric pipeline of mget() (src/softmagic.c:1651-1870):
// extraction (mcopy), type bounds check (the "Verify we have enough data" switch),
// byte-order conversion and mask application (mconvert). The final comparison is
// magiccheck(), which match() calls after mget() returns 1 (src/softmagic.c:289-300).
// Line numbers in comments refer to src/softmagic.c at tag FILE5_48.

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Evaluates one numeric rule against a byte buffer: extraction, bounds check,
/// conversion, and comparison, in upstream order.
/// </summary>
internal static class NumericRuleEvaluator
{
    /// <summary>
    /// Evaluates <paramref name="rule"/> at <paramref name="offset"/>.
    /// Port of the numeric path of <c>mget()</c> (src/softmagic.c:1651-2056) composed
    /// with the <c>magiccheck()</c> call from <c>match()</c> (src/softmagic.c:289-300).
    /// </summary>
    /// <param name="rule">The rule to evaluate.</param>
    /// <param name="buffer">The input bytes (upstream: <c>bb-&gt;fbuf</c>, with <c>bb-&gt;flen == nbytes</c>).</param>
    /// <param name="offset">
    /// The rule offset (<c>ms-&gt;offset</c>, uint32_t). Callers resolve absolute, relative
    /// and negative offsets through <see cref="OffsetCalculator.SetOffset"/> first; this
    /// method does not apply <c>OFFADD</c>/<c>OFFNEGATIVE</c> or the <c>INDIRECT_RELATIVE</c>
    /// base offset (<c>o</c>).
    /// </param>
    /// <param name="value">
    /// The extracted (and converted) value, as in <c>ms-&gt;ms_value</c>; fully overwritten
    /// on every call. Zero-padded when the buffer was too short (mcopy() semantics).
    /// The caller owns the instance, so the evaluation of many rules can reuse one buffer.
    /// </param>
    /// <returns>
    /// <see cref="MatchResult.Matched"/> (mget returned 1 and magiccheck() returned 1),
    /// <see cref="MatchResult.NotMatched"/> (bounds check failed, mconvert() failed, or
    /// magiccheck() returned 0), or <see cref="MatchResult.Error"/> (magiccheck() returned -1).
    /// </returns>
    public static MatchResult Evaluate(MagicRule rule, ReadOnlySpan<byte> buffer, uint offset, ExtractedValue value) =>
        Evaluate(rule, buffer, offset, value, out _);

    /// <summary>
    /// Evaluates one numeric rule and reports whether <c>mget()</c> reached
    /// <c>magiccheck()</c>. Upstream treats a failed <c>mget()</c> as a successful
    /// match for relation <c>!</c>; callers need this distinction because a failed
    /// comparison for an available value is still a non-match.
    /// </summary>
    /// <param name="rule">The rule to evaluate.</param>
    /// <param name="buffer">The input bytes.</param>
    /// <param name="offset">The resolved offset of the rule.</param>
    /// <param name="value">Reusable storage for the extracted value.</param>
    /// <param name="valueAvailable">Whether extraction and conversion succeeded and comparison was reached.</param>
    /// <returns>The comparison result.</returns>
    public static MatchResult Evaluate(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint offset,
        ExtractedValue value,
        out bool valueAvailable)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(value);
        valueAvailable = false;

        // mcopy() runs before the bounds check and zero-pads a short buffer
        // (src/softmagic.c:1680-1683 and 1490-1519).
        ValueExtractor.Extract(rule, buffer, offset, value);

        // "Verify we have enough data to match magic type" (src/softmagic.c:1888-1952).
        // A failed check makes mget() return 0, i.e. "no match" (src/softmagic.c:1893).
        if (ValueExtractor.IsOutOfBounds(rule, buffer.Length, offset))
        {
            return MatchResult.NotMatched;
        }

        // The INDIR block (src/softmagic.c:1700-1877) is intentionally absent: indirect
        // offsets are resolved by OffsetCalculator before evaluation, and the
        // FILE_INDIRECT/FILE_USE/FILE_NAME cases are not numeric rules.

        // if (!mconvert(ms, m, flip)) return 0; (src/softmagic.c:2053-2055)
        if (!ValueConverter.Convert(rule, value))
        {
            return MatchResult.NotMatched;
        }

        valueAvailable = true;
        // magiccheck() is called by match() once mget() returned 1
        // (src/softmagic.c:289-300).
        return MagicChecker.Check(rule, value);
    }
}
