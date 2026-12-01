"""Summarize paired raw passes without treating repeated files as independent samples."""
from collections import Counter, defaultdict
import csv
from itertools import product
import gzip
import json
from pathlib import Path
from statistics import median
import sys

from prepare import MANIFEST
from run import REPEATS


def rows(p):
    with (gzip.open(p, 'rt', encoding='ascii') if p.suffix == '.gz' else p.open(encoding='utf-8')) as f:
        yield from csv.DictReader(f, delimiter='\t', quoting=csv.QUOTE_NONE)


def band(n):
    for end, label in [(4096, '<=4KiB'), (65536, '4-64KiB'), (1048576, '64KiB-1MiB'), (7 << 20, '1-7MiB')]:
        if n <= end:
            return label
    return '>7MiB'


def report(out):
    sizes = {r['sha256']: int(r['bytes']) for r in rows(MANIFEST)}
    scenarios = list(product(('buffer', 'file'), ('desc', 'mime')))
    keys = set(product(scenarios, sizes))
    types, exact, errors, unchanged = {}, Counter(), Counter(), Counter()
    for r in rows(out/'outputs.tsv.gz'):
        api, mode = r['api'], r['mode']
        keys.remove(((api, mode), r['sha256']))  # reject duplicate/unlisted results
        if (api, mode) == ('buffer', 'mime'):
            types[r['sha256']] = json.loads(r['nativeJson']) if r['nativeStatus'] == 'ok' else '<error>'
        if 'beforeStatus' in r:
            unchanged[api, mode] += (r['beforeStatus'], r['beforeJson']) == (r['managedStatus'], r['managedJson'])
        for engine in ['native', 'managed']:
            errors[api, mode, engine] += r[engine+'Status'] != 'ok'
        exact[api, mode] += r['nativeStatus'] == r['managedStatus'] == 'ok' and r['nativeJson'] == r['managedJson']
    if keys or set(types) != set(sizes):
        raise ValueError('Incomplete reference classification')
    count = len(sizes)
    passes = {(r['api'], r['mode'], r['engine'], int(r['pair'])): r for r in rows(out/'passes.tsv')}
    engines = ('native', 'before', 'managed') if any(e == 'before' for _, _, e, _ in passes) else ('native', 'managed')
    pass_keys = {(a, m, e, i) for (a, m), e, i in product(scenarios, engines, range(1, REPEATS + 1))}
    if set(passes) != pass_keys:
        raise ValueError('Incomplete measured passes')
    observed = defaultdict(set)
    sums = defaultdict(Counter)
    members = Counter()
    for r in rows(out/'samples.tsv.gz'):
        api, mode, engine, key, pair = r['api'], r['mode'], r['engine'], r['sha256'], int(r['pair'])
        seen = observed[api, mode, engine, pair]
        if key in seen:
            raise ValueError('Duplicate file time in a pass')
        seen.add(key)
        for field, val in [('size', band(sizes[key])), ('mime', types[key])]:
            group = (api, mode, field, val)
            sums[group][engine, pair] += int(r['ns'])
            if engine == 'native' and pair == 1:
                members[group] += 1
    if set(observed) != pass_keys or any(ids != types.keys() for ids in observed.values()):
        raise ValueError('Missing per-file times')
    with (out/'groups.tsv').open('w', encoding='ascii') as g:
        g.write('api\tmode\tgroupBy\tlabel\tfiles\tnativeMs\tmanagedMs\tpairedRatio\tdeltaMs\n')
        for group, times in sorted(sums.items()):
            pairs = sorted(i for e, i in times if e == 'native')
            nc, mc = [[times[e, i] / 1e6 for i in pairs] for e in ('native', 'managed')]
            ratios = [m/n for m, n in zip(mc, nc, strict=True)]
            g.write('\t'.join((*group, str(members[group]), f'{median(nc):.3f}', f'{median(mc):.3f}',
                               f'{median(ratios):.3f}', f'{median([m-n for m,n in zip(mc,nc,strict=True)]):.3f}')) + '\n')
    with (out/'summary.tsv').open('w', encoding='ascii') as f:
        f.write('api\tmode\tfiles\texact\tnativeErrors\tmanagedErrors\tnativeMs\tmanagedMs\tnativeFilesPerS\tmanagedFilesPerS\tnativeP95us\tmanagedP95us\tmanagedKiBPerFile\tpairedRatio\tpairRatios\n')
        for api, mode in sorted(exact):
            pairs = sorted(i for a,b,e,i in passes if (a,b,e)==(api,mode,'native'))
            def values(engine, key):
                return [int(passes[api, mode, engine, i][key]) for i in pairs]
            n, m = values('native', 'wallNs'), values('managed', 'wallNs')
            ratios = [y/x for x,y in zip(n,m,strict=True)]
            line = [api, mode, count, exact[api,mode], errors[api,mode,'native'], errors[api,mode,'managed'],
                    f'{median(n)/1e6:.2f}', f'{median(m)/1e6:.2f}', round(count*1e9/median(n)), round(count*1e9/median(m)),
                    f"{median(values('native','p95Ns'))/1000:.1f}", f"{median(values('managed','p95Ns'))/1000:.1f}",
                    f"{median(values('managed','managedBytes'))/1024/count:.1f}", f'{median(ratios):.3f}',
                    ','.join(f'{x:.3f}' for x in ratios)]
            f.write('\t'.join(map(str,line))+'\n')
    if 'before' in engines:
        if any(unchanged[s] != count for s in scenarios):
            raise ValueError('Incomplete or different before/after results')
        # The same paired rounds supply all ratios. Do not divide historical or independent medians.
        def ratio(a, b):
            return median(x/y for x, y in zip(a, b, strict=True))
        with (out/'revision.tsv').open('w', encoding='ascii') as f:
            f.write('api\tmode\tfiles\tbeforeAfterExact\tnativeMs\tbeforeMs\tafterMs\tbeforeOverC\tafterOverC\tafterOverBefore'
                    '\tbeforeP95us\tafterP95us\tbeforeKiBPerFile\tafterKiBPerFile\ttextFiles\ttextNativeMs\ttextBeforeMs\ttextAfterMs\tafterBeforeByRound\n')
            for api, mode in scenarios:
                def series(engine, key):
                    return [int(passes[api, mode, engine, i][key]) for i in range(1, REPEATS + 1)]
                n, b, m = [series(e, 'wallNs') for e in engines]
                text = (api, mode, 'mime', 'text/plain')
                fields = [api, mode, count, unchanged[api, mode], *(f'{median(x)/1e6:.2f}' for x in (n,b,m)),
                          *(f'{ratio(x,y):.3f}' for x,y in [(b,n),(m,n),(m,b)]),
                          *(f"{median(series(e, 'p95Ns'))/1000:.1f}" for e in ('before','managed')),
                          *(f"{median(series(e, 'managedBytes'))/1024/count:.1f}" for e in ('before','managed')),
                          members[text], *(f'{median(sums[text][e,i] for i in range(1, REPEATS+1))/1e6:.2f}' for e in engines),
                          ','.join(f'{v/w:.3f}' for v,w in zip(m,b,strict=True))]
                f.write('\t'.join(map(str,fields))+'\n')
        print((out/'revision.tsv').read_text(), end='')
    # A small human-readable index to the exhaustive group table. Selection is by
    # contribution in milliseconds, not by extreme ratios on very small groups.
    groups = list(rows(out/'groups.tsv'))
    with (out/'focus.tsv').open('w', encoding='ascii') as f:
        f.write((out/'groups.tsv').read_text().splitlines()[0] + '\n')
        for api, mode in scenarios:
            subset = [r for r in groups if (r['api'], r['mode']) == (api, mode)]
            labels = [r for r in subset if r['groupBy'] == 'mime']
            ranks = sorted(labels, key=lambda r: float(r['deltaMs']))
            selected = {r['label'] for r in ranks[:3] + ranks[-3:] +
                        sorted(labels, key=lambda r: -int(r['files']))[:3]}
            for r in subset:
                if r['groupBy'] == 'size' or r['label'] in selected:
                    f.write('\t'.join(r.values()) + '\n')
    print((out/'summary.tsv').read_text(), end='')


if __name__ == '__main__':
    report(Path(sys.argv[1]))
