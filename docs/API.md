# API

`MagicDatabase` owns the compiled rules. It is immutable and thread safe: load
it once and share it. `Magic` holds a database, flags (`MagicFlags`, the
`MAGIC_*` values of `magic.h`) and options (`MagicOptions`, the
`MAGIC_PARAM_*` limits with the same defaults). Each `Identify` call has its
own evaluation state and returns an immutable `MagicResult`. There is no native
handle to open or dispose.

- `new Magic()` uses `MagicDatabase.Default` (the embedded upstream rules),
  `MagicFlags.None` and `MagicOptions.Default`.
- `MagicDatabase.Load(path)` reads text magic files or a compiled `.lmdb`;
  `MagicDatabase.LoadCompiled(stream)` reads a compiled database.
- `Identify(ReadOnlySpan<byte>)`, `Identify(Stream)`, `IdentifyAsync(Stream,
  CancellationToken)` and `IdentifyFile(path)`.

## Usage

```csharp
using LibMagic.Managed;

var descriptions = new Magic();
var mime = descriptions.WithFlags(MagicFlags.MimeType);
MagicResult result = await mime.IdentifyAsync(inputStream, cancellationToken);
string? type = result.MimeType;
```

`Description` is the formatted output for **this call's flags**: for example,
`image/png` in MIME-type mode, not an English description. Use `MimeType`,
`MimeEncoding`, `Extensions`, and `AppleType` for available metadata; do not
parse a `Continue` list as a single type. `MatchedRules` is a trace, not a
claim that one rule produced every field. A known family can lack a specific
MIME type.

Identifiers are immutable. To change flags or options, create another one:

- `var other = magic.WithFlags(flags)` shares the same database and options.
- `new Magic(magic.Database, magic.Flags, magic.Options with { BytesMax = limit })`
  changes a limit.
- `magic.Options.WithDecompressor(MagicCompressionFormat.Xz, decoder)` returns
  options with an extra decoder. Duplicate registrations and replacing built-in
  codecs are rejected. See [compressed input](COMPRESSION.md).

It is safe to share an identifier across concurrent calls with independent
inputs. Immutability covers the **registration**, not the internals of a
caller-owned `IDecompressor`: a shared factory must itself support concurrent
calls and return a separate reader for each call. Set `TimeZone` explicitly
if output must not depend on the process time zone.

## Stream I/O and cancellation

Both stream methods start reading at the caller's current position and leave
the stream open. Do not use the same stream concurrently. `IdentifyAsync`
uses `Stream.ReadAsync` with the supplied token, handles short reads, and does
not read an extra byte past `BytesMax` to test for EOF. Cancellation is checked
before and between prefix reads and before matching. It is not a CPU timeout
and does not interrupt a synchronous parser or decoder already running.

- **Non-seekable input:** all reads from the caller's stream use `ReadAsync`.
  At most `BytesMax` bytes are consumed; on cancellation the bytes already
  read cannot be put back. A prefix limit is not a limit on an HTTP request.
- **Seekable input:** the original position is restored, including on a
  failed or cancelled prefix read. When starting at zero and observing EOF,
  the buffered data also supplies a seekable view. Otherwise, just as in
  `Identify(Stream)`, negative-offset rules and ELF/CDF readers can use the
  original stream for **synchronous** positional reads beyond the prefix.
  Such streams must support synchronous reads for those probes. The API is
  not a fully asynchronous random-access parser; silently treating a prefix
  as the complete file would give incorrect answers.

The [facade tests](../tests/LibMagic.Managed.Tests/MagicApiTests.cs),
[async stream tests](../tests/LibMagic.Managed.Tests/Integration/AsyncIdentificationTests.cs),
[decoder tests](../tests/LibMagic.Managed.Tests/Builtins/OptionalCompressionTests.cs)
and the existing ELF/CDF cases beyond `BytesMax` exercise these contracts.
