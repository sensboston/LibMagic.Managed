// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Port of parse() (src/apprentice.c:2039-2463) and its immediate helpers
// get_cond() / check_cond() (src/apprentice.c:1823-1890), parse_indirect_modifier()
// (src/apprentice.c:1894-1912), parse_op_modifier() (src/apprentice.c:1914-1929),
// parse_string_modifier() (src/apprentice.c:1931-2032) and string_modifier_check()
// (src/apprentice.c:1740-1798). Line numbers in comments refer to src/apprentice.c
// at tag FILE5_48.
//
// The C code walks a NUL-terminated buffer with `const char *l`; this port walks an
// index `l` into the line bytes. At() returns 0 past the end of the line, which is
// exactly what the C code reads at the terminating NUL.

using System.Globalization;
using System.Text;

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>
/// Port of <c>parse()</c> (src/apprentice.c:2039-2463): turn one magic(5) rule line
/// into a <see cref="MagicRule"/> appended to the pending entry.
/// </summary>
internal static class MagicRuleLineParser
{
    /// <summary>
    /// Parses <paramref name="line"/> into <paramref name="pending"/>. Returns 0 on
    /// success, 1 when the caller must store the open entry and re-parse the same
    /// line (upstream's level 0 case), and -1 on a parse error.
    /// </summary>
    /// <param name="parser">The parser that owns the diagnostics and the file state.</param>
    /// <param name="pending">The entry under construction (<c>struct magic_entry me</c>).</param>
    /// <param name="line">The line bytes, without the trailing newline.</param>
    /// <param name="lineno">The line number stored in <c>m-&gt;lineno</c>.</param>
    public static int Parse(
        MagicTextParser parser,
        MagicTextParser.PendingEntry pending,
        ReadOnlySpan<byte> line,
        uint lineno)
    {
        int l = 0;

        // Parse the offset. (src/apprentice.c:2053-2058)
        uint contLevel = 0;
        while (At(line, l) == (byte)'>')
        {
            // The C check `if (l >= el) return -1;` sits after the first `*l == '>'`,
            // so it only triggers for a buffer whose last byte was consumed already.
            if (l >= line.Length)
            {
                return -1;
            }

            l++;
            contLevel++;
        }

        if (contLevel == 0 || contLevel > parser.LastContLevel)
        {
            // file_check_mem() (src/funcs.c:640-660) only resets the condition state for
            // the levels it grows; a list that grows on demand has the same effect.
            parser.ResetConditions(contLevel);
        }

        parser.LastContLevel = contLevel;

        MagicRule m;
        if (contLevel != 0)
        {
            if (!pending.HasRules)
            {
                parser.Error("No current entry for continuation");
                return -1;
            }

            MagicRule previous = pending.Last;
            int diff = (int)contLevel - previous.ContinuationLevel;
            if (diff > 1)
            {
                parser.Warn(string.Create(CultureInfo.InvariantCulture,
                    $"New continuation level {contLevel} is more than one larger than current level {previous.ContinuationLevel}"));
            }

            m = new MagicRule { ContinuationLevel = (byte)contLevel };
            pending.Add(m);
        }
        else
        {
            if (pending.HasRules)
            {
                // Upstream returns 1; the caller stores the entry and re-parses the line.
                return 1;
            }

            m = new MagicRule { ContinuationLevel = 0 };
            m.StrengthFactorOp = MagicChars.FactorOpNone; // FILE_FACTOR_OP_NONE
            pending.Add(m);
        }

        m.LineNumber = lineno;
        m.SourceFile = parser.FileName;

        int result = ParseBody(parser, pending, m, line, ref l);
        if (result < 0)
        {
            // Upstream keeps the half-built rule on a parse error (me->cont_count is
            // already incremented). Keeping it here would put a rule with invalid
            // fields into the database, so it is dropped; the difference is documented
            // in the pull request.
            pending.DropLast();
            return -1;
        }

        return 0;
    }

    private static int ParseBody(
        MagicTextParser parser,
        MagicTextParser.PendingEntry pending,
        MagicRule m,
        ReadOnlySpan<byte> line,
        ref int l)
    {
        _ = pending;

        // Relative offset prefixes (src/apprentice.c:2119-2140).
        if (At(line, l) == (byte)'&')
        {
            l++; // step over
            m.Flags |= RuleFlags.OffAdd;
        }

        if (At(line, l) == (byte)'(')
        {
            l++; // step over
            m.Flags |= RuleFlags.Indir;
            if ((m.Flags & RuleFlags.OffAdd) != 0)
            {
                m.Flags = (m.Flags & ~RuleFlags.OffAdd) | RuleFlags.IndirOffAdd;
            }

            if (At(line, l) == (byte)'&')
            {
                l++;
                m.Flags |= RuleFlags.OffAdd;
            }
        }

        // Indirect offsets are not valid at level 0. (src/apprentice.c:2142-2147)
        if (m.ContinuationLevel == 0 && (m.Flags & (RuleFlags.OffAdd | RuleFlags.IndirOffAdd)) != 0)
        {
            parser.Warn("relative offset at level 0");
            return -1;
        }

        // Get offset, then skip over it. (src/apprentice.c:2149-2161)
        if (At(line, l) == (byte)'-' || At(line, l) == (byte)'+')
        {
            byte sign = line[l];
            l++;
            m.Flags |= sign == (byte)'-' ? RuleFlags.OffNegative : RuleFlags.OffPositive;
        }

        CIntegerParseResult offsetValue = CIntegerParser.ParseSignedBase0(line.Length > l ? line[l..] : ReadOnlySpan<byte>.Empty);
        if (!offsetValue.HasValue)
        {
            parser.Warn("offset `" + Rest(line, l) + "' invalid");
            return -1;
        }

        m.Offset = (int)offsetValue.SignedValue;
        l += offsetValue.ConsumedBytes;

        if ((m.Flags & RuleFlags.Indir) != 0)
        {
            if (ParseIndirectOffset(parser, m, line, ref l) < 0)
            {
                return -1;
            }
        }

        EatTab(line, ref l);

        // ENABLE_CONDITIONALS block (src/apprentice.c:2188-2196).
        m.Condition = GetCond(line, ref l);
        if (CheckCond(parser, m.Condition, m.ContinuationLevel) < 0)
        {
            return -1;
        }

        EatTab(line, ref l);

        // Parse the type. (src/apprentice.c:2198-2322)
        if (ParseType(parser, m, line, ref l) < 0)
        {
            return -1;
        }

        if (m.Type == MagicFileType.Name && m.ContinuationLevel != 0)
        {
            // Upstream passes the rest of the line to the format string: "`name%s'
            // entries can only be declared at top level" (src/apprentice.c:2317-2320).
            parser.Warn("`name" + Rest(line, l) + "' entries can only be declared at top level");
            return -1;
        }

        // New-style anding: "0 byte&0x80 =0x80 dynamically linked"
        // New and improved: ~ & | ^ + - * / % -- exciting, isn't it?
        // (src/apprentice.c:2325-2358)
        m.MaskOp = 0;
        if (At(line, l) == (byte)'~')
        {
            if (!MagicTypeTable.IsString(m.Type))
            {
                m.MaskOp |= MagicOperator.OpInverse;
            }
            else
            {
                parser.Warn("'~' invalid for string types");
            }

            l++;
        }

        m.StringRange = 0;
        m.StringFlags = m.Type == MagicFileType.PString ? StringModifierFlags.PString1Le : StringModifierFlags.None;

        int op = GetOp(At(line, l));
        if (op >= 0)
        {
            if (!MagicTypeTable.IsString(m.Type))
            {
                ParseOpModifier(m, line, ref l, op);
            }
            else
            {
                if (op != (int)MagicOperator.OpDivide)
                {
                    // Upstream prints *t, a stale pointer left over from the offset
                    // parse, so the message text is meaningless there; this port prints
                    // the operator that was actually read.
                    parser.Warn("invalid string/indirect op: `" + Char(At(line, l)) + "'");
                    return -1;
                }

                int modifierResult = m.Type == MagicFileType.Indirect
                    ? ParseIndirectModifier(parser, m, line, ref l)
                    : ParseStringModifier(parser, m, line, ref l);
                if (modifierResult < 0)
                {
                    return -1;
                }
            }
        }

        // We used to set mask to all 1's here, instead let's just not do anything if
        // mask = 0. (src/apprentice.c:2360-2366)
        EatTab(line, ref l);

        switch (At(line, l))
        {
            case (byte)'>':
            case (byte)'<':
                m.Relation = At(line, l);
                l++;
                if (At(line, l) == (byte)'=')
                {
                    parser.Warn(Char(m.Relation) + "= not supported");
                    return -1;
                }

                break;

            // Old-style anding: "0 byte &0x80 dynamically linked"
            case (byte)'&':
            case (byte)'^':
            case (byte)'=':
                m.Relation = At(line, l);
                l++;
                if (At(line, l) == (byte)'=')
                {
                    // HP compat: ignore &= etc.
                    l++;
                }

                break;

            case (byte)'!':
                m.Relation = At(line, l);
                l++;
                break;

            default:
                m.Relation = (byte)'='; // the default relation
                if (At(line, l) == (byte)'x'
                    && ((IsAscii(At(line, l + 1)) && IsSpace(At(line, l + 1))) || At(line, l + 1) == 0))
                {
                    m.Relation = At(line, l);
                    l++;
                }

                break;
        }

        // Grab the value part, except for an 'x' reln. (src/apprentice.c:2408-2420)
        if (m.Relation != (byte)'x')
        {
            if (At(line, l) == 0)
            {
                parser.Warn("incomplete magic `" + CString(line) + "'");
                return -1;
            }

            // getvalue() compiles FILE_REGEX patterns through file_regcomp()
            // (src/apprentice.c:2903-2911) and caches the compiled PosixRegex on `m`.
            GetValueResult value = GetValue.RuleValue(
                line,
                l,
                m,
                warn: true,
                regexCompile: (pattern, ignoreCase) => CompileRegex(parser, m, pattern, ignoreCase));
            if (!value.Success)
            {
                // getvalue() reports through file_magwarn(), and parse() only returns -1.
                foreach (string warning in value.Warnings)
                {
                    parser.Warn(warning);
                }

                return -1;
            }

            foreach (string warning in value.Warnings)
            {
                parser.Warn(warning);
            }

            l = value.NewIndex;
        }

        // Now get last part - the description (src/apprentice.c:2427-2447)
        EatTab(line, ref l);
        if (At(line, l) == (byte)'\b')
        {
            l++;
            m.Flags |= RuleFlags.NoSpace;
        }
        else if (At(line, l) == (byte)'\\' && At(line, l + 1) == (byte)'b')
        {
            l += 2;
            m.Flags |= RuleFlags.NoSpace;
        }

        // for (i = 0; i < sizeof(m->desc) && (m->desc[i++] = *l++) != '\0';)
        int descLength = 0;
        Span<byte> desc = stackalloc byte[MagicLimits.MaxDescriptionBytes];
        desc.Clear();
        while (descLength < desc.Length)
        {
            byte c = At(line, l);
            l++;
            desc[descLength] = c;
            descLength++;
            if (c == 0)
            {
                break;
            }
        }

        string description = MagicTextParser.CString(desc[..descLength]);
        if (description.Length == 0)
        {
            // Tuck in the filename for debugging: strlcpy(m->desc + 1, file, ...).
            description = "\0" + Truncate(parser.FileName, MagicLimits.MaxDescriptionBytes - 1);
        }

        if (descLength == desc.Length)
        {
            // m->desc[sizeof(m->desc) - 1] = '\0' keeps the C string NUL terminated.
            description = TrimToNul(description);
            parser.Warn("description `" + description + "' truncated");
        }

        m.Description = description;

        // We only do this check while compiling. (src/apprentice.c:2453-2458)
        if (MagicFormatChecker.Check(parser, m) < 0)
        {
            return -1;
        }

        // m->mimetype[0] = '\0'; initialise MIME type to none (src/apprentice.c:2461)
        m.MimeType = string.Empty;
        return 0;
    }

    // file_regcomp() (src/funcs.c:746-777): validates check_regex() and compiles the
    // POSIX ERE pattern (after NUL truncation). Returns 0 on success, non-zero on error.
    private static int CompileRegex(
        MagicTextParser parser,
        MagicRule rule,
        ReadOnlySpan<byte> pattern,
        bool ignoreCase)
    {
        if (!Engine.PosixRegex.TryCompile(pattern, ignoreCase, parser, out Engine.PosixRegex? compiled))
        {
            return 1;
        }

        rule.CompiledRegex = compiled;
        return 0;
    }

    // EATAB (src/apprentice.c:56-57): skip isascii() && isspace() characters.
    private static void EatTab(ReadOnlySpan<byte> line, ref int l)
    {
        while (l < line.Length && IsAscii(line[l]) && IsSpace(line[l]))
        {
            l++;
        }
    }

    // Reads *l, 0 at and past the end of the line (the NUL terminator).
    private static byte At(ReadOnlySpan<byte> line, int index) =>
        index < line.Length ? line[index] : (byte)0;

    private static string Rest(ReadOnlySpan<byte> line, int index) =>
        Encoding.Latin1.GetString(index < line.Length ? line[index..] : ReadOnlySpan<byte>.Empty);

    private static string CString(ReadOnlySpan<byte> line) => MagicTextParser.CString(line);

    // "%c" of a byte: Latin-1 matches the raw byte upstream printed.
    private static string Char(byte c) => ((char)c).ToString(CultureInfo.InvariantCulture);

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private static string TrimToNul(string value)
    {
        int nul = value.IndexOf('\0');
        return nul < 0 ? value : value[..nul];
    }

    private static bool IsAscii(byte c) => c < 0x80;

    // C locale isspace() for the ASCII range.
    private static bool IsSpace(byte c) =>
        c is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r';

    private static bool IsDigit(byte c) => c is >= (byte)'0' and <= (byte)'9';

    // C locale isalpha() for the ASCII range.
    private static bool IsAlpha(byte c) => c is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';

    /// <summary>Indirect offset parsing (src/apprentice.c:2163-2255).</summary>
    private static int ParseIndirectOffset(MagicTextParser parser, MagicRule m, ReadOnlySpan<byte> line, ref int l)
    {
        m.IndirectType = MagicFileType.Long; // FILE_LONG
        m.IndirectOffset = 0;
        m.IndirectOp = 0;

        // read [.,lbs][+-]nnnnn)
        if (At(line, l) == (byte)'.' || At(line, l) == (byte)',')
        {
            if (At(line, l) == (byte)',')
            {
                m.IndirectOp |= MagicOperator.OpSigned;
            }

            l++;
            m.IndirectType = At(line, l) switch
            {
                (byte)'l' => MagicFileType.LeLong,
                (byte)'L' => MagicFileType.BeLong,
                (byte)'m' => MagicFileType.MeLong,
                (byte)'h' or (byte)'s' => MagicFileType.LeShort,
                (byte)'H' or (byte)'S' => MagicFileType.BeShort,
                (byte)'c' or (byte)'b' or (byte)'C' or (byte)'B' => MagicFileType.Byte,
                (byte)'e' or (byte)'f' or (byte)'g' => MagicFileType.LeDouble,
                (byte)'E' or (byte)'F' or (byte)'G' => MagicFileType.BeDouble,
                (byte)'i' => MagicFileType.LeId3,
                (byte)'I' => MagicFileType.BeId3,
                (byte)'o' => MagicFileType.Octal,
                (byte)'q' => MagicFileType.LeQuad,
                (byte)'Q' => MagicFileType.BeQuad,
                _ => MagicFileType.Invalid,
            };

            if (m.IndirectType == MagicFileType.Invalid)
            {
                parser.Warn("indirect offset type `" + Char(At(line, l)) + "' invalid");
                return -1;
            }

            l++;
        }

        if (At(line, l) == (byte)'~')
        {
            m.IndirectOp |= MagicOperator.OpInverse;
            l++;
        }

        int op = GetOp(At(line, l));
        if (op >= 0)
        {
            m.IndirectOp |= (MagicOperator)op;
            l++;
        }

        if (At(line, l) == (byte)'(')
        {
            m.IndirectOp |= MagicOperator.OpIndirect;
            l++;
        }

        if (IsDigit(At(line, l)) || At(line, l) == (byte)'-')
        {
            CIntegerParseResult inOffset = CIntegerParser.ParseSignedBase0(line[l..]);
            if (!inOffset.HasValue)
            {
                parser.Warn("in_offset `" + Rest(line, l) + "' invalid");
                return -1;
            }

            m.IndirectOffset = (int)inOffset.SignedValue;
            l += inOffset.ConsumedBytes;
        }

        // if (*l++ != ')' || ((m->in_op & FILE_OPINDIRECT) && *l++ != ')'))
        bool closed = At(line, l) == (byte)')';
        l++;
        if (closed && (m.IndirectOp & MagicOperator.OpIndirect) != 0)
        {
            closed = At(line, l) == (byte)')';
            l++;
        }

        if (!closed)
        {
            parser.Warn("missing ')' in indirect offset");
            return -1;
        }

        return 0;
    }

    /// <summary>get_cond() (src/apprentice.c:1824-1849).</summary>
    private static RuleCondition GetCond(ReadOnlySpan<byte> line, ref int l)
    {
        ReadOnlySpan<(string Name, RuleCondition Cond)> condTable =
        [
            ("if", RuleCondition.If),
            ("elif", RuleCondition.Elif),
            ("else", RuleCondition.Else),
        ];

        foreach ((string name, RuleCondition cond) in condTable)
        {
            if (l + name.Length < line.Length + 1
                && line.Slice(l, Math.Min(name.Length, line.Length - l)).SequenceEqual(Encoding.ASCII.GetBytes(name))
                && IsSpace(At(line, l + name.Length)))
            {
                l += name.Length;
                return cond;
            }
        }

        return RuleCondition.None;
    }

    /// <summary>check_cond() (src/apprentice.c:1851-1890).</summary>
    private static int CheckCond(MagicTextParser parser, RuleCondition cond, uint contLevel)
    {
        RuleCondition lastCond = parser.GetLastCondition(contLevel);

        switch (cond)
        {
            case RuleCondition.If:
                if (lastCond != RuleCondition.None && lastCond != RuleCondition.Elif)
                {
                    parser.Warn("syntax error: `if'");
                    return -1;
                }

                lastCond = RuleCondition.If;
                break;

            case RuleCondition.Elif:
                if (lastCond != RuleCondition.If && lastCond != RuleCondition.Elif)
                {
                    parser.Warn("syntax error: `elif'");
                    return -1;
                }

                lastCond = RuleCondition.Elif;
                break;

            case RuleCondition.Else:
                if (lastCond != RuleCondition.If && lastCond != RuleCondition.Elif)
                {
                    parser.Warn("syntax error: `else'");
                    return -1;
                }

                lastCond = RuleCondition.None;
                break;

            case RuleCondition.None:
            default:
                lastCond = RuleCondition.None;
                break;
        }

        parser.SetLastCondition(contLevel, lastCond);
        return 0;
    }

    /// <summary>Parse the type (src/apprentice.c:2198-2322).</summary>
    private static int ParseType(MagicTextParser parser, MagicRule m, ReadOnlySpan<byte> line, ref int l)
    {
        int consumed;
        if (At(line, l) == (byte)'u')
        {
            // Try it as a keyword type prefixed by "u"; match what follows the "u".
            // get_type(type_tbl, l + 1, &l) sets *t = l + 1 + p->len, so the "u" counts
            // as part of the advance. (src/apprentice.c:2202-2217)
            m.Type = MagicTypeTable.GetType(MagicTypeTable.TypeTable, Slice(line, l + 1), out consumed);
            if (m.Type != MagicFileType.Invalid)
            {
                // It's unsigned.
                l += 1 + consumed;
                m.Flags |= RuleFlags.Unsigned;
            }
            else
            {
                // Not a keyword type; parse it as an SUS type, 'u' possibly followed by
                // a number or C/S/L. get_standard_integer_type(l, &l) leaves the pointer
                // alone when it fails, and includes the "u" when it succeeds.
                m.Type = MagicTypeTable.GetStandardIntegerType(Slice(line, l), out consumed);
                if (m.Type != MagicFileType.Invalid)
                {
                    l += consumed;
                    m.Flags |= RuleFlags.Unsigned;
                }
            }
        }
        else
        {
            // Try it as a keyword type. If that fails, try it as an SUS integer type if
            // it begins with "d" or as an SUS string type if it begins with "s".
            // (src/apprentice.c:2219-2241)
            m.Type = MagicTypeTable.GetType(MagicTypeTable.TypeTable, Slice(line, l), out consumed);
            if (m.Type != MagicFileType.Invalid)
            {
                l += consumed;
            }
            else if (At(line, l) == (byte)'d')
            {
                m.Type = MagicTypeTable.GetStandardIntegerType(Slice(line, l), out consumed);
                if (m.Type != MagicFileType.Invalid)
                {
                    l += consumed;
                }
            }
            else if (At(line, l) == (byte)'s' && !IsAlpha(At(line, l + 1)))
            {
                m.Type = MagicFileType.String;
                l++;
            }
        }

        if (m.Type == MagicFileType.Invalid)
        {
            // Not found - try it as a special keyword. (src/apprentice.c:2243-2246)
            m.Type = MagicTypeTable.GetType(MagicTypeTable.SpecialTable, Slice(line, l), out consumed);
            if (m.Type != MagicFileType.Invalid)
            {
                l += consumed;
            }
        }

        if (m.Type == MagicFileType.Invalid)
        {
            parser.Warn("type `" + Rest(line, l) + "' invalid");
            return -1;
        }

        return 0;
    }

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> line, int index) =>
        index < line.Length ? line[index..] : ReadOnlySpan<byte>.Empty;

    /// <summary>get_op() (src/apprentice.c:1795-1821): -1 when not an operator.</summary>
    private static int GetOp(byte c) => c switch
    {
        (byte)'&' => (int)MagicOperator.OpAnd,
        (byte)'|' => (int)MagicOperator.OpOr,
        (byte)'^' => (int)MagicOperator.OpXor,
        (byte)'+' => (int)MagicOperator.OpAdd,
        (byte)'-' => (int)MagicOperator.OpMinus,
        (byte)'*' => (int)MagicOperator.OpMultiply,
        (byte)'/' => (int)MagicOperator.OpDivide,
        (byte)'%' => (int)MagicOperator.OpModulo,
        _ => -1,
    };

    /// <summary>parse_indirect_modifier() (src/apprentice.c:1894-1912).</summary>
    private static int ParseIndirectModifier(MagicTextParser parser, MagicRule m, ReadOnlySpan<byte> line, ref int l)
    {
        while (true)
        {
            l++;
            if (l >= line.Length)
            {
                // Upstream reads past the NUL here; stop at the end of the line instead.
                l = line.Length;
                return 0;
            }

            if (IsSpace(line[l]))
            {
                return 0;
            }

            if (line[l] == MagicChars.IndirectRelative)
            {
                m.StringFlags |= StringModifierFlags.IndirectRelative;
            }
            else
            {
                parser.Warn("indirect modifier `" + Char(line[l]) + "' invalid");
                return -1;
            }
        }
    }

    /// <summary>parse_op_modifier() (src/apprentice.c:1914-1929).</summary>
    private static void ParseOpModifier(MagicRule m, ReadOnlySpan<byte> line, ref int l, int op)
    {
        l++;
        m.MaskOp |= (MagicOperator)op;

        CIntegerParseResult value = CIntegerParser.ParseUnsignedBase0(Slice(line, l));
        ulong val = value.HasValue ? value.UnsignedValue : 0;
        l += value.HasValue ? value.ConsumedBytes : 0;
        m.NumericMask = SignExtend.Extend(m.Type, m.Flags, val);
        l = CIntegerParser.EatSize(line, l);
    }

    /// <summary>parse_string_modifier() (src/apprentice.c:1931-2032).</summary>
    private static int ParseStringModifier(MagicTextParser parser, MagicRule m, ReadOnlySpan<byte> line, ref int l)
    {
        bool haveRange = false;

        while (true)
        {
            l++;
            if (l >= line.Length)
            {
                // Upstream reads past the NUL here for a line that ends inside a string
                // modifier; stop at the end of the line instead.
                l = line.Length;
                break;
            }

            if (IsSpace(line[l]))
            {
                break;
            }

            if (IsDigit(line[l]))
            {
                if (haveRange)
                {
                    parser.Warn("multiple ranges");
                }

                haveRange = true;

                // m->str_range = strtoul(l, &t, 0); l = t - 1;
                CIntegerParseResult range = CIntegerParser.ParseUnsignedBase0(line[l..]);
                m.StringRange = range.HasValue ? (uint)range.UnsignedValue : 0;
                if (m.StringRange == 0)
                {
                    parser.Warn("zero range");
                }

                l += range.HasValue ? range.ConsumedBytes - 1 : 0;
            }
            else
            {
                StringModifierFlags? flag = line[l] switch
                {
                    MagicChars.CompactWhitespace => StringModifierFlags.StringCompactWhitespace,
                    MagicChars.CompactOptionalWhitespace => StringModifierFlags.StringCompactOptionalWhitespace,
                    MagicChars.IgnoreLowercase => StringModifierFlags.StringIgnoreLowercase,
                    MagicChars.IgnoreUppercase => StringModifierFlags.StringIgnoreUppercase,
                    MagicChars.RegexOffsetStart => StringModifierFlags.RegexOffsetStart,
                    MagicChars.BinTest => StringModifierFlags.StringBinTest,
                    MagicChars.TextTest => StringModifierFlags.StringTextTest,
                    MagicChars.Trim => StringModifierFlags.StringTrim,
                    MagicChars.FullWord => StringModifierFlags.StringFullWord,
                    _ => null,
                };

                if (flag.HasValue)
                {
                    m.StringFlags |= flag.Value;
                }
                else
                {
                    int pstring = ParsePStringModifier(parser, m, line[l]);
                    if (pstring != 0)
                    {
                        return pstring;
                    }
                }
            }

            // allow multiple '/' for readability
            if (At(line, l + 1) == (byte)'/' && !IsSpace(At(line, l + 2)))
            {
                l++;
            }
        }

        return StringModifierCheck(parser, m);
    }

    // PSTRING_* length modifiers (src/apprentice.c:1978-2013). Returns 0 on success
    // and -1 when the character is not a valid modifier for this type.
    private static int ParsePStringModifier(MagicTextParser parser, MagicRule m, byte c)
    {
        StringModifierFlags? length = null;
        switch (c)
        {
            case MagicChars.PString1Le:
                length = StringModifierFlags.PString1Le;
                break;
            case MagicChars.PString2Be:
                length = StringModifierFlags.PString2Be;
                break;
            case MagicChars.PString2Le:
                length = StringModifierFlags.PString2Le;
                break;
            case MagicChars.PString4Be:
                length = StringModifierFlags.PString4Be;
                break;
            case MagicChars.PString4Le:
                // 'l' is also REGEX_LINE_COUNT, so it is allowed on regex too.
                if (m.Type is MagicFileType.PString or MagicFileType.Regex)
                {
                    length = StringModifierFlags.PString4Le;
                }

                break;
            case MagicChars.PStringLengthIncludesItself:
                if (m.Type == MagicFileType.PString)
                {
                    m.StringFlags |= StringModifierFlags.PStringLengthIncludesItself;
                    return 0;
                }

                break;
            default:
                break;
        }

        if (length.HasValue && (m.Type == MagicFileType.PString || c == MagicChars.PString4Le))
        {
            m.StringFlags = (m.StringFlags & ~StringModifierFlags.PStringLen) | length.Value;
            return 0;
        }

        parser.Warn("string modifier `" + Char(c) + "' invalid");
        return -1;
    }

    /// <summary>string_modifier_check() (src/apprentice.c:1740-1798).</summary>
    private static int StringModifierCheck(MagicTextParser parser, MagicRule m)
    {
        if ((m.Type != MagicFileType.Regex || (m.StringFlags & StringModifierFlags.RegexLineCount) == 0) &&
            (m.Type != MagicFileType.PString && (m.StringFlags & StringModifierFlags.PStringLen) != 0))
        {
            parser.Warn("'/BHhLl' modifiers are only allowed for pascal strings");
            return -1;
        }

        switch (m.Type)
        {
            case MagicFileType.BeString16:
            case MagicFileType.LeString16:
                if (m.StringFlags != StringModifierFlags.None)
                {
                    parser.Warn("no modifiers allowed for 16-bit strings");
                    return -1;
                }

                break;
            case MagicFileType.String:
            case MagicFileType.PString:
                if ((m.StringFlags & StringModifierFlags.RegexOffsetStart) != 0)
                {
                    parser.Warn("'/" + Char(MagicChars.RegexOffsetStart) + "' only allowed on regex and search");
                    return -1;
                }

                break;
            case MagicFileType.Search:
                if (m.StringRange == 0)
                {
                    // STRING_DEFAULT_RANGE is 64 * 1024 (src/file.h:438).
                    parser.Warn(string.Create(CultureInfo.InvariantCulture, $"missing range; defaulting to {StringDefaultRange}"));
                    m.StringRange = StringDefaultRange;
                    return -1;
                }

                break;
            case MagicFileType.Regex:
                if ((m.StringFlags & StringModifierFlags.StringCompactWhitespace) != 0)
                {
                    parser.Warn("'/" + Char(MagicChars.CompactWhitespace) + "' not allowed on regex");
                    return -1;
                }

                if ((m.StringFlags & StringModifierFlags.StringCompactOptionalWhitespace) != 0)
                {
                    parser.Warn("'/" + Char(MagicChars.CompactOptionalWhitespace) + "' not allowed on regex");
                    return -1;
                }

                break;
            default:
                parser.Warn(string.Create(CultureInfo.InvariantCulture, $"coding error: m->type={(int)m.Type}\n"));
                return -1;
        }

        return 0;
    }

    private const uint StringDefaultRange = 64 * 1024;
}
