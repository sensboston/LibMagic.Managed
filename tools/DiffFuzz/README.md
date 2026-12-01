# Differential fuzz against native FILE5_48

Mutates seed files (truncation, bit flips, special bytes, 32-bit extremes and
short prefixes), then compares both the description and MIME type returned by
native `magic_buffer` and managed `Magic.Identify(ReadOnlySpan<byte>)`.
The reference pin is `eb754ace19fed5481d8142426543100a2d6bae4e` (FILE5_48).

From the repository root:

```sh
work=$(mktemp -d)
bench/tika/build-native.sh "$work/native"
gcc -O2 -I"$work/native/src" tools/DiffFuzz/native.c \
  "$work/native/src/.libs/libmagic.a" -lz -lbz2 -llzma -lzstd -o "$work/reference"
dotnet build tools/DiffFuzz/managed/DiffFuzz.csproj -c Release -f net10.0
python3 tools/DiffFuzz/generate.py \
  third_party/file/tests:tests/fixtures/real-files/files "$work/in" 20000 42
TZ=UTC LC_ALL=C "$work/reference" third_party/file/magic/Magdir "$work/in.list" > "$work/c.out"
TZ=UTC LC_ALL=C dotnet tools/DiffFuzz/managed/bin/Release/net10.0/DiffFuzz.dll "$work/in.list" > "$work/m.out"
python3 tools/DiffFuzz/compare.py "$work/c.out" "$work/m.out" "$work/in.list"
```

The comparison exits nonzero for any description difference, MIME difference,
managed exception or row-count mismatch. The separate Linux x64 CI job runs
20,000 inputs with seed 42 and the two checked-in seed directories. It does
not download Tika. Reports are uploaded as `diff-fuzz-seed-42` and the summary
is written to the run summary, including on comparison failure.

For additional testing, materialize the pinned Tika archive using
`bench/tika/prepare.py` and append its destination to the colon-separated seed
list. Run seed 42 with Tika, and seeds 1, 2 and 3 without Tika. Keep generated inputs outside Git.

## Native behaviour reproduced by the port

Source inspection of `softmagic.c:mget` confirms:

- Initial mcopy reads `bb->fbuf` at `uint32_t(offset + o)`, with `bb->flen`
  as the available length. The final bounds switch checks `offset`, not
  `offset + o`, against that full length.
- `use` calls `match` with the original buffer `b` and base `offset + o`.
  Nested calls accumulate that base; they do not slice the input. In contrast,
  `indirect` creates a sliced buffer and starts matching with base zero.
- Indirect scalar bounds also check the relative offset. After resolving an
  indirect pointer, mcopy reads the resolved offset without adding the base.
- Quad/date, MS-DOS date/time and string16 types are absent from the final
  bounds switch. Pstring checks vallen, not its length-prefix width. The
  managed union is zero-padded without reading outside the span.
- `funcs.c:file_buffer` invokes readelf only when `fd != -1`. Buffer calls
  must therefore omit descriptor-only ELF details.

Local native captures used unmodified pinned sources, built with the portable
GCC recipe in `tools/OutputOracle/regenerate.sh`, plus `src/file.c` for `-d`
traces. Compact witnesses and exact description/MIME bytes are stored in
`tests/LibMagic.Managed.Tests/Integration/TestData/DiffFuzzOracle.tsv`.
Representative trace facts (addresses omitted):

```text
AXLF, 307 bytes:
  mget(type=25, flag=0x10, offset=304, o=0, nbytes=307, il=0, nc=0)
  mget(type=28, flag=0x10, offset=312, o=0, nbytes=307, il=0, nc=0)
  ..., 12671638 bytes, created Thu Jan  1 00:00:00 1970
Zstandard, 28 b5 2f fd 16 01 02:
  mget(type=10, flag=0, offset=2, o=4, nbytes=7, il=0, nc=1)
  Zstandard compressed data (v0.8+), Dictionary ID: 2
OpenPGP certificate, 158 bytes (seed 42, input 016307):
  pgp-binary-keys:375 calls use pgp_binary_keys_end
  indirect +offs=152
  mget(type=45, flag=0, offset=0, o=277, nbytes=158, il=0, nc=6)
  mget(type=1, flag=0x10, offset=0, o=277, nbytes=158, il=0, nc=6)
  pgp-binary-keys:386 matches byte x on the zero-padded union
  pgp-binary-keys:387 supplies application/pgp-keys
```

The PNG 16-byte prefix returns `PNG image data, 0 x 0, 0-bit grayscale,
non-interlaced`. The signed-height witness returns `1 x -1734144767`, not
`1 x 2560822529`: printf's `%d` interprets the low 32 bits as signed even for
an unsigned magic rule. An 11-byte ARJ witness prints `created Jan 00 1980
00:00:00`.

## Minimal native regressions

`capture-regressions.py <reference.so>` captures 58 minimal cases into
`Integration/TestData/DiffFuzzMinimal.tsv`. Use the portable GCC recipe in
`tools/OutputOracle/regenerate.sh` with `-DBUILTIN_ELF -DELFCORE` added, or an
unmodified configured FILE5_48 shared build. Run with `TZ=UTC LC_ALL=C`.
The generator rejects a reference that does not distinguish ELF buffer/file
output. It records both expectations directly from native.

Coverage includes every native/little/big-endian q*/MS-DOS family with partial,
EOF and past-EOF reads (two-byte files), nested use with a base past EOF (two
bytes), signed printf (four bytes), ELF buffer versus descriptor (120 bytes),
and OpenPGP MIME (six bytes). Existing larger format-specific captures remain.
For `98 01 04 b4 00 88`, `file -d --mime-type` reaches the certificate wildcard
at offset 0, base 7, full length 6 and prints `application/pgp-keys` from line
387.

## Validation results

Linux x64, pinned FILE5_48, UTC/C locale:

| Seeds used | Random seed | Inputs | Description differences | MIME differences | Managed exceptions |
| --- | ---: | ---: | ---: | ---: | ---: |
| Upstream + real files | 42 | 20,000 | 0 | 0 | 0 |
| Upstream + real files | 1 | 20,000 | 0 | 0 | 0 |
| Upstream + real files | 2 | 20,000 | 0 | 0 | 0 |
| Upstream + real files | 3 | 20,000 | 0 | 0 | 0 |
| Upstream + real files + Tika | 42 | 20,000 | 0 | 0 | 0 |

Tika 4.2.0 was prepared with `bench/tika/prepare.py`, which checks its pinned
manifest. The separate strict recount gives **4,448/4,448** on .NET 8 and 10,
zero errors: 1,112 unique inputs x buffer/file x description/MIME. See
`docs/PARITY.md`. There is no allowlist of known differences.

The extended CI job runs on workflow_dispatch only.
It downloads Tika only in that explicit job, not in the ordinary seed-42 gate.
`tika-parity.py` reuses the resident native/managed benchmark workers but does
no timing, checks exact statuses/bytes, and fails for any error or difference.
Results go to the run summary and the `extended-diff-fuzz` artifact.
