// Upstream: src/funcs.c, src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of POSIX ERE compilation and execution used by file_regcomp() (src/funcs.c:746-777),
// file_regexec() (src/funcs.c:780-804), and alloc_regex() (src/softmagic.c:2150-2167).
//
// Upstream compiles every FILE_REGEX rule with REG_EXTENDED | REG_NEWLINE (and REG_ICASE when
// STRING_IGNORE_CASE is set) under LC_CTYPE=C, and executes it with regexec(..., nmatch=1)
// to obtain Group 0 (rm_so, rm_eo) under POSIX leftmost-longest semantics.
//
// Why a linear-time Thompson NFA instead of .NET Regex alone:
// .NET Regex (including RegexOptions.NonBacktracking) uses ordered alternation (Perl/PCRE
// priority), whereas POSIX regexec requires leftmost-longest matching across all branches
// and repeated alternation groups. A byte-level Thompson NFA with min-start tracking per
// active NFA state guarantees:
//   1. Exact POSIX ERE leftmost-longest (rm_so, rm_eo) on every pattern.
//   2. Guaranteed O(inputLength * stateCount) linear time on untrusted input with zero
//      backtracking.
//   3. Full NativeAOT and trimming compatibility (zero Reflection.Emit).

using System.Buffers;
using System.Text.RegularExpressions;

using LibMagic.Managed.Compiler;

namespace LibMagic.Managed.Engine;

/// <summary>
/// Compiled POSIX Extended Regular Expression (<c>REG_EXTENDED | REG_NEWLINE</c> under
/// <c>LC_CTYPE=C</c>) with exact leftmost-longest <c>regexec</c> matching.
/// </summary>
internal sealed partial class PosixRegex
{
    private readonly Instruction[] _instructions;
    private readonly int _startState;
    private readonly bool _lineStartOnly;
    private readonly SearchValues<byte>? _firstBytes;

    private readonly Lazy<Regex?>? _prefilter;
    private int _visited;

    private PosixRegex(Instruction[] instructions, int startState, bool lineStartOnly, Lazy<Regex?>? prefilter)
    {
        _prefilter = prefilter;
        _instructions = instructions;
        _startState = startState;
        _lineStartOnly = lineStartOnly;
        // Only a consuming entry instruction proves a required first byte. In
        // particular, never look through a Split: one arm could match empty.
        ref readonly Instruction entry = ref instructions[startState];
        _firstBytes = entry.Op switch
        {
            OpCode.Byte => SearchValues.Create((ReadOnlySpan<byte>)[entry.ByteValue]),
            OpCode.Class => entry.CharClass!.CreateSearchValues(),
            _ => null,
        };
    }

    /// <summary>Gets the number of NFA states in the compiled automaton.</summary>
    public int StateCount => _instructions.Length;

    /// <summary>
    /// Validates and compiles an unescaped <c>FILE_REGEX</c> pattern byte span under
    /// <c>REG_EXTENDED | REG_NEWLINE</c> and <c>LC_CTYPE=C</c>.
    /// Mirrors <c>file_regcomp()</c> (<c>src/funcs.c:746-777</c>).
    /// </summary>
    /// <param name="pattern">Unescaped pattern bytes from <c>m-&gt;value.s</c>.</param>
    /// <param name="ignoreCase">Whether <c>REG_ICASE</c> (<c>/c</c> or <c>/C</c>) is enabled.</param>
    /// <param name="parser">Optional parser to receive <c>check_regex()</c> warnings.</param>
    /// <param name="compiled">Compiled <see cref="PosixRegex"/> on success; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if valid and compiled; <see langword="false"/> on syntax or bounds error.</returns>
    public static bool TryCompile(
        ReadOnlySpan<byte> pattern,
        bool ignoreCase,
        MagicTextParser? parser,
        out PosixRegex? compiled)
    {
        compiled = null;
        MagicTextParser diagnosticSink = parser ?? new MagicTextParser();
        if (!MagicRegexValidator.Validate(diagnosticSink, pattern))
        {
            return false;
        }

        // regcomp() reads a NUL-terminated C string, stopping at the first 0x00 byte.
        int nulIndex = pattern.IndexOf((byte)0);
        if (nulIndex >= 0)
        {
            pattern = pattern[..nulIndex];
        }

        var ereParser = new EreParser(pattern, ignoreCase);
        if (!ereParser.TryParse(out AstNode? root) || root is null)
        {
            return false;
        }

        var builder = new NfaBuilder();
        if (!builder.TryCompile(root, out Instruction[]? instructions, out int startState) || instructions is null)
        {
            return false;
        }

        compiled = new PosixRegex(instructions, startState, RequiresLineStart(root), CreatePrefilter(pattern, ignoreCase));
        return true;
    }

    // A sufficient condition on the parsed ERE, not a test for '^' in its spelling.
    // An optional anchored branch proves nothing about a match that bypasses it.
    private static bool RequiresLineStart(AstNode node) => node.Kind switch
    {
        AstKind.Bol => true,
        AstKind.Sequence => RequiresLineStart(node.Children![0]),
        AstKind.Alternation => node.Children!.TrueForAll(RequiresLineStart),
        AstKind.Repeat => node.MinRepeat > 0 && RequiresLineStart(node.Child!),
        _ => false,
    };

    /// <summary>
    /// Executes the compiled POSIX ERE against <paramref name="input"/> (stopping at the first
    /// NUL byte just like C <c>regexec</c>) and returns the leftmost-longest match span
    /// <c>(matchStart, matchLength)</c>.
    /// Mirrors <c>file_regexec(ms, rx, search, 1, &amp;pmatch, 0)</c> (<c>src/funcs.c:780-804</c>).
    /// </summary>
    /// <param name="input">Search window bytes (already truncated to the search slice).</param>
    /// <param name="matchStart"><c>pmatch[0].rm_so</c> when matched; otherwise 0.</param>
    /// <param name="matchLength"><c>pmatch[0].rm_eo - pmatch[0].rm_so</c> when matched; otherwise 0.</param>
    /// <returns><see langword="true"/> if the pattern matched (<c>rc == 0</c>); <see langword="false"/> for <c>REG_NOMATCH</c>.</returns>
    public bool TryMatch(ReadOnlySpan<byte> input, out int matchStart, out int matchLength)
    {
        // regexec() operates on a NUL-terminated C string.
        int nul = input.IndexOf((byte)0);
        if (nul >= 0)
        {
            input = input[..nul];
        }

        // Don't construct a symbolic Regex for a one-off rule. On reuse, a miss in the
        // same regular language is conclusive; a hit (even a zero-length one) is not
        // an offset. Let the byte automaton determine the exact span on the original input.
        if (_prefilter is not null && (_prefilter.IsValueCreated || Interlocked.Exchange(ref _visited, 1) != 0) &&
            _prefilter.Value is { } filter && !MayMatch(filter, input))
        {
            matchStart = matchLength = 0;
            return false;
        }

        int n = input.Length;
        int stateCount = _instructions.Length;

        // currentStart[pc] holds the earliest match start offset `so` that can reach state `pc`
        // at the current input position, or int.MaxValue when state `pc` is inactive.
        int[] currentStart = new int[stateCount];
        int[] nextStart = new int[stateCount];
        int[] currentList = new int[stateCount];
        int[] nextList = new int[stateCount];
        int[] closureStack = new int[stateCount * 2 + 4];

        Array.Fill(currentStart, int.MaxValue);
        Array.Fill(nextStart, int.MaxValue);
        int currentCount = 0;

        int bestSo = -1;
        int bestEo = -1;

        for (int pos = 0; pos <= n; pos++)
        {
            // Spawn a new candidate match starting at `pos` only while no earlier start
            // offset has already produced a complete match. Once bestSo != -1, any match
            // starting at pos > bestSo would lose to bestSo under the leftmost rule.
            if (bestSo == -1 && (!_lineStartOnly || pos == 0 || input[pos - 1] == (byte)'\n'))
            {
                if (currentCount == 0 && _firstBytes is not null)
                {
                    // No earlier candidate needs these intervening bytes. Search only
                    // within the already NUL-truncated window; EOF cannot consume.
                    int offset = input[pos..].IndexOfAny(_firstBytes);
                    if (offset < 0) { break; }
                    pos += offset;
                }
                AddState(
                    _startState,
                    pos,
                    pos,
                    input,
                    currentStart,
                    currentList,
                    ref currentCount,
                    closureStack);
            }

            // Record any match reaching the accepting state at `pos`.
            // Match state is always emitted last (_instructions[stateCount - 1]).
            int matchState = stateCount - 1;
            int candSo = currentStart[matchState];
            if (candSo != int.MaxValue)
            {
                if (bestSo == -1 || candSo < bestSo || (candSo == bestSo && pos > bestEo))
                {
                    bestSo = candSo;
                    bestEo = pos;
                }
            }

            if (pos == n)
            {
                break;
            }

            byte b = input[pos];
            int nextCount = 0;

            for (int i = 0; i < currentCount; i++)
            {
                int pc = currentList[i];
                int so = currentStart[pc];
                currentStart[pc] = int.MaxValue;

                if (bestSo != -1 && so > bestSo)
                {
                    continue;
                }

                ref readonly Instruction inst = ref _instructions[pc];
                switch (inst.Op)
                {
                    case OpCode.Byte:
                        if (b == inst.ByteValue)
                        {
                            AddState(inst.Out1, so, pos + 1, input, nextStart, nextList, ref nextCount, closureStack);
                        }

                        break;

                    case OpCode.Class:
                        if (inst.CharClass!.Contains(b))
                        {
                            AddState(inst.Out1, so, pos + 1, input, nextStart, nextList, ref nextCount, closureStack);
                        }

                        break;

                    case OpCode.AnyNotNewline:
                        if (b != (byte)'\n')
                        {
                            AddState(inst.Out1, so, pos + 1, input, nextStart, nextList, ref nextCount, closureStack);
                        }

                        break;
                }
            }

            (currentStart, nextStart) = (nextStart, currentStart);
            (currentList, nextList) = (nextList, currentList);
            currentCount = nextCount;

            // Early exit: if we already found the leftmost match and no active NFA thread
            // with so <= bestSo remains alive, bestEo cannot grow further.
            if (currentCount == 0)
            {
                if (bestSo != -1) { break; }
                // No in-flight match can consume these bytes. For a line-anchored
                // expression the next possible seed is just after LF, including EOF
                // after a trailing LF. The for-loop advances past the LF itself.
                if (_lineStartOnly && b != (byte)'\n')
                {
                    int lf = input[(pos + 1)..].IndexOf((byte)'\n');
                    if (lf < 0) { break; }
                    pos += lf + 1;
                }
            }
        }

        if (bestSo < 0)
        {
            matchStart = 0;
            matchLength = 0;
            return false;
        }

        matchStart = bestSo;
        matchLength = bestEo - bestSo;
        return true;
    }

    private void AddState(
        int startPc,
        int so,
        int pos,
        ReadOnlySpan<byte> input,
        int[] stateStart,
        int[] activeList,
        ref int activeCount,
        int[] stack)
    {
        int sp = 0;
        stack[sp++] = startPc;

        while (sp > 0)
        {
            int pc = stack[--sp];
            int prevSo = stateStart[pc];
            if (prevSo <= so)
            {
                continue;
            }

            if (prevSo == int.MaxValue)
            {
                activeList[activeCount++] = pc;
            }

            stateStart[pc] = so;

            ref readonly Instruction inst = ref _instructions[pc];
            switch (inst.Op)
            {
                case OpCode.Jump:
                    stack[sp++] = inst.Out1;
                    break;

                case OpCode.Split:
                    stack[sp++] = inst.Out2;
                    stack[sp++] = inst.Out1;
                    break;

                case OpCode.Bol:
                    // REG_NEWLINE: '^' matches at start of string or right after '\n'.
                    if (pos == 0 || input[pos - 1] == (byte)'\n')
                    {
                        stack[sp++] = inst.Out1;
                    }

                    break;

                case OpCode.Eol:
                    // REG_NEWLINE: '$' matches at end of string or right before '\n'.
                    if (pos == input.Length || input[pos] == (byte)'\n')
                    {
                        stack[sp++] = inst.Out1;
                    }

                    break;
            }
        }
    }

    private enum OpCode : byte
    {
        Byte,
        Class,
        AnyNotNewline,
        Bol,
        Eol,
        Jump,
        Split,
        Match,
    }

    private readonly struct Instruction
    {
        public Instruction(OpCode op, byte byteValue = 0, ByteSet256? charClass = null, int out1 = 0, int out2 = 0)
        {
            Op = op;
            ByteValue = byteValue;
            CharClass = charClass;
            Out1 = out1;
            Out2 = out2;
        }

        public OpCode Op { get; }
        public byte ByteValue { get; }
        public ByteSet256? CharClass { get; }
        public int Out1 { get; init; }
        public int Out2 { get; init; }
    }

    private sealed class ByteSet256
    {
        private readonly ulong _w0;
        private readonly ulong _w1;
        private readonly ulong _w2;
        private readonly ulong _w3;

        public ByteSet256(ulong w0, ulong w1, ulong w2, ulong w3)
        {
            _w0 = w0;
            _w1 = w1;
            _w2 = w2;
            _w3 = w3;
        }

        // Constructed once per regex with a leading class, never in TryMatch.
        public SearchValues<byte> CreateSearchValues()
        {
            Span<byte> members = stackalloc byte[256];
            int count = 0;
            for (int i = 0; i < 256; i++)
            {
                if (Contains((byte)i)) { members[count++] = (byte)i; }
            }
            return SearchValues.Create(members[..count]);
        }

        public bool Contains(byte b)
        {
            int bucket = b >> 6;
            ulong mask = 1UL << (b & 63);
            return bucket switch
            {
                0 => (_w0 & mask) != 0,
                1 => (_w1 & mask) != 0,
                2 => (_w2 & mask) != 0,
                _ => (_w3 & mask) != 0,
            };
        }
    }

    private enum AstKind : byte
    {
        Empty,
        Literal,
        Class,
        AnyNotNewline,
        Bol,
        Eol,
        Sequence,
        Alternation,
        Repeat,
    }

    private sealed class AstNode
    {
        public AstKind Kind { get; init; }
        public byte Literal { get; init; }
        public ByteSet256? CharClass { get; init; }
        public List<AstNode>? Children { get; init; }
        public AstNode? Child { get; init; }
        public int MinRepeat { get; init; }
        public int MaxRepeat { get; init; } // -1 means unbounded
    }

    private ref struct EreParser
    {
        private readonly ReadOnlySpan<byte> _pattern;
        private readonly bool _ignoreCase;
        private int _pos;

        public EreParser(ReadOnlySpan<byte> pattern, bool ignoreCase)
        {
            _pattern = pattern;
            _ignoreCase = ignoreCase;
            _pos = 0;
        }

        public bool TryParse(out AstNode? node)
        {
            if (!TryParseAlternation(inGroup: false, out node))
            {
                return false;
            }

            return _pos == _pattern.Length;
        }

        private bool TryParseAlternation(bool inGroup, out AstNode? node)
        {
            if (!TryParseSequence(inGroup, out AstNode? first) || first is null)
            {
                node = null;
                return false;
            }

            List<AstNode>? branches = null;
            while (_pos < _pattern.Length && _pattern[_pos] == (byte)'|')
            {
                _pos++;
                if (!TryParseSequence(inGroup, out AstNode? next) || next is null)
                {
                    node = null;
                    return false;
                }

                branches ??= [first];
                branches.Add(next);
            }

            node = branches is null
                ? first
                : new AstNode { Kind = AstKind.Alternation, Children = branches };
            return true;
        }

        private bool TryParseSequence(bool inGroup, out AstNode? node)
        {
            var items = new List<AstNode>();
            while (_pos < _pattern.Length)
            {
                byte c = _pattern[_pos];
                if (c == (byte)'|' || (inGroup && c == (byte)')'))
                {
                    break;
                }

                if (c == (byte)')' && !inGroup)
                {
                    node = null;
                    return false;
                }

                if (!TryParseAtom(out AstNode? atom) || atom is null)
                {
                    node = null;
                    return false;
                }

                while (_pos < _pattern.Length && _pattern[_pos] is (byte)'*' or (byte)'+' or (byte)'?' or (byte)'{')
                {
                    byte q = _pattern[_pos];
                    if (q == (byte)'*')
                    {
                        _pos++;
                        atom = new AstNode { Kind = AstKind.Repeat, Child = atom, MinRepeat = 0, MaxRepeat = -1 };
                    }
                    else if (q == (byte)'+')
                    {
                        _pos++;
                        atom = new AstNode { Kind = AstKind.Repeat, Child = atom, MinRepeat = 1, MaxRepeat = -1 };
                    }
                    else if (q == (byte)'?')
                    {
                        _pos++;
                        atom = new AstNode { Kind = AstKind.Repeat, Child = atom, MinRepeat = 0, MaxRepeat = 1 };
                    }
                    else
                    {
                        if (TryParseBraceQuantifier(atom, out AstNode? repeated, out bool syntaxError) && repeated is not null)
                        {
                            atom = repeated;
                        }
                        else if (syntaxError)
                        {
                            node = null;
                            return false;
                        }
                        else
                        {
                            // glibc regcomp treats `{,2}` or `{foo}` (not starting with a digit
                            // or `}`) as a literal `{` character rather than a quantifier.
                            break;
                        }
                    }
                }

                items.Add(atom);
            }

            if (items.Count == 0)
            {
                node = new AstNode { Kind = AstKind.Empty };
                return true;
            }

            node = items.Count == 1
                ? items[0]
                : new AstNode { Kind = AstKind.Sequence, Children = items };
            return true;
        }

        private bool TryParseAtom(out AstNode? node)
        {
            byte c = _pattern[_pos];
            switch (c)
            {
                case (byte)'(':
                    _pos++;
                    if (!TryParseAlternation(inGroup: true, out AstNode? inner) || inner is null)
                    {
                        node = null;
                        return false;
                    }

                    if (_pos >= _pattern.Length || _pattern[_pos] != (byte)')')
                    {
                        node = null;
                        return false;
                    }

                    _pos++;
                    node = inner;
                    return true;

                case (byte)'[':
                    return TryParseBracket(out node);

                case (byte)'.':
                    _pos++;
                    node = new AstNode { Kind = AstKind.AnyNotNewline };
                    return true;

                case (byte)'^':
                    _pos++;
                    node = new AstNode { Kind = AstKind.Bol };
                    return true;

                case (byte)'$':
                    _pos++;
                    node = new AstNode { Kind = AstKind.Eol };
                    return true;

                case (byte)'\\':
                    _pos++;
                    if (_pos >= _pattern.Length)
                    {
                        node = null;
                        return false;
                    }

                    byte escaped = _pattern[_pos++];
                    node = MakeLiteral(escaped);
                    return true;

                case (byte)'*':
                case (byte)'+':
                case (byte)'?':
                    node = null;
                    return false;

                case (byte)'{':
                    // A `{` followed by `}` or a digit without a preceding atom is REG_BADRPT/REG_BADBR;
                    // otherwise (e.g. `{,2}` or `{abc}`) glibc ERE treats `{` as a literal byte.
                    if (_pos + 1 >= _pattern.Length ||
                        _pattern[_pos + 1] == (byte)'}' ||
                        _pattern[_pos + 1] is >= (byte)'0' and <= (byte)'9')
                    {
                        node = null;
                        return false;
                    }

                    _pos++;
                    node = MakeLiteral((byte)'{');
                    return true;

                default:
                    _pos++;
                    node = MakeLiteral(c);
                    return true;
            }
        }

        private bool TryParseBraceQuantifier(AstNode atom, out AstNode? result, out bool syntaxError)
        {
            result = null;
            syntaxError = false;
            int p = _pos + 1; // skip '{'
            if (p >= _pattern.Length)
            {
                syntaxError = true;
                return false;
            }

            // In glibc POSIX ERE (`regcomp` with REG_EXTENDED):
            // - `{}` is REG_BADBR (syntax error).
            // - `{` followed by anything other than a digit (e.g. `{,2}` or `{abc}`) is
            //   NOT an interval expression; `{` is parsed as a literal byte.
            // - Once `{` is followed by at least one digit, it MUST close as `{m}`,
            //   `{m,}`, or `{m,n}` with 0 <= m <= n <= RE_DUP_MAX; otherwise REG_BADBR/REG_EBRACE.
            if (_pattern[p] == (byte)'}')
            {
                syntaxError = true;
                return false;
            }

            if (_pattern[p] is < (byte)'0' or > (byte)'9')
            {
                return false;
            }

            syntaxError = true;
            int minVal = 0;
            while (p < _pattern.Length && _pattern[p] is >= (byte)'0' and <= (byte)'9')
            {
                minVal = (minVal * 10) + (_pattern[p] - (byte)'0');
                p++;
                if (minVal > 1000)
                {
                    return false;
                }
            }

            if (p < _pattern.Length && _pattern[p] == (byte)'}')
            {
                syntaxError = false;
                _pos = p + 1;
                result = new AstNode { Kind = AstKind.Repeat, Child = atom, MinRepeat = minVal, MaxRepeat = minVal };
                return true;
            }

            if (p < _pattern.Length && _pattern[p] == (byte)',')
            {
                p++;
                int nStart = p;
                int maxVal = 0;
                while (p < _pattern.Length && _pattern[p] is >= (byte)'0' and <= (byte)'9')
                {
                    maxVal = (maxVal * 10) + (_pattern[p] - (byte)'0');
                    p++;
                    if (maxVal > 1000)
                    {
                        return false;
                    }
                }

                bool hasMax = p > nStart;
                if (p < _pattern.Length && _pattern[p] == (byte)'}')
                {
                    int hi = hasMax ? maxVal : -1;
                    if (hi != -1 && hi < minVal)
                    {
                        return false;
                    }

                    syntaxError = false;
                    _pos = p + 1;
                    result = new AstNode { Kind = AstKind.Repeat, Child = atom, MinRepeat = minVal, MaxRepeat = hi };
                    return true;
                }
            }

            return false;
        }

        private bool TryParseBracket(out AstNode? node)
        {
            node = null;
            _pos++; // skip '['
            if (_pos >= _pattern.Length)
            {
                return false;
            }

            bool negated = false;
            if (_pattern[_pos] == (byte)'^')
            {
                negated = true;
                _pos++;
            }

            Span<ulong> bits = stackalloc ulong[4];
            bits.Clear();

            bool first = true;
            int prevByte = -1;

            while (_pos < _pattern.Length)
            {
                byte c = _pattern[_pos];
                if (c == (byte)']' && !first)
                {
                    _pos++;
                    if (negated)
                    {
                        bits[0] = ~bits[0];
                        bits[1] = ~bits[1];
                        bits[2] = ~bits[2];
                        bits[3] = ~bits[3];

                        // Under REG_NEWLINE, negated bracket expressions never match '\n',
                        // and regexec C strings never match the terminating '\0'.
                        ClearBit(bits, 0);
                        ClearBit(bits, (byte)'\n');
                    }
                    else
                    {
                        ClearBit(bits, 0);
                    }

                    node = new AstNode
                    {
                        Kind = AstKind.Class,
                        CharClass = new ByteSet256(bits[0], bits[1], bits[2], bits[3]),
                    };
                    return true;
                }

                first = false;

                // Check POSIX bracket expressions [:class:], [.coll.], [=equiv=].
                if (c == (byte)'[' && _pos + 1 < _pattern.Length &&
                    _pattern[_pos + 1] is (byte)':' or (byte)'.' or (byte)'=')
                {
                    byte delim = _pattern[_pos + 1];
                    int close = FindBracketSubTokenEnd(_pattern, _pos + 2, delim);
                    if (close >= 0)
                    {
                        if (delim != (byte)':')
                        {
                            // Collating symbols and equivalence classes are unsupported/invalid here.
                            return false;
                        }

                        ReadOnlySpan<byte> className = _pattern.Slice(_pos + 2, close - (_pos + 2));
                        if (!AddPosixClass(bits, className, _ignoreCase))
                        {
                            return false;
                        }

                        prevByte = -1;
                        _pos = close + 2;
                        continue;
                    }
                }

                // Character range a-z when '-' is preceded by a single character and not followed by ']'.
                if (c == (byte)'-' && prevByte >= 0 && _pos + 1 < _pattern.Length && _pattern[_pos + 1] != (byte)']')
                {
                    _pos++;
                    if (_pattern[_pos] == (byte)'[' && _pos + 1 < _pattern.Length &&
                        _pattern[_pos + 1] is (byte)':' or (byte)'.' or (byte)'=')
                    {
                        return false;
                    }

                    byte endByte = _pattern[_pos++];
                    if (prevByte > endByte)
                    {
                        return false;
                    }

                    for (int b = prevByte; b <= endByte; b++)
                    {
                        AddChar(bits, (byte)b, _ignoreCase);
                    }

                    prevByte = -1;
                    continue;
                }

                AddChar(bits, c, _ignoreCase);
                prevByte = c;
                _pos++;
            }

            return false;
        }

        private AstNode MakeLiteral(byte b)
        {
            if (_ignoreCase && IsAsciiLetter(b))
            {
                Span<ulong> bits = stackalloc ulong[4];
                bits.Clear();
                AddChar(bits, b, ignoreCase: true);
                return new AstNode
                {
                    Kind = AstKind.Class,
                    CharClass = new ByteSet256(bits[0], bits[1], bits[2], bits[3]),
                };
            }

            return new AstNode { Kind = AstKind.Literal, Literal = b };
        }

        private static int FindBracketSubTokenEnd(ReadOnlySpan<byte> span, int start, byte delim)
        {
            for (int i = start; i + 1 < span.Length; i++)
            {
                if (span[i] == delim && span[i + 1] == (byte)']')
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool AddPosixClass(Span<ulong> bits, ReadOnlySpan<byte> name, bool ignoreCase)
        {
            if (name.SequenceEqual("alnum"u8))
            {
                AddRange(bits, (byte)'0', (byte)'9', ignoreCase: false);
                AddRange(bits, (byte)'A', (byte)'Z', ignoreCase: false);
                AddRange(bits, (byte)'a', (byte)'z', ignoreCase: false);
                return true;
            }

            if (name.SequenceEqual("alpha"u8))
            {
                AddRange(bits, (byte)'A', (byte)'Z', ignoreCase: false);
                AddRange(bits, (byte)'a', (byte)'z', ignoreCase: false);
                return true;
            }

            if (name.SequenceEqual("blank"u8))
            {
                SetBit(bits, (byte)' ');
                SetBit(bits, (byte)'\t');
                return true;
            }

            if (name.SequenceEqual("cntrl"u8))
            {
                AddRange(bits, 1, 0x1F, ignoreCase: false);
                SetBit(bits, 0x7F);
                return true;
            }

            if (name.SequenceEqual("digit"u8))
            {
                AddRange(bits, (byte)'0', (byte)'9', ignoreCase: false);
                return true;
            }

            if (name.SequenceEqual("graph"u8))
            {
                AddRange(bits, 0x21, 0x7E, ignoreCase: false);
                return true;
            }

            if (name.SequenceEqual("lower"u8))
            {
                AddRange(bits, (byte)'a', (byte)'z', ignoreCase);
                return true;
            }

            if (name.SequenceEqual("print"u8))
            {
                AddRange(bits, 0x20, 0x7E, ignoreCase: false);
                return true;
            }

            if (name.SequenceEqual("punct"u8))
            {
                for (int b = 0x21; b <= 0x7E; b++)
                {
                    if (!IsAsciiDigitOrLetter((byte)b))
                    {
                        SetBit(bits, (byte)b);
                    }
                }

                return true;
            }

            if (name.SequenceEqual("space"u8))
            {
                SetBit(bits, (byte)' ');
                SetBit(bits, (byte)'\t');
                SetBit(bits, (byte)'\n');
                SetBit(bits, (byte)'\v');
                SetBit(bits, (byte)'\f');
                SetBit(bits, (byte)'\r');
                return true;
            }

            if (name.SequenceEqual("upper"u8))
            {
                AddRange(bits, (byte)'A', (byte)'Z', ignoreCase);
                return true;
            }

            if (name.SequenceEqual("xdigit"u8))
            {
                AddRange(bits, (byte)'0', (byte)'9', ignoreCase: false);
                AddRange(bits, (byte)'A', (byte)'F', ignoreCase: false);
                AddRange(bits, (byte)'a', (byte)'f', ignoreCase: false);
                return true;
            }

            return false;
        }

        private static void AddRange(Span<ulong> bits, byte start, byte end, bool ignoreCase)
        {
            for (int b = start; b <= end; b++)
            {
                AddChar(bits, (byte)b, ignoreCase);
            }
        }

        private static void AddChar(Span<ulong> bits, byte b, bool ignoreCase)
        {
            SetBit(bits, b);
            if (ignoreCase)
            {
                if (b is >= (byte)'A' and <= (byte)'Z')
                {
                    SetBit(bits, (byte)(b + 32));
                }
                else if (b is >= (byte)'a' and <= (byte)'z')
                {
                    SetBit(bits, (byte)(b - 32));
                }
            }
        }

        private static void SetBit(Span<ulong> bits, byte b) =>
            bits[b >> 6] |= 1UL << (b & 63);

        private static void ClearBit(Span<ulong> bits, byte b) =>
            bits[b >> 6] &= ~(1UL << (b & 63));

        private static bool IsAsciiLetter(byte b) =>
            b is (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z');

        private static bool IsAsciiDigitOrLetter(byte b) =>
            b is (>= (byte)'0' and <= (byte)'9') or (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z');
    }

    private sealed class NfaBuilder
    {
        private const int MaxInstructions = 16_384;
        private readonly List<Instruction> _instructions = [];

        private readonly record struct PatchTarget(int Index, bool IsSecond);

        private readonly record struct Fragment(int Start, List<PatchTarget> Out);

        public bool TryCompile(AstNode root, out Instruction[]? instructions, out int startState)
        {
            if (!TryBuild(root, out Fragment frag))
            {
                instructions = null;
                startState = 0;
                return false;
            }

            int matchIdx = Emit(new Instruction(OpCode.Match));
            Patch(frag.Out, matchIdx);
            instructions = _instructions.ToArray();
            startState = frag.Start;
            return true;
        }

        private bool TryBuild(AstNode node, out Fragment frag)
        {
            if (_instructions.Count > MaxInstructions)
            {
                frag = default;
                return false;
            }

            switch (node.Kind)
            {
                case AstKind.Empty:
                {
                    int idx = Emit(new Instruction(OpCode.Jump));
                    frag = new Fragment(idx, [new PatchTarget(idx, IsSecond: false)]);
                    return true;
                }

                case AstKind.Literal:
                {
                    int idx = Emit(new Instruction(OpCode.Byte, byteValue: node.Literal));
                    frag = new Fragment(idx, [new PatchTarget(idx, IsSecond: false)]);
                    return true;
                }

                case AstKind.Class:
                {
                    int idx = Emit(new Instruction(OpCode.Class, charClass: node.CharClass));
                    frag = new Fragment(idx, [new PatchTarget(idx, IsSecond: false)]);
                    return true;
                }

                case AstKind.AnyNotNewline:
                {
                    int idx = Emit(new Instruction(OpCode.AnyNotNewline));
                    frag = new Fragment(idx, [new PatchTarget(idx, IsSecond: false)]);
                    return true;
                }

                case AstKind.Bol:
                {
                    int idx = Emit(new Instruction(OpCode.Bol));
                    frag = new Fragment(idx, [new PatchTarget(idx, IsSecond: false)]);
                    return true;
                }

                case AstKind.Eol:
                {
                    int idx = Emit(new Instruction(OpCode.Eol));
                    frag = new Fragment(idx, [new PatchTarget(idx, IsSecond: false)]);
                    return true;
                }

                case AstKind.Sequence:
                {
                    List<AstNode> items = node.Children!;
                    if (!TryBuild(items[0], out Fragment current))
                    {
                        frag = default;
                        return false;
                    }

                    for (int i = 1; i < items.Count; i++)
                    {
                        if (!TryBuild(items[i], out Fragment next))
                        {
                            frag = default;
                            return false;
                        }

                        Patch(current.Out, next.Start);
                        current = new Fragment(current.Start, next.Out);
                    }

                    frag = current;
                    return true;
                }

                case AstKind.Alternation:
                {
                    List<AstNode> branches = node.Children!;
                    if (!TryBuild(branches[0], out Fragment acc))
                    {
                        frag = default;
                        return false;
                    }

                    var combinedOut = new List<PatchTarget>(acc.Out);
                    int start = acc.Start;
                    for (int i = 1; i < branches.Count; i++)
                    {
                        if (!TryBuild(branches[i], out Fragment branch))
                        {
                            frag = default;
                            return false;
                        }

                        int split = Emit(new Instruction(OpCode.Split, out1: start, out2: branch.Start));
                        start = split;
                        combinedOut.AddRange(branch.Out);
                    }

                    frag = new Fragment(start, combinedOut);
                    return true;
                }

                case AstKind.Repeat:
                    return TryBuildRepeat(node.Child!, node.MinRepeat, node.MaxRepeat, out frag);

                default:
                    frag = default;
                    return false;
            }
        }

        private bool TryBuildRepeat(AstNode sub, int minRepeat, int maxRepeat, out Fragment frag)
        {
            if (maxRepeat == 0)
            {
                int idx = Emit(new Instruction(OpCode.Jump));
                frag = new Fragment(idx, [new PatchTarget(idx, IsSecond: false)]);
                return true;
            }

            Fragment prefix = default;
            bool hasPrefix = false;
            for (int i = 0; i < minRepeat; i++)
            {
                if (!TryBuild(sub, out Fragment copy))
                {
                    frag = default;
                    return false;
                }

                if (!hasPrefix)
                {
                    prefix = copy;
                    hasPrefix = true;
                }
                else
                {
                    Patch(prefix.Out, copy.Start);
                    prefix = new Fragment(prefix.Start, copy.Out);
                }
            }

            if (maxRepeat < 0)
            {
                // Unbounded tail: star(sub)
                if (!TryBuild(sub, out Fragment body))
                {
                    frag = default;
                    return false;
                }

                int split = Emit(new Instruction(OpCode.Split, out1: body.Start, out2: 0));
                Patch(body.Out, split);

                if (hasPrefix)
                {
                    Patch(prefix.Out, split);
                    frag = new Fragment(prefix.Start, [new PatchTarget(split, IsSecond: true)]);
                }
                else
                {
                    frag = new Fragment(split, [new PatchTarget(split, IsSecond: true)]);
                }

                return true;
            }

            int optionalCopies = maxRepeat - minRepeat;
            if (optionalCopies == 0)
            {
                frag = prefix;
                return true;
            }

            List<PatchTarget> currentOut = hasPrefix ? prefix.Out : [];
            int firstStart = hasPrefix ? prefix.Start : -1;

            for (int i = 0; i < optionalCopies; i++)
            {
                if (!TryBuild(sub, out Fragment opt))
                {
                    frag = default;
                    return false;
                }

                int split = Emit(new Instruction(OpCode.Split, out1: opt.Start, out2: 0));
                if (firstStart < 0)
                {
                    firstStart = split;
                }
                else
                {
                    Patch(currentOut, split);
                }

                var nextOut = new List<PatchTarget>(opt.Out.Count + 1);
                nextOut.AddRange(opt.Out);
                nextOut.Add(new PatchTarget(split, IsSecond: true));
                currentOut = nextOut;
            }

            frag = new Fragment(firstStart, currentOut);
            return true;
        }

        private int Emit(Instruction inst)
        {
            int idx = _instructions.Count;
            _instructions.Add(inst);
            return idx;
        }

        private void Patch(List<PatchTarget> targets, int destination)
        {
            foreach (PatchTarget target in targets)
            {
                Instruction old = _instructions[target.Index];
                _instructions[target.Index] = target.IsSecond
                    ? old with { Out2 = destination }
                    : old with { Out1 = destination };
            }
        }
    }
}
