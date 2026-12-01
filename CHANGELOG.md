# Changelog

## 0.1.0 - unreleased

First public release.

- Full magic(5) language: every type, offset form, operator, flag, `name`/`use`,
  `indirect`, `default`/`clear`, strength and the `!:mime`, `!:ext`, `!:apple`,
  `!:strength` directives.
- Embedded upstream FILE5_48 database (`LibMagic.Managed.Database`), text magic
  files at runtime, and a compiler to the binary format (`tools/MagicCompiler`).
- Built-in tests from upstream: text and encoding detection, JSON, CSV, tar,
  SIMH, ELF, CDF (OLE compound documents).
- Compressed input through `System.IO.Compression` and pluggable decoders.
- POSIX leftmost-longest regex matcher on bytes, optional .NET Regex prefilter.
- Output identical to native libmagic 5.48 on all upstream tests, the Apache
  Tika test documents and differential fuzzing.
- .NET 8 and 10; NativeAOT, trimming and browser-wasm supported.
