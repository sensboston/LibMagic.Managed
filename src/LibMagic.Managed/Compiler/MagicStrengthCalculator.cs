// Upstream: src/apprentice.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Ports nonmagic() (src/apprentice.c:814-852), typesize() (src/apprentice.c:854-918),
// apprentice_magic_strength_1() (src/apprentice.c:926-1061), file_magic_strength()
// (src/apprentice.c:1065-1120), apprentice_sort() (src/apprentice.c:1126-1152),
// set_test_type()/set_text_binary() (src/apprentice.c:1200-1450) and the
// file_looks_utf8() helper those classify with (src/encoding.c:246-433).
//
// The observable contract is native `file -l`: the same 3,867 strength records in the
// same order for the FILE5_48 Magdir corpus (tests/.../Compiler/TestData/README.md).

using System.Buffers.Binary;
using System.Globalization;

using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Compiler;

/// <summary>Ports the rule strength, test classification and ordering helpers from <c>src/apprentice.c</c>.</summary>
internal static class MagicStrengthCalculator
{
    // MULT (src/apprentice.c:928).
    private const int Multiplier = 10;

    // sizeof(struct magic) on the FILE5_48 layout: flag(2) cont_level(1) factor(1)
    // reln(1) vallen(1) type(1) in_type(1) in_op(1) mask_op(1) cond(1) factor_op(1)
    // offset(4) in_offset(4) lineno(4) _u(8) value(128) desc(64) mimetype(80)
    // apple(8) ext(120). There are no padding holes; apprentice_sort() memcmp()s it
    // raw, so the byte offsets below are the upstream field offsets.
    private const int StructMagicSize = 432;
    private const int UnionOffset = 24;
    private const int ValueOffset = 32;
    private const int DescriptionOffset = 160;
    private const int MimeTypeOffset = 224;
    private const int AppleTypeOffset = 304;
    private const int ExtensionOffset = 312;

    /// <summary>Returns upstream <c>file_magic_strength()</c> for a single rule.</summary>
    public static int Calculate(MagicRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        long value = BaseStrength(rule);
        value = rule.StrengthFactorOp switch
        {
            MagicChars.FactorOpNone => value,
            MagicChars.FactorOpPlus => value + rule.StrengthFactor,
            MagicChars.FactorOpMinus => value - rule.StrengthFactor,
            MagicChars.FactorOpTimes => value * rule.StrengthFactor,
            MagicChars.FactorOpDiv when rule.StrengthFactor != 0 => value / rule.StrengthFactor,
            MagicChars.FactorOpDiv => throw new InvalidOperationException("A zero strength divisor is rejected by the upstream parser."),
            _ => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"Unsupported strength factor operator {rule.StrengthFactorOp}.")),
        };

        if (value <= 0)
        {
            value = 1;
        }

        // file_magic_strength() adds the bonus unless the notyet build option is enabled
        // (src/apprentice.c:1110-1117).
        if (IsEmptyDescription(rule.Description))
        {
            value++;
        }

        return checked((int)value);
    }

    /// <summary>Classifies and sorts top-level entry slices, and computes continuation skip indexes.</summary>
    public static void Process(IList<MagicRule> rules, IList<(int Start, int Count)> entries)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(entries);

        // set_text_binary() (src/apprentice.c:1423-1451) walks the entry array, and every
        // element of that array is a top-level magic line: `me[i].mp->cont_level` is 0 for
        // each i, so the do/while terminates after one iteration and set_test_type() only
        // ever looks at the entry root, never at its continuation rules.
        foreach ((int start, int count) in entries)
        {
            if (start < 0 || count < 1 || start > rules.Count - count || rules[start].ContinuationLevel != 0)
            {
                throw new ArgumentException("Entry boundaries do not describe a top-level rule tree.", nameof(entries));
            }

            SetTestType(rules[start]);
        }

        // apprentice_load() keeps two entry arrays (addentry(), src/apprentice.c:1300-1327):
        // mset[0] for regular rules and mset[1] for FILE_NAME rules, each qsort()ed
        // separately by apprentice_sort() (src/apprentice.c:1608-1613). Each continuation
        // tree stays intact because the comparison is between entry roots only.
        var regular = new List<(int Start, int Count)>();
        var named = new List<(int Start, int Count)>();
        foreach ((int start, int count) in entries)
        {
            (rules[start].Type == MagicFileType.Name ? named : regular).Add((start, count));
        }

        var sorted = new List<(int Start, int Count)>(entries.Count);
        sorted.AddRange(SortEntries(regular, rules));
        sorted.AddRange(SortEntries(named, rules));

        var flattened = new List<MagicRule>(rules.Count);
        var newEntries = new List<(int Start, int Count)>(sorted.Count);
        foreach ((int start, int count) in sorted)
        {
            newEntries.Add((flattened.Count, count));
            for (int i = 0; i < count; i++)
            {
                flattened.Add(rules[start + i]);
            }
        }

        rules.Clear();
        foreach (MagicRule rule in flattened)
        {
            rules.Add(rule);
        }

        entries.Clear();
        foreach ((int start, int count) in newEntries)
        {
            entries.Add((start, count));
        }

        // The engine uses this skip index when a failed rule requires skipping its
        // continuation subtree (derived from the flattened continuation levels).
        for (int i = 0; i < rules.Count; i++)
        {
            int next = i + 1;
            while (next < rules.Count && rules[next].ContinuationLevel > rules[i].ContinuationLevel)
            {
                next++;
            }

            rules[i].NextSiblingIndex = next == rules.Count ? -1 : next;
        }
    }

    /// <summary>Returns the first following top-level rule after a <c>default</c>, matching <c>set_last_default()</c>.</summary>
    public static MagicRule? FindDefaultNotLast(IReadOnlyList<MagicRule> rules, IReadOnlyList<(int Start, int Count)> entries)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(entries);

        foreach (bool named in new[] { false, true })
        {
            bool foundDefault = false;
            foreach ((int start, _) in entries)
            {
                MagicRule root = rules[start];
                if ((root.Type == MagicFileType.Name) != named)
                {
                    continue;
                }

                if (foundDefault)
                {
                    return root;
                }

                foundDefault = root.Type == MagicFileType.Default;
            }
        }

        return null;
    }

    /// <summary>Upstream <c>file_magic_strength()</c>; retained as an explicit name for tests.</summary>
    public static int FileMagicStrength(MagicRule rule) => Calculate(rule);

    /// <summary>True when the C <c>desc[0] == '\0'</c> test of <c>file_magic_strength()</c> holds.</summary>
    public static bool IsEmptyDescription(string description) =>
        description.Length == 0 || description[0] == '\0';

    private static long BaseStrength(MagicRule rule)
    {
        long value = 2 * Multiplier;
        switch (rule.Type)
        {
            case MagicFileType.Default:
                return 0;

            case MagicFileType.Byte:
            case MagicFileType.Short:
            case MagicFileType.LeShort:
            case MagicFileType.BeShort:
            case MagicFileType.Long:
            case MagicFileType.LeLong:
            case MagicFileType.BeLong:
            case MagicFileType.MeLong:
            case MagicFileType.Date:
            case MagicFileType.LeDate:
            case MagicFileType.BeDate:
            case MagicFileType.MeDate:
            case MagicFileType.LDate:
            case MagicFileType.LeLDate:
            case MagicFileType.BeLDate:
            case MagicFileType.MeLDate:
            case MagicFileType.Float:
            case MagicFileType.BeFloat:
            case MagicFileType.LeFloat:
            case MagicFileType.Quad:
            case MagicFileType.BeQuad:
            case MagicFileType.LeQuad:
            case MagicFileType.QDate:
            case MagicFileType.LeQDate:
            case MagicFileType.BeQDate:
            case MagicFileType.QLDate:
            case MagicFileType.LeQLDate:
            case MagicFileType.BeQLDate:
            case MagicFileType.QWDDate:
            case MagicFileType.LeQWDDate:
            case MagicFileType.BeQWDDate:
            case MagicFileType.Double:
            case MagicFileType.BeDouble:
            case MagicFileType.LeDouble:
            case MagicFileType.BeVarInt:
            case MagicFileType.LeVarInt:
            case MagicFileType.Guid:
            case MagicFileType.LeGuid:
            case MagicFileType.BeGuid:
            case MagicFileType.BeId3:
            case MagicFileType.LeId3:
            case MagicFileType.Offset:
            case MagicFileType.MsDosDate:
            case MagicFileType.BeMsDosDate:
            case MagicFileType.LeMsDosDate:
            case MagicFileType.MsDosTime:
            case MagicFileType.BeMsDosTime:
            case MagicFileType.LeMsDosTime:
                value += TypeSize(rule.Type) * Multiplier;
                break;

            case MagicFileType.PString:
            case MagicFileType.String:
            case MagicFileType.Octal:
                value += rule.ValueLength * Multiplier;
                break;

            case MagicFileType.BeString16:
            case MagicFileType.LeString16:
                value += rule.ValueLength * Multiplier / 2;
                break;

            case MagicFileType.Search:
                // val += m->vallen * MAX(MULT / m->vallen, 1) (src/apprentice.c:1006-1010).
                if (rule.ValueLength != 0)
                {
                    value += rule.ValueLength * Math.Max(Multiplier / rule.ValueLength, 1);
                }

                break;

            case MagicFileType.Regex:
                // v = nonmagic(m->value.s); val += v * MAX(MULT / v, 1)
                // (src/apprentice.c:1012-1015). nonmagic() counts the C string, so it
                // stops at the first NUL byte stored in value.s and it is scaled like
                // every other "how much of the pattern is literal" weight.
                int nonMagic = NonMagic(ValueCString(rule));
                value += nonMagic * Math.Max(Multiplier / nonMagic, 1);
                break;

            case MagicFileType.Indirect:
            case MagicFileType.Name:
            case MagicFileType.Use:
            case MagicFileType.Clear:
                break;

            case MagicFileType.Der:
                value += Multiplier;
                break;

            default:
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"Unsupported rule type {rule.Type} in strength calculation (src/apprentice.c:926-1061)."));
        }

        value = rule.Relation switch
        {
            (byte)'x' or (byte)'!' => 0,
            (byte)'=' => value + Multiplier,
            (byte)'>' or (byte)'<' => value - 2 * Multiplier,
            (byte)'^' or (byte)'&' => value - Multiplier,
            _ => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"Unsupported relation {(char)rule.Relation} in strength calculation.")),
        };

        return value;
    }

    private static int TypeSize(MagicFileType type) => type switch
    {
        MagicFileType.Byte => 1,
        MagicFileType.Short or MagicFileType.LeShort or MagicFileType.BeShort or
            MagicFileType.MsDosDate or MagicFileType.BeMsDosDate or MagicFileType.LeMsDosDate or
            MagicFileType.MsDosTime or MagicFileType.BeMsDosTime or MagicFileType.LeMsDosTime => 2,
        MagicFileType.Long or MagicFileType.LeLong or MagicFileType.BeLong or MagicFileType.MeLong or
            MagicFileType.Date or MagicFileType.LeDate or MagicFileType.BeDate or MagicFileType.MeDate or
            MagicFileType.LDate or MagicFileType.LeLDate or MagicFileType.BeLDate or MagicFileType.MeLDate or
            MagicFileType.Float or MagicFileType.BeFloat or MagicFileType.LeFloat or
            MagicFileType.BeId3 or MagicFileType.LeId3 => 4,
        MagicFileType.Quad or MagicFileType.LeQuad or MagicFileType.BeQuad or
            MagicFileType.QDate or MagicFileType.LeQDate or MagicFileType.BeQDate or
            MagicFileType.QLDate or MagicFileType.LeQLDate or MagicFileType.BeQLDate or
            MagicFileType.QWDDate or MagicFileType.LeQWDDate or MagicFileType.BeQWDDate or
            MagicFileType.Double or MagicFileType.BeDouble or MagicFileType.LeDouble or
            MagicFileType.Offset or MagicFileType.BeVarInt or MagicFileType.LeVarInt => 8,
        MagicFileType.Guid or MagicFileType.LeGuid or MagicFileType.BeGuid => 16,
        _ => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"Unsupported fixed-size rule type {type} in typesize() (src/apprentice.c:854-918).")),
    };

    /// <summary>
    /// Port of <c>nonmagic()</c> (src/apprentice.c:814-852): how many "real" characters the
    /// pattern has. Escapes count 1; <c>? * . + ^ $</c> count 0; a closed <c>[...]</c> class
    /// counts 1 (upstream's loop skips to the ']' and the for-increment counts it) while an
    /// unclosed one counts 0; a <c>{...}</c> repeat counts 0; the result is at least 1.
    /// The argument is the C string form of <c>value.s</c>, so an embedded NUL ends it.
    /// </summary>
    private static int NonMagic(ReadOnlySpan<byte> pattern)
    {
        int count = 0;
        for (int i = 0; i < pattern.Length; i++)
        {
            switch (pattern[i])
            {
                case (byte)'\\':
                    if (i + 1 < pattern.Length)
                    {
                        i++;
                    }

                    count++;
                    break;
                case (byte)'?':
                case (byte)'*':
                case (byte)'.':
                case (byte)'+':
                case (byte)'^':
                case (byte)'$':
                    break;
                case (byte)'[':
                    while (i < pattern.Length && pattern[i] != (byte)']')
                    {
                        i++;
                    }

                    // The upstream loop leaves *p on ']' and the for-increment lands on
                    // it, so a closed class counts exactly one character.
                    if (i < pattern.Length)
                    {
                        count++;
                    }

                    break;
                case (byte)'{':
                    while (i < pattern.Length && pattern[i] != (byte)'}')
                    {
                        i++;
                    }

                    break;
                default:
                    count++;
                    break;
            }
        }

        return count == 0 ? 1 : count;
    }

    /// <summary>
    /// The value of a string/regex/search rule as a C string: upstream passes
    /// <c>m-&gt;value.s</c> to <c>nonmagic()</c> and the union is zero filled, so the
    /// pattern is everything before the first NUL byte (an escaped <c>\0</c> therefore
    /// truncates it too).
    /// </summary>
    private static ReadOnlySpan<byte> ValueCString(MagicRule rule)
    {
        ReadOnlySpan<byte> bytes = rule.Value.ReadBytes(0, ExtractedValue.MaxBytes);
        int nul = bytes.IndexOf((byte)0);
        return nul < 0 ? bytes : bytes[..nul];
    }

    /// <summary>
    /// Port of <c>set_test_type()</c> (src/apprentice.c:1200-1293). Upstream calls it once
    /// per entry with <c>mstart == m == the entry root</c> (see <see cref="Process"/>).
    /// </summary>
    private static void SetTestType(MagicRule rule)
    {
        switch (rule.Type)
        {
            case MagicFileType.Byte or MagicFileType.Short or MagicFileType.Long or MagicFileType.Date or
                MagicFileType.BeShort or MagicFileType.BeLong or MagicFileType.BeDate or
                MagicFileType.LeShort or MagicFileType.LeLong or MagicFileType.LeDate or
                MagicFileType.LDate or MagicFileType.BeLDate or MagicFileType.LeLDate or
                MagicFileType.MeDate or MagicFileType.MeLDate or MagicFileType.MeLong or
                MagicFileType.Quad or MagicFileType.LeQuad or MagicFileType.BeQuad or
                MagicFileType.QDate or MagicFileType.LeQDate or MagicFileType.BeQDate or
                MagicFileType.QLDate or MagicFileType.LeQLDate or MagicFileType.BeQLDate or
                MagicFileType.QWDDate or MagicFileType.LeQWDDate or MagicFileType.BeQWDDate or
                MagicFileType.Float or MagicFileType.BeFloat or MagicFileType.LeFloat or
                MagicFileType.Double or MagicFileType.BeDouble or MagicFileType.LeDouble or
                MagicFileType.BeVarInt or MagicFileType.LeVarInt or MagicFileType.Der or
                MagicFileType.Guid or MagicFileType.LeGuid or MagicFileType.BeGuid or
                MagicFileType.Offset or MagicFileType.MsDosDate or MagicFileType.BeMsDosDate or
                MagicFileType.LeMsDosDate or MagicFileType.MsDosTime or MagicFileType.BeMsDosTime or
                MagicFileType.LeMsDosTime or MagicFileType.Octal:
                rule.Flags |= RuleFlags.BinTest;
                break;
            case MagicFileType.String or MagicFileType.PString or MagicFileType.BeString16 or
                MagicFileType.LeString16 or MagicFileType.Regex or MagicFileType.Search:
                if ((rule.StringFlags & StringModifierFlags.StringBinTest) != 0)
                {
                    rule.Flags |= RuleFlags.BinTest;
                }

                if ((rule.StringFlags & StringModifierFlags.StringTextTest) != 0)
                {
                    rule.Flags |= RuleFlags.TextTest;
                }

                if ((rule.Flags & (RuleFlags.BinTest | RuleFlags.TextTest)) != 0)
                {
                    break;
                }

                // XXX: Compatibility: for string types assume binary match
                // (src/apprentice.c:1258-1264).
                if (rule.Type is not (MagicFileType.Regex or MagicFileType.Search))
                {
                    rule.Flags |= RuleFlags.BinTest;
                    break;
                }

                // Binary test if the pattern is not text. Upstream reads exactly
                // m->vallen bytes here (src/apprentice.c:1266-1271).
                if (LooksUtf8(CheckedValueBytes(rule)) <= 0)
                {
                    rule.Flags |= RuleFlags.BinTest;
                }
                else
                {
                    rule.Flags |= RuleFlags.TextTest;
                }

                break;
            default:
                // FILE_DEFAULT cannot be classified; FILE_INVALID and the rest are left
                // alone "but no need to complain here" (src/apprentice.c:1282-1292).
                break;
        }
    }

    private static ReadOnlySpan<byte> CheckedValueBytes(MagicRule rule)
    {
        // vallen is a uint8_t; MAXstring is 128 and getstr() never stores more, so the
        // native read of vallen bytes from the 128-byte union is the same slice.
        int length = Math.Min((int)rule.ValueLength, ExtractedValue.MaxBytes);
        return rule.Value.ReadBytes(0, length);
    }

    // file_looks_utf8() return codes (src/encoding.c:296-306).
    private const int Utf8Invalid = -1;
    private const int Utf8Control = 0;
    private const int Utf8Ascii = 1;
    private const int Utf8MultiByte = 2;

    // first[] classes (src/encoding.c:310-343).
    private const int Xx = 0xF1;
    private const int As = 0xF0;
    private const int S1 = 0x02;
    private const int S2 = 0x13;
    private const int S3 = 0x03;
    private const int S4 = 0x23;
    private const int S5 = 0x34;
    private const int S6 = 0x04;
    private const int S7 = 0x44;

    /// <summary>
    /// Port of <c>file_looks_utf8(buf, nbytes, NULL, NULL)</c> (src/encoding.c:356-433):
    /// -1 for invalid UTF-8, 0 for text with odd control characters, 1 for 7-bit text and
    /// 2 for valid multi-byte text. <c>set_test_type()</c> treats anything <c>&lt;= 0</c>
    /// as a binary test.
    /// </summary>
    private static int LooksUtf8(ReadOnlySpan<byte> bytes)
    {
        bool gotOne = false;
        bool control = false;
        for (int i = 0; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            if ((b & 0x80) == 0)
            {
                if (!IsTextChar(b))
                {
                    control = true;
                }

                continue;
            }

            if ((b & 0x40) == 0)
            {
                return Utf8Invalid;
            }

            int x = FirstByteClass(b);
            if (x == Xx)
            {
                return Utf8Invalid;
            }

            int following;
            if ((b & 0x20) == 0)
            {
                following = 1;
            }
            else if ((b & 0x10) == 0)
            {
                following = 2;
            }
            else if ((b & 0x08) == 0)
            {
                following = 3;
            }
            else if ((b & 0x04) == 0)
            {
                following = 4;
            }
            else if ((b & 0x02) == 0)
            {
                following = 5;
            }
            else
            {
                return Utf8Invalid;
            }

            (byte lo, byte hi) = AcceptRange(x >> 4);
            for (int n = 0; n < following; n++)
            {
                i++;
                if (i >= bytes.Length)
                {
                    // Truncated sequence at the end of the buffer: upstream falls through
                    // to `done` and reports whatever it has seen so far.
                    return control ? Utf8Control : (gotOne ? Utf8MultiByte : Utf8Ascii);
                }

                if (n == 0 && (bytes[i] < lo || bytes[i] > hi))
                {
                    return Utf8Invalid;
                }

                if ((bytes[i] & 0x80) == 0 || (bytes[i] & 0x40) != 0)
                {
                    return Utf8Invalid;
                }
            }

            gotOne = true;
        }

        return control ? Utf8Control : (gotOne ? Utf8MultiByte : Utf8Ascii);
    }

    // text_chars[b] == T (src/encoding.c:246-266): BEL BS HT LF VT FF CR, SUB, ESC and
    // the printable range. Everything else below 0x80 is a control character.
    private static bool IsTextChar(byte b) =>
        (b >= 0x07 && b <= 0x0D) || b == 0x1A || b == 0x1B || (b >= 0x20 && b <= 0x7E);

    // first[] (src/encoding.c:329-343) collapsed to its class values.
    private static int FirstByteClass(byte b)
    {
        if (b < 0x80)
        {
            return As;
        }

        if (b < 0xC2)
        {
            return Xx;
        }

        if (b < 0xE0)
        {
            return S1;
        }

        return b switch
        {
            0xE0 => S2,
            0xED => S4,
            < 0xF0 => S3,
            0xF0 => S5,
            < 0xF4 => S6,
            0xF4 => S7,
            _ => Xx,
        };
    }

    // accept_ranges[] (src/encoding.c:346-353); the index is x >> 4.
    private static (byte Lo, byte Hi) AcceptRange(int index) => index switch
    {
        1 => (0xA0, 0xBF),
        2 => (0x80, 0x9F),
        3 => (0x90, 0xBF),
        4 => (0x80, 0x8F),
        _ => (0x80, 0xBF),
    };

    /// <summary>
    /// qsort()s entry slices with <c>apprentice_sort()</c> semantics. glibc's qsort() is a
    /// stable merge sort, so entries whose comparison is a tie (structurally identical
    /// rules that only differ in lineno) keep their parse order; the index tie-break
    /// reproduces that instead of relying on an unstable in-place sort.
    /// </summary>
    private static List<(int Start, int Count)> SortEntries(
        List<(int Start, int Count)> entries,
        IList<MagicRule> rules)
    {
        var indexed = new List<(int Start, int Count, int Index)>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            indexed.Add((entries[i].Start, entries[i].Count, i));
        }

        indexed.Sort((left, right) =>
        {
            int result = CompareEntries(rules, (left.Start, left.Count), (right.Start, right.Count));
            return result != 0 ? result : left.Index.CompareTo(right.Index);
        });

        var sorted = new List<(int Start, int Count)>(indexed.Count);
        foreach ((int start, int count, _) in indexed)
        {
            sorted.Add((start, count));
        }

        return sorted;
    }

    // apprentice_sort() (src/apprentice.c:1126-1152): strength, descending; ties broken by
    // a raw memcmp() of struct magic with lineno zeroed, larger image first.
    private static int CompareEntries(
        IList<MagicRule> rules,
        (int Start, int Count) left,
        (int Start, int Count) right)
    {
        int strength = Calculate(rules[right.Start]).CompareTo(Calculate(rules[left.Start]));
        if (strength != 0)
        {
            return strength;
        }

        return -CompareRules(rules[left.Start], rules[right.Start]);
    }

    private static int CompareRules(MagicRule left, MagicRule right)
    {
        Span<byte> leftBytes = stackalloc byte[StructMagicSize];
        Span<byte> rightBytes = stackalloc byte[StructMagicSize];
        WriteComparableRule(left, leftBytes);
        WriteComparableRule(right, rightBytes);
        return leftBytes.SequenceCompareTo(rightBytes);
    }

    private static void WriteComparableRule(MagicRule rule, Span<byte> bytes)
    {
        // apprentice_sort() copies struct magic, zeroes lineno, then memcmp()s it. This
        // reproduces FILE5_48's field layout and zero-filled arrays on the little-endian
        // oracle platform.
        bytes.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)rule.Flags);
        bytes[2] = rule.ContinuationLevel;
        bytes[3] = rule.StrengthFactor;
        bytes[4] = rule.Relation;
        bytes[5] = rule.ValueLength;
        bytes[6] = (byte)rule.Type;
        bytes[7] = (byte)rule.IndirectType;
        bytes[8] = (byte)rule.IndirectOp;
        bytes[9] = (byte)rule.MaskOp;
        bytes[10] = (byte)rule.Condition;
        bytes[11] = rule.StrengthFactorOp;
        BinaryPrimitives.WriteInt32LittleEndian(bytes[12..], rule.Offset);
        BinaryPrimitives.WriteInt32LittleEndian(bytes[16..], rule.IndirectOffset);
        // bytes[20..24] are lineno: apprentice_sort() zeroes it before the memcmp().
        BinaryPrimitives.WriteUInt64LittleEndian(bytes[UnionOffset..], rule.NumericMask);
        rule.Value.ReadBytes(0, ExtractedValue.MaxBytes).CopyTo(bytes[ValueOffset..]);
        WriteLatin1(rule.Description, bytes[DescriptionOffset..MimeTypeOffset]);
        WriteLatin1(rule.MimeType, bytes[MimeTypeOffset..AppleTypeOffset]);
        WriteLatin1(rule.AppleType, bytes[AppleTypeOffset..ExtensionOffset]);
        WriteLatin1(rule.Extensions, bytes[ExtensionOffset..StructMagicSize]);
    }

    // The character arrays of struct magic hold raw bytes and the parser carries them as
    // Latin-1 strings (see MagicRule), so copying one byte per character reproduces exactly
    // what strlcpy()/%s stored upstream.
    private static void WriteLatin1(string text, Span<byte> target)
    {
        target.Clear();
        int length = Math.Min(text.Length, target.Length);
        for (int i = 0; i < length; i++)
        {
            target[i] = (byte)text[i];
        }
    }
}
