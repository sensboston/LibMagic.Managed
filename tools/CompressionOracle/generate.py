#!/usr/bin/env python3
"""Regenerate the FILE5_48 file_zmagic oracle. Test/maintenance tool only."""
import argparse
import base64
import ctypes as c
import os
from pathlib import Path
import tarfile
import zlib

ROOT = Path(__file__).resolve().parents[2]
COMPRESS, MIME_TYPE, CONTINUE, RAW = 0x4, 0x10, 0x20, 0x100
ENCODING, APPLE, SKIP = 0x400, 0x800, 0x1000
EXT, TRANSPARENT, NO_FORK = 0x1000000, 0x2000000, 0x4000000
MIME = MIME_TYPE | ENCODING
MAX = 7 * 1024 * 1024


def gzip_member(data, flags=0, extras=b''):
    # Fixed mtime, XFL and OS. Build only one raw DEFLATE member.
    compressor = zlib.compressobj(wbits=-15)
    return (bytes([31, 139, 8, flags]) + bytes(5) + b'\xff' + extras +
            compressor.compress(data) + compressor.flush() +
            zlib.crc32(data).to_bytes(4, 'little') + len(data).to_bytes(4, 'little'))


def cases():
    payload = b'{"version":1}\n'
    gz, zl = gzip_member(payload), zlib.compress(payload)
    for name, data in [('gzip', gz), ('zlib', zl)]:
        for flags in [0, TRANSPARENT, COMPRESS, COMPRESS | TRANSPARENT, COMPRESS | SKIP,
                      COMPRESS | MIME_TYPE, COMPRESS | ENCODING, COMPRESS | MIME,
                      COMPRESS | MIME | TRANSPARENT, COMPRESS | MIME | SKIP,
                      COMPRESS | NO_FORK, COMPRESS | NO_FORK | MIME_TYPE,
                      COMPRESS | CONTINUE | RAW, COMPRESS | EXT, COMPRESS | APPLE]:
            yield name, data, flags, MAX

    for name, data in [
        ('empty-payload', gzip_member(b'')), ('one-byte-payload', gzip_member(b'x')),
        ('tar-gzip', gzip_member(tarfile.TarInfo('entry.txt').tobuf(format=tarfile.USTAR_FORMAT) + bytes(1024))),
        ('nested', gzip_member(zl)), ('two-members', gzip_member(payload) + gzip_member(b'xyz')),
        ('optional-fields', gzip_member(payload, 0x1e, b'\x04\x00abcdname.txt\0comment\0\x00\x00')),
        ('no-gzip-trailer', gz[:-8]), ('partial-zlib', zl[:-7]),
        ('non-wrapper', b'ordinary text\n'), ('bad-fcheck', b'\x78\x00abc'),
        ('one-byte', b'\x1f'), ('short-gzip', b'\x1f\x8b'),
        ('short-extra', gz[:3] + b'\x04' + gz[4:10] + b'\xff'),
        ('short-name', gz[:3] + b'\x08' + gz[4:10] + b'nonterminated'),
        ('short-comment', gz[:3] + b'\x10' + gz[4:10] + b'nonterminated'),
        ('short-hcrc', gz[:3] + b'\x02' + gz[4:10] + b'x'),
        ('invalid-block', gz[:10] + b'\x07'), ('zlib-header-only', zl[:2]),
        ('zlib-dictionary', zlib.compressobj(zdict=b'abc').flush()),
        ('utf8', zlib.compress('bonjour, café!\n'.encode())),
    ]:
        for flags in [COMPRESS, COMPRESS | TRANSPARENT, COMPRESS | ENCODING, COMPRESS | MIME]:
            yield name, data, flags, MAX

    # Both bounds matter: give magic_buffer the same front window as Magic.Identify,
    # and set upstream bytes_max to limit inflate's output window separately.
    data = gzip_member(b'A' * 1500 + b'\n')
    for cap in [0, 1, 2, 10, 16, 64, 300, 301, 1501]:
        yield 'bounded', data, COMPRESS | TRANSPARENT, cap


def generate(library):
    lib = c.CDLL(str(library.resolve()))
    for name, args, result in [
        ('magic_version', [], c.c_int), ('magic_open', [c.c_int], c.c_void_p),
        ('magic_load', [c.c_void_p, c.c_char_p], c.c_int),
        ('magic_setparam', [c.c_void_p, c.c_int, c.c_void_p], c.c_int),
        ('magic_setflags', [c.c_void_p, c.c_int], c.c_int),
        ('magic_buffer', [c.c_void_p, c.c_void_p, c.c_size_t], c.c_char_p),
        ('magic_error', [c.c_void_p], c.c_char_p), ('magic_close', [c.c_void_p], None),
    ]:
        fn = getattr(lib, name)
        fn.argtypes, fn.restype = args, result
    if lib.magic_version() != 548:
        raise RuntimeError('This oracle requires FILE5_48')
    ms = lib.magic_open(0)
    if not ms:
        raise RuntimeError('magic_open failed')

    def check(status):
        if status != 0:
            raise RuntimeError(lib.magic_error(ms) or 'libmagic call failed')

    try:
        check(lib.magic_load(ms, os.fsencode(ROOT / 'third_party/file/magic/Magdir')))
        # Guard against accidentally generating from a build without built-in zlib.
        check(lib.magic_setflags(ms, COMPRESS | NO_FORK | TRANSPARENT))
        if lib.magic_buffer(ms, b'\x1f\x8b', 2) != b'ERROR:[zlib: Fork is required to uncompress, but disabled]':
            raise RuntimeError('The FILE5_48 build must include built-in zlib')
        rows = ['# FILE5_48\tcase\tflags(hex)\tbytes_max\tinput(base64)\tnative output (LF as \\n)']
        for name, data, flags, cap in cases():
            check(lib.magic_setparam(ms, 6, c.byref(c.c_size_t(cap))))
            check(lib.magic_setflags(ms, flags))
            result = lib.magic_buffer(ms, data, min(len(data), cap))
            if result is None:
                raise RuntimeError(lib.magic_error(ms) or 'magic_buffer failed')
            rows.append('\t'.join([name, f'{flags:x}', str(cap), base64.b64encode(data).decode(),
                                   result.decode('ascii').replace('\n', r'\n')]))
        return '\n'.join(rows) + '\n'
    finally:
        lib.magic_close(ms)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('library', type=Path, help='FILE5_48 shared library built with zlib support')
    parser.add_argument('--output', type=Path, default=ROOT / 'tests/LibMagic.Managed.Tests/Builtins/TestData/CompressionOracle.tsv')
    args = parser.parse_args()
    args.output.write_bytes(generate(args.library).encode('ascii'))
