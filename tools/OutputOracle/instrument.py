"""Build a test-only copy of softmagic.c with a side channel for emitted fields."""
from pathlib import Path
import sys

source = Path(sys.argv[1]).read_text()
anchor = 'file_private int\nhandle_annotation(struct magic_set *ms, struct magic *m, int firstline)'
if source.count(anchor) != 1:
    raise ValueError('not the pinned handle_annotation')
before, tail = source.split(anchor)
for flag, args in [('MAGIC_MIME_TYPE', '"%s", p'), ('MAGIC_APPLE', '"%.8s", m->apple'),
                   ('MAGIC_EXTENSION', '"%s", m->ext')]:
    call = f'if (file_printf(ms, {args}) == -1)\n\t\t\treturn -1;'
    if tail.count(call) != 1:
        raise ValueError(f'unexpected {flag} emission path')
    tail = tail.replace(call, call + f'\n\t\toracle_visit(observe, m, {flag}, NULL);')
Path(sys.argv[2]).write_text(before + '#include "probe.h"\n' + anchor + tail)
