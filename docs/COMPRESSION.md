# Compressed input

The reference is `FILE5_48` (`eb754ace19fed5481d8142426543100a2d6bae4e`),
`src/compress.c` with built-in zlib, and `src/funcs.c:file_buffer`. This is
about identifying input, not the Brotli resource used by `MagicDatabase.Default`.

## Dispatch and output contract

- Empty/one-byte bypass and the initial encoding probe precede `file_zmagic`.
  It runs before tar/JSON and soft magic, only with `Compress` set and
  `NoCheckCompress` clear. `CompressTransp` **alone** does not enable it:
  CLI `-Z` sets both flags.
- `compr[]` recognizes gzip by `1f 8b`; the zlib predicate checks DEFLATE CM,
  window bits and the header modulo 31. Raw DEFLATE and Brotli have no such
  reliable signature. They require the caller to specify the input format.
- `uncompressgzipped` skips the header and optional extra/name/comment/CRC,
  then inflates raw DEFLATE. It reads the first member, not all concatenated
  members, and does not validate the gzip trailer. This is prefix inspection,
  not an archive integrity check.
- Limit both the compressed input window and decoded output to `BytesMax`.
  On success, identify the decoded prefix with `Compress` cleared. For an
  ordinary description, append ` (wrapper description)` by identifying the
  original window with compression disabled too. The wrapper is not a canned
  codec name. At most one layer is decoded, even with `Continue`.
- Transparent, MIME-type-only and encoding-only requests return the inner
  output. Combined MIME uses `inner compressed-encoding=outer` (no semicolon
  before `compressed-encoding`). Return immediately, not via the ordinary
  outer charset append. Native `ERRDATA` uses `ERROR:[method: reason]` or
  `application/x-decompression-error-method-reason` in MIME modes.
- `FILE5_48`'s `uncompressbuf` surprisingly returns the "Fork is required"
  diagnostic for a **built-in** decoder with `NoCompressFork` set. This is
  distinct from `NoCheckCompress`. Never actually fork or run a helper.

## Native oracle

`tests/LibMagic.Managed.Tests/Builtins/TestData/CompressionOracle.tsv` contains
exact `magic_buffer` output, with and without `Compress`, for the full pinned
Magdir. Cases include tar.gz, nested/concatenated streams, optional gzip headers,
empty/partial output, malformed headers, MIME modes and byte-window edges.
The generator sets UTC/C locale via the command below. A minimal Linux build
can use the same C sources as `tools/build-strength-oracle.sh`, as a shared
library with the zlib development headers installed:

```sh
# From a checkout of upstream FILE5_48, in bash:
sed 's/X.YY/548/' src/magic.h.in > src/magic.h
gcc -std=gnu11 -O2 -fPIC -shared -D_GNU_SOURCE -DHAVE_STDINT_H -DHAVE_INTTYPES_H \
  -DHAVE_UNISTD_H -DHAVE_FORK=1 -DHAVE_SYS_WAIT_H -DHAVE_MKSTEMP -DHAVE_ZLIB_H \
  -DZLIBSUPPORT -DHAVE_ASPRINTF -DHAVE_VASPRINTF -DVERSION='"5.48"' -DMAGIC='"magic/Magdir"' \
  -Isrc -o libmagic-oracle.so src/{buffer,magic,apprentice,softmagic,ascmagic,encoding,compress,is_csv,is_json,is_simh,is_tar,readelf,print,fsmagic,funcs,apptype,der,cdf,cdf_time,readcdf,swap,fmtcheck,strlcpy}.c -lz -lm
# From this repository (the checked-in fixture was generated with zlib 1.2.13):
LC_ALL=C TZ=UTC python3 tools/CompressionOracle/generate.py /path/to/libmagic-oracle.so
```

The C library and Python are only needed for regeneration, not for CI tests or
at runtime. Managed-only formats and optional decoder registration need direct
contract tests, not invented native oracle output.

### Malformed wrapper descriptions

All 119 native comparisons now match byte for byte. The former `short-extra`
and `short-hcrc` exemptions in normal `Compress` mode have been removed without
changing the native TSV. In `Magdir/compress:gzip-info`, FILE5_48 tests relative
offsets against the full input length, while mcopy reads at base plus offset
and zero-pads absent bytes. It reports `from FAT filesystem (MS-DOS, OS/2, NT)`
for a missing OS byte and, in `short-hcrc`, `was ""` for a missing name. The
managed engine now reproduces this safely, without accessing outside the span.
Decompression errors, transparent output and MIME still match the same oracle.

## Using the managed API

```csharp
var options = new MagicOptions { BytesMax = 64 * 1024 };
var inspector = new Magic(MagicDatabase.Default, MagicFlags.Compress, options);
MagicResult result = inspector.Identify(stream); // gzip and zlib recognized by bytes

// Known raw Brotli input: identify the payload only. Use RawDeflate for RFC 1951.
var brotli = new Magic(inspector.Database, inspector.Flags | MagicFlags.CompressTransp,
    options with { CompressionFormat = MagicCompressionFormat.Brotli });
MagicResult inner = brotli.Identify(brotliStream);
```

`Description` is the formatted result for the selected flags. After a successful
decode, `MimeType`, `MimeEncoding`, extensions, Apple type and matched rules
refer to the inner prefix. On a decode error the result holds the error MIME
type, no encoding and no matches. .NET does not expose all of zlib's diagnostic
strings. Where the reason cannot be determined (e.g. corrupt checksum), the
managed decoder returns `data error`, not a localized exception message. The
built-ins inspect prefixes, not validated whole archives.

### Optional codecs

Use `var updated = options.WithDecompressor(MagicCompressionFormat.Xz, myXzDecoder);`
and pass `updated` to a new `Magic`. Earlier options and identifiers are
unchanged. No codec packages, reflection or process-wide registry are needed.
A provider shared across threads must support concurrent calls. See
[API](API.md#usage).

- Auto selection tests the supported subset of upstream `compr[]` in order:
  gzip, `BZh` (bzip2), `LZIP`, `fd 37 7a 58 5a 00` (xz), `28 b5 2f fd`
  (zstd), the 13-byte LZMA-alone predicate (`5d 00 00` and byte 12 `00` or
  `ff`), then zlib. It never tries decoders in registration order. An explicit
  hint selects only that format; the decoder validates its input. The `Compress`
  and `NoCheckCompress` gates and zero/one-byte bypass still apply.
- Only one provider per optional format; duplicates and attempts to replace
  built-ins are rejected. If absent, fall through to normal wrapper
  identification, also in transparent or MIME mode. No external fallback. If
  present, apply the same output, nesting and `NoCompressFork` policy as for
  built-ins. Other legacy compression signatures have no decoder in the core.
- `OpenRead(compressedInput, maxOutputBytes)` gets a private, read-only input
  prefix at position zero, never the caller's stream. Return a per-call reader
  that decodes on demand, including on short reads. Do not trust header sizes,
  eagerly expand, or drain on dispose. The engine stops reading at `BytesMax`
  and disposes both streams even on error; the registrant owns the provider.
  Signal malformed data with `InvalidDataException`, not a fabricated payload.
  Programming errors and unrelated I/O errors are not swallowed.

On .NET 8 and 10 browser-wasm the BCL does not implement Brotli. Do not request
explicit Brotli input decoding there. This does not prevent ordinary file
identification: the database NuGet package supplies a browser-specific managed
assembly with an uncompressed LMDB resource.
