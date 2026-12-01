# LibMagic.Managed Architecture

This document defines the architecture of `LibMagic.Managed`, a fully managed C# port of
`libmagic` pinned to upstream tag `FILE5_48` (`eb754ace19fed5481d8142426543100a2d6bae4e`).

## 1. Upstream C Files to C# Mapping

The table below maps every source and header file in `src/Makefile.am` (`libmagic_la_SOURCES`)
to its corresponding C# file(s) and responsibility in `LibMagic.Managed`.

| Upstream File | Lines (`FILE5_48`) | C# Target File(s) | Responsibility |
| :--- | ---: | :--- | :--- |
| `src/magic.h.in` | 172 | `src/LibMagic.Managed/MagicFlags.cs`, `src/LibMagic.Managed/MagicOptions.cs` | Public flags (`MAGIC_*`) and parameter limits (`MAGIC_PARAM_*`). |
| `src/magic.c` | 599 | `src/LibMagic.Managed/Magic.cs`, `src/LibMagic.Managed/MagicDatabase.cs`, `src/LibMagic.Managed/MagicResult.cs` | Public API entry points (`Identify`, `IdentifyFile`, `MagicDatabase.Load`, `MagicDatabase.Default`). |
| `src/file.h` | 757 | `src/LibMagic.Managed/Internal/MagicRule.cs`, `src/LibMagic.Managed/Internal/MagicTypes.cs`, `src/LibMagic.Managed/Internal/EvaluationContext.cs` | Core rule definitions, `FILE_*` type constants, operator flags, and per-evaluation state. |
| `src/apprentice.c` | 3701 | `src/LibMagic.Managed/Compiler/MagicTextParser.cs`, `src/LibMagic.Managed/Compiler/MagicStrengthCalculator.cs`, `src/LibMagic.Managed/Database/MagicBinaryReader.cs`, `tools/MagicCompiler/MagicBinaryWriter.cs` | Parses `magic(5)` text files, calculates rule strength (`file_magic_strength`), sorts top-level rules, classifies `BINTEST`/`TEXTTEST`, and reads/writes compiled binary databases. |
| `src/softmagic.c` | 2502 | `src/LibMagic.Managed/Engine/SoftMagicEngine.cs`, `src/LibMagic.Managed/Engine/SoftMagicFormatter.cs` | Evaluates compiled rules (`file_softmagic`, `match`, `mget`, `msetoffset`, `moffset`, `mcopy`, `mconvert`, `magiccheck`, `mprint`, `handle_annotation`, `varexpand`). |
| `src/funcs.c` | 936 | `src/LibMagic.Managed/Engine/IdentificationPipeline.cs`, `src/LibMagic.Managed/Engine/OutputBuffer.cs`, `src/LibMagic.Managed/Engine/GuidHelper.cs`, `src/LibMagic.Managed/Regex/PosixRegex.cs` | Orchestrates the detection pipeline (`file_buffer`, `file_default`), output buffer formatting (`file_printf`, `file_printable`, `file_push_buffer`), GUID parsing/formatting, and regex compilation/execution wrappers. |
| `src/print.c` | 325 | `src/LibMagic.Managed/Engine/ValueFormatter.cs` | Formats timestamps (`file_fmtdatetime`), MS-DOS dates/times (`file_fmtdate`, `file_fmttime`), varints (`file_fmtvarint`), and octal numbers (`file_fmtnum`). |
| `src/buffer.c` | 128 | `src/LibMagic.Managed/Engine/InputBuffer.cs` | Manages the input byte span (`fbuf`/`flen`) and lazy end-of-stream buffer (`ebuf`/`elen`) for negative offsets (`OFFNEGATIVE`). |
| `src/encoding.c` | 716 | `src/LibMagic.Managed/Builtins/EncodingDetector.cs` | Detects character encodings (ASCII, UTF-8, UTF-7, UTF-16LE/BE, UTF-32LE/BE, ISO-8859-1, extended ASCII, EBCDIC) and decodes code points (`file_encoding`, `file_looks_utf8`). |
| `src/ascmagic.c` | 373 | `src/LibMagic.Managed/Builtins/AscMagicAnalyzer.cs`, `src/LibMagic.Managed/Builtins/TextTokenTable.cs` | Runs text softmagic over UTF-8 re-encoded text and reports text properties (line endings, long lines, escape sequences, and `names.h` language tokens). |
| `src/is_json.c` | 485 | `src/LibMagic.Managed/Builtins/JsonDetector.cs` | Built-in RFC 8259 JSON and JSON Lines detector (`file_is_json`). |
| `src/is_csv.c` | 239 | `src/LibMagic.Managed/Builtins/CsvDetector.cs` | Built-in RFC 4180 CSV detector (`file_is_csv`). |
| `src/is_tar.c`, `src/tar.h` | 290 | `src/LibMagic.Managed/Builtins/TarDetector.cs` | Built-in UNIX, POSIX ustar, and GNU tar archive detector (`file_is_tar`). |
| `src/is_simh.c` | 167 | `src/LibMagic.Managed/Builtins/SimhDetector.cs` | Built-in SIMH tape image detector (`file_is_simh`). |
| `src/der.c`, `src/der.h` | 428 | `src/LibMagic.Managed/Builtins/DerMatcher.cs` | ASN.1 DER tag/length parser and comparator (`der_offs`, `der_cmp`) for `FILE_DER` rules. |
| `src/readelf.c`, `src/readelf.h`, `src/elfclass.h` | 2751 | `src/LibMagic.Managed/Builtins/Elf/ElfAnalyzer.cs`, `src/LibMagic.Managed/Builtins/Elf/ElfStructures.cs` | Built-in 32/64-bit ELF header, program/section headers, notes, capabilities, dynamic section, and build-id inspector (`file_tryelf`). |
| `src/cdf.c`, `src/cdf_time.c`, `src/readcdf.c`, `src/cdf.h` | 2671 | `src/LibMagic.Managed/Builtins/Cdf/CdfReader.cs`, `src/LibMagic.Managed/Builtins/Cdf/CdfTime.cs`, `src/LibMagic.Managed/Builtins/Cdf/CdfAnalyzer.cs`, `src/LibMagic.Managed/Builtins/Cdf/CdfStructures.cs` | Built-in Microsoft Compound Document File (OLE2) parser and summary property inspector (`file_trycdf`). |
| `src/compress.c` | 1105 | `src/LibMagic.Managed/Compression/CompressionHandler.cs`, `src/LibMagic.Managed/IDecompressor.cs`, `src/LibMagic.Managed/MagicCompressionFormat.cs` | Compressed stream detection and decompression (`file_zmagic`) using `System.IO.Compression` (gzip, zlib, deflate, brotli) and pluggable `IDecompressor` implementations. External `fork`/`exec` helpers are omitted. |
| `src/fsmagic.c` | 412 | `src/LibMagic.Managed/Engine/FileSystemMagic.cs` | Filesystem stat checks (`file_fsmagic`) for `IdentifyFile(string)` (directories, symlinks, empty files, special files). |
| `src/swap.c`, `src/swap.h` | 150 | `src/LibMagic.Managed/Internal/EndianHelper.cs` | Replaced by `System.Buffers.Binary.BinaryPrimitives` and middle-endian (`ME32`) helper methods. |
| `src/apptype.c` | 140 | *(skipped)* | OS/2 EMX executable application type check. Skipped (OS/2 only); `MagicFlags.NoCheckApptype` is kept for flag compatibility. |
| `src/file.c`, `src/seccomp.c`, `src/landlock.c`, `src/file_opts.h`, `src/mygetopt.h` | - | *(not ported)* | CLI frontend and Linux kernel sandboxing; out of scope for the managed library. |

---

## 2. C Struct and Union to C# Type Mapping

### 2.1 `struct magic` (`src/file.h:223-392`) -> `MagicRule`

In C, `struct magic` is a 432-byte fixed-layout struct with inline fixed-length character buffers.
In C#, the parser fills internal `MagicRule` objects. They are stored in prepared order
in a single rule array. Section 4.2 describes the more compact on-disk layout.

| C Field (`struct magic`) | C Type | C# Property / Field (`MagicRule`) | C# Type | Notes |
| :--- | :--- | :--- | :--- | :--- |
| `flag` | `uint16_t` | `Flags` | `RuleFlags` (`ushort`) | Bitmask: `INDIR` (`0x01`), `OFFADD` (`0x02`), `INDIROFFADD` (`0x04`), `UNSIGNED` (`0x08`), `NOSPACE` (`0x10`), `BINTEST` (`0x20`), `TEXTTEST` (`0x40`), `OFFNEGATIVE` (`0x80`), `OFFPOSITIVE` (`0x100`). |
| `cont_level` | `uint8_t` | `ContinuationLevel` | `byte` | Nesting level of `>` (0..30 in `Magdir`). |
| `factor` | `uint8_t` | `StrengthFactor` | `byte` | Operand of `!:strength`. |
| `reln` | `uint8_t` | `Relation` | `byte` | `'='`, `'!'`, `'<'`, `'>'`, `'&'`, `'^'`, or `'x'`. |
| `vallen` | `uint8_t` | `ValueLength` | `byte` | Length of unescaped pattern bytes (`0..128`). |
| `type` | `uint8_t` | `Type` | `MagicFileType` (`byte`) | `FILE_INVALID` (0) through `FILE_OCTAL` (61). |
| `in_type` | `uint8_t` | `IndirectType` | `MagicFileType` (`byte`) | Pointer value type for `INDIR` offsets. |
| `in_op` | `uint8_t` | `IndirectOp` | `MagicOperator` (`byte`) | Low 3 bits: `FILE_OPAND`..`FILE_OPMODULO`; flags: `FILE_OPSIGNED` (`0x20`), `FILE_OPINVERSE` (`0x40`), `FILE_OPINDIRECT` (`0x80`). |
| `mask_op` | `uint8_t` | `MaskOp` | `MagicOperator` (`byte`) | Operator and `FILE_OPINVERSE` flag for numeric/date masks. |
| `cond` | `uint8_t` | `Condition` | `RuleCondition` (`byte`) | `COND_NONE` (0), `COND_IF` (1), `COND_ELIF` (2), `COND_ELSE` (3). |
| `factor_op` | `uint8_t` | `StrengthFactorOp` | `byte` | `'\0'`, `'+'`, `'-'`, `'*'`, `'/'`. |
| `offset` | `int32_t` | `Offset` | `int` | Primary byte offset (positive or negative magnitude). |
| `in_offset` | `int32_t` | `IndirectOffset` | `int` | Secondary offset / operand inside `(...)`. |
| `lineno` | `uint32_t` | `LineNumber` | `uint` | Line number in source magic file. |
| `_u._mask` (`num_mask`) | `uint64_t` | `NumericMask` | `ulong` | Mask / arithmetic operand for numeric and date types. |
| `_u._s._count` (`str_range`) | `uint32_t` | `StringRange` | `uint` | Byte or line count limit for `string`, `search`, `regex`. |
| `_u._s._flags` (`str_flags`) | `uint32_t` | `StringFlags` | `StringModifierFlags` (`uint`) | `STRING_COMPACT_WHITESPACE`..`STRING_FULL_WORD`, `PSTRING_*`, `REGEX_*`, `INDIRECT_RELATIVE`. |
| `value` | `union VALUETYPE` | `Value` | `ExtractedValue` | All scalar and pattern views share the same 128 bytes. |
| `desc[MAXDESC]` | `char[64]` | `Description` | `string` | Latin-1 byte mapping, including the hidden source name after a leading NUL. |
| `mimetype[MAXMIME]` | `char[80]` | `MimeType` | `string` | Deduplicated on disk via the annotation and string tables. |
| `apple[8]` | `char[8]` | `AppleType` | `string` | Up to 8 original bytes. |
| `ext[MAXEXT]` | `char[120]` | `Extensions` | `string` | The original extension list. |
| *(managed)* | - | `SourceFile`, `CompiledRegex` | `string`, `PosixRegex?` | Source for diagnostics; derived regex cache for matching. |
| *(computed)* | - | `NextSiblingIndex` | `int` | Precomputed index of the next rule at `<= ContinuationLevel` for O(1) subtree skipping on failed matches. |

### 2.2 `union VALUETYPE` (`src/file.h:204-221`) -> `ExtractedValue`

`ExtractedValue` stores the raw union in one little-endian 128-byte array.
Numeric accessors, including floating point and both halves of a GUID, overlay
that array using `BinaryPrimitives`. `ReadBytes` / `WriteBytes` access patterns
without a cast. There is no separate pattern length in the union: `ValueLength`
is a rule field. The same type represents an extracted value during evaluation.

### 2.3 `struct mlist` (`src/file.h:439-445`) -> `MagicDatabase`

The prepared array holds both upstream lists: strength-sorted regular trees
(`mlist[0]`) followed by sorted `name` definitions (`mlist[1]`). All indexes
refer to that one array, so sibling jumps are identical for text and LMDB.
The BINTEST and TEXTTEST indexes each hold `(Start, Count)` slices in match
order. `use` resolves a name via a frozen ordinal dictionary of slices, not a
scan. The per-rule `CompiledRegex` caches correspond to upstream `magic_rxcomp`.

Both the text and compiled loaders derive a first-byte index
from the ordered pass slices. An outer pass over a nonempty window can skip
provable literal misses, retaining the first miss in each run for its effects
on limits and evaluation state. Empty windows, named and indirect evaluation
keep their original paths. The index belongs to the loaded database: it adds
no LMDB field, public API or configuration switch.

### 2.4 `struct magic_set`, `struct cont`, `struct level_info`, `struct out` (`src/file.h:457-534`) -> `Magic`, `MagicOptions`, and `EvaluationContext`

For the public contract, see [API](API.md).

In C, `struct magic_set` mixes immutable database pointers, configuration parameters, and mutable
per-call state (`o.buf`, `c.li`, `offset`, `eoffset`, `search`, `ms_value`, `error`), which makes a
single `magic_t` handle non-thread-safe for concurrent `magic_buffer()` calls.

In C#, we separate these into three types:
1. **`MagicDatabase`**: Immutable compiled rules (shared across the process).
2. **`Magic`** + **`MagicOptions`**: Binds immutable flags and limits to a shared `MagicDatabase`. The `MAGIC_PARAM_*` defaults are:
   - `IndirMax` (`FILE_INDIR_MAX = 50`)
   - `NameMax` (`FILE_NAME_MAX = 150`)
   - `ElfPhNumMax` (`FILE_ELF_PHNUM_MAX = 2048`)
   - `ElfShNumMax` (`FILE_ELF_SHNUM_MAX = 32768`)
   - `ElfNotesMax` (`FILE_ELF_NOTES_MAX = 256`)
   - `RegexMax` (`FILE_REGEX_MAX = 8192`)
   - `BytesMax` (`FILE_BYTES_MAX = 7 * 1024 * 1024`)
   - `EncodingMax` (`FILE_ENCODING_MAX = 64 * 1024`)
   - `ElfShSizeMax` (`FILE_ELF_SHSIZE_MAX = 128 * 1024 * 1024`)
   - `MagWarnMax` (`FILE_MAGWARN_MAX = 64`)
3. **`EvaluationContext`** (internal per-call state allocated on each `Identify` invocation):

| C Field in `struct magic_set` | C# Field in `EvaluationContext` | C# Type |
| :--- | :--- | :--- |
| `c` (`struct cont`: `len`, `struct level_info *li`) | `ContinuationLevels` | `LevelInfo[]` (`struct LevelInfo { int Offset; bool GotMatch; bool LastMatch; RuleCondition LastCond; }`) |
| `o` (`struct out`: `buf`, `blen`, `pbuf`) | `Output` | `OutputBuffer` (wraps `StringBuilder` + stack of pushed buffers for `file_push_buffer` / `file_pop_buffer`) |
| `offset` | `Offset` | `uint` |
| `eoffset` | `EndOffset` | `uint` |
| `error`, `event_flags` | `ErrorMessage`, `HadError` | `string?`, `bool` |
| `flags` | `Flags` | `MagicFlags` |
| `file`, `line` | `CurrentFile`, `CurrentLine` | `string?`, `uint` |
| `mode` | `FileMode` | `uint` |
| `search` (`s`, `s_len`, `offset`, `rm_len`) | `SearchBuffer`, `SearchOffset`, `SearchMatchLength` | `ReadOnlyMemory<byte>`, `int`, `int` |
| `ms_value` (`union VALUETYPE`) | `CurrentValue` | `ExtractedValue` |
| *(debug trace)* | `MatchedRules` | `List<MagicRuleMatch>` |

### 2.5 `struct buffer` (`src/file.h:194-202`) -> `InputBuffer`

| C Field (`struct buffer`) | C# Field (`InputBuffer`) | C# Type | Purpose |
| :--- | :--- | :--- | :--- |
| `fd`, `st` (`struct stat`) | `SourceStream`, `TotalLength`, `FileMode` | `Stream?`, `long`, `uint` | Underlying seekable stream (if any) and total file length/mode. |
| `fbuf`, `flen` | `FrontSpan` / `FrontMemory` | `ReadOnlyMemory<byte>` | Initial bytes read from the beginning of the input (up to `BytesMax`). |
| `ebuf`, `elen`, `eoff` | `EndMemory`, `EndFileOffset` | `ReadOnlyMemory<byte>`, `long` | Lazily populated tail buffer when a rule uses `OFFNEGATIVE` on a stream longer than `FrontMemory.Length`. |

---

## 3. Data Flow Pipeline

```text
+-------------------------------------------------------------------------+
| 1. Database Load / Build-Time Compilation                               |
|                                                                         |
|   magic/Magdir/* (357 text files)                                       |
|        |                                                                |
|        v                                                                |
|   MagicTextParser (port of apprentice.c: load_1, parse, getvalue)       |
|        |  - Parses offsets, types, masks, string modifiers, relations   |
|        |  - Attaches !:mime, !:ext, !:apple, !:strength                 |
|        v                                                                |
|   MagicStrengthCalculator                                               |
|        |  - Classifies top-level trees as BINTEST or TEXTTEST           |
|        |  - Computes file_magic_strength() and sorts mset[0]            |
|        |  - Places level-0 default rules last                           |
|        |  - Indexes mset[1] (name definitions) into FrozenDictionary    |
|        v                                                                |
|   MagicDatabase (in-memory)  <--->  MagicBinaryWriter / Reader (.lmdb)  |
+-------------------------------------------------------------------------+
                                   |
                                   v
+-------------------------------------------------------------------------+
| 2. Runtime Identification (Magic.Identify / IdentifyFile)               |
|                                                                         |
|   Input: ReadOnlySpan<byte>, Stream, or file path                       |
|        |                                                                |
|        +--> [IdentifyFile only] FileSystemMagic (fsmagic.c)             |
|        |      Checks directory, symlink, special file, empty file       |
|        v                                                                |
|   InputBuffer initialization (reads up to BytesMax = 7 MB)              |
|        |                                                                |
|        +--> 0 bytes: "empty" / "application/x-empty"                    |
|        +--> 1 byte:  "very short file (no magic)"                       |
|        v                                                                |
|   Step A: EncodingDetector (encoding.c)                                 |
|           Unless NoCheckEncoding: determines looks_text, code,          |
|           code_mime (e.g. us-ascii, utf-8, utf-16le, binary)            |
|        |                                                                |
|        v                                                                |
|   Step B: CompressionHandler (compress.c)                               |
|           Compress and not NoCheckCompress: decode one bounded layer.   |
|           Identify the inner prefix with Compress cleared.              |
|           CompressTransp suppresses the wrapper, not a decode trigger.  |
|        |                                                                |
|        v                                                                |
|   Step C: Built-in Format Detectors (unless disabled by NoCheck* flags) |
|           1. TarDetector  (is_tar.c)   [!NoCheckTar]                    |
|           2. JsonDetector (is_json.c)  [!NoCheckJson]                   |
|           3. CsvDetector  (is_csv.c)   [!NoCheckCsv]                    |
|           4. SimhDetector (is_simh.c)  [!NoCheckSimh]                   |
|           5. CdfAnalyzer  (readcdf.c)  [!NoCheckCdf]                    |
|           6. ElfAnalyzer  (readelf.c)  [!NoCheckElf, buffered in rbuf]  |
|        |                                                                |
|        v                                                                |
|   Step D: Binary SoftMagic Pass (softmagic.c)                           |
|           Unless NoCheckSoft: runs SoftMagicEngine with mode = BINTEST  |
|           on raw InputBuffer; appends buffered ELF details if matched   |
|        |                                                                |
|        v                                                                |
|   Step E: Text / AscMagic Pass (ascmagic.c)                             |
|           If unmatched (or Continue) and !NoCheckText and looks_text:   |
|           1. Re-encodes decoded Unicode code points to UTF-8 buffer     |
|           2. Runs SoftMagicEngine with mode = TEXTTEST on UTF-8 buffer  |
|           3. Checks token table (!NoCheckTokens) and formats text       |
|              description (encoding name, CRLF/LF/CR terminators, etc.)  |
|        |                                                                |
|        v                                                                |
|   Step F: Default Fallback & Output Formatting (funcs.c)                |
|           - Falls back to "data", "application/octet-stream",           |
|             "UNKNUNKN" (Apple), or "???" (Extension)                    |
|           - Appends "; charset=<code_mime>" if MimeEncoding is set      |
|           - Applies printable escaping unless MagicFlags.Raw is set     |
|           - Returns structured MagicResult                              |
+-------------------------------------------------------------------------+
```

---

## 4. Binary Database Format and `magic.mgc` Decision

### 4.1 Decision on Reading Upstream `magic.mgc`: No

`LibMagic.Managed` will **not** use upstream `magic.mgc` as its database format. Instead,
`tools/MagicCompiler` compiles upstream `magic/Magdir/*` at build time into our own compact binary
format (`.lmdb`), embedded as a resource in `LibMagic.Managed.Database`, while `MagicDatabase.Load`
also parses standard `magic(5)` text files at runtime.

Reasons for not reading `magic.mgc`:
1. **Fragile C memory dump**: Upstream `magic.mgc` is produced by writing the raw `struct magic` C array
   directly to disk (`apprentice_compile` in `src/apprentice.c`). It is tied to `sizeof(struct magic) == 432`
   and `VERSIONNO == 21` (`file 5.48`), and upstream rejects files from any other `VERSIONNO`.
2. **Severe size waste**: Every rule in `magic.mgc` occupies 432 bytes because `desc[64]`, `mimetype[80]`,
   `apple[8]`, `ext[120]`, and `value.s[128]` are inline fixed arrays. Across the 25,013 rules in
   `FILE5_48`, `magic.mgc` is **10.8 MB** (`25,014 * 432` bytes), of which over 85% is zero padding.
3. **Lack of structural indexes**: `magic.mgc` stores a flat array without sibling skip pointers or a
   hash index for `name` rules (`mlist[1]`), forcing linear scans when skipping failed continuation trees
   and when resolving the 1,300 `use` rules against the 350 `name` definitions.
4. **Full text rule compatibility**: Because `MagicTextParser` supports the complete `magic(5)` text
   grammar, users can load any custom text magic file at runtime or compile it with `MagicCompiler`.

### 4.2 LMDB version 1

The file is independent of CLR layout and endianness. All integer fields are
little-endian. Counts, lengths and indexes are nonnegative 32-bit integers.
There is no native code, object serializer, type discovery or dependency on a
filesystem at runtime.

| Header offset | Bytes | Meaning |
| ---: | ---: | --- |
| 0 | 4 | ASCII `LMDB` (`0x42444D4C`). |
| 4 | 2 | Format version: `1`. |
| 6 | 2 | Flags: `0` = stored (`--stored` or the browser RID asset), `1` = Brotli (the compiler default). |
| 8 | 4 | Upstream magic version: `548`. |
| 12 | 4 | Stored payload length. |
| 16 | 4 | Decoded body length. |
| 20 | 32 | SHA-256 of the stored payload. An integrity check, not a signature. |

The payload starts at byte 52. Both lengths are bounded (32 MiB), including on
non-seekable streams. The reader checks the digest, exact lengths and end of
stream before accepting a database. Each table starts with its row count (at
most 262144 and bounded by the bytes remaining). Tables in body order:

1. **Strings**: byte length followed by UTF-8 bytes. IDs are zero-based; ID 0
   is empty. Lengths preserve embedded NULs, including the hidden filename in
   a descriptionless rule. Magdir source filenames are basenames, not build paths.
2. **Annotations**: triples of string IDs `(mime, extensions, apple)`. Row 0 is
   all zeros. Both pools assign IDs in first-use order.
3. **Rules**: prepared parser order (regular trees, then named trees). The
   following is the actual variable-width v1 record, replacing the draft's
   separate pattern pool. All fields of the managed rule are recoverable:

   | Record offset | Field(s) |
   | ---: | --- |
   | 0 | `u16 Flags` |
   | 2..11 | One byte each: `ContinuationLevel, StrengthFactor, Relation, ValueLength, Type, IndirectType, IndirectOp, MaskOp, Condition, StrengthFactorOp`. |
   | 12, 16, 20, 24 | `i32 Offset, i32 IndirectOffset, u32 LineNumber, i32 NextSiblingIndex` (`-1` means end). |
   | 28 | `u64 NumericMask`, including the overlapping `StringRange` and `StringFlags`. |
   | 36, 40, 44 | Description string ID, source file string ID, annotation ID. |
   | 48 | One-byte stored value size, followed by that many raw `VALUETYPE` bytes. Zero-fill the rest of the 128-byte union. This size is independent of `ValueLength`. |

   Runtime POSIX regex automata are derived caches, not serialized objects.
   Rebuild them from the exact pattern bytes and case flags before publication,
   as for text rules.
4. **BINTEST index**, then **TEXTTEST index**: each is a table of rule indexes
   into (3), strictly increasing and pointing at regular roots. A tree eligible
   in both passes is stored once and indexed twice. Its end is the root's
   checked `NextSiblingIndex`. Unclassified rules are not lost or made eligible.
5. **Name table**: `(root rule index, name string ID)` in prepared order. The
   reader builds an ordinal frozen dictionary, keeping the first definition of
   a duplicate name. No strength sort or text parsing on binary load.

`LibMagic.Managed.Database` embeds the generated stream under the logical name
`LibMagic.Managed.Database.Magdir.lmdb`. The core has a static reference to the
resource accessor, so `MagicDatabase.Default` works without registration or
loading assemblies by name. To avoid a cycle, the build-only `MagicCompiler`
links the same parser, rule types and POSIX regex sources used for runtime text
loading. No compiler executable or loose database is needed at runtime.
