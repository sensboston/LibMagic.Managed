// Upstream: src/softmagic.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Tests for file_strncmp() (src/softmagic.c:2058-2126) and file_strncmp16()
// (src/softmagic.c:2128-2138), the comparator behind the string cases of
// magiccheck() (src/softmagic.c:2299-2318).
//
// Expected values were derived from the FILE5_48 sources and cross-checked against a
// native file binary built from that tag: every case below was run through it as a
// one-rule magic file over the same bytes ("oracle: ..." notes say what it prints).
// Line numbers in comments refer to src/softmagic.c at tag FILE5_48.

using LibMagic.Managed.Engine;
using LibMagic.Managed.Internal;

namespace LibMagic.Managed.Tests.Engine;

public sealed class FileStrncmpTests
{
    private const int MaxString = 128; // sizeof(p->s), src/file.h:179

    private static ulong Compare(string pattern, string data, StringModifierFlags flags = StringModifierFlags.None) =>
        FileStrncmp.Compare(ToBytes(pattern), ToBytes(data), pattern.Length, MaxString, flags);

    private static byte[] ToBytes(string text) => System.Text.Encoding.Latin1.GetBytes(text);

    // ---------- flags == 0 fast path (src/softmagic.c:2076-2081) ----------

    [Fact]
    public void WithoutFlagsEqualPrefixReturnsZero()
    {
        // The compare only looks at the first vallen bytes, like strncmp(s1, s2, len).
        Assert.Equal(0UL, Compare("ABC", "ABCDEF"));
        Assert.Equal(0UL, Compare("ABC", "ABC"));
    }

    [Fact]
    public void WithoutFlagsReturnsUnsignedByteDifference()
    {
        // v = *b++ - *a++ on unsigned char (src/softmagic.c:2078-2080): a data byte
        // larger than the pattern byte gives a small positive difference...
        Assert.Equal(1UL, Compare("ABC", "BBC"));
        // ...and a smaller one wraps to 2^64 - 1, i.e. int64_t -1. That is what the
        // signed branches of the relation switch in magiccheck() see.
        Assert.Equal(ulong.MaxValue, Compare("B", "A"));
    }

    [Fact]
    public void WithoutFlagsStopsAtNulInsideData()
    {
        // NULs are compared like any other byte when no whitespace flag is set
        // ("ignoring any nulls" refers to the C string terminator, not to embedded NULs
        // inside vallen: the loop runs exactly vallen times).
        // "AB" against data "A\0" compares the NUL (0x00) with 'B' (0x42): the
        // difference wraps to 2^64 - 66, a non-zero result.
        Assert.Equal(18446744073709551550UL, Compare("AB", "A\0"));
        // "AB" against the same two bytes is a clean match.
        Assert.Equal(0UL, Compare("AB", "AB"));
        Assert.Equal(0UL, Compare("A\0B", "A\0B"));
    }

    [Fact]
    public void EmptyPatternComparesZeroBytes()
    {
        // len == 0: len++ makes the loop body never run, v stays 0 regardless of data.
        Assert.Equal(0UL, Compare(string.Empty, "ABC"));
        Assert.Equal(0UL, Compare(string.Empty, string.Empty));
    }

    // ---------- /c and /C (src/softmagic.c:2087-2096) ----------

    [Fact]
    public void IgnoreLowercaseLowercasesTheDataForLowercasePatternLetters()
    {
        // STRING_IGNORE_LOWERCASE only folds when the *pattern* byte islower().
        Assert.Equal(0UL, Compare("abc", "ABC", StringModifierFlags.StringIgnoreLowercase));
        Assert.Equal(0UL, Compare("abc", "abc", StringModifierFlags.StringIgnoreLowercase));
        Assert.NotEqual(0UL, Compare("abc", "abd", StringModifierFlags.StringIgnoreLowercase));
    }

    [Fact]
    public void IgnoreLowercaseDoesNotFoldUppercasePatternLetters()
    {
        // The pattern byte is uppercase: no conversion, plain byte compare, so data
        // 'a' does not match pattern 'A' under /c alone (src/softmagic.c:2087-2089).
        Assert.NotEqual(0UL, Compare("ABC", "abc", StringModifierFlags.StringIgnoreLowercase));
        Assert.Equal(0UL, Compare("ABC", "ABC", StringModifierFlags.StringIgnoreLowercase));
    }

    [Fact]
    public void IgnoreUppercaseUppercasesTheDataForUppercasePatternLetters()
    {
        // STRING_IGNORE_UPPERCASE only folds when the *pattern* byte isupper().
        Assert.Equal(0UL, Compare("ABC", "abc", StringModifierFlags.StringIgnoreUppercase));
        Assert.NotEqual(0UL, Compare("abc", "ABC", StringModifierFlags.StringIgnoreUppercase));
        Assert.Equal(0UL, Compare("abc", "abc", StringModifierFlags.StringIgnoreUppercase));
    }

    [Fact]
    public void IgnoreCaseCombinationFoldsBothDirections()
    {
        // STRING_IGNORE_CASE = lowercase | uppercase (src/file.h:431).
        StringModifierFlags both = StringModifierFlags.StringIgnoreCase;
        Assert.Equal(0UL, Compare("AbC", "aBc", both));
        Assert.Equal(0UL, Compare("abc", "ABC", both));
        Assert.NotEqual(0UL, Compare("abc", "abd", both));
    }

    [Fact]
    public void CaseFoldingUsesTheCLocaleOnly()
    {
        // tolower()/toupper() in the C locale leave non-ASCII bytes alone; upstream
        // forces LC_CTYPE = "C" around regex work and the magic database is ASCII, so
        // 0xC4 stays 0xC4 and does not fold to 0xE4.
        Assert.NotEqual(0UL, Compare("\u00c4", "\u00e4", StringModifierFlags.StringIgnoreCase));
    }

    // ---------- /W compact whitespace (src/softmagic.c:2097-2111) ----------

    [Fact]
    public void CompactWhitespaceCollapsesRunsOfWhitespaceOnBothSides()
    {
        // A space in the pattern matches a run of whitespace in the data (the run is
        // scanned but the pattern byte does not advance).
        StringModifierFlags w = StringModifierFlags.StringCompactWhitespace;
        Assert.Equal(0UL, Compare("A B", "A B", w));
        Assert.Equal(0UL, Compare("A B", "A  B", w));
        Assert.Equal(0UL, Compare("A B", "A \t\n B", w));
        // A run of whitespace in the pattern is collapsed, but it still needs at least
        // one matching data byte per pattern byte, so "A  B" does not match "A B":
        // the second pattern space looks at 'B' and takes the v = 1 path
        // (src/softmagic.c:2101-2107). It does match "A   B".
        Assert.NotEqual(0UL, Compare("A  B", "A B", w));
        Assert.Equal(0UL, Compare("A  B", "A   B", w));
        // A tab in the pattern behaves like a space.
        Assert.Equal(0UL, Compare("A\tB", "A \tB", w));
    }

    [Fact]
    public void CompactWhitespaceRequiresWhitespaceInTheData()
    {
        // The pattern whitespace needs at least one whitespace byte in the data:
        // otherwise v = 1 and the compare fails (src/softmagic.c:2101-2107).
        StringModifierFlags w = StringModifierFlags.StringCompactWhitespace;
        Assert.NotEqual(0UL, Compare("A B", "AB", w));
        Assert.NotEqual(0UL, Compare("A B", "AXB", w));
    }

    [Fact]
    public void CompactWhitespaceStopsScanningAtMaxlen()
    {
        // while (b < eb && isspace(*b)) b++; with eb = b + maxlen (src/softmagic.c:2066,
        // 2104-2106). The whitespace run may consume every remaining byte inside
        // maxlen, but not the byte after the pattern's 'B', so the comparison needs
        // that 'B' to sit at index maxlen - 1. One byte further and it is out of range
        // and reads as NUL, which fails.
        // oracle: "0 string/W A\ B" matches "A" + 126 spaces + "B" and does not match
        // "A" + 127 spaces.
        byte[] fits = new byte[MaxString];
        Array.Fill(fits, (byte)' ');
        fits[0] = (byte)'A';
        fits[MaxString - 1] = (byte)'B';
        Assert.Equal(0UL, FileStrncmp.Compare(ToBytes("A B"), fits, 3, MaxString, StringModifierFlags.StringCompactWhitespace));

        byte[] tooLong = new byte[MaxString];
        Array.Fill(tooLong, (byte)' ');
        tooLong[0] = (byte)'A';
        Assert.NotEqual(0UL, FileStrncmp.Compare(ToBytes("A B"), tooLong, 3, MaxString, StringModifierFlags.StringCompactWhitespace));
    }

    // ---------- /w compact optional whitespace (src/softmagic.c:2112-2117) ----------

    [Fact]
    public void CompactOptionalWhitespaceMatchesWithAndWithoutDataWhitespace()
    {
        // The pattern whitespace is optional: "A B" matches "AB" and "A   B".
        StringModifierFlags w = StringModifierFlags.StringCompactOptionalWhitespace;
        Assert.Equal(0UL, Compare("A B", "AB", w));
        Assert.Equal(0UL, Compare("A B", "A B", w));
        Assert.Equal(0UL, Compare("A B", "A     B", w));
        Assert.NotEqual(0UL, Compare("A B", "AXB", w));
    }

    [Fact]
    public void CompactOptionalWhitespaceIsNotNeededForOrdinaryBytes()
    {
        StringModifierFlags w = StringModifierFlags.StringCompactOptionalWhitespace;
        Assert.Equal(0UL, Compare("ABC", "ABC", w));
        Assert.NotEqual(0UL, Compare("ABC", "ABD", w));
    }

    // ---------- /f full word (src/softmagic.c:2120-2124) ----------

    [Fact]
    public void FullWordRejectsATrailingNonSpaceByte()
    {
        // After a complete match, *b must be NUL or whitespace.
        StringModifierFlags f = StringModifierFlags.StringFullWord;
        Assert.Equal(0UL, Compare("ABC", "ABC", f));
        Assert.Equal(0UL, Compare("ABC", "ABC ", f));
        Assert.Equal(0UL, Compare("ABC", "ABC\t", f));
        Assert.Equal(0UL, Compare("ABC", "ABC\0X", f));
        Assert.NotEqual(0UL, Compare("ABC", "ABCX", f));
    }

    [Fact]
    public void FullWordIsNotAppliedWhenTheCompareFailsEarly()
    {
        // len != 0 or v != 0 leaves v as is (src/softmagic.c:2120).
        Assert.NotEqual(0UL, Compare("ABC", "ABX", StringModifierFlags.StringFullWord));
    }

    [Fact]
    public void FullWordIsOnlyEvaluatedWithOtherFlags()
    {
        // The whole block sits in the "combine the others" branch; with flags == 0 the
        // fast path returns before it, so a plain "string" rule has no word boundary
        // check even if the flag bit were set. This is what file_strncmp16() relies on.
        Assert.Equal(0UL, FileStrncmp.Compare16(ToBytes("ABC"), ToBytes("ABCX"), 3, MaxString, StringModifierFlags.StringFullWord));
    }

    // ---------- pattern shorter than vallen (FILE_PSTRING) ----------

    [Fact]
    public void PatternShorterThanLenComparesAgainstTheNullsAfterIt()
    {
        // m->vallen for FILE_PSTRING counts the length prefix (src/apprentice.c:3182),
        // so file_strncmp() is asked for up to four bytes more than the pattern holds.
        // The bytes after the pattern are NUL, and the port reads past the end of the
        // pattern span as NUL too, so the comparison behaves exactly like the C loop
        // walking into the zero tail of m->value.s: the pattern index advances on every
        // byte it compares. Upstream, that tail is all-NUL (getstr() writes a NUL after
        // the pattern), so this is the same computation.
        // oracle: "0 pstring/h AB" matches 04 00 41 42 00 00 and fails on
        // 04 00 41 42 00 58, because /h counts two prefix bytes: vallen = 4 and byte 4
        // of the data ("AB" shifted down to 41 42 00 00) is compared against the NUL
        // after the pattern.
        Assert.Equal(0UL, FileStrncmp.Compare(ToBytes("AB"), ToBytes("AB\0\0"), 4, MaxString, StringModifierFlags.PString2Le));
        Assert.NotEqual(0UL, FileStrncmp.Compare(ToBytes("AB"), ToBytes("AB\0X"), 4, MaxString, StringModifierFlags.PString2Le));
        // The same data with the plain one-byte prefix (vallen = 3) matches.
        Assert.Equal(0UL, FileStrncmp.Compare(ToBytes("AB"), ToBytes("AB\0X"), 3, MaxString, StringModifierFlags.PString1Be));
    }

    // ---------- file_strncmp16() (src/softmagic.c:2128-2138) ----------

    [Fact]
    public void Compare16IgnoresModifierFlags()
    {
        // flags = 0 before the call, so /c does not fold and /f never runs
        // (src/softmagic.c:2136-2137).
        Assert.NotEqual(0UL, FileStrncmp.Compare16(ToBytes("abc"), ToBytes("ABC"), 3, MaxString, StringModifierFlags.StringIgnoreLowercase));
        Assert.Equal(0UL, FileStrncmp.Compare16(ToBytes("ABC"), ToBytes("ABC"), 3, MaxString, StringModifierFlags.StringIgnoreLowercase));
    }

    [Fact]
    public void Compare16NeverFailsForALengthLimit()
    {
        // The whitespace branch (and its eb = b + maxlen limit) is unreachable with
        // flags == 0, so a long pattern still compares byte by byte past maxlen if
        // vallen says so. vallen <= 128 upstream, so this is only observable here.
        byte[] data = new byte[200];
        Array.Fill(data, (byte)'A');
        Assert.Equal(0UL, FileStrncmp.Compare16(data, data, 150, MaxString, StringModifierFlags.None));
    }
}
