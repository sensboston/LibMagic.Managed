#!/usr/bin/env bash
# Build the normal optimized Linux library, not the instrumented oracle or host libmagic.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$1"
cd "$1"
pin=eb754ace19fed5481d8142426543100a2d6bae4e
curl -fsSL --retry 2 "https://codeload.github.com/file/file/tar.gz/$pin" | tar xz --strip-components=1
autoreconf -fiv
CC=gcc CFLAGS='-O2 -g' ./configure --disable-shared --enable-static --disable-dependency-tracking
make -C src magic.h
make -C src -j2 libmagic.la
./libtool --mode=link gcc -std=c11 -O2 -Wall -Wextra -Werror -Isrc "$here/native.c" src/libmagic.la -o native-worker
