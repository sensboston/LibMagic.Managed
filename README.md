# <img src="assets/icon.png" width="48" align="top"> LibMagic.Managed

[![NuGet](https://img.shields.io/nuget/v/LibMagic.Managed)](https://www.nuget.org/packages/LibMagic.Managed)
[![CI](https://github.com/sensboston/LibMagic.Managed/actions/workflows/build.yml/badge.svg)](https://github.com/sensboston/LibMagic.Managed/actions/workflows/build.yml)
[![.NET](https://img.shields.io/badge/.NET-8%20%7C%2010-512BD4)](https://dotnet.microsoft.com)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

Fully managed C# port of **libmagic**, the library behind the Unix `file`
command. It identifies files by content using the magic(5) rule language and
the upstream rule database, and returns the same description, MIME type, MIME
encoding and extensions as `file` 5.48. No native binaries, no P/Invoke, no
`unsafe` code.

```csharp
using LibMagic.Managed;

var magic = new Magic();
MagicResult r = magic.IdentifyFile("photo.jpg");
Console.WriteLine(r.Description);   // JPEG image data, JFIF standard 1.01, ...

var mime = magic.WithFlags(MagicFlags.MimeType);
Console.WriteLine(mime.Identify(bytes).MimeType);   // image/jpeg
```

## libmagic

`file` and libmagic were written by **Ian F. Darwin** and have been maintained
for three decades by **Christos Zoulas** with many contributors. The rule
language, the database of thousands of formats and every expected result in
this repository come from their work ([github.com/file/file](https://github.com/file/file)).
The upstream database is redistributed unchanged under its BSD license; see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Why

- **Same answers as `file`.** The full magic(5) interpreter, the full upstream
  database and the built-in tests (text and encoding, JSON, CSV, tar, ELF, OLE
  compound documents). Outputs are compared byte for byte with native libmagic
  5.48 built from the same source: 4,448 of 4,448 on the Apache Tika test
  documents, zero differences on 100,000 truncated and corrupted files. See
  [parity](docs/PARITY.md).
- **Runs anywhere .NET runs.** .NET 8 and 10, Windows, Linux, macOS, arm64,
  NativeAOT, trimmed apps and browser-wasm. Nothing to install on the server
  or in the container.
- **Safe on untrusted input.** Every upstream bounds check is kept, recursion
  and size limits match `MAGIC_PARAM_*`, regular expressions run on a
  linear-time matcher. Built for upload validation.
- **Fast.** On the Tika corpus a warm pass takes 1.1x the time of native C on
  Linux (0.75x with the optional Regex prefilter on .NET 10). See
  [benchmarks](docs/BENCHMARKS.md).
- **Free for commercial use.** MIT for the port, BSD for the upstream rules.

## Packages

```
dotnet add package LibMagic.Managed
```

| Package | Contents |
| --- | --- |
| `LibMagic.Managed` | Rule compiler and identification engine |
| `LibMagic.Managed.Database` | The upstream FILE5_48 database, compiled and embedded (about 350 KB) |

The core package references the database package, so `new Magic()` works with
no setup and no file system access.

## Usage

`Magic` is immutable and thread safe; create it once and share it.

```csharp
var magic = new Magic();                                        // embedded database
var mimeAndCharset = magic.WithFlags(MagicFlags.Mime);         // "text/plain; charset=us-ascii"
MagicResult r = await magic.IdentifyAsync(stream, cancellationToken);
```

- `Identify(ReadOnlySpan<byte>)`, `Identify(Stream)`, `IdentifyAsync(Stream)`
  and `IdentifyFile(path)`.
- `MagicFlags` mirrors `MAGIC_*` (`MimeType`, `MimeEncoding`, `Extension`,
  `Apple`, `Continue`, `Raw`, `Compress`, `NoCheck*` ...).
- `MagicOptions` mirrors `MAGIC_PARAM_*` (bytes to read, recursion, name/use
  and regex limits) with the upstream defaults.
- `MagicResult` has `Description`, `MimeType`, `MimeEncoding`, `Extensions`,
  `AppleType` and the matched rules for debugging.

Custom rules: `MagicDatabase.Load("my.magic")` loads text magic(5) files or a
directory of them. `tools/MagicCompiler` compiles them to the binary format
for faster loading. Compressed input (`MagicFlags.Compress`) uses
`System.IO.Compression` for gzip, zlib, deflate and Brotli; other codecs plug
in through `IDecompressor`. Details: [API](docs/API.md),
[compressed input](docs/COMPRESSION.md).

For ASP.NET Core upload validation see [samples/UploadValidation](samples/UploadValidation).

### Regex prefilter

For long-running services that identify many files, enable the prefilter once
at startup, before the database is loaded:

```csharp
AppContext.SetSwitch("LibMagic.Managed.UseStandardRegexPrefilter", true);
```

It speeds up warm throughput by 20-38% and keeps about 50 MB more managed
memory. The exact POSIX matcher still decides every match, so results do not
change. Keep it off for short-lived processes.

## Documentation

- [Architecture](docs/ARCHITECTURE.md): C sources and structures mapped to C# types, data flow, binary database format.
- [Regex](docs/REGEX.md): POSIX leftmost-longest matching on bytes.
- [Parity](docs/PARITY.md) and [benchmarks](docs/BENCHMARKS.md).
- [Magdir inventory](docs/INVENTORY.md): every type, offset form and directive used by the upstream rules.
- [Upstream pin and re-import](UPSTREAM.md).

## Building and testing

```
dotnet test LibMagic.Managed.slnx -c Release
```

The tests run offline and compare against native captures stored in the
repository. Regenerating the captures needs Linux with GCC and autotools; see
the generators under `tools/`.

## License

MIT, see [LICENSE](LICENSE). The upstream libmagic rules and the parts of the
code derived from libmagic are under the upstream BSD license, see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
