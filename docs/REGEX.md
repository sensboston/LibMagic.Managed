# Regex Decision and Design (`FILE_REGEX`)

This document describes how `FILE_REGEX` rules are implemented in `LibMagic.Managed`,
based on the complete inventory of `magic/Magdir/*` at upstream tag `FILE5_48`
(`eb754ace19fed5481d8142426543100a2d6bae4e`).

## 1. Summary

`PosixRegex` (`src/LibMagic.Managed/Engine/PosixRegex.cs`) is a dedicated, linear-time byte-level
Thompson NFA with min-start tracking for exact POSIX ERE leftmost-longest matching
(`REG_EXTENDED | REG_NEWLINE` under `LC_CTYPE=C`). A translation to .NET `Regex` was evaluated
and rejected for the reasons below.

The byte NFA always decides matches and offsets. With the opt-in [Regex prefilter](BENCHMARKS.md#regex-prefilter),
a reused rule can use a bounded filter to answer **no match**. It receives the *language* of the validated ERE and a one-to-one
Latin-1 window. It never provides a match offset. All hits and all unsupported filters
still run the byte automaton. No backtracking engine or dynamic code is required.

Empirical testing across all 368 `Magdir` `FILE_REGEX` rules and synthetic edge cases against native
glibc `regcomp`/`regexec` (`FILE5_48`) identified the following issues for a direct substitution with `.NET Regex`
(`RegexOptions.NonBacktracking`):
1. **Ordered alternation vs POSIX leftmost-longest**: Across probe inputs for all 368 `Magdir` regexes,
   ordered alternation produced **7 concrete `(rm_so, rm_eo)` mismatches** on `msooxml:38` (`(0, 9)` vs
   `(0, 18)`, shifting `>>>&26` by +9 bytes), `ruby:45` (`(0, 5)` vs `(0, 10)`, shifting `>>&0`), and
   `windows:666` (`(0, 3)` vs `(0, 11)`, truncating `%s` output). Furthermore, `\G` is **unsupported**
   with `RegexOptions.NonBacktracking` in .NET (throws `NotSupportedException`), and top-level branch
   splitting does not fix repeated group alternation such as `(a|ab)+` on `"abab"` (`(0, 3)` vs POSIX
   `(0, 4)`).
2. **LF, not CRLF normalization**: Under POSIX `REG_NEWLINE`, `$`
   matches immediately before `\n` (not before `\r\n`), so `[^;]+$` on `"AES256\r\nfoo"` matches 7 bytes
   (`"AES256\r"`). Use `Multiline` on the unchanged widened bytes for this anchor, not CR stripping
   or a lookaround rewrite (`NonBacktracking` does not support lookarounds).
3. **POSIX ERE syntax edge cases**: Unmatched `]` outside `[...]` is literal in POSIX ERE (17 rules in
   `windows`), `\` inside `[...]` is literal (`animation:857`), `{,n}` (missing lower bound) is treated
   as literal `{,n}` in glibc ERE (`regcomp` `rc=0`), and `[[:space:]]` / `[[:punct:]]` follow strict
   ASCII `LC_CTYPE=C`.
4. **Zero-copy `ReadOnlySpan<byte>` execution & NativeAOT**: A byte-level Thompson NFA (`PosixRegex`)
   runs directly on `ReadOnlySpan<byte>` without Latin-1 `string` allocation, uses zero `Reflection.Emit`
   (100% NativeAOT/trim-safe), enforces a hard state cap (`MaxInstructions = 16,384`; largest `Magdir`
   NFA is 555 states) plus `MAGIC_PARAM_REGEX_MAX` (`8192` bytes default), and guarantees strict
   `O(inputLength * stateCount)` linear time with zero backtracking. Verified against native glibc
   `regexec` across **13,752 `(pattern, input)` pairs (all 368 `Magdir` rules + 14 tricky synthetic
   EREs) with 0 mismatches**, and across **6,471 end-to-end `Magdir` `search`/`regex` oracle cases**.

---

## 2. Evidence from the `Magdir` Regex Inventory

From `docs/INVENTORY.md` (Section 6), across all 357 files and 25,013 rules in `magic/Magdir/*`:

| Metric | Count | Share of `FILE_REGEX` |
| :--- | ---: | ---: |
| Total `FILE_REGEX` rules | 368 | 100.0% |
| Unique regex patterns (after `getstr` unescaping) | 312 | - |
| `Magdir` files containing `regex` rules | 73 | - |
| Top-level `regex` rules (`cont_level == 0`) | 76 | 20.7% |
| Continuation `regex` rules (`cont_level > 0`) | 292 | 79.3% |
| Relation `=` | 366 | 99.5% |
| Relation `!` (negated match) | 2 | 0.5% |
| Modifier `/l` (`REGEX_LINE_COUNT`) | 40 | 10.9% |
| Modifier `/c` (`STRING_IGNORE_LOWERCASE` -> `REG_ICASE`) | 30 | 8.2% |
| Modifier `/s` (`REGEX_OFFSET_START`) | 9 | 2.4% |
| Modifier `/b` (`STRING_BINTEST`) | 3 | 0.8% |
| Modifier `/t` (`STRING_TEXTTEST`) | 3 | 0.8% |
| Modifier `/T` (`STRING_TRIM`) | 3 | 0.8% |
| Explicit numeric range (`regex/N...`) | 83 | 22.6% |

### 2.1 POSIX Constructs Present in `Magdir`

| Construct | Rules | Total Tokens | Details |
| :--- | ---: | ---: | :--- |
| Bracket expressions `[...]` | 316 | - | Standard ASCII character sets and ranges under `LC_CTYPE=C`. |
| Negated brackets `[^...]` | 34 | - | Under `REG_NEWLINE`, `[^...]` never matches `\n`. |
| Start-of-line anchor `^` | 182 | - | Matches start of buffer or after `\n`. |
| End-of-line anchor `$` | 44 | - | Matches end of buffer or before `\n`. |
| Wildcard `.` | 116 | - | Matches any byte except `\n` and `\0`. |
| Bounded quantifiers `{m,n}` / `{m}` | 109 | - | Max bound in `Magdir` is 255 (`check_regex` rejects `> 1000`). |
| Grouping `(...)` | 84 | - | Used for alternation and repetition only (`nmatch = 1`). |
| Alternation `\|` (outside `[...]`) | 44 | - | 44 rules (3 other rules have literal `\|` inside `[...]`). |
| POSIX classes `[[:...:]]` | 66 | 126 | `[:space:]` (107), `[:alpha:]` (8), `[:alnum:]` (4), `[:print:]` (3), `[:digit:]` (2), `[:xdigit:]` (2). |
| Backreferences `\1`..`\9` | 0 | 0 | Not in POSIX ERE; 0 occurrences in `Magdir`. |
| Collating `[.ch.]` / equivalence `[=c=]` | 0 | 0 | 0 occurrences in `Magdir`. |
| Non-ASCII byte (`>= 0x80`) | 1 | 1 | `apple:310`: `[=.<>\|!^\x8a]{79}` (whitelisted in `src/funcs.c:731`). |
| Embedded NUL byte (`\0`) | 2 | 2 | `cad:317` (`^[ \t]*0\r?\x00$`) and `games:439` (`[a-z0-9: ]+\x00\x00`). |

---

## 3. Where Leftmost-Longest Semantics Matter

In `src/softmagic.c`, `magiccheck()` (lines 2376-2425) runs `file_regexec(ms, rx, search, 1, &pmatch, 0)`
and updates the search state on a match (`rc == 0`):

```c
ms->search.s += (int)pmatch.rm_so;
ms->search.offset += (size_t)pmatch.rm_so;
ms->search.rm_len = (size_t)(pmatch.rm_eo - pmatch.rm_so);
```

Downstream code uses these values in three ways:
1. **Pass/fail boolean (`rc == 0` vs `REG_NOMATCH`)**:
   Because POSIX ERE has no backreferences or lookarounds, the set of strings matched by an ERE is
   identical under POSIX leftmost-longest and .NET `Regex`.
2. **Match start offset (`pmatch.rm_so`)**:
   Both POSIX `regexec` and .NET `Regex` scan left-to-right from index 0 and return the match that
   starts at the **lowest index `rm_so`**. Therefore, `rm_so` is always identical between POSIX and
   .NET `Regex`.
3. **Match length (`rm_len = pmatch.rm_eo - pmatch.rm_so`)**:
   `rm_len` is consumed in only two places in `src/softmagic.c`:
   - `mprint()` (lines 808-824): when `m->desc` contains a `%s` format specifier (**109 rules** in
     `Magdir`), `mprint()` prints the `rm_len` bytes starting at `ms->search.s`.
   - `moffset()` (lines 966-970): when `(m->str_flags & REGEX_OFFSET_START) == 0` and a child
     continuation rule uses a relative offset `>&...` or `>(&...` (**53 rules** in `Magdir`),
     `moffset()` sets the continuation base offset to `ms->search.offset + rm_len` (i.e., `rm_eo`).

   Combining both cases (with 8 rules in common), **`rm_len` is used by 154 out of 368 `regex` rules**
   (and ignored by the remaining 214 rules).

### 3.1 When Can .NET `Regex` and POSIX ERE Disagree on `rm_len`?

A different end can change `%s` or the base of a relative child. Ordered alternatives
are a common cause, **not** a necessary one. For example `a*(ab)?` on `aaab` can
consume `aaa` and skip the optional group, while POSIX can consume all four bytes.
Greedy does not mean globally longest. Neither “no `|`” nor “passed the corpus”
is a safe general offset rule.

The original inventory found **10 Magdir rules** that both have explicit alternation
and expose the length through `%s` or a relative child without `/s`:

| File:Line | Pattern (after `getstr`) | Uses `%s` | Uses `>&` (no `/s`) | Alternatives Overlap at Same `rm_so`? |
| :--- | :--- | :---: | :---: | :--- |
| `android:77` | `^([^n\n]\|n[^o]\|no[^n]\|non[^e]\|none.+).*` | Yes | No | **No** - mutually exclusive prefixes, all followed by `.*` to EOL. |
| `c-lang:26` | `^#[[:space:]]*(if\|ifn)def` | No | Yes | **No** - `ifdef` and `ifndef` are disjoint. |
| `pmem:9` | `LOG\|BLK\|OBJ` | Yes | No | **No** - disjoint 3-byte literals. |
| `ruby:27` | `def [a-z]\| do$` | No | Yes | **No** - disjoint prefixes (`def ` vs ` do`). |
| `ruby:32` | `(modul\|includ)e [A-Z]\|def [a-z]` | No | Yes | **No** - disjoint prefixes. |
| `ruby:37` | `^[[:space:]]*(class\|module)[[:space:]][A-Z]` | No | Yes | **No** - disjoint (`class` vs `module`). |
| `wordprocessors:598` | `^(main\|opt)` | Yes | Yes | **No** - disjoint (`main` vs `opt`). |
| `windows:666` | `^([^\r>]*\|.*\.hlp)` | Yes | No | **Yes** - at `rm_so = 0`, `[^\r>]*` matches a shorter prefix (or 0 chars on `>foo.hlp`) before `.*\.hlp`. |
| `ruby:45` | `^[[:space:]]*def [a-z]\|def [[:alpha:]]+::[a-z]` | No | Yes | **Yes** - at line start, `def foo::bar` matches 5 chars on branch 1 vs 10 chars on branch 2. |
| `msooxml:38` | `\[Content_Types\]\.xml\|_rels/\.rels\|docProps\|customXml\|.*\.md\|.*\.png` | No | Yes | **Yes** - if `customXml/a.md` is at `0x1E`, `customXml` is 9 bytes vs `.*\.md` (14 bytes). |

The earlier native probes found differences on the last three entries. This is
an inventory of observed cases, not a proof that all other inputs and custom rules
have identical ends. The filter doesn't need such a claim: it returns no offsets.

---

## 4. Engine Design (`PosixRegex` Byte-Level Thompson NFA)

### 4.1 Search Window Preparation (Exact Match with `mcopy` and `magiccheck`)

Before invoking `PosixRegex`, `SearchRegexEvaluator` prepares the byte slice exactly as
`src/softmagic.c` (lines 1396-1446 and 2393-2409) does:
1. Compute `byteCount`:
   - If `REGEX_LINE_COUNT` (`/l`) is set: `lineCount = m.StringRange`, `byteCount = lineCount * 80`.
   - Otherwise: `lineCount = 0`, `byteCount = m.StringRange`.
   - If `byteCount == 0` or `byteCount > availableBytes`: `byteCount = availableBytes`.
   - Clamp `byteCount = Math.Min(byteCount, options.RegexMax)` (`8192` default).
   - If `lineCount > 0`, replicate the exact `memchr('\n') || memchr('\r')` line-scanning loop from
     `src/softmagic.c:1422-1436`.
2. Replicate C string termination semantics (`copy[--slen] = '\0'` and NUL byte stop):
   - If `slice.Length == 0`, pass `ReadOnlySpan<byte>.Empty` (`""`).
   - Otherwise, pass `slice[..(slice.Length - 1)]` (matching `copy[--slen] = '\0'`), and `PosixRegex`
     truncates at the first `0x00` byte just like `regexec`.

### 4.2 Compilation and Leftmost-Longest Execution (`PosixRegex`)

1. **`check_regex()` + C-string NUL truncation**:
   - Validate the raw pattern with `MagicRegexValidator.Validate()` (`src/funcs.c:692-743`).
   - Truncate the pattern byte span at the first `0x00` byte (`cad:317`, `games:439`), matching `regcomp`.
2. **POSIX ERE AST and 256-bit `LC_CTYPE=C` character classes**:
   - Bracket expressions `[...]` and `[^...]` compile into 256-bit `ByteSet256` bitmaps (`4 x ulong`).
   - Under `REG_NEWLINE`, negated brackets `[^...]` clear both `0x00` and `0x0A` (`\n`); positive
     brackets clear `0x00`.
   - All 12 POSIX character classes (`[:alnum:]`, `[:alpha:]`, `[:blank:]`, `[:cntrl:]`, `[:digit:]`,
     `[:graph:]`, `[:lower:]`, `[:print:]`, `[:punct:]`, `[:space:]`, `[:upper:]`, `[:xdigit:]`) use
     exact `LC_CTYPE=C` ASCII definitions.
   - `\` inside `[...]` is treated as a literal `\` byte, and unmatched `]` outside `[...]` is treated
     as a literal `]` byte.
   - `REG_ICASE` (`/c` or `/C`) folds ASCII `A-Z` / `a-z` on literals and bracket items.
3. **Thompson NFA with min-start tracking (exact leftmost-longest in `O(N * |NFA|)` time)**:
   - Bounded quantifiers `{m}`, `{m,}`, and `{m,n}` unroll into Thompson NFA `Split` fragments
     with a hard cap of `MaxInstructions = 16,384` (all 368 `Magdir` regexes compile into at most 555
     instructions).
   - Zero-width assertions `Bol` (`^`: `pos == 0 || input[pos - 1] == '\n'`) and `Eol` (`$`:
     `pos == input.Length || input[pos] == '\n'`) are evaluated during epsilon-closure, matching
     `REG_NEWLINE` on both `\n` and `\r\n` inputs.
   - During simulation, each active NFA state `pc` tracks the **minimum match start offset `so`** that
     can reach `pc` at the current byte position. New candidate threads start at `pos` only while no
     complete match has been found (`bestSo == -1`). Whenever the accepting `Match` state is active,
     `(candSo, pos)` updates `(bestSo, bestEo)` iff `candSo < bestSo` or (`candSo == bestSo && pos > bestEo`),
     and simulation exits early as soon as no active thread with `so <= bestSo` remains alive.
   - A sufficient compile-time proof can restrict **new** candidates to start-of-line: a
     `Bol`, the first item of a sequence, all arms of an alternation, or at least one
     mandatory repetition of a proven expression. In `^a|b`, the second arm is not
     anchored; `(^a)?b` can bypass the anchor. Neither qualifies. With no threads active,
     `IndexOf` skips to just after LF (not CR), including end-of-window after a final LF.
   - Separately, if the NFA entry instruction *itself* consumes a literal or a class,
     cache its accepted bytes as `SearchValues<byte>` at compilation. With no threads
     active, `IndexOfAny` finds the next possible start in the NUL-truncated span. No
     prefix is guessed through a split, optional or empty match. Both filters leave
     all existing threads and earliest-start/longest-end updates to the same NFA.
     See [benchmarks](BENCHMARKS.md).

4. **Opt-in negative-only prefilter on reuse**: the first visit uses the NFA alone. On reuse,
   `PosixRegex` lazily renders the validated ERE for `RegexOptions.NonBacktracking`;
   a declined expression is cached as no filter. A negative `IsMatch` avoids the NFA
   scratch arrays and scan. A positive result, including an empty match, takes the
   ordinary byte path on the *original* window. See the [implementation](../src/LibMagic.Managed/Engine/PosixRegex.Prefilter.cs)
   and [benchmarks](BENCHMARKS.md#regex-prefilter).
