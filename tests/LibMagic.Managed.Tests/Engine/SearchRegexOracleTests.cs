// Upstream: src/softmagic.c, src/funcs.c (FILE5_48, eb754ace19fed5481d8142426543100a2d6bae4e)
// Oracle and unit tests for FILE_SEARCH, FILE_REGEX, and PosixRegex leftmost-longest matching.

using System.Globalization;
using System.IO.Compression;
using System.Text;

using LibMagic.Managed.Engine;

namespace LibMagic.Managed.Tests.Engine;

public sealed class SearchRegexOracleTests
{
    private const string OracleRelativePath = "Engine/TestData/SearchRegexOracle.tsv.gz";

    [Fact]
    public void AllMagdirSearchAndRegexRulesMatchUpstreamOracle()
    {
        string oraclePath = Path.Combine(AppContext.BaseDirectory, OracleRelativePath);
        Assert.True(File.Exists(oraclePath), $"Oracle table not found at {oraclePath}");

        using var fs = File.OpenRead(oraclePath);
        using var gz = new GZipStream(fs, CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.ASCII);

        MagicDatabase? cachedDatabase = null;
        string? cachedMagicHex = null;

        int totalCases = 0;
        var seenRules = new HashSet<string>(StringComparer.Ordinal);
        var failures = new List<string>();

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] parts = line.Split('\t');
            Assert.Equal(10, parts.Length);

            string file = parts[0];
            int lineNo = int.Parse(parts[1], CultureInfo.InvariantCulture);
            string ruleType = parts[2];
            string caseLabel = parts[3];
            string magicHex = parts[4];
            byte[] inputBytes = Convert.FromHexString(parts[5]);
            bool expectedMatched = parts[6] == "1";
            int expectedEndOffset = int.Parse(parts[7], CultureInfo.InvariantCulture);
            string expectedFullOutput = Encoding.Latin1.GetString(Convert.FromHexString(parts[8]));
            string expectedCleanOutput = Encoding.Latin1.GetString(Convert.FromHexString(parts[9]));

            seenRules.Add($"{file}:{lineNo}");

            if (!string.Equals(magicHex, cachedMagicHex, StringComparison.Ordinal))
            {
                byte[] magicBytes = Convert.FromHexString(magicHex);
                using var ms = new MemoryStream(magicBytes, writable: false);
                cachedDatabase = MagicDatabase.Load(ms);
                cachedMagicHex = magicHex;
            }

            var pipeline = new IdentificationPipeline(cachedDatabase!);
            MagicResult result = pipeline.IdentifySoftMagicOnly(inputBytes);
            string actualFullOutput = result.Description;

            bool isContinuationRule = magicHex.StartsWith("3009627974650978095f5f520a", StringComparison.OrdinalIgnoreCase);
            int markerIdx = actualFullOutput.LastIndexOf("__END=", StringComparison.Ordinal);
            int actualEndOffset = -1;
            bool actualMatched;
            string actualCleanOutput;

            if (markerIdx >= 0)
            {
                actualMatched = true;
                string numSlice = actualFullOutput[(markerIdx + "__END=".Length)..];
                actualEndOffset = int.Parse(numSlice, CultureInfo.InvariantCulture);
                int prefixEnd = markerIdx > 0 && actualFullOutput[markerIdx - 1] == ' '
                    ? markerIdx - 1
                    : markerIdx;
                actualCleanOutput = actualFullOutput[..prefixEnd];
            }
            else if (!isContinuationRule)
            {
                actualMatched = !string.Equals(actualFullOutput, "data", StringComparison.Ordinal);
                actualCleanOutput = actualMatched ? actualFullOutput : string.Empty;
            }
            else
            {
                actualMatched = !string.Equals(actualFullOutput, "__R", StringComparison.Ordinal);
                actualCleanOutput = actualFullOutput;
            }

            totalCases++;

            if (actualMatched != expectedMatched ||
                actualEndOffset != expectedEndOffset ||
                !string.Equals(actualFullOutput, expectedFullOutput, StringComparison.Ordinal) ||
                !string.Equals(actualCleanOutput, expectedCleanOutput, StringComparison.Ordinal))
            {
                if (failures.Count < 25)
                {
                    failures.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{file}:{lineNo} [{ruleType}] ({caseLabel}): " +
                        $"expected (matched={expectedMatched}, end={expectedEndOffset}, out='{expectedFullOutput}') " +
                        $"actual (matched={actualMatched}, end={actualEndOffset}, out='{actualFullOutput}')"));
                }
            }
        }

        Assert.Equal(1148, seenRules.Count);
        Assert.True(totalCases >= 6400, $"Expected at least 6400 oracle cases, ran {totalCases}");
        Assert.True(
            failures.Count == 0,
            $"Oracle mismatches ({failures.Count} shown):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    [Fact]
    public void PosixRegexEnforcesLeftmostLongestWhereOrderedAlternationDiverges()
    {
        // 1. msooxml:38 - ordered alternation stops at `docProps` (len 8), whereas
        // POSIX ERE leftmost-longest extends across `.*\.png` to match 18 bytes.
        ReadOnlySpan<byte> msooxmlPat = @"\[Content_Types\]\.xml|_rels/\.rels|docProps|customXml|.*\.md|.*\.png"u8;
        Assert.True(PosixRegex.TryCompile(msooxmlPat, ignoreCase: false, parser: null, out PosixRegex? rx1));
        Assert.NotNull(rx1);
        Assert.True(rx1!.TryMatch("docProps/media.pngPK"u8, out int so1, out int len1));
        Assert.Equal(0, so1);
        Assert.Equal(18, len1);

        // 2. ruby:45 - ordered alternation picks `module` (len 6) on `module_function`,
        // whereas POSIX leftmost-longest picks `module_function` (len 15).
        ReadOnlySpan<byte> rubyPat = @"(^|[[:space:]];)(def|class|module|include|autoload|module_function)[[:space:](;]"u8;
        Assert.True(PosixRegex.TryCompile(rubyPat, ignoreCase: false, parser: null, out PosixRegex? rx2));
        Assert.NotNull(rx2);
        Assert.True(rx2!.TryMatch("module_function "u8, out int so2, out int len2));
        Assert.Equal(0, so2);
        Assert.Equal(16, len2);

        // 3. windows:666 - ordered alternation stops before '>' on `foo>bar.hlp`,
        // whereas POSIX leftmost-longest matches `foo>bar.hlp` via `.*\.hlp`.
        ReadOnlySpan<byte> winPat = @"^([^\r>]*|.*\.hlp)"u8;
        Assert.True(PosixRegex.TryCompile(winPat, ignoreCase: true, parser: null, out PosixRegex? rx3));
        Assert.NotNull(rx3);
        Assert.True(rx3!.TryMatch("foo>bar.HLP\r\n"u8, out int so3, out int len3));
        Assert.Equal(0, so3);
        Assert.Equal(11, len3);

        // 4. Repeated alternation `(a|ab)+` on `abab`: leftmost-longest is (0, 4),
        // whereas PCRE/.NET NonBacktracking stops at (0, 3) ("aba").
        Assert.True(PosixRegex.TryCompile("(a|ab)+"u8, ignoreCase: false, parser: null, out PosixRegex? rx4));
        Assert.True(rx4!.TryMatch("abab!"u8, out int so4, out int len4));
        Assert.Equal(0, so4);
        Assert.Equal(4, len4);
    }

    // Group 0 offsets from glibc regexec (REG_EXTENDED | REG_NEWLINE, C locale).
    [Theory]
    [InlineData("^word", "x\rword\nword!", false, 7, 4)]
    [InlineData("^b", "a\rb", false, -1, 0)]
    [InlineData("^$", "", false, 0, 0)]
    [InlineData("^x", "", false, -1, 0)]
    [InlineData("^$", "last\n", false, 5, 0)]
    [InlineData("^$", "last\r\n\0more", false, 6, 0)]
    [InlineData("^x", "z\0\nx", false, -1, 0)]
    [InlineData("^x", "z\nX\0tail", true, 2, 1)]
    [InlineData("(^foo|^foobar)", "bad\nfoobar!\nfoo", false, 4, 6)]
    [InlineData("^A\nB+|^B", "no\nA\nBBBB", false, 3, 6)]
    [InlineData("^a\nzz|^X", "--\na\nX", false, 5, 1)]
    [InlineData("^(|a+)", "!aaa\naaa", false, 0, 0)]
    [InlineData("(^a|^b){1,2}", "!\nB", true, 2, 1)]
    [InlineData("^foo|bar", "zzbar", false, 2, 3)]
    [InlineData("(^a)?b", "zzb", false, 2, 1)]
    [InlineData("(^a){0}b", "zzb", false, 2, 1)]
    [InlineData("\\^x", "--^x", false, 2, 2)]
    [InlineData("^needle", "not a match not a match not a match not a match not a match not a match not a match not a match not a match not a match not a match not a match \nneedle", false, 145, 6)]
    [InlineData("aba", "xxaaba", false, 3, 3)]
    [InlineData("a(ab|b)", "--aab", false, 2, 3)]
    [InlineData("a(a+z|b)", "-aaaaab", false, 5, 2)]
    [InlineData("[a-c]+", "\n--caBca!", true, 3, 5)]
    [InlineData("[^ab]+", "a\nb\u0080Z", false, 3, 2)]
    [InlineData("[[:space:]]x", "--\nx", false, 2, 2)]
    [InlineData("[\u008a]z", "\u00e9\u008az", false, 1, 2)]
    [InlineData("z", "xxxx\0z", false, -1, 0)]
    [InlineData("[a-z]", "", false, -1, 0)]
    [InlineData("z?|q", "x", false, 0, 0)]
    [InlineData("x$", "\0x", false, -1, 0)]
    [InlineData("a|[b]", "--b", false, 2, 1)]
    [InlineData("a|ab", "ab", false, 0, 2)]
    [InlineData("(a|ab)+", "--abab!", false, 2, 4)]
    [InlineData("a*(ab)?", "aaab", false, 0, 4)]
    [InlineData("[[:alpha:]]", "\u00e9Z", false, 1, 1)]
    [InlineData("[[:space:]]x", "\u00a0x\tx", false, 2, 2)]
    [InlineData("x\0unread", "--X!", true, 2, 1)]
    [InlineData("(ab|a){2}", "--aAB", true, 2, 3)]
    [InlineData("[^;]+$", "AES256\r\nrest", false, 0, 7)]
    public void CandidateStartsPreserveNativeMatchOffsets(string pattern, string input, bool ignoreCase, int expectedStart, int expectedLength)
    {
        Assert.True(PosixRegex.TryCompile(Encoding.Latin1.GetBytes(pattern), ignoreCase, parser: null, out PosixRegex? regex));
        byte[] bytes = Encoding.Latin1.GetBytes(input);
        for (int visit = 0; visit < 3; visit++) // first-use NFA, lazy construction, cached filter
        {
            bool matched = regex!.TryMatch(bytes, out int start, out int length);
            Assert.Equal(expectedStart >= 0, matched);
            Assert.Equal(Math.Max(expectedStart, 0), start);
            Assert.Equal(expectedLength, length);
        }
    }

    [Fact]
    public void LargeAcceptedByteProgramStillMatchesIfTheStandardEngineDeclinesIt()
    {
        Assert.True(PosixRegex.TryCompile("^a{700}b{700}$"u8, false, null, out var regex));
        byte[] bytes = Encoding.ASCII.GetBytes(new string('a', 700) + new string('b', 700));
        Assert.False(regex!.TryMatch("x"u8, out _, out _));
        Assert.True(regex.TryMatch(bytes, out int start, out int length));
        Assert.Equal(0, start);
        Assert.Equal(bytes.Length, length);
        Assert.False(regex.TryMatch(bytes.AsSpan(1), out _, out _));
    }

    [Fact]
    public void ConcurrentCallersDoNotShareWidenedWindowsOrMatchState()
    {
        Assert.True(PosixRegex.TryCompile("a|ab"u8, false, null, out var regex));
        byte[] miss = Encoding.ASCII.GetBytes(new string('x', 2048));
        byte[] hit = (byte[])miss.Clone();
        hit[^2] = (byte)'a';
        hit[^1] = (byte)'b';
        Parallel.For(0, 64, i =>
        {
            bool expected = (i & 1) == 0;
            bool matched = regex!.TryMatch(expected ? hit : miss, out int start, out int length);
            Assert.Equal(expected, matched);
            Assert.Equal(expected ? hit.Length - 2 : 0, start);
            Assert.Equal(expected ? 2 : 0, length);
        });
    }

    [Fact]
    public void PosixRegexDollarMatchesBeforeLfWithoutStrippingCr()
    {
        // Under REG_NEWLINE, `$` matches right before `\n` (not before `\r\n`),
        // so `[^;]+$` on `AES256\r\nrest` includes `\r` in the match (length 7).
        Assert.True(PosixRegex.TryCompile("[^;]+$"u8, ignoreCase: false, parser: null, out PosixRegex? rx));
        Assert.NotNull(rx);
        Assert.True(rx!.TryMatch("AES256\r\nrest"u8, out int so, out int len));
        Assert.Equal(0, so);
        Assert.Equal(7, len);
    }

    [Fact]
    public void RegexMaxOptionClampsSearchWindow()
    {
        const string magicText = "0\tregex\tFOUND_[0-9]+\thit=%s\n";
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(magicText));
        MagicDatabase db = MagicDatabase.Load(stream);

        byte[] payload = new byte[512];
        Array.Fill(payload, (byte)'_');
        Encoding.ASCII.GetBytes("FOUND_42\n").CopyTo(payload, 200);

        // Default RegexMax (8192) finds it at offset 200.
        Assert.Equal("hit=FOUND_42, ASCII text, with very long lines (303)", new Magic(db).Identify(payload).Description);

        // Lowering RegexMax to 100 clamps the search window before offset 200.
        var clampedOptions = new MagicOptions { RegexMax = 100 };
        Assert.Equal("ASCII text, with very long lines (303)", new Magic(db, MagicFlags.None, clampedOptions).Identify(payload).Description);
    }

    [Fact]
    public void RegexOffsetStartAndTrimFlagsMatchUpstream()
    {
        const string magicText =
            "0\tbyte\tx\troot\n" +
            ">0\tregex/sT\t[[:space:]]+[A-Z]+[[:space:]]+\ttrimmed=[%s]\n" +
            ">>&0\toffset\tx\tstart=%llu\n";
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(magicText));
        MagicDatabase db = MagicDatabase.Load(stream);

        byte[] input = Encoding.ASCII.GetBytes("123   HELLO   !\n");
        string actual = new Magic(db).Identify(input).Description;
        // Match starts at index 3 ("   HELLO   "), trimmed output is "HELLO",
        // and `/s` leaves continuation offset at match start (3) instead of match end (14).
        Assert.Equal("root trimmed=[HELLO] start=3", actual);
    }

    [Fact]
    public void SearchInclusiveVsExclusiveRangeBoundaryMatchesUpstream()
    {
        // Upstream softmagic.c:2342-2361:
        // - `search/5` (str_flags == 0) searches `str_range + slen` bytes, so index 5 MATCHES.
        // - `search/5/c` (str_flags != 0) loops `idx < str_range`, so index 5 DOES NOT MATCH (index 4 does).
        const string magicPlain = "0\tsearch/5\tABC\tfound-plain\n";
        const string magicFlags = "0\tsearch/5/c\tABC\tfound-flags\n";

        using var s1 = new MemoryStream(Encoding.ASCII.GetBytes(magicPlain));
        using var s2 = new MemoryStream(Encoding.ASCII.GetBytes(magicFlags));
        MagicDatabase dbPlain = MagicDatabase.Load(s1);
        MagicDatabase dbFlags = MagicDatabase.Load(s2);

        byte[] atIndex5 = "12345ABC__"u8.ToArray();
        byte[] atIndex4 = "1234ABC___"u8.ToArray();

        Assert.Equal("found-plain, ASCII text, with no line terminators", new Magic(dbPlain).Identify(atIndex5).Description);
        Assert.Equal("ASCII text, with no line terminators", new Magic(dbFlags).Identify(atIndex5).Description);
        Assert.Equal("found-flags, ASCII text, with no line terminators", new Magic(dbFlags).Identify(atIndex4).Description);
    }

    [Fact]
    public void PosixRegexRejectsInvalidSyntaxAndExcessiveAutomata()
    {
        // Unbalanced parentheses / bracket / trailing backslash / empty interval / reversed range.
        Assert.False(PosixRegex.TryCompile("(abc"u8, ignoreCase: false, parser: null, out _));
        Assert.False(PosixRegex.TryCompile("abc)"u8, ignoreCase: false, parser: null, out _));
        Assert.False(PosixRegex.TryCompile("[abc"u8, ignoreCase: false, parser: null, out _));
        Assert.False(PosixRegex.TryCompile("abc\\"u8, ignoreCase: false, parser: null, out _));
        Assert.False(PosixRegex.TryCompile("a{}"u8, ignoreCase: false, parser: null, out _));
        Assert.False(PosixRegex.TryCompile("a{5,2}"u8, ignoreCase: false, parser: null, out _));
        Assert.False(PosixRegex.TryCompile("[z-a]"u8, ignoreCase: false, parser: null, out _));
        Assert.False(PosixRegex.TryCompile("[[:bogus:]]"u8, ignoreCase: false, parser: null, out _));

        // Nested bounded quantifiers exceeding MaxInstructions (16,384) fail cleanly at compile time.
        Assert.False(PosixRegex.TryCompile("(a{200}){200}"u8, ignoreCase: false, parser: null, out _));

        // Valid POSIX ERE quirks accepted by glibc regcomp:
        // - Unmatched `]` outside `[...]` is literal.
        // - `\` inside `[...]` is literal.
        // - `{,2}` (no leading digit) is literal `{,2}`.
        Assert.True(PosixRegex.TryCompile("a]b"u8, ignoreCase: false, parser: null, out PosixRegex? rxBracket));
        Assert.True(rxBracket!.TryMatch("a]b"u8, out _, out int bLen) && bLen == 3);

        Assert.True(PosixRegex.TryCompile(@"[a\b]+"u8, ignoreCase: false, parser: null, out PosixRegex? rxBackslash));
        Assert.True(rxBackslash!.TryMatch(@"a\ba"u8, out _, out int bsLen) && bsLen == 4);

        Assert.True(PosixRegex.TryCompile("a{,2}"u8, ignoreCase: false, parser: null, out PosixRegex? rxBrace));
        Assert.False(rxBrace!.TryMatch("aa"u8, out _, out _));
        Assert.True(rxBrace.TryMatch("a{,2}"u8, out _, out int brLen) && brLen == 5);
    }

    [Fact]
    public void RegexLineCountWindowMatchesUpstreamMemchrQuirk()
    {
        // Upstream `mcopy` (`softmagic.c:1422-1436`) increments `b` INSIDE the loop body
        // (`if (b < end - 1 && b[0] == '\n') b++; last = b;`) AND AGAIN in the `for` header
        // (`b++`), and finally copies `slen` bytes and overwrites `copy[--slen] = '\0'`.
        // Ensure lines are >= 2 chars and followed by a trailing byte so `copy[--slen]`
        // preserves the full `TARGET` token on line 3.
        const string magic1L = "0\tregex/1l\tTARGET\thit-1l\n";
        const string magic3L = "0\tregex/3l\tTARGET\thit-3l\n";

        using var s1 = new MemoryStream(Encoding.ASCII.GetBytes(magic1L));
        using var s3 = new MemoryStream(Encoding.ASCII.GetBytes(magic3L));
        MagicDatabase db1 = MagicDatabase.Load(s1);
        MagicDatabase db3 = MagicDatabase.Load(s3);

        byte[] input = Encoding.ASCII.GetBytes("line1\nline2\nTARGET\nline4\n");
        Assert.Equal("ASCII text", new Magic(db1).Identify(input).Description);
        Assert.Equal("hit-3l, ASCII text", new Magic(db3).Identify(input).Description);
    }
}
