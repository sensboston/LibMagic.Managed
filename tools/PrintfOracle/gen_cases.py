#!/usr/bin/env python3
# Build the printf oracle cases file: Format \t Type \t Value
# Types: i8 u8 i16 u16 i32 u32 i64 u64 f64 str chr
import glob, re, collections

FORMAT_RE = re.compile(
    r'%([#0+\- ]*)(\d+|\*)?(\.\d+|\.\*)?'
    r'(hh|h|l|ll|L|q|j|z|t)?([diouxXeEfFgGaAcspn%])')

INT_SIGNED = set('diouxXc')
FLOAT_SPEC = set('eEfFgG')

def spec_of(fmt):
    m = FORMAT_RE.fullmatch(fmt)
    return m

def length_of(fmt):
    m = FORMAT_RE.fullmatch(fmt)
    return m.group(5) or ''

def types_for(fmt):
    m = FORMAT_RE.fullmatch(fmt)
    spec = m.group(5)
    length = m.group(4) or ''
    if spec in FLOAT_SPEC:
        return ['f64']
    if spec == 's':
        return ['str']
    if spec == 'c':
        return ['i8']
    signed = spec in 'di'
    if length == 'll' or length == 'L' or length == 'q':
        return ['i64'] if signed else ['u64']
    if length == 'l':
        return ['i32'] if signed else ['u32']
    if length == 'h':
        return ['i16'] if signed else ['u16']
    if length == 'hh':
        return ['i8'] if signed else ['u8']
    return ['i32'] if signed else ['u32']

VALUES = {
    'i8':   [0, 1, 42, 127, -1, -42, -128],
    'u8':   [0, 1, 42, 255, 128],
    'i16':  [0, 1, 42, 256, 32767, -1, -42, -256, -32768],
    'u16':  [0, 1, 42, 255, 256, 65535],
    'i32':  [0, 1, 42, 256, 1024, 65535, 65536, 2147483647, -1, -42, -256, -65536, -2147483648],
    'u32':  [0, 1, 42, 255, 256, 1024, 65535, 65536, 4294967295, 0xFFFFFFFF],
    'i64':  [0, 1, 42, 65536, 2147483647, 9223372036854775807, -1, -42, -65536, -2147483648, -9223372036854775808],
    'u64':  [0, 1, 42, 255, 65535, 4294967295, 18446744073709551615, 0xFFFFFFFFFFFFFFFF],
    'f64':  [0, 1, 1.5, -2.5, 3.1415926535, 1e-7, 1e20, 1e-5, 9999.9, 0.0001, 'inf', 'nan'],
    'str':  ['hello world', '', 'he\nllo', '\ttab', 'short', 'a considerably longer string than the precision', '1234567890ABCDEF'],
    'chr':  [0, 10, 65, 255, 256, -1],
}

seen = collections.OrderedDict()
for path in sorted(glob.glob('/home/user/LibMagic.Managed-work/third_party/file/magic/Magdir/*')):
    with open(path, 'rb') as f:
        data = f.read()
    for raw in data.split(b'\n'):
        if not raw or raw[0:1] in (b'#', b'!'):
            continue
        line = raw.decode('latin1')
        for m in FORMAT_RE.finditer(line):
            fmt = m.group(0)
            if fmt not in seen:
                seen[fmt] = line.strip()

out = []
for fmt in seen:
    for typ in types_for(fmt):
        for val in VALUES[typ][:3]:
            out.append((fmt, typ, val))

# Extra edge cases (not necessarily in Magdir) to pin glibc quirks.
extra = [
    ("%#x", "u32", 0), ("%#x", "u32", 255),
    ("%#o", "u32", 0), ("%#o", "u32", 1), ("%#o", "u32", 8),
    ("%#.0x", "u32", 0), ("%#.4x", "u32", 0), ("%#.4o", "u32", 1),
    ("%.0d", "i32", 0), ("%.0d", "i32", 42),
    ("%+d", "i32", 42), ("%+d", "i32", -42), ("% d", "i32", 42), ("% d", "i32", -42),
    ("%05d", "i32", 6), ("%05.3d", "i32", 6),
    ("%#05x", "u32", 255), ("%#05x", "u32", 0),
    ("%-12345X", "u32", 255),
    ("%#c", "i32", 65), ("%#d", "i32", 42),
    ("%Lo", "u64", 255), ("%0llx", "u64", 0), ("%#016llx", "u64", 255),
    ("%.8s", "str", "hello world"),
    ("%-.4s", "str", "hi"), ("%0.3s", "str", "ok"), ("%.0s", "str", "abc"),
    ("%10.3s", "str", "hello"), ("%5c", "i32", 65), ("%-5c", "i32", 65),
    ("%c", "i32", 0), ("%c", "i32", 256), ("%c", "i32", -1),
    ("%s", "str", "<NULL>"),
    ("%%", "str", ""),
]
for fmt, typ, val in extra:
    if (fmt, typ, val) not in out:
        out.append((fmt, typ, val))

with open('/tmp/cases.txt', 'w') as f:
    for fmt, typ, val in out:
        if typ == 'str' and val == '<NULL>':
            f.write(fmt + "\t" + typ + "\t<NULL>\n")
        elif typ == 'str':
            f.write(fmt + "\t" + typ + "\t" + val.replace('\n', '\\n').replace('\t', '\\t') + "\n")
        else:
            f.write(fmt + "\t" + typ + "\t" + str(val) + "\n")

print("cases:", len(out))
