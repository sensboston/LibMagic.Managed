// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of the FILE_SEARCH and FILE_REGEX paths through mcopy() (src/softmagic.c:1387-1447),
// mget() bounds checks (src/softmagic.c:1930-1938), mconvert() (src/softmagic.c:1345-1346),
// and magiccheck() (src/softmagic.c:2320-2425, 2457-2549).

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Tracks upstream <c>ms-&gt;search</c> state (<c>s</c>, <c>s_len</c>, <c>offset</c>,
/// <c>rm_len</c> in <c>src/file.h:501-506</c>) across rule evaluations within a match pass.
/// </summary>
internal struct SearchState
{
    /// <summary>Gets or sets whether <c>ms-&gt;search.s</c> is non-null.</summary>
    public bool HasBuffer { get; set; }

    /// <summary>Gets or sets the start index of <c>ms-&gt;search.s</c> in the active buffer.</summary>
    public int BufferStart { get; set; }

    /// <summary>Gets or sets <c>ms-&gt;search.s_len</c>.</summary>
    public int BufferLength { get; set; }

    /// <summary>Gets or sets <c>ms-&gt;search.offset</c>.</summary>
    public int MatchOffset { get; set; }

    /// <summary>Gets or sets <c>ms-&gt;search.rm_len</c>.</summary>
    public int MatchLength { get; set; }
}

/// <summary>
/// Evaluates <c>FILE_SEARCH</c> (<c>search/N</c>) and <c>FILE_REGEX</c> (<c>regex/N</c>) rules
/// against an input buffer in exact upstream <c>mget()</c> + <c>magiccheck()</c> order.
/// </summary>
internal static class SearchRegexEvaluator
{
    /// <summary>
    /// Port of the <c>FILE_SEARCH</c> and <c>FILE_REGEX</c> arms of <c>mcopy()</c>
    /// (src/softmagic.c:1388-1446): configures <paramref name="searchState"/> at
    /// <paramref name="copyOffset"/> (which includes <c>baseOffset</c> unless <c>INDIR</c>
    /// re-copied at the resolved offset).
    /// </summary>
    public static void Prepare(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint copyOffset,
        int regexMax,
        ref SearchState searchState)
    {
        ArgumentNullException.ThrowIfNull(rule);

        if (rule.Type is MagicFileType.Search or MagicFileType.Der)
        {
            SetupSearchWindow(buffer, copyOffset, ref searchState);
        }
        else if (rule.Type == MagicFileType.Regex)
        {
            SetupRegexWindow(rule, buffer, copyOffset, regexMax, ref searchState);
        }
    }

    /// <summary>
    /// Port of the <c>FILE_SEARCH</c> and <c>FILE_REGEX</c> arms of <c>magiccheck()</c>
    /// (src/softmagic.c:2320-2425, 2457-2549).
    /// </summary>
    public static MatchResult Check(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        ref SearchState searchState)
    {
        ArgumentNullException.ThrowIfNull(rule);

        if (rule.Type == MagicFileType.Search)
        {
            return CheckSearch(rule, buffer, ref searchState);
        }

        if (rule.Type == MagicFileType.Regex)
        {
            return CheckRegex(rule, buffer, ref searchState);
        }

        return MatchResult.Error;
    }

    /// <summary>
    /// Evaluates one <c>FILE_SEARCH</c> or <c>FILE_REGEX</c> rule at <paramref name="offset"/>.
    /// </summary>
    /// <param name="rule">The <c>FILE_SEARCH</c> or <c>FILE_REGEX</c> rule to evaluate.</param>
    /// <param name="buffer">Active input buffer (<c>bb-&gt;fbuf</c>, length <c>bb-&gt;flen</c>).</param>
    /// <param name="offset">Resolved rule offset (<c>ms-&gt;offset</c>).</param>
    /// <param name="regexMax"><c>ms-&gt;regex_max</c> (<c>MAGIC_PARAM_REGEX_MAX</c>, default 8192).</param>
    /// <param name="searchState">Mutable <c>ms-&gt;search</c> state updated in place like upstream.</param>
    /// <param name="valueAvailable">
    /// <see langword="true"/> when <c>mget()</c> succeeded and reached <c>magiccheck()</c>;
    /// <see langword="false"/> when <c>mget()</c> returned 0 on an out-of-bounds offset.
    /// </param>
    /// <returns>The rule comparison outcome.</returns>
    public static MatchResult Evaluate(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint offset,
        int regexMax,
        ref SearchState searchState,
        out bool valueAvailable)
    {
        ArgumentNullException.ThrowIfNull(rule);
        valueAvailable = false;

        // Upstream mget() calls mcopy(..., indir = m->flag & INDIR, offset + o) first,
        // and when INDIR != 0 it resolves the indirect pointer and calls mcopy(..., indir = 0, offset)
        // second (src/softmagic.c:1680-1683, 1871-1873). Because mcopy() is a no-op on
        // ms->search when indir != 0 (it only zeros/copies p), the net effect on ms->search
        // is always a single setup at the resolved `offset` with `indir == 0` BEFORE the
        // `Verify we have enough data` switch in mget() (src/softmagic.c:1888-1938).
        if (rule.Type == MagicFileType.Search)
        {
            SetupSearchWindow(buffer, offset, ref searchState);
            if (ValueExtractor.IsOutOfBounds(rule, buffer.Length, offset))
            {
                return MatchResult.NotMatched;
            }

            valueAvailable = true;
            return CheckSearch(rule, buffer, ref searchState);
        }

        if (rule.Type == MagicFileType.Regex)
        {
            SetupRegexWindow(rule, buffer, offset, regexMax, ref searchState);
            if (ValueExtractor.IsOutOfBounds(rule, buffer.Length, offset))
            {
                return MatchResult.NotMatched;
            }

            valueAvailable = true;
            return CheckRegex(rule, buffer, ref searchState);
        }

        return MatchResult.Error;
    }

    // mcopy() case FILE_SEARCH (src/softmagic.c:1388-1394):
    // Note: ms->search.rm_len is intentionally NOT cleared here upstream!
    private static void SetupSearchWindow(
        ReadOnlySpan<byte> buffer,
        uint offset,
        ref SearchState searchState)
    {
        int clampedOffset = offset > (ulong)buffer.Length ? buffer.Length : (int)offset;
        searchState.HasBuffer = true;
        searchState.BufferStart = clampedOffset;
        searchState.BufferLength = buffer.Length - clampedOffset;
        searchState.MatchOffset = clampedOffset;
    }

    // mcopy() case FILE_REGEX (src/softmagic.c:1396-1446):
    private static void SetupRegexWindow(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint offset,
        int regexMax,
        ref SearchState searchState)
    {
        if ((ulong)offset > (ulong)buffer.Length)
        {
            searchState.BufferLength = 0;
            searchState.HasBuffer = false;
            return;
        }

        int start = (int)offset;
        int available = buffer.Length - start;

        ulong lineCount;
        ulong byteCount;
        if ((rule.StringFlags & StringModifierFlags.RegexLineCount) != 0)
        {
            lineCount = rule.StringRange;
            byteCount = lineCount * 80UL;
        }
        else
        {
            lineCount = 0;
            byteCount = rule.StringRange;
        }

        if (byteCount == 0 || byteCount > (ulong)available)
        {
            byteCount = (ulong)available;
        }

        if (regexMax >= 0 && byteCount > (ulong)regexMax)
        {
            byteCount = (ulong)regexMax;
        }

        int end = start + (int)byteCount;
        int last = end;

        // Line counting loop (src/softmagic.c:1422-1436):
        //   for (lines = linecnt, b = buf; lines && b < end &&
        //        ((b = memchr(c = b, '\n', end - b)) || (b = memchr(c, '\r', end - c)));
        //        lines--, b++) {
        //       if (b < end - 1 && b[0] == '\r' && b[1] == '\n') b++;
        //       if (b < end - 1 && b[0] == '\n') b++;
        //       last = b;
        //   }
        //   if (lines) last = end;
        // Notice the exact quirk: memchr searches the ENTIRE remaining window for '\n' first,
        // and only searches for '\r' if no '\n' exists anywhere before `end`. And when a '\n'
        // is found before `end - 1`, `b` is incremented inside the body AND again by `b++` in
        // the loop header, leaving `last` at `newline + 1` and resuming the next iteration one
        // byte past the start of the next line. Keep this exact loop to match upstream 100%.
        ulong lines = lineCount;
        int b = start;
        while (lines > 0 && b < end)
        {
            int c = b;
            ReadOnlySpan<byte> rem = buffer.Slice(c, end - c);
            int nlRel = rem.IndexOf((byte)'\n');
            int found;
            if (nlRel >= 0)
            {
                found = c + nlRel;
            }
            else
            {
                int crRel = rem.IndexOf((byte)'\r');
                if (crRel < 0)
                {
                    break;
                }

                found = c + crRel;
            }

            b = found;
            if (b < end - 1 && buffer[b] == (byte)'\r' && buffer[b + 1] == (byte)'\n')
            {
                b++;
            }

            if (b < end - 1 && buffer[b] == (byte)'\n')
            {
                b++;
            }

            last = b;
            lines--;
            b++;
        }

        if (lines > 0)
        {
            last = end;
        }

        searchState.HasBuffer = true;
        searchState.BufferStart = start;
        searchState.BufferLength = last - start;
        searchState.MatchOffset = start;
        searchState.MatchLength = 0;
    }

    // magiccheck() case FILE_SEARCH (src/softmagic.c:2320-2375) + Compare tail (2457-2549).
    private static MatchResult CheckSearch(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        ref SearchState searchState)
    {
        if (!searchState.HasBuffer)
        {
            return MatchResult.NotMatched;
        }

        int slen = Math.Min((int)rule.ValueLength, ExtractedValue.MaxBytes);
        ReadOnlySpan<byte> needle = rule.Value.ReadBytes(0, slen);
        ReadOnlySpan<byte> haystack = buffer.Slice(searchState.BufferStart, searchState.BufferLength);

        // /s changes the continuation offset; /b and /t select the input class. None
        // change byte equality. On a flagged range-exhausted miss the scalar loop can
        // return the *signed last difference*, so only fold '=' and '!' to hit/miss.
        const StringModifierFlags exactModifiers = StringModifierFlags.RegexOffsetStart |
            StringModifierFlags.StringBinTest | StringModifierFlags.StringTextTest;
        StringModifierFlags flags = rule.StringFlags;
        if (slen > 0 && (flags == 0 || ((flags & ~exactModifiers) == 0 && rule.Relation is (byte)'=' or (byte)'!')))
        {
            int windowLength = haystack.Length;
            if (rule.StringRange != 0)
            {
                // memmem permits start == range; file_strncmp permits only start < range.
                long end = (long)rule.StringRange + slen - (flags == 0 ? 0 : 1);
                windowLength = (int)Math.Min(end, windowLength);
            }

            int idx = haystack[..windowLength].IndexOf(needle);
            if (idx < 0) { return CompareResult(rule, 1); }
            // Do not advance the window pointer or truncate rm_len to the search range.
            searchState.MatchOffset += idx;
            searchState.MatchLength = searchState.BufferLength - idx;
            return CompareResult(rule, 0);
        }

        ulong v = 0;
        // General loop (src/softmagic.c:2360-2372):
        // for (idx = 0; m->str_range == 0 || idx < m->str_range; idx++)
        for (uint idx = 0; rule.StringRange == 0 || idx < rule.StringRange; idx++)
        {
            if ((ulong)slen + idx > (ulong)haystack.Length)
            {
                v = 1;
                break;
            }

            int i = (int)idx;
            v = FileStrncmp.Compare(
                needle,
                haystack[i..],
                slen,
                haystack.Length - i,
                rule.StringFlags);
            if (v == 0)
            {
                searchState.MatchOffset += i;
                searchState.MatchLength = searchState.BufferLength - i;
                break;
            }
        }

        return CompareResult(rule, v);
    }

    // magiccheck() case FILE_REGEX (src/softmagic.c:2376-2425) + Compare tail (2457-2549).
    private static MatchResult CheckRegex(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        ref SearchState searchState)
    {
        if (!searchState.HasBuffer)
        {
            return MatchResult.NotMatched;
        }

        PosixRegex? regex = rule.GetOrCompileRegex();
        if (regex is null)
        {
            return MatchResult.Error;
        }

        // Upstream copies `slen` bytes and overwrites the last byte with NUL:
        //   if (slen != 0) { memcpy(copy, ms->search.s, slen); copy[--slen] = '\0'; search = copy; }
        //   else { search = ""; }
        // (src/softmagic.c:2393-2406).
        ReadOnlySpan<byte> searchSlice = searchState.BufferLength > 0
            ? buffer.Slice(searchState.BufferStart, searchState.BufferLength - 1)
            : ReadOnlySpan<byte>.Empty;

        ulong v;
        if (regex.TryMatch(searchSlice, out int rmSo, out int rmLen))
        {
            searchState.BufferStart += rmSo;
            searchState.MatchOffset += rmSo;
            searchState.MatchLength = rmLen;
            v = 0;
        }
        else
        {
            v = 1;
        }

        return CompareResult(rule, v);
    }

    // Shared tail of magiccheck() (src/softmagic.c:2457-2549) with l = 0.
    private static MatchResult CompareResult(MagicRule rule, ulong v0)
    {
        ulong v = SignExtend.Extend(rule.Type, rule.Flags, v0);
        const ulong l = 0;

        return rule.Relation switch
        {
            (byte)'x' => MatchResult.Matched,
            (byte)'!' => v != l ? MatchResult.Matched : MatchResult.NotMatched,
            (byte)'=' => v == l ? MatchResult.Matched : MatchResult.NotMatched,
            (byte)'>' => (rule.Flags & RuleFlags.Unsigned) != 0
                ? (v > l ? MatchResult.Matched : MatchResult.NotMatched)
                : (unchecked((long)v) > 0 ? MatchResult.Matched : MatchResult.NotMatched),
            (byte)'<' => (rule.Flags & RuleFlags.Unsigned) != 0
                ? (v < l ? MatchResult.Matched : MatchResult.NotMatched)
                : (unchecked((long)v) < 0 ? MatchResult.Matched : MatchResult.NotMatched),
            (byte)'&' => MatchResult.Matched,     // (v & 0) == 0 is always true
            (byte)'^' => MatchResult.NotMatched,  // (v & 0) != 0 is always false
            _ => MatchResult.Error,
        };
    }
}
