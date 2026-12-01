"""Fetch pinned public files or capture their FILE5_48 output. Do not run the inputs."""
import argparse
import csv
import gzip
import hashlib
import locale
import os
from pathlib import Path
import re
import sys
import time
from urllib.parse import quote
from urllib.request import Request, urlopen

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
import generate as oracle


def manifest():
    with (oracle.ROOT / 'tests/fixtures/real-files/manifest.tsv').open(encoding='utf-8', newline='') as f:
        rows = list(csv.DictReader(f, delimiter='\t'))
    ids = {r['id'] for r in rows}
    if not rows or len(ids) != len(rows) or not all(re.fullmatch('[a-z0-9-]+', i) for i in ids):
        raise ValueError('missing, invalid or duplicate sample id')
    return rows


def checked(data, row):
    if len(data) != int(row['bytes']) or hashlib.sha256(data).hexdigest() != row['sha256']:
        raise ValueError(f"size or SHA-256 mismatch: {row['id']}")
    return data


def fetch(cache):
    cache.mkdir(parents=True, exist_ok=True)
    for row in manifest():
        path = cache / row['id']
        if path.exists():
            checked(path.read_bytes(), row)
        else:
            url = f"https://api.github.com/repos/{row['repo']}/contents/{quote(row['path'])}?ref={row['commit']}"
            request = Request(url, headers={'Accept': 'application/vnd.github.raw+json', 'User-Agent': 'LibMagic.Managed corpus'})
            if token := os.environ.get('GITHUB_TOKEN'):
                request.add_unredirected_header('Authorization', 'Bearer ' + token)
            with urlopen(request, timeout=30) as response:
                data = checked(response.read(int(row['bytes']) + 1), row)
            path.write_bytes(data)
        print(f"{row['id']}: {row['bytes']} bytes verified")


def capture(ref, trace, cache, output):
    locale.setlocale(locale.LC_ALL, 'C')
    os.environ['TZ'] = 'UTC'
    time.tzset()
    os.chdir(oracle.MAGIC)
    ref.load('Magdir')
    trace.load('Magdir')
    rules, _ = oracle.annotated_rules()
    events = []
    observer = oracle.OBSERVER(lambda *args: events.append(args))
    trace.lib.oracle_set_observer(observer)
    rows, fields = [], set()
    try:
        for sample in manifest():
            ident = sample['id']
            data = checked((cache / ident).read_bytes(), sample)
            for flags in oracle.MODES:
                events.clear()
                result = ref.identify(data, flags)
                if result != trace.identify(data, flags):
                    raise ValueError(f'observer changed output: {ident} 0x{flags:x}')
                hits = [f'{rules[tuple(key)]}/{oracle.KINDS[flag]}' for *key, flag, _ in events]
                fields.update(hits)
                rows.append((ident, f'{flags:x}', result.hex(), ','.join(hits) or '-'))
    finally:
        trace.lib.oracle_set_observer(oracle.OBSERVER())
    with output.open('w', encoding='ascii', newline='') as f:
        writer = csv.writer(f, delimiter='\t', lineterminator='\n')
        writer.writerow(('id', 'flags', 'nativeHex', 'emitters'))
        writer.writerows(rows)
    with gzip.open(oracle.DATA / 'annotations.tsv.gz', 'rt', encoding='ascii') as f:
        baseline = {f'{rule}/{kind}' for rule, kind, _, _, ids in csv.reader(f, delimiter='\t') if ids != '-'}
    new = fields - baseline
    print(f'{len(rows)} native comparisons, clean == observed. {len(fields)} fields emitted, {len(new)} new vs {len(baseline)}.')
    print('New native fields:', ', '.join(sorted(new)))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest='action', required=True)
    sub.add_parser('fetch').add_argument('cache', type=Path)
    cmd = sub.add_parser('capture')
    for arg in ('reference', 'observed', 'cache', 'output'):
        cmd.add_argument(arg, type=Path)
    args = parser.parse_args()
    if args.action == 'fetch':
        fetch(args.cache)
    else:
        ref = oracle.Native(args.reference, False)
        trace = oracle.Native(args.observed, True)
        try:
            capture(ref, trace, args.cache.resolve(), args.output.resolve())
        finally:
            trace.close()
            ref.close()
