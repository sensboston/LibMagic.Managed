# Benchmarks

Corpus: the 1,112 unique Apache Tika 4.2.0 test documents (143 MB: office files,
PDF, images, audio, archives, executables, text). Single thread, files already
in memory unless stated. Each number is a median of paired, alternating rounds
on the same machine; ratios are computed per round.

## Against native C libmagic 5.48 (Linux)

Same upstream version, same Magdir, native built with GCC `-O2`
(`bench/tika/benchmark.sh`). Oracle Cloud Ampere (Neoverse-N1, 4 cores),
Ubuntu 24.04, arm64. Ratio is managed / C time for a full pass; below 1 is faster.

| .NET | Regex prefilter | buffer, description | buffer, MIME | file, description | file, MIME |
| --- | --- | ---: | ---: | ---: | ---: |
| 8 | off (default) | 1.14 | 1.17 | 1.18 | 1.20 |
| 10 | off (default) | 1.11 | 1.08 | 1.10 | 1.08 |
| 8 | on | 0.97 | 0.98 | 1.02 | 1.01 |
| 10 | on | 0.75 | 0.72 | 0.80 | 0.81 |

A full pass takes about 380 ms in C on this machine. On GitHub Actions x64
(AMD EPYC 7763) the ratios are in the same range.

## Against the `Mime` NuGet package (Windows)

`Mime` 3.8.0 wraps a native libmagic **5.46** with its own compiled database,
so outputs are not identical (MIME type agrees on 1,040 of 1,112 files) and the
comparison shows magnitude only. Full pass, description mode, ms:

| Machine | CPU | Native | Managed .NET 8 | Managed .NET 10 | .NET 10 with prefilter |
| --- | --- | ---: | ---: | ---: | ---: |
| Laptop | Core i7-6700HQ | 905 | 447 | 386 | 220 |
| Desktop | Core i7-3770 | 789 | 382 | 347 | 239 |
| Mini PC | Intel N150 | 629 | 351 | 326 | n/a |

## Cold start

New process, database load plus the first identification of a small buffer
(process launch excluded), median of 10 runs, ms:

| Machine | .NET 8 | .NET 10 | Native (`Mime` package) |
| --- | ---: | ---: | ---: |
| Desktop, i7-3770 | 95 | 106 | 13 |
| Mini PC, N150 | 105 | 97 | 33 |

About two thirds of this is JIT compilation of the identification code on the
first call. It is paid once per process. Publishing the application with
ReadyToRun or NativeAOT removes most of it.

## Regex prefilter

`AppContext.SetSwitch("LibMagic.Managed.UseStandardRegexPrefilter", true)`
before the database is loaded lets reused regex rules reject non-matching input
with .NET `Regex` (non-backtracking) before the exact POSIX matcher runs. The
POSIX matcher still decides every match and offset, so output is unchanged.
It speeds up warm throughput by 20-38%, but the first files are slower and the
shared database keeps about 50 MB more managed memory after many files. Enable
it for long-running services with a memory budget for it; keep it off for
short-lived processes.

## Reproducing

- `bench/tika/benchmark.sh WORK_DIR OUT_DIR` (Linux): downloads Tika and the
  pinned libmagic source, builds the native worker and runs paired rounds.
  `TIKA_BASE=<commit>` adds an older managed build to the same rounds,
  `TIKA_STANDARD_REGEX=1` enables the prefilter.
- `bench/startup/run.sh` measures cold start.
- `bench/run.sh` runs BenchmarkDotNet microbenchmarks on five small inputs.
- The `benchmarks` workflow runs any of these on GitHub Actions on demand.
