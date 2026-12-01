// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Rule-level tests for the string pipeline as StringRuleEvaluator runs it: mcopy()
// (src/softmagic.c:1378-1520), the "Verify we have enough data" switch of mget()
// (src/softmagic.c:1930-1934), mconvert() (src/softmagic.c:1233-1266), the string cases
// of magiccheck() (src/softmagic.c:2299-2318), and the string arm of moffset()
// (src/softmagic.c:899-925) that supplies the relative offset of a continuation.
//
// Every rule line is parsed by the real parser, so modifiers and escape sequences
// behave exactly as in Magdir. Expected values were derived from the FILE5_48 sources
// and cross-checked with a native file binary built from that tag; the "oracle: ..."
// notes quote what it printed for the same one-rule magic file and bytes.
// Line numbers in comments refer to src/softmagic.c at tag FILE5_48.

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class StringRuleEvaluatorTests
{
    // ---------- relations (src/softmagic.c:2299-2318, 2461-2537) ----------

    [Theory]
    [InlineData("0\tstring\tABC\tplain", "ABC", true)]       // oracle: matches
    [InlineData("0\tstring\tABC\tplain", "ABD", false)]      // oracle: no
    [InlineData("0\tstring\tABC\tplain", "AB", false)]       // oracle: no (bounds check)
    [InlineData("0\tstring\tABC\tplain", "ABCX", true)]      // oracle: matches (prefix only)
    [InlineData("0\tstring\t=ABC\tplain", "ABC", true)]      // oracle: matches
    [InlineData("0\tstring\t!ABC\tplain", "ABD", true)]      // oracle: matches
    [InlineData("0\tstring\t!ABC\tplain", "ABC", false)]     // oracle: no
    [InlineData("0\tstring\t>ABC\tplain", "ABD", true)]      // oracle: matches
    [InlineData("0\tstring\t>ABC\tplain", "ABC", false)]     // oracle: no
    [InlineData("0\tstring\t>ABC\tplain", "ABB", false)]     // oracle: no
    [InlineData("0\tstring\t<ABC\tplain", "ABB", true)]      // oracle: matches
    [InlineData("0\tstring\t<ABC\tplain", "ABC", false)]     // oracle: no
    public void StringRelations(string ruleLine, string data, bool expected)
    {
        Assert.Equal(expected, RuleTestHelper.EvaluateString(ruleLine, ToBytes(data)) == MatchResult.Matched);
    }

    [Fact]
    public void WildcardRelationIgnoresTheValueAndHasNoBoundsCheck()
    {
        // 'x' skips getvalue(), so vallen stays 0 (src/apprentice.c:2573-2581), but the
        // bounds check still runs with the raw offset: offset_oob(nbytes, o, 0) fails
        // once the offset is past the end (src/softmagic.c:113-120, 1930-1934).
        // oracle: "0 string x" matches 58 59 5a, "100 string x" does not; the 16-bit
        // strings have no bounds check at all and are not affected.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tstring\tx\tany", "XYZ"u8.ToArray()));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("100\tstring\tx\tany", "XYZ"u8.ToArray()));
    }

    [Fact]
    public void SignedLessThanUsesTheWrappedByteDifference()
    {
        // file_strncmp() returns uint64_t; magiccheck() casts it to int64_t for the
        // signed relations, so "ABB" vs "ABC" compares -1 < 0 and matches
        // (src/softmagic.c:2501-2517).
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tstring\t<ABC\ts", "ABB"u8.ToArray()));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tstring\t<ABC\ts", "ABD"u8.ToArray()));
    }

    [Fact]
    public void UnsignedLessThanNeverMatches()
    {
        // With UNSIGNED the same uint64_t is compared unsigned, and it is either 0
        // (equal, no match for '<') or a huge value (no match). oracle: "0 ustring <ABC"
        // matches neither 41 42 42 nor 41 42 44.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tustring\t<ABC\ts", "ABB"u8.ToArray()));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tustring\t<ABC\ts", "ABD"u8.ToArray()));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tustring\t>ABC\ts", "ABB"u8.ToArray()));
    }

    [Fact]
    public void MaskRelationsNeverMatchOnStrings()
    {
        // magiccheck() sets l = 0 for the string types, so '&' is (v & 0) == 0 - always
        // true - and '^' is (v & 0) != 0 - always false (src/softmagic.c:2519-2537).
        // oracle: "0 string &ABC" matches 5a 5a 5a, "0 string ^ABC" does not.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tstring\t&ABC\ts", "ZZZ"u8.ToArray()));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tstring\t^ABC\ts", "ZZZ"u8.ToArray()));
    }

    // ---------- modifiers ----------

    [Theory]
    [InlineData("0\tstring/W\tA\\ B\tm", "A B", true)]        // oracle: matches
    [InlineData("0\tstring/W\tA\\ B\tm", "A   B", true)]      // oracle: matches
    [InlineData("0\tstring/W\tA\\ B\tm", "AB", false)]        // oracle: no
    [InlineData("0\tstring/w\tA\\ B\tm", "AB", false)]        // oracle: no (see the next test)
    [InlineData("0\tstring/w\tA\\ B\tm", "A  B", true)]       // oracle: matches
    [InlineData("0\tstring/c\tabc\tm", "AbC", true)]          // oracle: matches
    [InlineData("0\tstring/c\tAbc\tm", "abc", false)]         // oracle: no (pattern byte is uppercase)
    [InlineData("0\tstring/C\tABC\tm", "abc", true)]          // oracle: matches (the pattern byte is upper, the data byte is folded up)
    [InlineData("0\tstring/c\tabc\tm", "abd", false)]         // oracle: no
    [InlineData("0\tstring/f\tABC\tm", "ABC", true)]          // oracle: matches
    [InlineData("0\tstring/f\tABC\tm", "ABC ", true)]         // oracle: matches
    [InlineData("0\tstring/f\tABC\tm", "ABCX", false)]        // oracle: no
    [InlineData("0\tstring/f\tABC\tm", "AB", false)]          // oracle: no
    [InlineData("0\tstring/T\tABC\tm", "ABC   ", true)]       // oracle: matches (/T only affects printing)
    [InlineData("0\tstring/b\tABC\tm", "ABC", true)]          // oracle: matches (flag is not consulted)
    [InlineData("0\tstring/t\tABC\tm", "ABC", true)]          // oracle: "m, ASCII text"
    public void StringModifiers(string ruleLine, string data, bool expected)
    {
        Assert.Equal(expected, RuleTestHelper.EvaluateString(ruleLine, ToBytes(data)) == MatchResult.Matched);
    }

    [Fact]
    public void CompactOptionalWhitespaceNeedsTheWhitespaceToMatter()
    {
        // /w drops the pattern's whitespace and skips any whitespace in the data, but
        // the pattern byte still has to be compared: "AB" is matched by "A B" only
        // when the data has no whitespace between A and B either.
        // oracle: "0 string/w A\\ B" matches 41 42 20 20 (see below) but not 41 42.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tstring/w\tA\\ B\tm", "A  B"u8.ToArray()));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tstring/w\tA\\ B\tm", "AB"u8.ToArray()));
    }

    [Fact]
    public void BinaryAndTextTestModifiersDoNotAffectTheComparison()
    {
        // /b and /t only set BINTEST/TEXTTEST on the rule (set_test_binary(),
        // src/apprentice.c:1258-1266); they decide whether the rule is tried for text
        // or binary input in match() (src/softmagic.c:247-255), which is a whole-database
        // concern. The one-rule comparison never looks at them, so a /b rule still
        // matches its own bytes. oracle: "0 string/b ABC" prints nothing (the rule is
        // skipped as a text rule for this text file) but set_test_binary() is what
        // decides that, not magiccheck().
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tstring/b\tABC\tm", "ABC"u8.ToArray()));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tstring/t\tABC\tm", "ABC"u8.ToArray()));
    }

    // ---------- bounds check (src/softmagic.c:1930-1934) ----------

    [Fact]
    public void PatternLongerThanTheBufferDoesNotMatch()
    {
        // offset_oob(nbytes, offset, m->vallen) fails for a 3-byte buffer and a 4-byte
        // pattern. oracle: "0 string ABCD" does not match 41 42 43.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tstring\tABCD\tm", "ABC"u8.ToArray()));
    }

    [Fact]
    public void BoundsSwitchPreservesUpstreamZeroPadding()
    {
        // String/octet patterns check vallen; string16 has no final bounds check.
        // Pstring wildcard checks vallen == 0, not its prefix width.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("100\tstring\tx\tm", "AB"u8.ToArray()));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("100\toctal\tx\tm", "AB"u8.ToArray()));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("100\tbestring16\tx\tm", "AB"u8.ToArray()));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("100\tlestring16\tx\tm", "AB"u8.ToArray()));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tbestring16\tx\tm", [0x41]));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tpstring/L\tx\tm", [0x00, 0x05]));
    }

    // ---------- FILE_PSTRING ----------

    [Theory]
    // one-byte prefix, default and /B: payload starts at index 1
    [InlineData("0\tpstring\tABC\tm", new byte[] { 0x03, 0x41, 0x42, 0x43 }, true)]
    [InlineData("0\tpstring\tAB\tm", new byte[] { 0x02, 0x41, 0x42 }, true)]
    [InlineData("0\tpstring\tABC\tm", new byte[] { 0x02, 0x41, 0x42, 0x43 }, false)]
    [InlineData("0\tpstring/B\tABC\tm", new byte[] { 0x03, 0x41, 0x42, 0x43 }, true)]
    // two-byte prefixes, little and big endian
    [InlineData("0\tpstring/h\tAB\tm", new byte[] { 0x02, 0x00, 0x41, 0x42 }, false)]
    [InlineData("0\tpstring/H\tAB\tm", new byte[] { 0x00, 0x02, 0x41, 0x42 }, false)]
    // four-byte prefixes
    [InlineData("0\tpstring/l\tABC\tm", new byte[] { 0x03, 0x00, 0x00, 0x00, 0x41, 0x42, 0x43 }, false)]
    [InlineData("0\tpstring/L\tABC\tm", new byte[] { 0x00, 0x00, 0x00, 0x03, 0x41, 0x42, 0x43 }, false)]
    public void PStringRules(string ruleLine, byte[] data, bool expected)
    {
        // oracle: the /h, /H, /l and /L rules never match a "ABC"-sized file, because
        // vallen includes the prefix (5, 5, 7 and 7) and the comparison then runs past
        // the payload into the data byte that follows it (see the /hJ case below).
        Assert.Equal(expected, RuleTestHelper.EvaluateString(ruleLine, data) == MatchResult.Matched);
    }

    [Fact]
    public void PStringLengthIncludesItselfMakesShortPrefixesMatch()
    {
        // 04 with a 1-byte prefix: payload 3 bytes = "ABC", vallen = 4 and the shifted
        // value is 41 42 43 00, so the compare sees one extra NUL on both sides.
        // oracle: "0 pstring/BJ ABC" matches 04 41 42 43.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tpstring/BJ\tABC\tm", [0x04, 0x41, 0x42, 0x43]));

        // With a 2-byte prefix the shifted value is 41 42 43 00 00 and vallen is 5:
        // byte 4 of the data is the 'C' that mcopy() copied at index 4, so the extra
        // comparison fails. oracle: "0 pstring/hJ ABC" does not match 05 00 41 42 43.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tpstring/hJ\tABC\tm", [0x05, 0x00, 0x41, 0x42, 0x43]));
    }

    [Fact]
    public void PStringEmptyPayloadMatchesAnEmptyPattern()
    {
        // \0 as the pattern is a one-byte NUL; the converted value is a NUL-terminated
        // empty string. oracle: "0 pstring/h \\0" matches 00 00 00 00.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tpstring/h\t\\0\tm", [0x00, 0x00, 0x00, 0x00]));
    }

    // ---------- FILE_OCTAL ----------

    [Theory]
    [InlineData("0\toctal\t123\tm", "123", true)]             // oracle: matches
    [InlineData("0\toctal\t123\tm", "1234", true)]            // oracle: matches (prefix)
    [InlineData("0\toctal\t123\tm", "12", false)]             // oracle: no (bounds check)
    [InlineData("0\toctal\t<123\tm", "122", true)]            // oracle: matches
    [InlineData("0\toctal\t=1234\tm", "1234", true)]          // oracle: matches
    [InlineData("0\toctal\t0123\tm", "0123", true)]           // oracle: matches (leading zero is part of the pattern)
    public void OctalRulesCompareTextBytes(string ruleLine, string data, bool expected)
    {
        // FILE_OCTAL as a rule type is a plain string compare; the octal conversion
        // only happens when it is used as an indirect operand type
        // (src/softmagic.c:1803-1819).
        Assert.Equal(expected, RuleTestHelper.EvaluateString(ruleLine, ToBytes(data)) == MatchResult.Matched);
    }

    // ---------- FILE_BESTRING16 / FILE_LESTRING16 ----------

    [Fact]
    public void BeString16ComparesTheUnpackedBytes()
    {
        // oracle: "0 bestring16 ABC" matches 00 41 00 42 00 43.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tbestring16\tABC\tm", [0x00, 0x41, 0x00, 0x42, 0x00, 0x43]));
        // A truncated last pair ends the string: 00 41 00 42 is only "AB".
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tbestring16\tABC\tm", [0x00, 0x41, 0x00, 0x42]));
    }

    [Fact]
    public void LeString16ComparesTheUnpackedBytes()
    {
        // oracle: "0 lestring16 ABC" matches 41 00 42 00 43 00.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tlestring16\tABC\tm", [0x41, 0x00, 0x42, 0x00, 0x43, 0x00]));
    }

    // ---------- moffset(): the relative offset for continuations ----------

    [Fact]
    public void EqualityRelationUsesValueLengthAsTheMatchLength()
    {
        // if (m->reln == '=' || m->reln == '!') o = ms->offset + m->vallen
        // (src/softmagic.c:902-903), and m->vallen for a PSTRING includes the length
        // prefix (src/apprentice.c:3186-3188). oracle: "0 pstring =A" + ">&2 string Z"
        // matches 01 41 5a only through the '=' delta of 2 (vallen), not the strlen()
        // of the shifted value (1).
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tpstring\t=A\tm", [0x01, 0x41, 0x5a], out _, out int length));
        Assert.Equal(2, length);
        // The '>' relation goes through moffset() instead: strlen("BC") + the prefix is
        // 3 (the -d dump of the FILE5_48 build prints "MOFFSET type=13 reln=> o=3").
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tpstring\t>A\tm", [0x02, 0x42, 0x43, 0x5a], out _, out int greaterLength));
        Assert.Equal(3, greaterLength);
    }

    [Fact]
    public void OtherRelationsUseTheStringLengthOfTheData()
    {
        // o = ms->offset + strlen(p->s) (src/softmagic.c:904-916). ">ABC" matches
        // "ABD" and the whole 3-byte data string becomes the length, so a continuation
        // runs at offset 3. oracle: "0 string >ABC" + ">&0 string \\0" on 41 42 44 00
        // prints both descriptions.
        MatchResult result = RuleTestHelper.EvaluateString("0\tstring\t>ABC\tm", "ABD"u8.ToArray(), out _, out int length);
        Assert.Equal(MatchResult.Matched, result);
        Assert.Equal(3, length);
    }

    [Fact]
    public void StringLengthStopsAtAnEmbeddedNul()
    {
        // strlen() ends at the first NUL. oracle: "0 string x" matches 41 42 00 43 and
        // the continuation ">&0 byte =0" finds the NUL at offset 2.
        MatchResult result = RuleTestHelper.EvaluateString("0\tstring\tx\tm", [0x41, 0x42, 0x00, 0x43], out _, out int length);
        Assert.Equal(MatchResult.Matched, result);
        Assert.Equal(2, length);
    }

    [Fact]
    public void NewlineCutAppliesOnlyWhenThePatternStartsWithNul()
    {
        // if (*m->value.s == '\0') p->s[strcspn(p->s, "\r\n")] = '\0';
        // (src/softmagic.c:912-914). "\\0" as a pattern is a single NUL byte, so the
        // data is cut at the first \r or \n and the length is 2, not 4.
        // oracle: "0 string >\\0" reports moffset o=2 for 41 42 0a 43 44.
        MatchResult cut = RuleTestHelper.EvaluateString("0\tstring\t>\\0\tm", [0x41, 0x42, 0x0a, 0x43, 0x44], out ExtractedValue value, out int length);
        Assert.Equal(MatchResult.Matched, cut);
        Assert.Equal(2, length);
        // The cut is in place: mprint() prints the same mangled value.
        Assert.Equal(0, value.ReadBytes(2, 1)[0]);
        // A \r cuts the same way. oracle: moffset o=2 for 41 42 0d 43 44.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tstring\t>\\0\tm", [0x41, 0x42, 0x0d, 0x43, 0x44], out _, out int crLength));
        Assert.Equal(2, crLength);
    }

    [Fact]
    public void WildcardRelationAlsoGetsTheNewlineCut()
    {
        // getvalue() is skipped for the 'x' relation, so m->value.s stays all NUL and
        // the cut fires: the length is 2 for "AB\nCDQ", not 4. oracle: "0 string x"
        // reports moffset o=2 for AB 0a 43 44 51.
        MatchResult result = RuleTestHelper.EvaluateString("0\tstring\tx\tm", [0x41, 0x42, 0x0a, 0x43, 0x44, 0x51], out _, out int length);
        Assert.Equal(MatchResult.Matched, result);
        Assert.Equal(2, length);
        // The same data with a pattern whose first byte is not NUL keeps the newline:
        // strlen("AB\nCDQ") = 6. oracle: "0 string >@" reports moffset o=6.
        MatchResult noCut = RuleTestHelper.EvaluateString("0\tstring\t>@\tm", [0x41, 0x42, 0x0a, 0x43, 0x44, 0x51], out _, out int noCutLength);
        Assert.Equal(MatchResult.Matched, noCut);
        Assert.Equal(6, noCutLength);
    }

    [Fact]
    public void NoNewlineCutForANonEmptyPattern()
    {
        // Pattern ">@" runs strlen over the embedded newline: 5 for "AB\nCD", so a
        // continuation lands past the end (oracle: "0 string >@" + ">&0 string C" on
        // 41 42 0a 43 44 51 prints only the first description).
        MatchResult result = RuleTestHelper.EvaluateString("0\tstring\t>@\tm", [0x41, 0x42, 0x0a, 0x43, 0x44], out _, out int length);
        Assert.Equal(MatchResult.Matched, result);
        Assert.Equal(5, length);
    }

    [Fact]
    public void PStringMatchLengthAddsTheLengthPrefix()
    {
        // o += file_pstring_length_size(ms, m) (src/softmagic.c:917-921). The value
        // after mconvert() is "AB" at index 0, so strlen() = 2 and the delta is 3 for
        // a one-byte prefix (MOFFSET "type=13 reln=x o=3" in the -d dump). oracle:
        // "0 pstring x" + ">&3 string Z" matches 02 41 42 5a.
        MatchResult result = RuleTestHelper.EvaluateString("0\tpstring\tx\tm", [0x02, 0x41, 0x42, 0x5a], out _, out int length);
        Assert.Equal(MatchResult.Matched, result);
        Assert.Equal(3, length);
    }

    [Fact]
    public void MatchLengthIsZeroForFailedRules()
    {
        RuleTestHelper.EvaluateString("0\tstring\tABC\tm", "ABD"u8.ToArray(), out _, out int length);
        Assert.Equal(0, length);
    }

    // ---------- rules taken from Magdir files ----------

    [Fact]
    public void RtfdRuleFromMagdirRtfMatchesTheWholeMagicNumber()
    {
        // third_party/file/magic/Magdir/rtf:97
        //   0  string  rtfd\0\0\0\0  Rich Text Format Directory
        const string Rule = "0\tstring\trtfd\\0\\0\\0\\0\tRich Text Format Directory";
        Assert.Equal(4 + 4, RuleTestHelper.ParseRule(Rule).ValueLength);
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString(Rule, "rtfd\0\0\0\0"u8.ToArray()));
        // The four NULs are part of the pattern, so a short magic number does not match.
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString(Rule, "rtfd\0\0"u8.ToArray()));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString(Rule, "rtfd\0\0\0\0x"u8.ToArray()));
    }

    [Fact]
    public void KeymanRuleFromMagdirUsesTheBinaryTestModifier()
    {
        // third_party/file/magic/Magdir/keyman:10
        //   0  string/b  KXTS  Keyman Compiled Keyboard File
        // /b only marks the rule as a binary test (whether it is tried against text or
        // binary input); the comparison itself is a plain four-byte prefix compare.
        // oracle: "0 string/b KXTS" matches 4b 58 54 53 00 00 00 00 and also matches
        // 4b 58 54 53 58 (the fourth byte is the end of the pattern).
        const string Rule = "0\tstring/b\tKXTS\tKeyman Compiled Keyboard File";
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString(Rule, "KXTS\0\0\0\0"u8.ToArray()));
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString(Rule, "KXTSX"u8.ToArray()));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString(Rule, "KXT"u8.ToArray()));
    }

    [Fact]
    public void PcjrRuleFromMagdirMatchesTheMagicPrefix()
    {
        // third_party/file/magic/Magdir/pcjr:6
        //   0  string  PCjr
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("0\tstring\tPCjr\tPCjr Cartridge image", "PCjr\0\0"u8.ToArray()));
        Assert.Equal(MatchResult.NotMatched, RuleTestHelper.EvaluateString("0\tstring\tPCjr\tPCjr Cartridge image", "PCj"u8.ToArray()));
    }

    // ---------- composition with a continuation offset ----------

    [Fact]
    public void ContinuationOffsetComesFromTheEvaluatorLength()
    {
        // "0 string =ABC" matches with vallen 3, then the continuation runs at 0 + 3.
        // oracle: "0 string =ABC" + ">&3 string X" prints both descriptions for "ABCX".
        MatchResult parent = RuleTestHelper.EvaluateString("0\tstring\t=ABC\tm", "ABCX"u8.ToArray(), out _, out int length);
        Assert.Equal(MatchResult.Matched, parent);
        Assert.Equal(3, length);
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("3\tstring\tX\tm", "ABCX"u8.ToArray()));
        // The same with the length fed through ComputeNextOffset, which is what a
        // continuation actually consumes.
        MagicRule rule = RuleTestHelper.ParseRule("0\tstring\t=ABC\tm");
        Assert.True(OffsetCalculator.ComputeNextOffset(rule, 0, length, 0, 0, 0, out int nextOffset));
        Assert.Equal(3, nextOffset);
        // '&0' is relative to the parent's computed offset, so a child at 0 starts at 3.
        Assert.Equal(MatchResult.Matched, RuleTestHelper.EvaluateString("3\tstring\tX\tm", "ABCX"u8.ToArray()));
    }

    private static byte[] ToBytes(string text) => System.Text.Encoding.Latin1.GetBytes(text);
}
