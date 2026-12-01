#!/usr/bin/env bash
# Build test-only FILE5_48, independent of system file / libmagic / magic.mgc.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
caller=$PWD
capture=("$here/generate.py")
if [[ ${1:-} == --real-files ]]; then
    capture=("$here/real-files/corpus.py" capture)
    shift
fi
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
curl -fsSL https://codeload.github.com/file/file/tar.gz/eb754ace19fed5481d8142426543100a2d6bae4e | tar xz --strip-components=1
sed 's/X.YY/548/' src/magic.h.in > src/magic.h
python3 "$here/instrument.py" src/softmagic.c "$work/observed.c"
args=(-std=gnu11 -O2 -shared -fPIC -D_GNU_SOURCE -DHAVE_STDINT_H -DHAVE_INTTYPES_H
      -DHAVE_UNISTD_H -DHAVE_MKSTEMP -DHAVE_ASPRINTF -DHAVE_VASPRINTF -DVERSION='"5.48"' -DMAGIC='"Magdir"'
      -Isrc -I"$here" src/{buffer,magic,apprentice,ascmagic,encoding,compress,is_csv,is_json,is_simh,is_tar,readelf,print,fsmagic,funcs,apptype,der,cdf,cdf_time,readcdf,swap,fmtcheck,strlcpy}.c)
# Unmodified code is the sole source of expected bytes. The second build only
# attributes emissions to rules; its result must equal the first for every row.
gcc "${args[@]}" src/softmagic.c -lm -o reference.so
gcc "${args[@]}" observed.c -lm -o observed.so
cd "$caller"
LC_ALL=C TZ=UTC python3 "${capture[@]}" "$work/reference.so" "$work/observed.so" "$@"
