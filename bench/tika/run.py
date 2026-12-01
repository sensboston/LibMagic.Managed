"""Run resident C and .NET workers in paired, non-overlapping full-corpus passes."""
import argparse
from contextlib import ExitStack, contextmanager
import csv
import gzip
import hashlib
import json
import math
import os
from pathlib import Path
import subprocess
import tempfile

from prepare import MANIFEST

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
# Keep complete permutations; the longer confirmation is not an early-stop loop.
REPEATS = int(os.getenv('TIKA_REPEATS', '6'))
if REPEATS not in (6, 24):
    raise ValueError('TIKA_REPEATS must be 6 or 24')


def checked_files(directory):
    with MANIFEST.open(encoding='utf-8', newline='') as f:
        sizes = {r['sha256']: int(r['bytes']) for r in csv.DictReader(f, delimiter='\t', quoting=csv.QUOTE_NONE)}
    if set(sizes) != {p.name for p in directory.iterdir()}:
        raise ValueError('Wrong corpus membership')
    for key in sorted(sizes):
        p = directory / key
        if p.is_symlink() or not p.is_file() or p.stat().st_mode & 0o777 != 0o644:
            raise ValueError('Expected an ordinary mode 0644 file: ' + key)
        if p.stat().st_size != sizes[key] or hashlib.sha256(p.read_bytes()).hexdigest() != key:
            raise ValueError('Corrupt corpus file: ' + key)
    return sorted(sizes)


@contextmanager
def worker(command, count, *, expected_regex=None, name=None):
    p = subprocess.Popen(command, cwd=ROOT/'third_party/file/magic', text=True, encoding='ascii',
                         stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                         env={**os.environ, 'TZ': 'UTC', 'LC_ALL': 'C'})

    def read():
        line = p.stdout.readline()
        if not line:
            raise RuntimeError(f'Worker exited unexpectedly: {command} ({p.poll()})')
        return line.rstrip('\n')

    try:
        ready, frequency, version = read().split('\t')
        if ready != 'ready' or int(frequency) < 1:
            raise ValueError('Invalid worker greeting')
        freq = int(frequency)
        if expected_regex is not None and not version.endswith(f' standardRegexPrefilter={expected_regex}'):
            raise ValueError(f'{name}: effective Regex switch does not match requested policy: {version}')
        print(f'{version}, monotonic clock {freq} ticks/s' + (f' ({name})' if name else ''), flush=True)

        def run(api, mode, reverse=False, verify=False):
            p.stdin.write(f"{int(api == 'file')} {int(mode == 'mime')} {int(reverse)} {int(verify)}\n")
            p.stdin.flush()
            if verify:
                results = []
                for _ in range(count):
                    status, value = read().split('\t')
                    if status not in ('ok', 'error'):
                        raise ValueError('Invalid worker status')
                    results.append((status, bytes.fromhex(value)))
            else:
                tag, elapsed, allocated = read().split('\t')
                if tag != 'time':
                    raise ValueError('Invalid timing header')
                values, success = [], []
                for _ in range(count):
                    ticks, ok = read().split('\t')
                    if int(ticks) < 0 or ok not in ('0', '1'):
                        raise ValueError('Invalid per-input time or status')
                    values.append(int(ticks) * 10**9 // freq)
                    success.append(ok == '1')
                results = (int(elapsed) * 10**9 // freq, allocated, values, success)
            if read() != 'end':
                raise ValueError('Unexpected worker row count')
            return results

        yield run
        p.stdin.close()
        if p.wait(timeout=15):
            raise RuntimeError(f'Worker failure: {command}')
    finally:
        if p.poll() is None:
            p.kill()
            p.wait()
        p.stdin.close()
        p.stdout.close()


def pass_order(pair, compare_revisions):
    if not compare_revisions:
        return ['native', 'managed'] if pair % 2 else ['managed', 'native']
    # Six permutations: each engine in each slot once forward and once reverse.
    names = ['native', 'before', 'managed']
    rotation = ((pair - 1) // 2) % 3
    order = names[rotation:] + names[:rotation]
    return order if pair % 2 else order[::-1]


def main(files, native, tfm, out, before, standard_regex=False, both_regex=False):
    if both_regex and not before:
        raise ValueError('--standard-regex-both requires --before')
    ids = checked_files(files)
    out.mkdir(parents=True, exist_ok=False)
    with tempfile.TemporaryDirectory() as tmp, ExitStack() as stack:
        paths = Path(tmp) / 'paths'
        paths.write_text(''.join(str(files / key) + '\n' for key in ids), encoding='utf-8')
        commands = {'native': [native, paths], 'managed': ['dotnet', HERE/'bin/Release'/tfm/'TikaBench.dll', paths]}
        if before:
            commands['before'] = ['dotnet', before.resolve(), paths]
        # Only the candidate uses the prefilter unless the both-worker mode was requested.
        workers = {}
        for name, cmd in commands.items():
            enabled = None if name == 'native' else both_regex or (name == 'managed' and standard_regex)
            if enabled:
                cmd.append('--standard-regex')
            workers[name] = stack.enter_context(worker(cmd, len(ids), expected_regex=enabled, name=name))

        def table(name, header):
            path = out/name
            f = gzip.open(path, 'wt', encoding='ascii') if name.endswith('.gz') else path.open('w', encoding='ascii')
            stream = stack.enter_context(f)
            stream.write(header + '\n')
            return stream
        header = 'api\tmode\tsha256\tnativeStatus\tnativeJson\tmanagedStatus\tmanagedJson'
        checks = table('outputs.tsv.gz', header + ('\tbeforeStatus\tbeforeJson' if before else ''))
        deltas = table('differences.tsv', header)
        revision_deltas = table('revision-differences.tsv', 'api\tmode\tsha256\tbeforeJson\tafterJson') if before else None
        per_file = table('samples.tsv.gz', 'api\tmode\tpair\tengine\tsha256\tns')
        totals = table('passes.tsv', 'api\tmode\tpair\tfirst\torder\tengine\twallNs\tp95Ns\tmanagedBytes')
        for api in ('buffer', 'file'):
            for mode in ('desc', 'mime'):
                print(f'{tfm} {api}/{mode}: warm-up and verification', flush=True)
                expected_ok = {}
                answers = {}
                for engine, run in workers.items():
                    run(api, mode, reverse=True)  # full untimed warm-up
                    values = run(api, mode, verify=True)  # second full pass, no timings used
                    codec = 'latin-1' if engine == 'native' else 'utf-8'
                    answers[engine] = [(s, v.decode(codec)) for s, v in values]
                    expected_ok[engine] = [s == 'ok' for s, _ in values]
                if before and answers['before'] != answers['managed']:
                    for key, old, new in zip(ids, answers['before'], answers['managed'], strict=True):
                        if old != new:
                            revision_deltas.write(f'{api}\t{mode}\t{key}\t{json.dumps(old)}\t{json.dumps(new)}\n')
                    raise ValueError('Public output/status changed from the baseline; see revision-differences.tsv')
                mismatches = 0
                for i, (key, (a, x), (b, y)) in enumerate(zip(ids, answers['native'], answers['managed'], strict=True)):
                    row = '\t'.join([api, mode, key, a, json.dumps(x), b, json.dumps(y)])
                    extra = ''
                    if before:
                        old_status, old_value = answers['before'][i]
                        extra = f'\t{old_status}\t{json.dumps(old_value)}'
                    checks.write(row + extra + '\n')
                    if a != 'ok' or b != 'ok' or x != y:
                        deltas.write(row + '\n')
                        mismatches += 1
                print(f'{len(ids) - mismatches}/{len(ids)} exact, {mismatches} differences/errors; timing all inputs', flush=True)
                for pair in range(1, REPEATS + 1):
                    reverse = pair % 2 == 0
                    order = pass_order(pair, before is not None)
                    for engine in order:
                        wall, allocated, times, ok = workers[engine](api, mode, reverse)
                        if ok != expected_ok[engine]:
                            raise ValueError(f'Unstable success/error status: {engine} {api}/{mode} pair {pair}')
                        p95 = sorted(times)[math.ceil(.95 * len(ids)) - 1]
                        totals.write(f'{api}\t{mode}\t{pair}\t{order[0]}\t{"rev" if reverse else "fwd"}\t{engine}\t{wall}\t{p95}\t{allocated}\n')
                        per_file.writelines(f'{api}\t{mode}\t{pair}\t{engine}\t{k}\t{t}\n' for k, t in zip(ids, times, strict=True))
                totals.flush()
                deltas.flush()


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('files', type=Path)
    p.add_argument('native_worker', type=Path)
    p.add_argument('tfm', choices=['net8.0', 'net10.0'])
    p.add_argument('out', type=Path)
    p.add_argument('--before', type=Path, help='identical TikaBench.dll built against the baseline engine')
    policy = p.add_mutually_exclusive_group()
    policy.add_argument('--standard-regex-both', action='store_true', help='enable the prefilter on BOTH managed workers')
    policy.add_argument('--standard-regex', action='store_true', help='opt the candidate into the bounded .NET Regex prefilter')
    a = p.parse_args()
    main(a.files.resolve(), a.native_worker.resolve(), a.tfm, a.out, a.before, a.standard_regex, a.standard_regex_both)
