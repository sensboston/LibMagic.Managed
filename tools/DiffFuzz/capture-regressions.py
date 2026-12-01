"""Capture minimal regression rows using an unmodified FILE5_48 shared library.

Usage: TZ=UTC LC_ALL=C python3 tools/DiffFuzz/capture-regressions.py reference.so
Build the reference with BUILTIN_ELF enabled for descriptor coverage.
"""
import ctypes as c
import os
from pathlib import Path
import struct
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/OutputOracle'))
from generate import Native

n = Native(Path(sys.argv[1]), False)
n.lib.magic_file.argtypes = [c.c_void_p, c.c_char_p]
n.lib.magic_file.restype = c.c_char_p
cases = []
for family in ('quad', 'qdate', 'qldate', 'qwdate', 'msdosdate', 'msdostime'):
    for endian in ('', 'le', 'be'):
        kind = endian + family
        fmt = '%llu' if family == 'quad' else '%s'
        for offset in (1, 2, 100):
            magic = f'0 byte 0xaa ROOT\n>{offset} {kind} x {kind}={fmt}\n'
            cases.append((f'{kind}-offset-{offset}', magic.encode(), b'\xaa\x01'))
# Nested use can legally accumulate a base past EOF. Bounds still use offset=0.
cases.append(('nested-use-past-eof', b'0 name inner\n>0 leshort x value=%u\n\n'
              b'0 name outer\n>2 use inner\n\n0 byte 0xaa ROOT\n>2 use outer\n', b'\xaa\x00'))
cases.append(('unsigned-rule-signed-printf', b'0 ubelong x value=%d\n', bytes.fromhex('98a30d01')))
# ELF64 header plus one program header; no section table.
elf = bytearray(120)
elf[:16] = bytes.fromhex('7f454c46020101000000000000000000')
struct.pack_into('<HHIQQQIHHHHHH', elf, 16, 2, 62, 1, 0, 64, 0, 0, 64, 56, 1, 64, 0, 0)
cases.append(('elf-one-program-header', None, bytes(elf)))
# Old-format public-key packet, v4, empty user ID, truncated signature packet.
# Its nested use reaches pgp_binary_keys_end beyond EOF, including the MIME rule.
cases.append(('pgp-minimal-certificate', None, bytes.fromhex('980104b40088')))

rows = ['# FILE5_48 eb754ace19fed5481d8142426543100a2d6bae4e; TZ=UTC LC_ALL=C\n',
        '# label, magic hex or MAGDIR, input hex, buffer description hex, file description hex, MIME hex\n']
with tempfile.TemporaryDirectory() as work:
    work = Path(work)
    for label, magic, data in cases:
        if magic is None:
            n.load(ROOT / 'third_party/file/magic/Magdir')
        else:
            (work / 'case.magic').write_bytes(magic)
            n.load(work / 'case.magic')
        description = n.identify(data, 0)
        (work / 'input').write_bytes(data)
        os.chmod(work / 'input', 0o644)
        descriptor = n.lib.magic_file(n.cookie, os.fsencode(work / 'input'))
        if descriptor is None:
            raise RuntimeError(n.lib.magic_error(n.cookie))
        mime = n.identify(data, 16)
        if label == 'elf-one-program-header' and descriptor == description:
            raise RuntimeError('Reference must enable BUILTIN_ELF')
        rows.append('\t'.join((label, magic.hex() if magic else 'MAGDIR', data.hex(),
                               description.hex(), descriptor.hex(), mime.hex())) + '\n')
n.close()
(ROOT / 'tests/LibMagic.Managed.Tests/Integration/TestData/DiffFuzzMinimal.tsv').write_text(''.join(rows))
print(f'Captured {len(cases)} minimal native regressions')
