// Upstream: src/softmagic.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of file_softmagic()/match()/mget()/save_cont()/restore_cont() traversal across
// numeric, date/time, float/double, string, search/regex, GUID, ASN.1 DER, octal,
// conditional continuations (if/elif/else), FILE_NAME/FILE_USE subroutines, and
// FILE_INDIRECT recursion.

using System.Globalization;
using System.Runtime.InteropServices;

using LibMagic.Managed.Compiler;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Evaluates compiled soft-magic rules across the full rule type surface (<c>src/softmagic.c</c>).
/// </summary>
internal sealed class SoftMagicEngine
{
    private readonly MagicDatabase _database;

    public SoftMagicEngine(MagicDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
    }

    // file_softmagic() (src/softmagic.c:127-166): initializes per-call counters and
    // formatting flags, then runs match() across mlist[0] (regular entries).
    internal int FileSoftMagic(InputBuffer buffer, RuleFlags mode, bool looksText, MatchState state)
    {
        state.IndirCount = 0;
        state.NameCount = 0;
        bool printedSomething = false;
        bool needSeparator = false;
        bool firstLine = true;
        bool returnVal = false;
        bool foundMatch = false;

        var entries = _database.GetOuterEntries(mode, buffer.FrontBuffer.Span, out var candidates);
        return MatchEntries(
            entries,
            buffer,
            baseOffset: 0,
            mode,
            looksText,
            flip: false,
            state,
            ref printedSomething,
            ref needSeparator,
            ref firstLine,
            ref returnVal,
            ref foundMatch,
            candidates);
    }

    // match() (src/softmagic.c:205-505): evaluates a slice of top-level entries
    // (either mlist[0] for top-level / FILE_INDIRECT, or one FILE_NAME slice for FILE_USE).
    private int MatchEntries(
        ReadOnlySpan<(int Start, int Count)> entries,
        InputBuffer sourceBuffer,
        uint baseOffset,
        RuleFlags mode,
        bool looksText,
        bool flip,
        MatchState state,
        ref bool printedSomething,
        ref bool needSeparator,
        ref bool firstLine,
        ref bool returnVal,
        ref bool foundMatch,
        ReadOnlySpan<(int Start, int Count)> candidates = default)
    {
        IReadOnlyList<MagicRule> rules = _database.Rules;
        state.Cont.EnsureLevel(0);

        // Stable merge of disjoint, already ordered root lists. A surviving entry
        // (including its children) still runs the full matcher in its original slot.
        int i = 0, j = 0;
        while (i < entries.Length || j < candidates.Length)
        {
            (int start, int count) = j < candidates.Length && (i == entries.Length || candidates[j].Start < entries[i].Start)
                ? candidates[j++] : entries[i++];
            if (count <= 0 || start < 0 || start > rules.Count - count)
            {
                continue;
            }

            int end = start + count;
            MagicRule root = rules[start];

            // src/softmagic.c:248-259: FILE_NAME bypasses the mode / IS_STRING filter.
            if (root.Type != MagicFileType.Name && !IsRuleEligible(root, mode, looksText))
            {
                continue;
            }

            if (!IsSupported(root.Type))
            {
                continue;
            }

            InputBuffer activeBuffer = sourceBuffer;
            uint ruleOffset = 0;
            uint endOffset = state.EndOffset;
            if (!OffsetCalculator.SetOffset(root, sourceBuffer, ref activeBuffer, baseOffset, 0, ref ruleOffset, ref endOffset))
            {
                continue;
            }

            state.Offset = ruleOffset;
            state.EndOffset = endOffset;

            bool flush;
            int mgetResult = MGet(
                root,
                sourceBuffer,
                activeBuffer,
                baseOffset,
                contLevel: 0,
                mode,
                looksText,
                flip,
                state,
                ref printedSomething,
                ref needSeparator,
                ref firstLine,
                ref returnVal,
                ref foundMatch);

            switch (mgetResult)
            {
                case -1:
                    return -1;
                case 0:
                    flush = root.Relation != (byte)'!';
                    break;
                default:
                    if (root.Type == MagicFileType.Indirect)
                    {
                        foundMatch = true;
                        returnVal = true;
                    }

                    MatchResult rootCheck = CheckRule(root, activeBuffer.FrontBuffer.Span, state);
                    if (rootCheck == MatchResult.Error)
                    {
                        state.ErrorMessage ??= "Invalid magic comparison.";
                        return -1;
                    }

                    flush = rootCheck != MatchResult.Matched;
                    break;
            }

            if (flush)
            {
                continue;
            }

            state.Record(root);
            if (state.TryAppendAnnotation(root, ref firstLine, ref needSeparator, ref printedSomething))
            {
                foundMatch = true;
                returnVal = true;
                return 1;
            }

            if (HasDescription(root))
            {
                foundMatch = true;
                if (state.PrintDescriptions)
                {
                    returnVal = true;
                    needSeparator = true;
                    printedSomething = true;
                    if (!SoftMagicFormatter.PrintSep(state.Output, firstLine))
                    {
                        state.ErrorMessage = "Could not append a magic description separator.";
                        return -1;
                    }

                    if (!SoftMagicFormatter.MPrint(
                        state.Output,
                        root,
                        state.Value,
                        state.Executable,
                        state.Raw,
                        activeBuffer.FrontBuffer.Span,
                        state.Search,
                        state.TimeZone))
                    {
                        state.ErrorMessage = "The magic rule description could not be formatted.";
                        return -1;
                    }
                }
            }

            if (!TryComputeNextOffset(root, state, activeBuffer.FrontBuffer.Span, baseOffset, out int rootNextOffset))
            {
                continue;
            }

            state.Cont.SetOffset(0, rootNextOffset);
            int contLevel = 1;
            state.Cont.EnsureLevel(contLevel);

            bool entryFlushed = false;
            for (int index = start + 1; index < end; index++)
            {
                MagicRule rule = rules[index];
                int level = rule.ContinuationLevel;

                if (contLevel < level)
                {
                    continue;
                }

                if (contLevel > level)
                {
                    contLevel = level;
                }

                if (level == 0 || !IsSupported(rule.Type))
                {
                    continue;
                }

                endOffset = state.EndOffset;
                ruleOffset = 0;
                if (!OffsetCalculator.SetOffset(
                    rule,
                    sourceBuffer,
                    ref activeBuffer,
                    baseOffset,
                    (uint)contLevel,
                    ref ruleOffset,
                    ref endOffset))
                {
                    entryFlushed = true;
                    break;
                }

                state.Offset = ruleOffset;
                state.EndOffset = endOffset;

                if ((rule.Flags & RuleFlags.OffAdd) != 0)
                {
                    if (contLevel == 0)
                    {
                        return 0;
                    }

                    state.Offset = unchecked(state.Offset + (uint)state.Cont.GetOffset(contLevel - 1));
                }

                // ENABLE_CONDITIONALS (src/softmagic.c:383-389): skip `elif`/`else` when the
                // immediately preceding conditional branch at `contLevel` matched.
                if (rule.Condition is RuleCondition.Else or RuleCondition.Elif &&
                    state.Cont.GetLastMatch(contLevel))
                {
                    continue;
                }

                bool contFlush;
                int contMget = MGet(
                    rule,
                    sourceBuffer,
                    activeBuffer,
                    baseOffset,
                    contLevel,
                    mode,
                    looksText,
                    flip,
                    state,
                    ref printedSomething,
                    ref needSeparator,
                    ref firstLine,
                    ref returnVal,
                    ref foundMatch);

                switch (contMget)
                {
                    case -1:
                        return -1;
                    case 0:
                        if (rule.Relation != (byte)'!')
                        {
                            continue;
                        }

                        contFlush = true;
                        break;
                    default:
                        if (rule.Type == MagicFileType.Indirect)
                        {
                            foundMatch = true;
                            returnVal = true;
                        }

                        contFlush = false;
                        break;
                }

                if (!contFlush)
                {
                    MatchResult contCheck = CheckRule(rule, activeBuffer.FrontBuffer.Span, state);
                    if (contCheck == MatchResult.Error)
                    {
                        state.ErrorMessage ??= "Invalid magic comparison.";
                        return -1;
                    }

                    if (contCheck == MatchResult.NotMatched)
                    {
                        // src/softmagic.c:414-417
                        state.Cont.SetLastMatch(contLevel, false);
                        continue;
                    }
                }

                // src/softmagic.c:419-421
                state.Cont.SetLastMatch(contLevel, true);

                if (rule.Type == MagicFileType.Clear)
                {
                    state.Cont.SetGotMatch(contLevel, false);
                }
                else if (state.Cont.GetGotMatch(contLevel))
                {
                    if (rule.Type == MagicFileType.Default)
                    {
                        continue;
                    }
                }
                else
                {
                    state.Cont.SetGotMatch(contLevel, true);
                }

                state.Record(rule);
                if (state.TryAppendAnnotation(rule, ref firstLine, ref needSeparator, ref printedSomething))
                {
                    foundMatch = true;
                    returnVal = true;
                    return 1;
                }

                if (HasDescription(rule))
                {
                    foundMatch = true;
                    if (state.PrintDescriptions)
                    {
                        returnVal = true;
                        if (!printedSomething)
                        {
                            printedSomething = true;
                            if (!SoftMagicFormatter.PrintSep(state.Output, firstLine))
                            {
                                state.ErrorMessage = "Could not append a magic description separator.";
                                return -1;
                            }
                        }

                        if (needSeparator && (rule.Flags & RuleFlags.NoSpace) == 0)
                        {
                            state.Output.Append(" ");
                        }

                        if (!SoftMagicFormatter.MPrint(
                            state.Output,
                            rule,
                            state.Value,
                            state.Executable,
                            state.Raw,
                            activeBuffer.FrontBuffer.Span,
                            state.Search,
                            state.TimeZone))
                        {
                            state.ErrorMessage = "The magic rule description could not be formatted.";
                            return -1;
                        }

                        needSeparator = true;
                    }
                }

                // src/softmagic.c:462-477: when moffset() fails (-1 or 0), upstream does
                // cont_level--; followed by file_check_mem(ms, ++cont_level), keeping
                // contLevel unchanged (skipping children, continuing siblings) and
                // resetting got_match and last_match at that level.
                if (TryComputeNextOffset(rule, state, activeBuffer.FrontBuffer.Span, baseOffset, out int nextOffset))
                {
                    state.Cont.SetOffset(contLevel, nextOffset);
                    contLevel++;
                }

                state.Cont.EnsureLevel(contLevel);
            }

            if (entryFlushed)
            {
                continue;
            }

            if (printedSomething)
            {
                firstLine = false;
            }

            if (foundMatch)
            {
                if (!state.WantContinue)
                {
                    return returnVal ? 1 : 0;
                }

                // So that the next matching top-level entry prints a separator.
                printedSomething = false;
                firstLine = false;
            }
        }

        return returnVal ? 1 : 0;
    }

    // mget() (src/softmagic.c:1656-2055): enforces recursion limits, runs mcopy(),
    // resolves INDIR offsets with cvt_flip(), dispatches FILE_INDIRECT/FILE_USE/FILE_NAME,
    // validates bounds, and runs mconvert().
    private int MGet(
        MagicRule rule,
        InputBuffer sourceBuffer,
        InputBuffer activeBuffer,
        uint baseOffset,
        int contLevel,
        RuleFlags mode,
        bool looksText,
        bool flip,
        MatchState state,
        ref bool printedSomething,
        ref bool needSeparator,
        ref bool firstLine,
        ref bool returnVal,
        ref bool foundMatch)
    {
        // src/softmagic.c:1667-1678: enforce MAGIC_PARAM_INDIR_MAX and MAGIC_PARAM_NAME_MAX.
        if (state.IndirCount >= state.IndirMax)
        {
            state.ErrorMessage = string.Create(
                CultureInfo.InvariantCulture,
                $"indirect count ({state.IndirCount}) exceeded");
            return -1;
        }

        if (state.NameCount >= state.NameMax)
        {
            state.ErrorMessage = string.Create(
                CultureInfo.InvariantCulture,
                $"name use count ({state.NameCount}) exceeded");
            return -1;
        }

        uint offset = state.Offset;
        ReadOnlySpan<byte> s = activeBuffer.FrontBuffer.Span;
        int nbytes = s.Length;
        bool hasIndir = (rule.Flags & RuleFlags.Indir) != 0;
        long initialReadOffset = (long)offset + baseOffset;

        // Initial mcopy() at offset + baseOffset (src/softmagic.c:1680-1683).
        // Guard against uint32 wraparound when offset + baseOffset exceeds uint.MaxValue.
        if (initialReadOffset <= uint.MaxValue)
        {
            MCopy(rule, s, (uint)initialReadOffset, hasIndir, state);
        }
        else
        {
            state.Value.Clear();
            state.Search = default;
        }

        // Indirect offset resolution (src/softmagic.c:1697-1878).
        if (hasIndir)
        {
            uint parentLevelOffset = contLevel == 0
                ? 0u
                : unchecked((uint)state.Cont.GetOffset(contLevel - 1));

            if (!OffsetCalculator.ResolveIndirectOffset(
                rule,
                s,
                state.Value,
                (uint)contLevel,
                parentLevelOffset,
                flip,
                ref offset))
            {
                return 0;
            }

            // Re-copy at resolved offset WITHOUT baseOffset (src/softmagic.c:1875-1878).
            MCopy(rule, s, offset, indir: false, state);
            state.Offset = offset;
        }

        // Verify we have enough data / special rule dispatch (src/softmagic.c:1888-2048).
        switch (rule.Type)
        {
            case MagicFileType.Indirect:
            {
                // src/softmagic.c:1948-1993 (hardened against uint32 wraparound on offset + baseOffset).
                long targetOffset = (rule.StringFlags & StringModifierFlags.IndirectRelative) != 0
                    ? (long)offset + baseOffset
                    : offset;

                if (targetOffset <= 0 || targetOffset > nbytes)
                {
                    return 0;
                }

                offset = (uint)targetOffset;

                state.Output.PushBuffer();
                uint savedOffset = state.Offset;
                state.IndirCount++;

                // sbb = *b; sbb.fbuf = s + offset; sbb.flen = nbytes - offset; sbb.ebuf = NULL;
                var subBuffer = new InputBuffer(activeBuffer.FrontBuffer[(int)offset..]);
                bool subReturnVal = false;
                bool subFoundMatch = false;

                int rv = MatchEntries(
                    _database.GetEntries(RuleFlags.BinTest),
                    subBuffer,
                    baseOffset: 0,
                    RuleFlags.BinTest,
                    looksText,
                    flip: false,
                    state,
                    ref printedSomething,
                    ref needSeparator,
                    ref firstLine,
                    ref subReturnVal,
                    ref subFoundMatch);

                string captured = state.Output.PopBuffer();
                state.Offset = savedOffset;

                if (rv == -1)
                {
                    return -1;
                }

                if (rv == 1)
                {
                    if (state.PrintDescriptions && HasDescription(rule))
                    {
                        if (!SoftMagicFormatter.FormatIndirectDescription(state.Output, rule.Description, offset))
                        {
                            state.ErrorMessage = "The indirect magic rule description could not be formatted.";
                            return -1;
                        }
                    }

                    if (!state.Output.FilePrintf("%s", captured))
                    {
                        state.ErrorMessage = "Could not append indirect magic output.";
                        return -1;
                    }
                }

                return rv;
            }

            case MagicFileType.Use:
            {
                // src/softmagic.c:1994-2038
                if (offset > (uint)nbytes)
                {
                    return 0;
                }

                string targetName = rule.ReadValueCString();
                bool subFlip = flip;
                if (targetName.Length > 0 && targetName[0] == '^')
                {
                    targetName = targetName[1..];
                    subFlip = !subFlip;
                }

                if (!_database.TryGetNamedEntry(targetName, out (int Start, int Count) namedEntry))
                {
                    state.ErrorMessage = $"cannot find entry `{targetName}'";
                    return -1;
                }

                // save_cont(ms, &c) (src/softmagic.c:1627-1640)
                ContinuationLevels savedCont = state.Cont;
                state.Cont = savedCont.Clone();

                bool savedNeedSeparator = needSeparator;
                if ((rule.Flags & RuleFlags.NoSpace) != 0)
                {
                    needSeparator = false;
                }

                bool subFoundMatch = false;
                state.NameCount++;
                uint savedEndOffset = state.EndOffset;

                ReadOnlySpan<(int Start, int Count)> singleEntry =
                    MemoryMarshal.CreateReadOnlySpan(ref namedEntry, 1);

                int rv = MatchEntries(
                    singleEntry,
                    sourceBuffer,
                    unchecked(offset + baseOffset),
                    mode,
                    looksText,
                    subFlip,
                    state,
                    ref printedSomething,
                    ref needSeparator,
                    ref firstLine,
                    ref returnVal,
                    ref subFoundMatch);

                state.Value.Q = subFoundMatch ? 1UL : 0UL;
                state.NameCount--;
                foundMatch |= subFoundMatch;

                // restore_cont(ms, &c) (src/softmagic.c:1642-1647)
                state.Cont = savedCont;

                if (rv != 1)
                {
                    needSeparator = savedNeedSeparator;
                }

                state.Offset = offset;
                state.EndOffset = savedEndOffset;
                return rv != 0 ? rv : (foundMatch ? 1 : 0);
            }

            case MagicFileType.Name:
            {
                // src/softmagic.c:2039-2044
                if (!state.PrintDescriptions)
                {
                    return 1;
                }

                if (HasDescription(rule) && !state.Output.FilePrintf("%s", rule.Description))
                {
                    state.ErrorMessage = "The named magic rule description could not be formatted.";
                    return -1;
                }

                return 1;
            }

            case MagicFileType.Default:
            case MagicFileType.Clear:
                break;

            default:
                // mget checks the relative offset against the full buffer length.
                // mcopy above adds the use base and safely zero-pads beyond EOF.
                if (ValueExtractor.IsOutOfBounds(rule, nbytes, offset))
                {
                    return 0;
                }

                break;
        }

        // if (!mconvert(ms, m, flip)) return 0; (src/softmagic.c:2050-2054)
        if (!ValueConverter.Convert(rule, state.Value, flip))
        {
            return 0;
        }

        return 1;
    }

    private static void MCopy(
        MagicRule rule,
        ReadOnlySpan<byte> buffer,
        uint copyOffset,
        bool indir,
        MatchState state)
    {
        if (!indir && rule.Type is MagicFileType.Search or MagicFileType.Regex or MagicFileType.Der)
        {
            SearchRegexEvaluator.Prepare(rule, buffer, copyOffset, state.RegexMax, ref state.Search);
            return;
        }

        ValueExtractor.Extract(rule, buffer, copyOffset, state.Value, indir);
    }

    private static MatchResult CheckRule(MagicRule rule, ReadOnlySpan<byte> buffer, MatchState state)
    {
        if (rule.Type is MagicFileType.Search or MagicFileType.Regex)
        {
            return SearchRegexEvaluator.Check(rule, buffer, ref state.Search);
        }

        if (rule.Type == MagicFileType.Der)
        {
            return DerEvaluator.Check(rule, buffer, in state.Search, state.Value);
        }

        return MagicChecker.Check(rule, state.Value);
    }

    private static bool TryComputeNextOffset(
        MagicRule rule,
        MatchState state,
        ReadOnlySpan<byte> activeBufferSpan,
        uint baseOffset,
        out int nextOffset)
    {
        if (rule.Type == MagicFileType.Der)
        {
            if (!DerEvaluator.TryComputeOffset(
                rule,
                activeBufferSpan,
                in state.Search,
                state.Offset,
                out nextOffset,
                out int? parentSiblingOffset))
            {
                state.Cont.SetOffset(rule.ContinuationLevel, 0);
                return false;
            }

            if (parentSiblingOffset is int siblingOffset)
            {
                state.Cont.SetOffset(rule.ContinuationLevel - 1, siblingOffset);
            }

            return true;
        }

        int bufferLength = activeBufferSpan.Length;
        int matchedStringLength = 0;
        if (rule.Type is MagicFileType.String or MagicFileType.PString or
            MagicFileType.BeString16 or MagicFileType.LeString16 or MagicFileType.Octal)
        {
            if (rule.Relation is (byte)'=' or (byte)'!')
            {
                matchedStringLength = rule.ValueLength;
            }
            else if (!OffsetCalculator.ComputeStringMatchLength(rule, state.Value, out matchedStringLength))
            {
                matchedStringLength = -1;
            }
        }

        if (!OffsetCalculator.ComputeNextOffset(
            rule,
            state.Offset,
            matchedStringLength,
            searchOffset: state.Search.HasBuffer ? state.Search.MatchOffset : 0,
            searchMatchLength: state.Search.HasBuffer ? state.Search.MatchLength : 0,
            baseOffset,
            out nextOffset))
        {
            return false;
        }

        return nextOffset >= 0 && nextOffset <= bufferLength;
    }

    // MagicRuleLineParser keeps a leading NUL plus the source filename for
    // diagnostics when the magic entry has no description. C's `if (*m->desc)`
    // treats both that sentinel and an empty string as no description.
    private static bool HasDescription(MagicRule rule) =>
        rule.Description.Length > 0 && rule.Description[0] != '\0';

    private static bool IsRuleEligible(MagicRule rule, RuleFlags mode, bool looksText)
    {
        if ((rule.Flags & mode) != mode)
        {
            return false;
        }

        if (!MagicTypeTable.IsString(rule.Type))
        {
            return true;
        }

        StringModifierFlags test = rule.StringFlags &
            (StringModifierFlags.StringBinTest | StringModifierFlags.StringTextTest);
        return !(looksText && test == StringModifierFlags.StringBinTest) &&
               !(!looksText && test == StringModifierFlags.StringTextTest);
    }

    // Every FILE_* rule type valid in upstream softmagic.c is supported here. Note that
    // FILE_BEID3/FILE_LEID3 (indirection-only) and FILE_BEVARINT/FILE_LEVARINT hit
    // `default: invalid type in mconvert(); return 0;` in src/softmagic.c:1358-1360.
    private static bool IsSupported(MagicFileType type) => type is
        MagicFileType.Byte or MagicFileType.Short or MagicFileType.BeShort or MagicFileType.LeShort or
        MagicFileType.Long or MagicFileType.BeLong or MagicFileType.LeLong or MagicFileType.MeLong or
        MagicFileType.Quad or MagicFileType.BeQuad or MagicFileType.LeQuad or MagicFileType.Offset or
        MagicFileType.Date or MagicFileType.BeDate or MagicFileType.LeDate or MagicFileType.MeDate or
        MagicFileType.LDate or MagicFileType.BeLDate or MagicFileType.LeLDate or MagicFileType.MeLDate or
        MagicFileType.QDate or MagicFileType.BeQDate or MagicFileType.LeQDate or
        MagicFileType.QLDate or MagicFileType.BeQLDate or MagicFileType.LeQLDate or
        MagicFileType.QWDDate or MagicFileType.BeQWDDate or MagicFileType.LeQWDDate or
        MagicFileType.MsDosDate or MagicFileType.BeMsDosDate or MagicFileType.LeMsDosDate or
        MagicFileType.MsDosTime or MagicFileType.BeMsDosTime or MagicFileType.LeMsDosTime or
        MagicFileType.Float or MagicFileType.BeFloat or MagicFileType.LeFloat or
        MagicFileType.Double or MagicFileType.BeDouble or MagicFileType.LeDouble or
        MagicFileType.String or MagicFileType.PString or MagicFileType.BeString16 or
        MagicFileType.LeString16 or MagicFileType.Search or MagicFileType.Regex or
        MagicFileType.Der or MagicFileType.Octal or
        MagicFileType.Guid or MagicFileType.LeGuid or MagicFileType.BeGuid or
        MagicFileType.Default or MagicFileType.Clear or
        MagicFileType.Name or MagicFileType.Use or MagicFileType.Indirect;

    // Port of struct cont / file_check_mem() / save_cont() / restore_cont()
    // (src/file.h, src/funcs.c:640-660, src/softmagic.c:1627-1647).
    internal sealed class ContinuationLevels
    {
        private int[] _offsets = new int[20];
        private bool[] _gotMatch = new bool[20];
        private bool[] _lastMatch = new bool[20];

        public void EnsureLevel(int level)
        {
            if (level >= _offsets.Length)
            {
                int newLength = 20 + level;
                Array.Resize(ref _offsets, newLength);
                Array.Resize(ref _gotMatch, newLength);
                Array.Resize(ref _lastMatch, newLength);
            }

            _gotMatch[level] = false;
            _lastMatch[level] = false;
        }

        public int GetOffset(int level) => _offsets[level];

        public void SetOffset(int level, int value) => _offsets[level] = value;

        public bool GetGotMatch(int level) => _gotMatch[level];

        public void SetGotMatch(int level, bool value) => _gotMatch[level] = value;

        public bool GetLastMatch(int level) => _lastMatch[level];

        public void SetLastMatch(int level, bool value) => _lastMatch[level] = value;

        public ContinuationLevels Clone() => new()
        {
            _offsets = (int[])_offsets.Clone(),
            _gotMatch = (bool[])_gotMatch.Clone(),
            _lastMatch = (bool[])_lastMatch.Clone(),
        };
    }

    internal sealed class ResultMetadata
    {
        public string? MimeType { get; set; }

        public string? Extensions { get; set; }

        public string? AppleType { get; set; }

        public void Capture(MagicRule rule, bool executable)
        {
            if (MimeType is null && rule.MimeType.Length != 0)
            {
                MimeType = SoftMagicFormatter.Varexpand(rule.MimeType, executable, out string? expanded)
                    ? expanded
                    : rule.MimeType;
            }

            if (Extensions is null && rule.Extensions.Length != 0)
            {
                Extensions = rule.Extensions;
            }

            if (AppleType is null && rule.AppleType.Length != 0)
            {
                AppleType = rule.AppleType;
            }
        }
    }

    internal sealed class MatchState
    {
        public MatchState(
            OutputBuffer output,
            ResultMetadata metadata,
            List<string> matchedRules,
            MagicFlags flags,
            bool executable,
            int regexMax,
            int indirMax,
            int nameMax,
            TimeZoneInfo timeZone)
        {
            Output = output;
            Metadata = metadata;
            MatchedRules = matchedRules;
            Flags = flags;
            Executable = executable;
            RegexMax = regexMax;
            IndirMax = indirMax;
            NameMax = nameMax;
            TimeZone = timeZone;
            PrintDescriptions = (flags & MagicFlags.NoDesc) == 0;
            WantApple = (flags & MagicFlags.Apple) != 0;
            WantExtension = (flags & MagicFlags.Extension) != 0;
            WantMime = (flags & MagicFlags.MimeType) != 0;
            WantContinue = (flags & MagicFlags.Continue) != 0;
            Raw = (flags & MagicFlags.Raw) != 0;
        }

        public OutputBuffer Output { get; }

        public ResultMetadata Metadata { get; }

        public List<string> MatchedRules { get; }

        public MagicFlags Flags { get; }

        public bool Executable { get; set; }

        public int RegexMax { get; }

        public int IndirMax { get; }

        public int NameMax { get; }

        public TimeZoneInfo TimeZone { get; }

        public bool PrintDescriptions { get; }

        public bool WantApple { get; }

        public bool WantExtension { get; }

        public bool WantMime { get; }

        public bool WantContinue { get; }

        public bool Raw { get; }

        public ExtractedValue Value { get; } = new();

        public SearchState Search;

        public ContinuationLevels Cont { get; set; } = new();

        public uint Offset { get; set; }

        public uint EndOffset { get; set; }

        public int IndirCount { get; set; }

        public int NameCount { get; set; }

        public string? ErrorMessage { get; set; }

        public void Record(MagicRule rule)
        {
            Metadata.Capture(rule, Executable);
            string source = string.IsNullOrEmpty(rule.SourceFile) ? "magic" : Path.GetFileName(rule.SourceFile);
            string entry = string.Create(
                CultureInfo.InvariantCulture,
                $"{source}:{rule.LineNumber} {rule.Type} at {rule.Offset}");
            if (HasDescription(rule))
            {
                entry += $" - {rule.Description}";
            }

            MatchedRules.Add(entry);
        }

        public bool TryAppendAnnotation(
            MagicRule rule,
            ref bool firstLine,
            ref bool needSeparator,
            ref bool printedSomething)
        {
            if (!SoftMagicFormatter.HandleAnnotation(
                Output,
                rule,
                firstLine,
                WantApple,
                WantExtension,
                WantMime,
                Executable,
                WantContinue))
            {
                return false;
            }

            needSeparator = true;
            printedSomething = true;
            firstLine = false;
            return true;
        }
    }
}
