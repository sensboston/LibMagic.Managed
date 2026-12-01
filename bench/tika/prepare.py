"""Materialize the *outer* Tika test documents, never unpack or execute a sample."""
import argparse
import hashlib
from pathlib import Path
import tarfile

PIN = '91361891b61f6cc043a5ea81ced4867c17b93a9c'  # Apache Tika 4.2.0
MANIFEST = Path(__file__).resolve().parents[2] / 'tests/fixtures/tika/manifest.tsv'


def prepare(archive, dest, record):
    dest.mkdir(parents=True, exist_ok=False)
    rows, seen = {}, set()
    with tarfile.open(archive, 'r|gz') as tar:
        for member in tar:
            path = member.name.removeprefix(f'tika-{PIN}/')
            if not member.isfile() or '/src/test/resources/test-documents/' not in path:
                continue
            if path == member.name or path in rows or any(c in path for c in '\t\r\n'):
                raise ValueError('Unexpected archive root or invalid/duplicate path: ' + path)
            data = tar.extractfile(member).read()
            key = hashlib.sha256(data).hexdigest()
            rows[path] = f'{key}\t{len(data)}\t{path}\n'
            if key not in seen:
                sample = dest / key  # filenames and mode bits cannot affect identification
                sample.write_bytes(data)
                sample.chmod(0o644)
                seen.add(key)
    if not seen:
        raise ValueError('No test documents found')
    manifest = ('sha256\tbytes\tupstreamPath\n' + ''.join(rows[p] for p in sorted(rows))).encode()
    if record:
        MANIFEST.write_bytes(manifest)
    elif manifest != MANIFEST.read_bytes():
        raise ValueError('Archive membership, path, length or SHA-256 differs from the pinned manifest')
    print(f'{len(rows)} paths, {len(seen)} unique inputs; manifest SHA-256 {hashlib.sha256(manifest).hexdigest()}')


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('archive', type=Path)
    p.add_argument('destination', type=Path, help='new directory outside the repository')
    p.add_argument('--record', action='store_true', help='maintainers: explicitly record a new manifest')
    a = p.parse_args()
    prepare(a.archive, a.destination, a.record)
