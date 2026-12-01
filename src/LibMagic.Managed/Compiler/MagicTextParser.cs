// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of load_1() (src/apprentice.c:1326-1454). Line numbers in comments refer to
// src/apprentice.c at tag FILE5_48.
//
// The port has no MAGIC_CHECK flag: apprentice_load() always sets it before parsing
// (src/apprentice.c:1544), so every check is active, exactly as in a normal `file`
// build. The magic database is always parsed from text here, so `action` is
// FILE_COMPILE everywhere; that matters only for getstr()'s warning flag, which
// getvalue() derives from it (src/apprentice.c:2900).

using System.Globalization;
using System.Text;

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Port of <c>load_1()</c> (src/apprentice.c:1326-1454): read one magic file line by
/// line, skip blanks and comments, dispatch <c>!:</c> directives and hand rule lines
/// to <see cref="MagicRuleLineParser"/>.
/// </summary>
internal sealed class MagicTextParser
{
    // FILE_MAGWARN_MAX (src/file.h:610).
    private const int MaxWarnings = 64;

    private readonly List<MagicRule> _rules = [];
    private readonly List<(int Start, int Count)> _entries = [];
    private readonly List<MagicCompileDiagnostic> _diagnostics = [];

    // ms->c.li[].last_cond (src/funcs.c:652-658). Upstream sizes this lazily through
    // file_check_mem(); a list does the same job.
    private readonly List<RuleCondition> _lastCondition = [];

    // ms->magwarn (src/print.c:276).
    private int _warningCount;

    private string _fileName = string.Empty;
    private uint _lineNumber;

    /// <summary>Gets the parsed rules in file order (one per accepted rule line).</summary>
    public IReadOnlyList<MagicRule> Rules => _rules;

    /// <summary>Gets the entry boundaries: one (start, count) pair per stored entry.</summary>
    public IReadOnlyList<(int Start, int Count)> Entries => _entries;

    /// <summary>
    /// Applies the post-load work of <c>apprentice_load()</c> (src/apprentice.c:1604-1624):
    /// classify every entry root for <c>BINTEST</c>/<c>TEXTTEST</c> (<c>set_text_binary()</c>),
    /// <c>qsort()</c> the regular and the <c>FILE_NAME</c> entries separately
    /// (<c>apprentice_sort()</c>), and report a level 0 <c>default</c> that did not sort
    /// last (<c>set_last_default()</c>).
    /// </summary>
    internal void PrepareEntries()
    {
        MagicStrengthCalculator.Process(_rules, _entries);
        MagicRule? ruleAfterDefault = MagicStrengthCalculator.FindDefaultNotLast(_rules, _entries);
        if (ruleAfterDefault is not null)
        {
            _lineNumber = ruleAfterDefault.LineNumber;
            Warn("level 0 \"default\" did not sort last");
        }
    }

    /// <summary>Gets every diagnostic in source order.</summary>
    public IReadOnlyList<MagicCompileDiagnostic> Diagnostics => _diagnostics;

    /// <summary>Gets the number of fatal errors recorded (<c>*errs</c> in load_1()).</summary>
    public int ErrorCount { get; private set; }

    /// <summary>Gets the number of accepted rule lines.</summary>
    public int RuleLineCount { get; private set; }

    /// <summary>Gets the number of <c>!:</c> directive lines seen, accepted or rejected.</summary>
    public int DirectiveLineCount { get; private set; }

    /// <summary>Gets the number of <c>file_magwarn()</c> calls (<c>ms-&gt;magwarn</c>).</summary>
    public int WarningCount => _warningCount;

    /// <summary>Gets the magic file name currently being read (<c>ms-&gt;file</c>).</summary>
    public string FileName => _fileName;

    /// <summary>Gets the current physical line number (<c>ms-&gt;line</c>).</summary>
    public uint LineNumber => _lineNumber;

    // static uint32_t last_cont_level (src/apprentice.c:2042-2044) is shared by every
    // parse() call, so it lives here and is reset when a file starts (apprentice_load()
    // parses one file per call into the same process, and the static only guards
    // file_check_mem() sizing).
    internal uint LastContLevel { get; set; }

    // file_magerror() (src/funcs.c:246-254): "line N:" prefix.
    internal void Error(string message) => AddDiagnostic(MagicDiagnosticSeverity.Error, message);

    // file_error() (src/funcs.c:233-241): no line prefix.
    internal void ErrorNoLine(string message) => AddDiagnostic(MagicDiagnosticSeverity.Error, message);

    // file_magwarn() (src/print.c:273-297): the 64th call prints the two suppression
    // lines and nothing else is printed after that.
    internal void Warn(string message)
    {
        _warningCount++;
        if (_warningCount == MaxWarnings)
        {
            AddDiagnostic(MagicDiagnosticSeverity.Warning,
                string.Create(CultureInfo.InvariantCulture, $"Maximum number of warnings ({MaxWarnings}) exceeded."));
            AddDiagnostic(MagicDiagnosticSeverity.Warning, "Additional warnings are suppressed.");
            return;
        }

        if (_warningCount > MaxWarnings)
        {
            return;
        }

        AddDiagnostic(MagicDiagnosticSeverity.Warning, message);
    }

    private void AddDiagnostic(MagicDiagnosticSeverity severity, string message) =>
        _diagnostics.Add(new MagicCompileDiagnostic(severity, message, _fileName, _lineNumber));

    // (*errs)++ in load_1(); separate from Error() because upstream also counts
    // failures that print through file_magwarn() only.
    internal void CountError() => ErrorCount++;

    // check_cond()'s ms->c.li[level].last_cond access (src/apprentice.c:1851-1891).
    internal RuleCondition GetLastCondition(uint level) =>
        level < (uint)_lastCondition.Count ? _lastCondition[(int)level] : RuleCondition.None;

    // file_check_mem() (src/funcs.c:640-660): grow the array and reset the entries it
    // added. Existing entries keep their value.
    internal void ResetConditions(uint level)
    {
        while (_lastCondition.Count <= level)
        {
            _lastCondition.Add(RuleCondition.None);
        }
    }

    internal void SetLastCondition(uint level, RuleCondition condition)
    {
        while (_lastCondition.Count <= level)
        {
            _lastCondition.Add(RuleCondition.None);
        }

        _lastCondition[(int)level] = condition;
    }

    /// <summary>
    /// Parses one magic(5) file. Upstream reads it with <c>getline()</c>, so a final
    /// line without a newline is still a line and the newline itself is stripped
    /// (src/apprentice.c:1351-1362).
    /// </summary>
    /// <param name="fileName">The file name reported in diagnostics (<c>ms-&gt;file</c>).</param>
    /// <param name="contents">The file bytes.</param>
    public void ParseFile(string fileName, ReadOnlySpan<byte> contents)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        _fileName = fileName;
        LastContLevel = 0;

        var pending = new PendingEntry();
        uint lineno = 0; // load_1()'s lineno counts lines that ended with a newline
        _lineNumber = 1;

        int offset = 0;
        while (offset < contents.Length)
        {
            // if (ms->magwarn >= ms->magwarn_max) break; (src/apprentice.c:1349-1350)
            if (_warningCount >= MaxWarnings)
            {
                break;
            }

            int newline = contents[offset..].IndexOf((byte)'\n');
            int length = newline < 0 ? contents.Length - offset : newline;
            bool complete = newline >= 0;
            if (complete)
            {
                lineno++;
            }

            ReadOnlySpan<byte> line = contents.Slice(offset, length);
            offset += length + (complete ? 1 : 0);
            _lineNumber = Math.Max(1, lineno);

            if (line.Length > 0)
            {
                if (line[0] == (byte)'!')
                {
                    if (line.Length > 1 && line[1] == (byte)':')
                    {
                        ParseDirective(pending, line);
                    }
                    else
                    {
                        ParseRule(pending, line, lineno);
                    }
                }
                else if (line[0] != (byte)'#' && line[0] != 0)
                {
                    ParseRule(pending, line, lineno);
                }
            }

            if (!complete)
            {
                break;
            }
        }

        // if (me.mp) addentry(ms, &me, mset); (src/apprentice.c:1448-1449)
        Flush(pending);
    }

    private void ParseRule(PendingEntry pending, ReadOnlySpan<byte> line, uint lineno)
    {
        // load_1()'s `again:` loop: a level 0 line returns 1 when an entry is open, and
        // the caller stores it and re-parses the same line as the first rule of a new
        // entry (src/apprentice.c:1418-1426).
        while (true)
        {
            int result = MagicRuleLineParser.Parse(this, pending, line, lineno);
            if (result == 1)
            {
                Flush(pending);
                continue;
            }

            if (result == 0)
            {
                RuleLineCount++;
            }
            else
            {
                CountError();
            }

            return;
        }
    }

    private void ParseDirective(PendingEntry pending, ReadOnlySpan<byte> line)
    {
        DirectiveLineCount++;

        // bang[] table (src/apprentice.c:160-177): mime, apple, ext, strength.
        (string Name, MagicDirective Directive)[] bang =
        [
            ("mime", MagicDirective.Mime),
            ("apple", MagicDirective.Apple),
            ("ext", MagicDirective.Ext),
            ("strength", MagicDirective.Strength),
        ];

        int nameLength = -1;
        MagicDirective which = default;
        foreach ((string name, MagicDirective directive) in bang)
        {
            // len - 2 > bang[i].len: the line must have at least one byte after the name.
            if (line.Length - 2 > name.Length
                && line.Slice(2, name.Length).SequenceEqual(Encoding.ASCII.GetBytes(name)))
            {
                nameLength = name.Length;
                which = directive;
                break;
            }
        }

        if (nameLength < 0)
        {
            ErrorNoLine("Unknown !: entry `" + CString(line) + "'");
            CountError();
            return;
        }

        if (!pending.HasRules)
        {
            ErrorNoLine("No current entry for :!%s type");
            CountError();
            return;
        }

        ReadOnlySpan<byte> argument = line[(2 + nameLength)..];
        if (!MagicDirectiveParser.Parse(this, pending, which, argument))
        {
            CountError();
        }
    }

    private void Flush(PendingEntry pending)
    {
        if (!pending.HasRules)
        {
            return;
        }

        _entries.Add((_rules.Count, pending.Count));
        _rules.AddRange(pending.Rules);
        pending.Clear();
    }

    internal static string CString(ReadOnlySpan<byte> bytes)
    {
        int nul = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(nul < 0 ? bytes : bytes[..nul]);
    }

    /// <summary>The <c>!:</c> directive kinds, one per bang[] row.</summary>
    internal enum MagicDirective
    {
        Mime,
        Apple,
        Ext,
        Strength,
    }

    /// <summary>
    /// Upstream <c>struct magic_entry</c> (src/apprentice.c:85-89): the rule lines of
    /// one top-level entry while a file is being read.
    /// </summary>
    internal sealed class PendingEntry
    {
        private readonly List<MagicRule> _rules = [];

        /// <summary>Gets the rules of the entry under construction (upstream <c>me.mp</c>).</summary>
        public IReadOnlyList<MagicRule> Rules => _rules;

        /// <summary>Gets the number of rules in the entry (<c>me.cont_count</c>).</summary>
        public int Count => _rules.Count;

        /// <summary>True when the entry has at least one rule (<c>me.mp != NULL</c>).</summary>
        public bool HasRules => _rules.Count > 0;

        /// <summary>Gets the most recently added rule (<c>&amp;me-&gt;mp[me-&gt;cont_count - 1]</c>).</summary>
        public MagicRule Last => _rules[^1];

        /// <summary>Gets the level 0 rule of the entry (<c>&amp;me-&gt;mp[0]</c>, used by parse_strength()).</summary>
        public MagicRule First => _rules[0];

        /// <summary>Adds one rule line to the entry (<c>me-&gt;mp[me-&gt;cont_count++]</c>).</summary>
        public void Add(MagicRule rule) => _rules.Add(rule);

        /// <summary>Empties the entry once its rules have been stored.</summary>
        public void Clear() => _rules.Clear();

        /// <summary>
        /// Removes the most recently added rule again. Upstream keeps a half-built rule
        /// on a parse error; keeping it here would put a rule with invalid fields into
        /// the database, so it is dropped and the difference is documented in the pull
        /// request.
        /// </summary>
        public void DropLast()
        {
            if (_rules.Count > 0)
            {
                _rules.RemoveAt(_rules.Count - 1);
            }
        }
    }
}
