#!/usr/bin/env bash
set -euo pipefail

ROUNDS="${STARTUP_ROUNDS:-12}"
OUT_DIR="${1:-artifacts/startup}"
mkdir -p "$OUT_DIR"

dotnet build bench/startup/StartupBench.csproj -c Release

for tfm in net8.0 net10.0; do
  dll="bench/startup/bin/Release/${tfm}/StartupBench.dll"
  echo "=== $tfm ==="
  uncomp="$OUT_DIR/Magdir-uncompressed-${tfm}.lmdb"
  dotnet "$dll" write-uncompressed "$uncomp"

  for cfg in default no-pgo no-tiered; do
    out="$OUT_DIR/e2e-${tfm}-${cfg}.tsv"
    : > "$out"
    for ((i=1; i<=ROUNDS; i++)); do
      case "$cfg" in
        default)   dotnet "$dll" e2e >> "$out" ;;
        no-pgo)    DOTNET_TieredPGO=0 dotnet "$dll" e2e >> "$out" ;;
        no-tiered) DOTNET_TieredCompilation=0 dotnet "$dll" e2e >> "$out" ;;
      esac
    done
  done

  out_u="$OUT_DIR/uncompressed-${tfm}.tsv"
  : > "$out_u"
  for ((i=1; i<=ROUNDS; i++)); do
    dotnet "$dll" uncompressed "$uncomp" >> "$out_u"
  done

  out_b="$OUT_DIR/breakdown-${tfm}.tsv"
  : > "$out_b"
  for ((i=1; i<=ROUNDS; i++)); do
    dotnet "$dll" breakdown >> "$out_b"
  done
done

python3 - "$OUT_DIR" <<'PY'
import sys, os, statistics

out_dir = sys.argv[1]

def med(vals):
    return statistics.median(vals)

print("\n### Cold Start End-to-End (median of fresh processes, ms)\n")
print("| TFM | Config | Load (ms) | First Identify (ms) | Cold Total (ms) | 2nd Identify (ms) | Alloc (MiB) | Live (MiB) |")
print("| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |")
for tfm in ["net8.0", "net10.0"]:
    for cfg in ["default", "no-pgo", "no-tiered"]:
        path = os.path.join(out_dir, f"e2e-{tfm}-{cfg}.tsv")
        rows = [line.strip().split("\t") for line in open(path) if line.strip()]
        load = med([float(r[1]) for r in rows])
        first = med([float(r[2]) for r in rows])
        cold = med([float(r[3]) for r in rows])
        second = med([float(r[4]) for r in rows])
        alloc = med([int(r[5]) for r in rows]) / (1024*1024)
        live = med([int(r[6]) for r in rows]) / (1024*1024)
        print(f"| {tfm} | {cfg} | {load:.2f} | {first:.2f} | {cold:.2f} | {second:.3f} | {alloc:.2f} | {live:.2f} |")
    path_u = os.path.join(out_dir, f"uncompressed-{tfm}.tsv")
    rows_u = [line.strip().split("\t") for line in open(path_u) if line.strip()]
    load_u = med([float(r[1]) for r in rows_u])
    first_u = med([float(r[2]) for r in rows_u])
    cold_u = med([float(r[3]) for r in rows_u])
    print(f"| {tfm} | uncompressed-lmdb | {load_u:.2f} | {first_u:.2f} | {cold_u:.2f} | - | - | - |")

print("\n### Cold Start Phase Breakdown (median of fresh processes, ms)\n")
print("| TFM | Resource | SHA-256 | Brotli | Strings UTF-8 | Annotations | Rules Scan | Names+Frozen | Sum (ms) |")
print("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
for tfm in ["net8.0", "net10.0"]:
    path = os.path.join(out_dir, f"breakdown-{tfm}.tsv")
    rows = [line.strip().split("\t") for line in open(path) if line.strip()]
    cols = [med([float(r[i]) for r in rows]) for i in range(1, 8)]
    print(f"| {tfm} | " + " | ".join(f"{c:.2f}" for c in cols) + f" | {sum(cols):.2f} |")
    print(f"Metadata ({tfm}): " + " ".join(rows[0][8:]))
PY
