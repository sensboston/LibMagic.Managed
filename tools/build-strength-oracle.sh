#!/usr/bin/env bash
set -euo pipefail

repo_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
work_dir=${1:-"${TMPDIR:-/tmp}/libmagic-file548-oracle"}
output=${2:-"$repo_root/tests/LibMagic.Managed.Tests/Compiler/TestData/oracle-file-strength.txt.gz"}
if [[ "$output" != /* ]]; then
  output="$repo_root/$output"
fi
rm -rf "$work_dir"
mkdir -p "$work_dir"
curl --fail --location --silent --show-error \
  https://codeload.github.com/file/file/tar.gz/refs/tags/FILE5_48 \
  | tar -xz --strip-components=1 -C "$work_dir"

cd "$work_dir"
sed 's/X.YY/548/' src/magic.h.in > src/magic.h
gcc -std=gnu11 -O1 -D_DEFAULT_SOURCE \
  -DHAVE_STDINT_H -DHAVE_INTTYPES_H -DHAVE_UNISTD_H -D_POSIX_C_SOURCE=200809L \
  -DVERSION='"5.48"' -DMAGIC='"magic/Magdir"' -Isrc -Imagic \
  -o src/file-manual \
  src/file.c src/buffer.c src/magic.c src/apprentice.c src/softmagic.c \
  src/ascmagic.c src/encoding.c src/compress.c src/is_csv.c src/is_json.c \
  src/is_simh.c src/is_tar.c src/readelf.c src/print.c src/fsmagic.c \
  src/funcs.c src/apptype.c src/der.c src/cdf.c src/cdf_time.c \
  src/readcdf.c src/swap.c src/fmtcheck.c src/strlcpy.c -lm

./src/file-manual -l -m magic/Magdir \
  | grep '^Strength = ' \
  | gzip -n -9 > "$output"
count=$(gzip -dc "$output" | wc -l)
if [[ "$count" -eq 0 ]]; then
  echo "Native file -l produced no strength records" >&2
  exit 1
fi
printf 'Generated %s (%s file -l strength records)\n' "$output" "$count"
