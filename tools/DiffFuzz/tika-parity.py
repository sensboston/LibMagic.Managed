"""Strict, untimed Tika parity using the existing descriptor/buffer workers."""
import sys
from pathlib import Path
from contextlib import ExitStack

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'bench/tika'))
from run import checked_files, worker

files, native, managed, out = map(lambda s: Path(s).resolve(), sys.argv[1:])
out.mkdir(parents=True, exist_ok=True)
ids = checked_files(files)
paths = out / 'paths.list'
paths.write_text(''.join(str(files / key) + '\n' for key in ids))
failures, matches = [], 0
with ExitStack() as stack:
    c = stack.enter_context(worker([str(native), str(paths)], len(ids)))
    m = stack.enter_context(worker(['dotnet', str(managed), str(paths)], len(ids)))
    for api in ('buffer', 'file'):
        for mode in ('description', 'mime'):
            expected, actual = c(api, mode, verify=True), m(api, mode, verify=True)
            for key, x, y in zip(ids, expected, actual):
                if x == y and x[0] == 'ok':
                    matches += 1
                else:
                    failures.append(f'{api}\t{mode}\t{key}\t{x!r}\t{y!r}')
(out / 'differences.tsv').write_text('\n'.join(failures))
print(f'Tika parity: {matches}/{len(ids) * 4}; differences/errors={len(failures)}')
for row in failures[:25]:
    print(row)
sys.exit(bool(failures))
