# Parity with native libmagic

The reference is upstream `file` / libmagic **FILE5_48** (commit
`eb754ace19fed5481d8142426543100a2d6bae4e`), built from source with the same
vendored `magic/Magdir`. Expected outputs are always captured from the native
build. They are never generated from managed results.

All comparisons use exact bytes: description, MIME type, MIME encoding,
extensions and Apple type, as returned by `magic_buffer()` / `magic_file()`.
Timezone is UTC, locale is `C`.

## Results

| Check | Inputs | Result | Where |
| --- | --- | --- | --- |
| Rule compiler | 25,013 parsed records from 357 Magdir files | identical fields | `tests/.../Compiler` |
| Strength and sort order (`file -l`) | 3,867 entries | 3,867 / 3,867 | `MagicStrengthOracleTests` |
| Upstream regression suite | 88 `tests/*.testfile` | 88 / 88 | `MagicEndToEndTests` |
| Regex and search rules | 6,471 cases on 1,148 rules | all match, including POSIX leftmost-longest offsets | `SearchRegexOracleTests` |
| Type-specific oracles | dates, MS-DOS dates, GUID, DER, indirect, name/use, printf, text/encoding, JSON, CSV, tar, SIMH, ELF, CDF | all match | `tests/.../Engine`, `tests/.../Builtins` |
| Output modes | 218 inputs x flag combinations | 4,378 / 4,378 | `OutputParityTests` |
| Compressed input | 119 comparisons | 119 / 119 | `CompressionOracleTests` |
| Real files (photos, audio, fonts, office, maps) | 17 files x 20 modes | 340 / 340 | `RealFileParityTests` |
| Truncated and corrupt input (differential fuzz) | 5 x 20,000 mutated files | 0 differences, 0 exceptions | `tools/DiffFuzz`, CI job `diff-fuzz` |
| Apache Tika 4.2.0 test documents | 1,112 files x buffer/file x description/MIME | 4,448 / 4,448 on .NET 8 and 10 | `tools/DiffFuzz/tika-parity.py` |

All rows except the last two run offline in `dotnet test` on Windows and Linux.
The differential fuzz job runs in CI on every push; the Tika comparison
downloads the Tika sources and runs on demand.

## Behaviour that matches C on purpose

- **Reads past the end of input.** Like `mcopy()`, values that extend past the
  end of the buffer are padded with zeros. Upstream also skips the bounds check
  for quad, qdate and MS-DOS date types, and inside `name`/`use` it checks the
  relative offset against the full buffer length. The port reproduces this
  exactly, without reading outside the array.
- **ELF details.** `Identify(ReadOnlySpan<byte>)` matches `magic_buffer()`,
  which has no file descriptor and does not run `readelf`. `Identify(Stream)`
  and `IdentifyFile(path)` match `magic_descriptor()` / `magic_file()` and
  include program and section header details.
- **printf conversions.** `%d` on an unsigned rule value prints the low 32 bits
  as signed, as C does.

## Regenerating the native captures

Every oracle has a generator under `tools/` (`OutputOracle`, `PrintfOracle`,
`CompressionOracle`, `DiffFuzz`, `build-strength-oracle.sh`). Each one
downloads the pinned upstream source, builds it and writes the expected data.
Linux with GCC, autotools, curl and Python 3 is required for regeneration only.

The real files in `tests/fixtures/real-files` are listed with their source
commit, SHA-256 and license in `manifest.tsv`; notices are in
`tests/fixtures/real-files/README.md`. They are not part of the NuGet packages.
