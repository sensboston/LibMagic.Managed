"""Capture exact FILE5_48 output bytes and the rule/field coverage of that corpus."""
import argparse
import collections
import ctypes as c
import gzip
import hashlib
import locale
import os
from pathlib import Path
import re
import struct
import time
import zlib

ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / 'tests/LibMagic.Managed.Tests/Integration/TestData'
MAGIC = ROOT / 'third_party/file/magic'
UPSTREAM = MAGIC.parent / 'tests'
MIME, APPLE, EXT, ENC, KEEP, RAW, NO_ENCODING = 0x10, 0x800, 0x1000000, 0x400, 0x20, 0x100, 0x200000
KINDS = {MIME: 'mime', APPLE: 'apple', EXT: 'ext'}
MODES = [mode | extra for extra in (0, KEEP, KEEP | RAW)
         for mode in (0, MIME, ENC, MIME | ENC, EXT, APPLE)] + [ENC | NO_ENCODING, MIME | ENC | NO_ENCODING]
OBSERVER = c.CFUNCTYPE(None, c.c_uint, c.c_uint, c.c_int, c.c_uint,
                        c.c_char_p, c.c_char_p, c.c_char_p, c.c_int, c.c_char_p)


class Native:
    def __init__(self, path, traced):
        self.lib = c.CDLL(str(path.resolve()))
        specs = [('magic_version', [], c.c_int), ('magic_open', [c.c_int], c.c_void_p),
                 ('magic_load', [c.c_void_p, c.c_char_p], c.c_int),
                 ('magic_setflags', [c.c_void_p, c.c_int], c.c_int),
                 ('magic_buffer', [c.c_void_p, c.c_void_p, c.c_size_t], c.c_char_p),
                 ('magic_close', [c.c_void_p], None), ('magic_error', [c.c_void_p], c.c_char_p)]
        if traced:
            specs += [('oracle_set_observer', [OBSERVER], None),
                      ('oracle_render_fields', [c.c_void_p, OBSERVER], c.c_int)]
        for name, args, result in specs:
            fn = getattr(self.lib, name)
            fn.argtypes, fn.restype = args, result
        if self.lib.magic_version() != 548:
            raise ValueError('wrong native version')
        self.cookie = self.lib.magic_open(0)
        if not self.cookie:
            raise RuntimeError('magic_open failed')

    def load(self, path):
        if self.lib.magic_load(self.cookie, os.fsencode(path)) != 0:
            raise ValueError(self.lib.magic_error(self.cookie))

    def identify(self, data, flags):
        if self.lib.magic_setflags(self.cookie, flags) != 0:
            raise ValueError('magic_setflags failed')
        result = self.lib.magic_buffer(self.cookie, data, len(data))
        if result is None:
            raise ValueError(self.lib.magic_error(self.cookie))
        return result

    def close(self):
        self.lib.magic_close(self.cookie)


def annotated_rules():
    # The ordinary native struct does not retain a source filename. Join its fields
    # to the independent file-order parser oracle; reject ambiguous row identities.
    path = ROOT / 'tests/LibMagic.Managed.Tests/Compiler/TestData/oracle-fileorder.txt.gz'
    rules = {}
    literal_roots = collections.defaultdict(list)
    for row in gzip.open(path, 'rt', encoding='ascii'):
        words = row.split()
        value, _, mime, apple, ext = (bytes.fromhex(s) for s in re.findall(r'\[([0-9a-f]*)\]', row))
        if not any((mime, apple, ext)):
            continue
        line, typ, offset = (int(words[words.index(k) + 1]) for k in ('L', 'T', 'O'))
        level = int(words[-1][1:])
        key = (line, typ, offset, level, mime, apple, ext)
        if key in rules:
            raise ValueError(f'ambiguous parser-oracle key: {key}')
        source = words[1]
        rules[key] = f'{source}:{line}'
        # Small, explicit positive witnesses, not guessed decoders or random data.
        # Use complete literal bytes only. Cover binary and text string roots.
        if (level == 0 and typ == 5 and words[words.index('R') + 1] == '61' and
            int(words[2]) & 0x87 == 0 and 0 <= offset <= 512 and
            2 <= len(value) == int(words[words.index('V') + 1])):
            literal_roots[source].append((key, bytes(offset) + value))
    return rules, literal_roots


def png():
    def chunk(name, data):
        return struct.pack('>I', len(data)) + name + data + struct.pack('>I', zlib.crc32(name + data))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', 1, 1, 8, 2, 0, 0, 0)) +
            chunk(b'IDAT', zlib.compress(b'\0\x7f\x20\x01')) + chunk(b'IEND', b''))


def vhd_footer():
    # The complete 512-byte footer at the start of a dynamic VHD, not a disk image.
    # Its current size (offset 48) needs more than 32 bits.
    size = 5 * 1024**3
    heads, sectors = 16, 63
    footer = bytearray(512)
    struct.pack_into('>8sIIQI4sI4s', footer, 0, b'conectix', 2, 0x10000, 512,
                     0, b'vbox', 0x10000, b'Wi2k')
    struct.pack_into('>QQHBBI', footer, 40, size, size, size // (512 * heads * sectors), heads, sectors, 3)
    footer[68:84] = bytes.fromhex('12345678123440008000000000000001')
    struct.pack_into('>I', footer, 64, ~sum(footer) & 0xffffffff)
    return bytes(footer)


def samples():
    return {'empty': b'', 'one': b'X', 'binary': b'\0\xff\x05', 'lf': b'hello\n',
            'utf8-bom': b'\xef\xbb\xbf' + 'café\n'.encode(), 'utf16le': b'\xff\xfeh\0i\0\n\0',
            'utf16be': b'\xfe\xff\0h\0i\0\n', 'utf32le': b'\xff\xfe\0\0' + 'hi\n'.encode('utf-32le'),
            'latin1': b'caf\xe9\r\n', 'csv': b'a,b,c\n1,2,3\n4,5,6\n', 'png': png(),
            'gif': bytes.fromhex('47494638396101000100800000000000ffffff21f90400000000002c00000000010001000002024401003b'),
            'wave': (b'RIFF' + struct.pack('<I', 38) + b'WAVEfmt ' + struct.pack('<IHHIIHH', 16, 1, 1, 8000, 8000, 1, 8)
                     + b'data\x02\x00\x00\x00\x80\x80'), 'svg': b'<svg xmlns="http://www.w3.org/2000/svg"/>\n'}


# Private rule trees exercise traversal and priority, not just the labels of
# common file types. Keep the database source alongside the corpus in the tests.
TREES = [
    ('child', b'BOX!good\0'), ('fallback', b'BOX!none\0'), ('clear', b'CLR!ok\0'),
    ('named', b'NAM!\x7fZ\0'), ('indirect', b'IND!PAY!\x01\0'), ('tie', b'TIE!AB\0'),
    ('text', b'TEXT ROW\n'), ('no-annotation', b'BARE\0'), ('control', b'CTL!\x01\xff\0')]


def dump(path, lines):
    with path.open('wb') as raw, gzip.GzipFile(filename='', mode='wb', fileobj=raw, mtime=0) as out:
        for fields in lines:
            out.write(('\t'.join(str(x) for x in fields) + '\n').encode('ascii'))


def generate(ref, trace, dest):
    rules, literals = annotated_rules()
    dest.mkdir(parents=True, exist_ok=True)
    events = []
    observer = OBSERVER(lambda *args: events.append(args))
    cases, results, inventory = [], [], []
    coverage = collections.defaultdict(set)

    def run(label, db, data, source=None):
        cases.append((label, db, source if source is not None else '=' + data.hex()))
        modes = MODES if db != 'trees' else MODES + [MIME | APPLE | EXT, MIME | EXT]
        for flags in modes:
            events.clear()
            expect = ref.identify(data, flags)
            if trace.identify(data, flags) != expect:
                raise ValueError(f'observer changed result for {label} flags={flags:x}')
            hits = []
            if db == 'Magdir':
                for *key, flag, _ in events:
                    row = (rules[tuple(key)], KINDS[flag])
                    coverage[row].add(label)
                    hits.append('/'.join(row))
            results.append((label, f'{flags:x}', expect.hex(), ','.join(hits) or '-'))

    os.chdir(MAGIC)  # Short, stable database path (hidden filename in empty descriptions).
    ref.load('Magdir')
    trace.load('Magdir')
    if trace.lib.oracle_render_fields(trace.cookie, observer) != 0:
        raise ValueError('failed to render a native annotation')
    for *key, flag, result in events:
        inventory.append((rules[tuple(key)], KINDS[flag], key[3], result.hex()))
    if len(inventory) != 2986 or len(set(row[:2] for row in inventory)) != len(inventory):
        raise ValueError('incomplete native field inventory')
    trace.lib.oracle_set_observer(observer)
    for p in sorted(UPSTREAM.glob('*.testfile')):
        run('up/' + p.stem, 'Magdir', p.read_bytes(), '@' + p.name)
    for label, data in samples().items():
        run('sample/' + label, 'Magdir', data)

    # Find a reachable literal root in each source file that has one, beyond the
    # upstream samples. Count coverage only when that exact native rule emits.
    for source, candidates in sorted(literals.items()):
        for key, data in candidates:
            rule = rules[key]
            if all((rule, kind) in coverage for kind, val in zip(('mime', 'apple', 'ext'), key[-3:]) if val):
                continue
            reached = False
            for flag, val in zip((MIME, APPLE, EXT), key[-3:]):
                if val:
                    events.clear()
                    trace.identify(data, flag)
                    if any(tuple(hit[:-2]) == key for hit in events):
                        reached = True
                        break
            if reached:
                run('literal/' + rule.replace(':', '-'), 'Magdir', data)
                break
    # Add the positive counterpart after literal selection so it cannot displace
    # the original eight-byte virtual:12 EOF witness from the matrix.
    run('sample/vhd-footer', 'Magdir', vhd_footer())
    # Fixed external samples and bounded short-input regressions. Run after literal
    # selection to preserve every witness. The managed tests need no generator.
    for p in sorted((Path(__file__).resolve().parent / 'samples').glob('sndhdr.*')):
        run('sox/' + p.name, 'Magdir', p.read_bytes())
    for n in (2, 7, 15, 31, 63, 127, 255, 511, 1023):
        run(f'short/random-{n}', 'Magdir', hashlib.shake_256(f'M5:{n}'.encode('ascii')).digest(n))
    for n in (8, 16, 24, 32):
        run(f'short/png-{n}', 'Magdir', png()[:n])
    for lib in (ref, trace):
        lib.load(DATA / 'trees.magic')
    for label, data in TREES:
        run('tree/' + label, 'trees', data)
    # As in the upstream multiple regression, load two independent -m lists.
    paths = ':'.join(str(UPSTREAM / ('multiple-' + l + '.magic')) for l in 'AB')
    for lib in (ref, trace):
        lib.load(paths)
    run('private/multiple', 'multiple', (UPSTREAM / 'multiple.testfile').read_bytes(), '@multiple.testfile')
    for db in ('regex-eol', 'searchbug'):
        for lib in (ref, trace):
            lib.load(UPSTREAM / (db + '.magic'))
        run('private/' + db, db, (UPSTREAM / (db + '.testfile')).read_bytes(), '@' + db + '.testfile')
    trace.lib.oracle_set_observer(OBSERVER())
    dump(dest / 'cases.tsv.gz', cases)
    dump(dest / 'outputs.tsv.gz', results)
    dump(dest / 'annotations.tsv.gz', ((*row, ','.join(sorted(coverage.get(row[:2], ()))) or '-') for row in sorted(inventory)))
    print(f'{len(cases)} inputs x modes = {len(results)} outputs; {len(coverage)}/{len(inventory)} fields emitted end-to-end')
    for kind in KINDS.values():
        print(kind, sum(r[1] == kind for r in coverage), '/', sum(r[1] == kind for r in inventory))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('reference', type=Path)
    parser.add_argument('observed', type=Path)
    parser.add_argument('--output', type=Path, default=DATA)
    args = parser.parse_args()
    locale.setlocale(locale.LC_ALL, 'C')
    os.environ['TZ'] = 'UTC'
    time.tzset()
    ref, trace = Native(args.reference, False), Native(args.observed, True)
    try:
        generate(ref, trace, args.output.resolve())
    finally:
        trace.close()
        ref.close()
