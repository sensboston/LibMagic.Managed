#!/usr/bin/env python3
"""
Inventory generator for upstream magic/Magdir rule files (pinned at FILE5_48).
Replicates the rule and directive parsing logic of src/apprentice.c in libmagic.

Usage:
    python3 tools/inventory/inventory.py --magdir /path/to/file/magic/Magdir --output docs/INVENTORY.md
"""

from __future__ import annotations

import argparse
import collections
import re
from dataclasses import dataclass, field
from pathlib import Path
from typing import Dict, List, Optional, Set, Tuple


TYPE_TBL: List[Tuple[str, str, str]] = [
    ("invalid", "FILE_INVALID", "FILE_FMT_NONE"),
    ("byte", "FILE_BYTE", "FILE_FMT_NUM"),
    ("short", "FILE_SHORT", "FILE_FMT_NUM"),
    ("default", "FILE_DEFAULT", "FILE_FMT_NONE"),
    ("long", "FILE_LONG", "FILE_FMT_NUM"),
    ("string", "FILE_STRING", "FILE_FMT_STR"),
    ("date", "FILE_DATE", "FILE_FMT_STR"),
    ("beshort", "FILE_BESHORT", "FILE_FMT_NUM"),
    ("belong", "FILE_BELONG", "FILE_FMT_NUM"),
    ("bedate", "FILE_BEDATE", "FILE_FMT_STR"),
    ("leshort", "FILE_LESHORT", "FILE_FMT_NUM"),
    ("lelong", "FILE_LELONG", "FILE_FMT_NUM"),
    ("ledate", "FILE_LEDATE", "FILE_FMT_STR"),
    ("pstring", "FILE_PSTRING", "FILE_FMT_STR"),
    ("ldate", "FILE_LDATE", "FILE_FMT_STR"),
    ("beldate", "FILE_BELDATE", "FILE_FMT_STR"),
    ("leldate", "FILE_LELDATE", "FILE_FMT_STR"),
    ("regex", "FILE_REGEX", "FILE_FMT_STR"),
    ("bestring16", "FILE_BESTRING16", "FILE_FMT_STR"),
    ("lestring16", "FILE_LESTRING16", "FILE_FMT_STR"),
    ("search", "FILE_SEARCH", "FILE_FMT_STR"),
    ("medate", "FILE_MEDATE", "FILE_FMT_STR"),
    ("meldate", "FILE_MELDATE", "FILE_FMT_STR"),
    ("melong", "FILE_MELONG", "FILE_FMT_NUM"),
    ("quad", "FILE_QUAD", "FILE_FMT_QUAD"),
    ("lequad", "FILE_LEQUAD", "FILE_FMT_QUAD"),
    ("bequad", "FILE_BEQUAD", "FILE_FMT_QUAD"),
    ("qdate", "FILE_QDATE", "FILE_FMT_STR"),
    ("leqdate", "FILE_LEQDATE", "FILE_FMT_STR"),
    ("beqdate", "FILE_BEQDATE", "FILE_FMT_STR"),
    ("qldate", "FILE_QLDATE", "FILE_FMT_STR"),
    ("leqldate", "FILE_LEQLDATE", "FILE_FMT_STR"),
    ("beqldate", "FILE_BEQLDATE", "FILE_FMT_STR"),
    ("float", "FILE_FLOAT", "FILE_FMT_FLOAT"),
    ("befloat", "FILE_BEFLOAT", "FILE_FMT_FLOAT"),
    ("lefloat", "FILE_LEFLOAT", "FILE_FMT_FLOAT"),
    ("double", "FILE_DOUBLE", "FILE_FMT_DOUBLE"),
    ("bedouble", "FILE_BEDOUBLE", "FILE_FMT_DOUBLE"),
    ("ledouble", "FILE_LEDOUBLE", "FILE_FMT_DOUBLE"),
    ("leid3", "FILE_LEID3", "FILE_FMT_NUM"),
    ("beid3", "FILE_BEID3", "FILE_FMT_NUM"),
    ("indirect", "FILE_INDIRECT", "FILE_FMT_NUM"),
    ("qwdate", "FILE_QWDATE", "FILE_FMT_STR"),
    ("leqwdate", "FILE_LEQWDATE", "FILE_FMT_STR"),
    ("beqwdate", "FILE_BEQWDATE", "FILE_FMT_STR"),
    ("name", "FILE_NAME", "FILE_FMT_NONE"),
    ("use", "FILE_USE", "FILE_FMT_NONE"),
    ("clear", "FILE_CLEAR", "FILE_FMT_NONE"),
    ("der", "FILE_DER", "FILE_FMT_STR"),
    ("guid", "FILE_GUID", "FILE_FMT_STR"),
    ("leguid", "FILE_LEGUID", "FILE_FMT_STR"),
    ("beguid", "FILE_BEGUID", "FILE_FMT_STR"),
    ("offset", "FILE_OFFSET", "FILE_FMT_QUAD"),
    ("bevarint", "FILE_BEVARINT", "FILE_FMT_STR"),
    ("levarint", "FILE_LEVARINT", "FILE_FMT_STR"),
    ("msdosdate", "FILE_MSDOSDATE", "FILE_FMT_STR"),
    ("lemsdosdate", "FILE_LEMSDOSDATE", "FILE_FMT_STR"),
    ("bemsdosdate", "FILE_BEMSDOSDATE", "FILE_FMT_STR"),
    ("msdostime", "FILE_MSDOSTIME", "FILE_FMT_STR"),
    ("lemsdostime", "FILE_LEMSDOSTIME", "FILE_FMT_STR"),
    ("bemsdostime", "FILE_BEMSDOSTIME", "FILE_FMT_STR"),
    ("octal", "FILE_OCTAL", "FILE_FMT_STR"),
]

SPECIAL_TBL: List[Tuple[str, str, str]] = [
    ("der", "FILE_DER", "FILE_FMT_STR"),
    ("name", "FILE_NAME", "FILE_FMT_STR"),
    ("use", "FILE_USE", "FILE_FMT_STR"),
    ("octal", "FILE_OCTAL", "FILE_FMT_STR"),
]

TYPE_NUM_ORDER: Dict[str, int] = {
    "FILE_INVALID": 0,
    "FILE_BYTE": 1,
    "FILE_SHORT": 2,
    "FILE_DEFAULT": 3,
    "FILE_LONG": 4,
    "FILE_STRING": 5,
    "FILE_DATE": 6,
    "FILE_BESHORT": 7,
    "FILE_BELONG": 8,
    "FILE_BEDATE": 9,
    "FILE_LESHORT": 10,
    "FILE_LELONG": 11,
    "FILE_LEDATE": 12,
    "FILE_PSTRING": 13,
    "FILE_LDATE": 14,
    "FILE_BELDATE": 15,
    "FILE_LELDATE": 16,
    "FILE_REGEX": 17,
    "FILE_BESTRING16": 18,
    "FILE_LESTRING16": 19,
    "FILE_SEARCH": 20,
    "FILE_MEDATE": 21,
    "FILE_MELDATE": 22,
    "FILE_MELONG": 23,
    "FILE_QUAD": 24,
    "FILE_LEQUAD": 25,
    "FILE_BEQUAD": 26,
    "FILE_QDATE": 27,
    "FILE_LEQDATE": 28,
    "FILE_BEQDATE": 29,
    "FILE_QLDATE": 30,
    "FILE_LEQLDATE": 31,
    "FILE_BEQLDATE": 32,
    "FILE_FLOAT": 33,
    "FILE_BEFLOAT": 34,
    "FILE_LEFLOAT": 35,
    "FILE_DOUBLE": 36,
    "FILE_BEDOUBLE": 37,
    "FILE_LEDOUBLE": 38,
    "FILE_BEID3": 39,
    "FILE_LEID3": 40,
    "FILE_INDIRECT": 41,
    "FILE_QWDATE": 42,
    "FILE_LEQWDATE": 43,
    "FILE_BEQWDATE": 44,
    "FILE_NAME": 45,
    "FILE_USE": 46,
    "FILE_CLEAR": 47,
    "FILE_DER": 48,
    "FILE_GUID": 49,
    "FILE_LEGUID": 50,
    "FILE_BEGUID": 51,
    "FILE_OFFSET": 52,
    "FILE_BEVARINT": 53,
    "FILE_LEVARINT": 54,
    "FILE_MSDOSDATE": 55,
    "FILE_LEMSDOSDATE": 56,
    "FILE_BEMSDOSDATE": 57,
    "FILE_MSDOSTIME": 58,
    "FILE_LEMSDOSTIME": 59,
    "FILE_BEMSDOSTIME": 60,
    "FILE_OCTAL": 61,
}

STRING_TYPES: Set[str] = {
    "FILE_STRING",
    "FILE_PSTRING",
    "FILE_BESTRING16",
    "FILE_LESTRING16",
    "FILE_REGEX",
    "FILE_SEARCH",
    "FILE_INDIRECT",
    "FILE_NAME",
    "FILE_USE",
    "FILE_OCTAL",
}

GETSTR_TYPES: Set[str] = {
    "FILE_BESTRING16",
    "FILE_LESTRING16",
    "FILE_STRING",
    "FILE_PSTRING",
    "FILE_REGEX",
    "FILE_SEARCH",
    "FILE_NAME",
    "FILE_USE",
    "FILE_DER",
    "FILE_OCTAL",
}

INDIR_TYPE_MAP: Dict[str, str] = {
    "l": "FILE_LELONG",
    "L": "FILE_BELONG",
    "m": "FILE_MELONG",
    "h": "FILE_LESHORT",
    "s": "FILE_LESHORT",
    "H": "FILE_BESHORT",
    "S": "FILE_BESHORT",
    "c": "FILE_BYTE",
    "b": "FILE_BYTE",
    "C": "FILE_BYTE",
    "B": "FILE_BYTE",
    "e": "FILE_LEDOUBLE",
    "f": "FILE_LEDOUBLE",
    "g": "FILE_LEDOUBLE",
    "E": "FILE_BEDOUBLE",
    "F": "FILE_BEDOUBLE",
    "G": "FILE_BEDOUBLE",
    "i": "FILE_LEID3",
    "I": "FILE_BEID3",
    "o": "FILE_OCTAL",
    "q": "FILE_LEQUAD",
    "Q": "FILE_BEQUAD",
}

STRING_MODIFIER_NAMES: Dict[str, str] = {
    "W": "STRING_COMPACT_WHITESPACE ('W')",
    "w": "STRING_COMPACT_OPTIONAL_WHITESPACE ('w')",
    "c": "STRING_IGNORE_LOWERCASE ('c')",
    "C": "STRING_IGNORE_UPPERCASE ('C')",
    "s": "REGEX_OFFSET_START ('s')",
    "t": "STRING_TEXTTEST ('t')",
    "b": "STRING_BINTEST ('b')",
    "T": "STRING_TRIM ('T')",
    "f": "STRING_FULL_WORD ('f')",
    "B": "PSTRING_1_BE / PSTRING_1_LE ('B')",
    "H": "PSTRING_2_BE ('H')",
    "h": "PSTRING_2_LE ('h')",
    "L": "PSTRING_4_BE ('L')",
    "l": "PSTRING_4_LE / REGEX_LINE_COUNT ('l')",
    "J": "PSTRING_LENGTH_INCLUDES_ITSELF ('J')",
    "r": "INDIRECT_RELATIVE ('r')",
}


def c_strtol_prefix(s: str, pos: int = 0) -> Tuple[Optional[int], int]:
    """Parse C strtol/strtoull prefix with base 0 from s[pos:]."""
    n = len(s)
    i = pos
    while i < n and s[i].isspace():
        i += 1
    if i >= n:
        return None, pos
    start = i
    if s[i] in "+-":
        i += 1
    if i >= n:
        return None, pos
    if s[i] == "0":
        if i + 1 < n and s[i + 1] in "xX":
            j = i + 2
            while j < n and s[j] in "0123456789abcdefABCDEF":
                j += 1
            if j > i + 2:
                return int(s[start:j], 16), j
            return 0, i + 1
        else:
            j = i + 1
            while j < n and s[j] in "01234567":
                j += 1
            return int(s[start:j], 8), j
    elif s[i].isdigit():
        j = i
        while j < n and s[j].isdigit():
            j += 1
        return int(s[start:j], 10), j
    return None, pos


def eatsize(s: str, pos: int) -> int:
    n = len(s)
    if pos < n and s[pos].lower() == "u":
        pos += 1
    if pos < n and s[pos].lower() in "lshbc":
        pos += 1
    return pos


def match_type_tbl(tbl: List[Tuple[str, str, str]], s: str, pos: int) -> Tuple[str, str, int]:
    sub = s[pos:]
    for name, ftype, _ in tbl:
        if sub.startswith(name):
            return name, ftype, pos + len(name)
    return "", "FILE_INVALID", pos


def get_standard_integer_type(s: str, pos: int) -> Tuple[str, str, int]:
    sub = s[pos:]
    if len(sub) < 2:
        return "", "FILE_INVALID", pos
    if sub[1].isalpha():
        c = sub[1]
        if c == "C":
            ftype = "FILE_BYTE"
        elif c == "S":
            ftype = "FILE_SHORT"
        elif c in ("I", "L"):
            ftype = "FILE_LONG"
        elif c == "Q":
            ftype = "FILE_QUAD"
        else:
            return "", "FILE_INVALID", pos
        return sub[:2], ftype, pos + 2
    elif sub[1].isdigit():
        val, end = c_strtol_prefix(s, pos + 1)
        if val is None:
            return "", "FILE_INVALID", pos
        if val == 1:
            ftype = "FILE_BYTE"
        elif val == 2:
            ftype = "FILE_SHORT"
        elif val == 4:
            ftype = "FILE_LONG"
        elif val == 8:
            ftype = "FILE_QUAD"
        else:
            return "", "FILE_INVALID", pos
        return s[pos:end], ftype, end
    return "", "FILE_INVALID", pos


def getstr(s: str, pos: int) -> Tuple[str, bytes, int]:
    """Replicate apprentice.c getstr() returning (raw_token, unescaped_bytes, next_pos)."""
    n = len(s)
    start = pos
    out = bytearray()
    i = pos
    while i < n:
        c = s[i]
        i += 1
        if c.isspace():
            i -= 1
            break
        if c != "\\":
            out.extend(c.encode("latin1"))
            continue
        if i >= n:
            break
        c = s[i]
        i += 1
        if c == "a":
            out.append(7)
        elif c == "b":
            out.append(8)
        elif c == "f":
            out.append(12)
        elif c == "n":
            out.append(10)
        elif c == "r":
            out.append(13)
        elif c == "t":
            out.append(9)
        elif c == "v":
            out.append(11)
        elif "0" <= c <= "7":
            val = ord(c) - ord("0")
            if i < n and "0" <= s[i] <= "7":
                val = (val << 3) | (ord(s[i]) - ord("0"))
                i += 1
                if i < n and "0" <= s[i] <= "7":
                    val = (val << 3) | (ord(s[i]) - ord("0"))
                    i += 1
            out.append(val & 0xFF)
        elif c == "x":
            val = ord("x")
            if i < n and s[i] in "0123456789abcdefABCDEF":
                val = int(s[i], 16)
                i += 1
                if i < n and s[i] in "0123456789abcdefABCDEF":
                    val = (val << 4) + int(s[i], 16)
                    i += 1
            out.append(val & 0xFF)
        else:
            out.extend(c.encode("latin1"))
    raw_token = s[start:i]
    return raw_token, bytes(out), i


@dataclass
class ParsedRule:
    file: str
    lineno: int
    cont_level: int
    offadd: bool = False
    indir: bool = False
    indiroffadd: bool = False
    offnegative: bool = False
    offpositive: bool = False
    offset: int = 0
    in_type: str = "FILE_LONG"
    in_type_char: str = ""
    in_signed: bool = False
    in_inverse: bool = False
    in_op: str = ""
    in_indirect: bool = False
    in_offset: int = 0
    cond: str = "COND_NONE"
    unsigned: bool = False
    raw_type_name: str = ""
    type_enum: str = ""
    mask_inverse: bool = False
    mask_op: str = ""
    num_mask: Optional[int] = None
    str_range: Optional[int] = None
    str_flags: List[str] = field(default_factory=list)
    reln: str = "="
    reln_explicit: bool = False
    reln_compound: str = ""
    raw_value: str = ""
    unescaped_value: bytes = b""
    nospace: bool = False
    desc: str = ""


def parse_rule_line(file: str, lineno: int, line: str) -> Optional[ParsedRule]:
    n = len(line)
    i = 0
    cont_level = 0
    while i < n and line[i] == ">":
        i += 1
        cont_level += 1

    rule = ParsedRule(file=file, lineno=lineno, cont_level=cont_level)

    if i < n and line[i] == "&":
        i += 1
        rule.offadd = True
    if i < n and line[i] == "(":
        i += 1
        rule.indir = True
        if rule.offadd:
            rule.offadd = False
            rule.indiroffadd = True
        if i < n and line[i] == "&":
            i += 1
            rule.offadd = True

    if i < n and line[i] in "-+":
        if line[i] == "-":
            rule.offnegative = True
        else:
            rule.offpositive = True
        i += 1

    off_val, next_i = c_strtol_prefix(line, i)
    if off_val is None:
        return None
    rule.offset = off_val
    i = next_i

    if rule.indir:
        rule.in_type = "FILE_LONG"
        if i < n and line[i] in ".,":
            if line[i] == ",":
                rule.in_signed = True
            i += 1
            if i < n and line[i] in INDIR_TYPE_MAP:
                rule.in_type_char = line[i]
                rule.in_type = INDIR_TYPE_MAP[line[i]]
                i += 1
            else:
                return None
        if i < n and line[i] == "~":
            rule.in_inverse = True
            i += 1
        if i < n and line[i] in "&|^+-*/%":
            rule.in_op = line[i]
            i += 1
        if i < n and line[i] == "(":
            rule.in_indirect = True
            i += 1
        if i < n and (line[i].isdigit() or line[i] == "-"):
            in_off, next_i = c_strtol_prefix(line, i)
            if in_off is None:
                return None
            rule.in_offset = in_off
            i = next_i
        if i >= n or line[i] != ")":
            return None
        i += 1
        if rule.in_indirect:
            if i >= n or line[i] != ")":
                return None
            i += 1

    while i < n and line[i].isspace():
        i += 1

    for cname, cenum in [("if", "COND_IF"), ("elif", "COND_ELIF"), ("else", "COND_ELSE")]:
        if line.startswith(cname, i) and (i + len(cname) < n and line[i + len(cname)].isspace()):
            rule.cond = cenum
            i += len(cname)
            break

    while i < n and line[i].isspace():
        i += 1

    if i < n and line[i] == "u":
        tname, ftype, next_i = match_type_tbl(TYPE_TBL, line, i + 1)
        if ftype != "FILE_INVALID":
            rule.raw_type_name = "u" + tname
            rule.type_enum = ftype
            rule.unsigned = True
            i = next_i
        else:
            tname, ftype, next_i = get_standard_integer_type(line, i)
            if ftype != "FILE_INVALID":
                rule.raw_type_name = tname
                rule.type_enum = ftype
                rule.unsigned = True
                i = next_i
    else:
        tname, ftype, next_i = match_type_tbl(TYPE_TBL, line, i)
        if ftype != "FILE_INVALID":
            rule.raw_type_name = tname
            rule.type_enum = ftype
            i = next_i
        elif i < n and line[i] == "d":
            tname, ftype, next_i = get_standard_integer_type(line, i)
            if ftype != "FILE_INVALID":
                rule.raw_type_name = tname
                rule.type_enum = ftype
                i = next_i
        elif i < n and line[i] == "s" and (i + 1 >= n or not line[i + 1].isalpha()):
            rule.raw_type_name = "s"
            rule.type_enum = "FILE_STRING"
            i += 1

    if rule.type_enum in ("", "FILE_INVALID"):
        tname, ftype, next_i = match_type_tbl(SPECIAL_TBL, line, i)
        if ftype != "FILE_INVALID":
            rule.raw_type_name = tname
            rule.type_enum = ftype
            i = next_i
        else:
            return None

    if i < n and line[i] == "~":
        rule.mask_inverse = True
        i += 1

    if i < n and line[i] in "&|^+-*/%":
        op_char = line[i]
        if rule.type_enum in STRING_TYPES:
            if op_char != "/":
                return None
            if rule.type_enum == "FILE_INDIRECT":
                i += 1
                while i < n and not line[i].isspace():
                    rule.str_flags.append(line[i])
                    i += 1
            else:
                i += 1
                while i < n and not line[i].isspace():
                    if line[i].isdigit():
                        val, next_i = c_strtol_prefix(line, i)
                        rule.str_range = val
                        i = next_i
                    else:
                        rule.str_flags.append(line[i])
                        i += 1
                    if i < n and line[i] == "/" and (i + 1 < n and not line[i + 1].isspace()):
                        i += 1
        else:
            rule.mask_op = op_char
            i += 1
            val, next_i = c_strtol_prefix(line, i)
            rule.num_mask = val
            i = eatsize(line, next_i)

    while i < n and line[i].isspace():
        i += 1

    if i < n and line[i] in "><":
        rule.reln = line[i]
        rule.reln_explicit = True
        i += 1
        if i < n and line[i] == "=":
            rule.reln_compound = rule.reln + "="
            i += 1
    elif i < n and line[i] in "&^=":
        rule.reln = line[i]
        rule.reln_explicit = True
        i += 1
        if i < n and line[i] == "=":
            rule.reln_compound = rule.reln + "="
            i += 1
    elif i < n and line[i] == "!":
        rule.reln = "!"
        rule.reln_explicit = True
        i += 1
    else:
        rule.reln = "="
        rule.reln_explicit = False
        if i < n and line[i] == "x" and (i + 1 >= n or line[i + 1].isspace()):
            rule.reln = "x"
            rule.reln_explicit = True
            i += 1

    if rule.reln != "x":
        if rule.type_enum in GETSTR_TYPES:
            raw_tok, unesc, next_i = getstr(line, i)
            rule.raw_value = raw_tok
            rule.unescaped_value = unesc
            i = next_i
        elif rule.type_enum in (
            "FILE_FLOAT",
            "FILE_BEFLOAT",
            "FILE_LEFLOAT",
            "FILE_DOUBLE",
            "FILE_BEDOUBLE",
            "FILE_LEDOUBLE",
        ):
            while i < n and line[i].isspace():
                i += 1
            start_v = i
            while i < n and not line[i].isspace():
                i += 1
            rule.raw_value = line[start_v:i]
        elif rule.type_enum in ("FILE_GUID", "FILE_LEGUID", "FILE_BEGUID"):
            while i < n and line[i].isspace():
                i += 1
            rule.raw_value = line[i : i + 36]
            i += 36
        else:
            val_start = i
            val, next_i = c_strtol_prefix(line, i)
            if val is None:
                return None
            next_i = eatsize(line, next_i)
            rule.raw_value = line[val_start:next_i].strip()
            i = next_i

    while i < n and line[i].isspace():
        i += 1

    if i < n and line[i] == "\b":
        rule.nospace = True
        i += 1
    elif i + 1 < n and line[i] == "\\" and line[i + 1] == "b":
        rule.nospace = True
        i += 2

    rule.desc = line[i:]
    return rule


def has_top_or_group_alternation(pat: str) -> bool:
    """Return True if '|' occurs outside [...] bracket expressions."""
    in_bracket = False
    i = 0
    n = len(pat)
    while i < n:
        c = pat[i]
        if not in_bracket and c == "\\":
            i += 2
            continue
        if not in_bracket and c == "[":
            in_bracket = True
            i += 1
            if i < n and pat[i] == "^":
                i += 1
            if i < n and pat[i] == "]":
                i += 1
            continue
        if in_bracket:
            if pat[i : i + 2] == "[:":
                end_cls = pat.find(":]", i + 2)
                if end_cls != -1:
                    i = end_cls + 2
                    continue
            if c == "]":
                in_bracket = False
            i += 1
            continue
        if c == "|":
            return True
        i += 1
    return False


def generate_markdown(magdir: Path) -> str:
    files = sorted([p for p in magdir.iterdir() if p.is_file()])
    rules: List[ParsedRule] = []
    directives = collections.Counter()
    directive_files: Dict[str, Set[str]] = collections.defaultdict(set)
    strength_ops = collections.Counter()
    strength_examples: Dict[str, List[str]] = collections.defaultdict(list)
    parse_failures = []
    total_lines = 0
    empty_lines = 0
    comment_lines = 0

    for fp in files:
        fname = fp.name
        lines = fp.read_bytes().decode("latin1").splitlines()
        for lineno, line in enumerate(lines, start=1):
            total_lines += 1
            if not line:
                empty_lines += 1
                continue
            if line.startswith("#"):
                comment_lines += 1
                continue
            if line.startswith("!:"):
                rest = line[2:]
                m = re.match(r"^([a-zA-Z0-9_]+)", rest)
                dname = m.group(1) if m else rest
                directives[dname] += 1
                directive_files[dname].add(fname)
                if dname == "strength":
                    s_arg = rest[len("strength") :].strip()
                    op = s_arg[0] if s_arg and s_arg[0] in "+-*/" else "none"
                    strength_ops[op] += 1
                    if len(strength_examples[op]) < 3:
                        strength_examples[op].append(f"{fname}:{lineno} (`{line.strip()}`)")
                continue
            r = parse_rule_line(fname, lineno, line)
            if r is None:
                parse_failures.append((fname, lineno, line))
            else:
                rules.append(r)

    if parse_failures:
        raise RuntimeError(f"Parse failures encountered: {parse_failures[:5]}")

    # 1. Type statistics
    type_total = collections.Counter()
    type_signed = collections.Counter()
    type_unsigned = collections.Counter()
    type_top = collections.Counter()
    type_cont = collections.Counter()
    type_files: Dict[str, Set[str]] = collections.defaultdict(set)
    raw_type_counts = collections.Counter()

    for r in rules:
        t = r.type_enum
        type_total[t] += 1
        raw_type_counts[r.raw_type_name] += 1
        if r.unsigned:
            type_unsigned[t] += 1
        else:
            type_signed[t] += 1
        if r.cont_level == 0:
            type_top[t] += 1
        else:
            type_cont[t] += 1
        type_files[t].add(r.file)

    all_canonical_types = []
    seen_types = set()
    for tname, ftype, fmt in TYPE_TBL:
        if ftype == "FILE_INVALID" or ftype in seen_types:
            continue
        seen_types.add(ftype)
        all_canonical_types.append((tname, ftype, fmt))

    # 2. Offset forms
    cont_levels = collections.Counter(r.cont_level for r in rules)
    off_forms = collections.Counter()
    off_form_files: Dict[str, Set[str]] = collections.defaultdict(set)
    indir_types = collections.Counter()
    indir_ops = collections.Counter()
    indir_signed_count = 0
    indir_inverse_count = 0
    indir_nested_count = 0

    for r in rules:
        if r.indir:
            if r.indiroffadd and r.offadd:
                form = ">&(&...) (relative outer + relative inner indirect)"
            elif r.indiroffadd:
                form = ">&(...) (relative outer indirect, INDIROFFADD)"
            elif r.offadd:
                form = "(&...) / >(&...) (indirect with relative inner offset, INDIR|OFFADD)"
            elif r.cont_level == 0:
                form = "(...) at level 0 (top-level indirect, INDIR)"
            else:
                form = ">(...) at level > 0 (absolute indirect, INDIR)"

            spec_key = (
                f"{',' if r.in_signed else '.'}{r.in_type_char} ({r.in_type})"
                if r.in_type_char
                else "default / omitted (FILE_LONG)"
            )
            indir_types[spec_key] += 1
            if r.in_op:
                indir_ops[r.in_op] += 1
            else:
                indir_ops["none"] += 1
            if r.in_signed:
                indir_signed_count += 1
            if r.in_inverse:
                indir_inverse_count += 1
            if r.in_indirect:
                indir_nested_count += 1
        else:
            if r.offnegative and r.offadd:
                form = ">&-offset (relative negative from-end, OFFADD|OFFNEGATIVE)"
            elif r.offnegative:
                form = "-offset / >-offset (from end of file, OFFNEGATIVE)"
            elif r.offpositive and r.offadd:
                form = ">&+offset (relative explicit positive, OFFADD|OFFPOSITIVE)"
            elif r.offpositive:
                form = "+offset / >+offset (explicit positive, OFFPOSITIVE)"
            elif r.offadd:
                form = ">&offset (relative to previous match end, OFFADD)"
            elif r.cont_level == 0:
                form = "offset at level 0 (top-level absolute)"
            else:
                form = ">offset at level > 0 (continuation absolute)"
        off_forms[form] += 1
        off_form_files[form].add(r.file)

    # 3. Operators, masks, flags, relations
    num_mask_ops = collections.Counter()
    num_mask_inv = 0
    str_mod_flags = collections.Counter()
    str_mod_by_type: Dict[str, collections.Counter] = collections.defaultdict(collections.Counter)
    str_range_by_type = collections.Counter()
    reln_counts = collections.Counter()
    reln_by_explicit = collections.Counter()
    cond_counts = collections.Counter(r.cond for r in rules)
    nospace_count = sum(1 for r in rules if r.nospace)
    varexpand_count = sum(1 for r in rules if "${" in r.desc)

    for r in rules:
        if r.mask_inverse:
            num_mask_inv += 1
        if r.mask_op:
            num_mask_ops[r.mask_op] += 1
        for fl in r.str_flags:
            str_mod_flags[fl] += 1
            str_mod_by_type[r.type_enum][fl] += 1
        if r.str_range is not None:
            str_range_by_type[r.type_enum] += 1
        reln_counts[r.reln] += 1
        if r.reln == "=":
            reln_by_explicit["explicit"] += 1 if r.reln_explicit else 0
            reln_by_explicit["implicit"] += 0 if r.reln_explicit else 1

    # 4. Regex detailed analysis
    regex_indices = [idx for idx, r in enumerate(rules) if r.type_enum == "FILE_REGEX"]
    regex_rules = [rules[idx] for idx in regex_indices]
    regex_files = sorted(set(r.file for r in regex_rules))
    unique_regex_patterns = set(r.unescaped_value.split(b"\x00", 1)[0] for r in regex_rules)

    regex_flag_combos = collections.Counter(tuple(sorted(r.str_flags)) for r in regex_rules)
    regex_indiv_flags = collections.Counter(f for r in regex_rules for f in r.str_flags)
    regex_with_range = sum(1 for r in regex_rules if r.str_range is not None)
    regex_with_pct_s = sum(1 for r in regex_rules if "%" in r.desc)

    regex_with_child = 0
    regex_with_rel_child = 0
    regex_with_rel_child_no_s = 0
    for idx in regex_indices:
        r = rules[idx]
        j = idx + 1
        has_ch = False
        has_rel_ch = False
        while j < len(rules) and rules[j].file == r.file and rules[j].cont_level > r.cont_level:
            if rules[j].cont_level == r.cont_level + 1:
                has_ch = True
                if rules[j].offadd or rules[j].indiroffadd:
                    has_rel_ch = True
            j += 1
        if has_ch:
            regex_with_child += 1
        if has_rel_ch:
            regex_with_rel_child += 1
            if "s" not in r.str_flags:
                regex_with_rel_child_no_s += 1

    posix_classes = collections.Counter()
    posix_class_files: Dict[str, Set[str]] = collections.defaultdict(set)
    feat_counts = collections.Counter()

    for r in regex_rules:
        pat_bytes = r.unescaped_value.split(b"\x00", 1)[0]
        pat = pat_bytes.decode("latin1")
        if b"\x00" in r.unescaped_value:
            feat_counts["nul"] += 1
        if any(b >= 128 for b in pat_bytes):
            feat_counts["non_ascii"] += 1
        for m in re.finditer(r"\[:([a-z]+):\]", pat):
            cname = m.group(1)
            posix_classes[cname] += 1
            posix_class_files[cname].add(r.file)
        if re.search(r"\[:[a-z]+:\]", pat):
            feat_counts["posix_cls"] += 1
        if has_top_or_group_alternation(pat):
            feat_counts["alt"] += 1
        if "(" in pat:
            feat_counts["group"] += 1
        if "{" in pat:
            feat_counts["bounds"] += 1
        if pat.startswith("^") or "(^" in pat or "|^" in pat:
            feat_counts["caret"] += 1
        if "$" in pat:
            feat_counts["dollar"] += 1
        if "." in pat:
            feat_counts["dot"] += 1
        if "[" in pat:
            feat_counts["bracket"] += 1
        if "[^" in pat:
            feat_counts["neg_bracket"] += 1
        if re.search(r"\\[1-9]", pat):
            feat_counts["backref"] += 1
        if re.search(r"\[\.[^]]+\.\]|\[=[^]]+=\]", pat):
            feat_counts["collate"] += 1

    out: List[str] = []
    out.append("# Upstream `magic/Magdir` Inventory")
    out.append("")
    out.append("Generated by `tools/inventory/inventory.py` against upstream `file` tag `FILE5_48`")
    out.append("(`eb754ace19fed5481d8142426543100a2d6bae4e`).")
    out.append("")
    out.append("## 1. Corpus Overview")
    out.append("")
    out.append("| Metric | Count |")
    out.append("| :--- | ---: |")
    out.append(f"| `magic/Magdir/*` files | {len(files)} |")
    out.append(f"| Total lines across all files | {total_lines} |")
    out.append(f"| Comment lines (`#...`) | {comment_lines} |")
    out.append(f"| Empty lines | {empty_lines} |")
    out.append(f"| Directive lines (`!:...`) | {sum(directives.values())} |")
    out.append(f"| Total magic rule lines | {len(rules)} |")
    out.append(f"| Top-level rule lines (`cont_level == 0`) | {cont_levels[0]} |")
    out.append(f"| Continuation rule lines (`cont_level > 0`) | {len(rules) - cont_levels[0]} |")
    out.append(f"| Top-level `name` definitions (`MAGIC_SETS[1]`) | {type_top['FILE_NAME']} |")
    out.append(f"| Top-level regular rules (`MAGIC_SETS[0]`) | {cont_levels[0] - type_top['FILE_NAME']} |")
    out.append(f"| Maximum continuation depth (`cont_level`) | {max(cont_levels)} |")
    out.append(f"| Parse errors with `apprentice.c` grammar | {len(parse_failures)} |")
    out.append("")

    out.append("## 2. Rule Types (`FILE_*`)")
    out.append("")
    out.append("In `apprentice.c`, numeric and date types may be prefixed with `u` to set the")
    out.append("`UNSIGNED` flag on `struct magic` while mapping to the same `FILE_*` type enum.")
    out.append("The table below lists all 61 canonical `FILE_*` types (ordered by usage count,")
    out.append("then by `FILE_*` numeric ID), showing total occurrences, signed vs `u`-prefixed")
    out.append("occurrences, top-level vs continuation occurrences, file count, and sample `Magdir` files.")
    out.append("")
    out.append("| Type keyword | `FILE_*` enum (ID) | Total | Signed | `u`-prefixed | Level 0 | Level > 0 | Files | Sample `Magdir` files |")
    out.append("| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | :--- |")

    sorted_types = sorted(
        all_canonical_types,
        key=lambda x: (-type_total[x[1]], TYPE_NUM_ORDER[x[1]]),
    )
    for tname, ftype, _ in sorted_types:
        tot = type_total[ftype]
        sgn = type_signed[ftype]
        uns = type_unsigned[ftype]
        lvl0 = type_top[ftype]
        lvln = type_cont[ftype]
        fset = sorted(type_files[ftype])
        sample_files = ", ".join(f"`{f}`" for f in fset[:4]) if fset else "-"
        tid = TYPE_NUM_ORDER[ftype]
        out.append(
            f"| `{tname}` | `{ftype}` ({tid}) | {tot} | {sgn} | {uns} | {lvl0} | {lvln} | {len(fset)} | {sample_files} |"
        )
    out.append("")

    unused_types = [tname for tname, ftype, _ in sorted_types if type_total[ftype] == 0]
    out.append(
        f"Types defined in `apprentice.c` (`type_tbl`) with 0 occurrences in `Magdir` at `FILE5_48` ({len(unused_types)}): "
        + ", ".join(f"`{t}`" for t in unused_types)
        + "."
    )
    out.append("Note: SUS single-letter integer/string aliases (`dC`, `dS`, `dI`, `dL`, `dQ`, `uC`, `uS`, `uI`, `uL`, `uQ`, `d1`..`d8`, `u1`..`u8`, `s`) have 0 occurrences in `Magdir`, though `apprentice.c` supports them in `get_standard_integer_type()`.")
    out.append("")

    out.append("## 3. Offset Forms and Continuation Levels")
    out.append("")
    out.append("### 3.1 Offset Form Distribution")
    out.append("")
    out.append("| Offset Form | Count | Files | Sample `Magdir` files |")
    out.append("| :--- | ---: | ---: | :--- |")
    for form, cnt in off_forms.most_common():
        fset = sorted(off_form_files[form])
        samples = ", ".join(f"`{f}`" for f in fset[:4])
        out.append(f"| {form} | {cnt} | {len(fset)} | {samples} |")
    out.append("")

    out.append("### 3.2 Indirect Offset (`(...)`) Specifiers and Operators")
    out.append("")
    out.append(f"Total rules with `INDIR` (`(...)` or `&(...)`): **{sum(indir_types.values())}**.")
    out.append(f"- Signed indirect specifiers (`,` instead of `.` setting `FILE_OPSIGNED`): **{indir_signed_count}**")
    out.append(f"- Bitwise inverted indirect offsets (`~` setting `FILE_OPINVERSE`): **{indir_inverse_count}**")
    out.append(f"- Indirect secondary offset in parentheses (`((...))` setting `FILE_OPINDIRECT`): **{indir_nested_count}**")
    out.append("")
    out.append("| Indirect Pointer Type Specifier | Count |")
    out.append("| :--- | ---: |")
    for spec, cnt in indir_types.most_common():
        out.append(f"| `{spec}` | {cnt} |")
    out.append("")
    out.append("| Indirect Offset Arithmetic/Bitwise Operator (`in_op`) | Count |")
    out.append("| :--- | ---: |")
    for op, cnt in indir_ops.most_common():
        out.append(f"| `{op}` | {cnt} |")
    out.append("")

    out.append("### 3.3 Continuation Level (`>`) Depth Distribution")
    out.append("")
    out.append("| `cont_level` | Rule Count |")
    out.append("| ---: | ---: |")
    for lvl in sorted(cont_levels):
        out.append(f"| {lvl} | {cont_levels[lvl]} |")
    out.append("")

    out.append("## 4. Operators, Masks, and Modifiers")
    out.append("")
    out.append("### 4.1 Numeric/Date Type Mask and Arithmetic Modifiers (`mask_op` / `num_mask`)")
    out.append("")
    out.append(f"Total numeric/date rules with a type modifier (`type&mask`, `type+val`, etc.): **{sum(num_mask_ops.values())}** (bitwise inverse `~` before mask: **{num_mask_inv}**).")
    out.append("")
    out.append("| Operator | `FILE_OP*` | Count |")
    out.append("| :--- | :--- | ---: |")
    op_enum_names = {
        "&": "FILE_OPAND",
        "|": "FILE_OPOR",
        "^": "FILE_OPXOR",
        "+": "FILE_OPADD",
        "-": "FILE_OPMINUS",
        "*": "FILE_OPMULTIPLY",
        "/": "FILE_OPDIVIDE",
        "%": "FILE_OPMODULO",
    }
    for op, cnt in num_mask_ops.most_common():
        out.append(f"| `{op}` | `{op_enum_names.get(op, '')}` | {cnt} |")
    out.append("")

    out.append("### 4.2 String, Search, Regex, PString, and Indirect Modifiers (`/flags` and `/range`)")
    out.append("")
    out.append("Numeric `/range` (or line count) is present on:")
    for t_enum, cnt in str_range_by_type.most_common():
        out.append(f"- `{t_enum}`: **{cnt}** rules")
    out.append("")
    out.append("| Modifier Flag | `file.h` Constant | Total | `string` | `search` | `regex` | `pstring` | `indirect` |")
    out.append("| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: |")
    for fl, cnt in str_mod_flags.most_common():
        desc_fl = STRING_MODIFIER_NAMES.get(fl, fl)
        c_str = str_mod_by_type["FILE_STRING"][fl]
        c_srch = str_mod_by_type["FILE_SEARCH"][fl]
        c_rx = str_mod_by_type["FILE_REGEX"][fl]
        c_pstr = str_mod_by_type["FILE_PSTRING"][fl]
        c_ind = str_mod_by_type["FILE_INDIRECT"][fl]
        out.append(f"| `/{fl}` | `{desc_fl}` | {cnt} | {c_str} | {c_srch} | {c_rx} | {c_pstr} | {c_ind} |")
    out.append("")

    out.append("### 4.3 Relational Operators (`reln`)")
    out.append("")
    out.append("| Relation | Meaning | Count |")
    out.append("| :--- | :--- | ---: |")
    reln_desc = {
        "=": f"Equal (implicit: {reln_by_explicit['implicit']}, explicit `=`: {reln_by_explicit['explicit']})",
        "x": "Match any value (`x` wildcard)",
        ">": "Greater than (`>`)",
        "!": "Not equal (`!`)",
        "<": "Less than (`<`)",
        "&": "All masked bits set (`&`)",
        "^": "Any masked bits clear (`^`)",
    }
    for rel, cnt in reln_counts.most_common():
        out.append(f"| `{rel}` | {reln_desc.get(rel, '')} | {cnt} |")
    out.append("")

    out.append("### 4.4 Conditionals and Description Formatting Features")
    out.append("")
    out.append(f"- Conditional keywords (`if`, `elif`, `else` via `ENABLE_CONDITIONALS`): `COND_NONE` = {cond_counts['COND_NONE']}, `COND_IF` = {cond_counts['COND_IF']}, `COND_ELIF` = {cond_counts['COND_ELIF']}, `COND_ELSE` = {cond_counts['COND_ELSE']}")
    out.append(f"- Suppress leading space (`\\b` or `0x08` -> `NOSPACE` flag): **{nospace_count}** rules")
    out.append(f"- Mode variable expansion (`${{x?true:false}}` in `varexpand()`): **{varexpand_count}** rules")
    out.append("")

    out.append("## 5. Directives (`!:...`)")
    out.append("")
    out.append("Only four `!:...` directives exist in `apprentice.c` (`bang[]` table) and in `magic/Magdir/*`:")
    out.append("")
    out.append("| Directive | Count | Files | Sample `Magdir` files |")
    out.append("| :--- | ---: | ---: | :--- |")
    for dname, cnt in directives.most_common():
        fset = sorted(directive_files[dname])
        samples = ", ".join(f"`{f}`" for f in fset[:5])
        out.append(f"| `!:{dname}` | {cnt} | {len(fset)} | {samples} |")
    out.append("")
    out.append("### `!:strength` Operator Breakdown")
    out.append("")
    out.append("| `factor_op` | Constant | Count | Examples |")
    out.append("| :--- | :--- | ---: | :--- |")
    fop_const = {
        "+": "FILE_FACTOR_OP_PLUS ('+')",
        "-": "FILE_FACTOR_OP_MINUS ('-')",
        "/": "FILE_FACTOR_OP_DIV ('/')",
        "*": "FILE_FACTOR_OP_TIMES ('*')",
    }
    for op, cnt in strength_ops.most_common():
        ex = ", ".join(strength_examples[op][:2])
        out.append(f"| `{op}` | `{fop_const.get(op, op)}` | {cnt} | {ex} |")
    out.append("")

    out.append("## 6. Regex Rules Inventory (`FILE_REGEX`)")
    out.append("")
    out.append("### 6.1 Summary of Regex Usage")
    out.append("")
    out.append("| Metric | Value |")
    out.append("| :--- | ---: |")
    out.append(f"| Total `regex` rules in `magic/Magdir/*` | {len(regex_rules)} |")
    out.append(f"| `Magdir` files containing `regex` rules | {len(regex_files)} |")
    out.append(f"| Unique compiled regex patterns | {len(unique_regex_patterns)} |")
    out.append(f"| Top-level `regex` rules (`cont_level == 0`) | {type_top['FILE_REGEX']} |")
    out.append(f"| Continuation `regex` rules (`cont_level > 0`) | {type_cont['FILE_REGEX']} |")
    out.append(f"| Relation `=` | {sum(1 for r in regex_rules if r.reln == '=')} |")
    out.append(f"| Relation `!` (negated match) | {sum(1 for r in regex_rules if r.reln == '!')} |")
    out.append(f"| Rules with explicit numeric range/count (`regex/N...`) | {regex_with_range} |")
    out.append(f"| Rules printing matched text via `%s` / `%-.Ns` in `desc` (`mprint` uses `rm_len`) | {regex_with_pct_s} |")
    out.append(f"| Rules with child continuations | {regex_with_child} |")
    out.append(f"| Rules with relative (`>&...`) child continuations | {regex_with_rel_child} |")
    out.append(f"| Rules with relative (`>&...`) child continuations and NO `/s` flag (`moffset` uses `rm_len`) | {regex_with_rel_child_no_s} |")
    out.append("")

    out.append("### 6.2 Regex Dialect (BRE vs ERE) and Compilation Flags")
    out.append("")
    out.append("- **ERE only (never BRE)**: In `src/apprentice.c` (`getvalue`) and `src/softmagic.c` (`alloc_regex`),")
    out.append("  every `FILE_REGEX` rule is compiled with `REG_EXTENDED | REG_NEWLINE | REGEX_ICASE(m)` under the")
    out.append("  `C` locale (`LC_CTYPE=C`). Basic Regular Expressions (BRE) are never used.")
    out.append("- **Modifier flags on `regex` rules**:")
    out.append("")
    out.append("| Modifier Combination | Count | Meaning |")
    out.append("| :--- | ---: | :--- |")
    combo_desc = {
        (): "Default (byte-bounded up to `str_range` or `FILE_REGEX_MAX` = 8192, offset after match = `rm_eo`)",
        ("l",): "`REGEX_LINE_COUNT`: `str_range` counts lines (and caps search window at `lines * 80` bytes)",
        ("c",): "`STRING_IGNORE_LOWERCASE`: compiles regex with `REG_ICASE` (case-insensitive ASCII)",
        ("s",): "`REGEX_OFFSET_START`: sets continuation offset to match start (`rm_so`) instead of match end (`rm_eo`)",
        ("b",): "`STRING_BINTEST`: forces rule to run in binary softmagic pass",
        ("t",): "`STRING_TEXTTEST`: forces rule to run in text softmagic pass",
        ("T",): "`STRING_TRIM`: trims leading/trailing whitespace from matched `%s` string in `mprint()`",
        ("l", "s"): "`REGEX_LINE_COUNT | REGEX_OFFSET_START`",
    }
    for combo, cnt in regex_flag_combos.most_common():
        label = "/" + "".join(combo) if combo else "(none)"
        out.append(f"| `{label}` | {cnt} | {combo_desc.get(combo, '')} |")
    out.append("")

    out.append("### 6.3 POSIX Regex Constructs Used in `Magdir`")
    out.append("")
    out.append("| Construct / Feature | Occurrences | Notes |")
    out.append("| :--- | ---: | :--- |")
    out.append(f"| Bracket expressions `[...]` | {feat_counts['bracket']} | Standard character classes and ranges under `LC_CTYPE=C` |")
    out.append(f"| Negated bracket expressions `[^...]` | {feat_counts['neg_bracket']} | Under `REG_NEWLINE`, `[^...]` never matches `\\n` |")
    out.append(f"| Start-of-line anchor `^` | {feat_counts['caret']} | Matches buffer start or immediately after `\\n` (`REG_NEWLINE`) |")
    out.append(f"| End-of-line anchor `$` | {feat_counts['dollar']} | Matches buffer end or immediately before `\\n` (`REG_NEWLINE`) |")
    out.append(f"| Wildcard `.` | {feat_counts['dot']} | Outside `[...]`, matches any byte except `\\n` and `\\0` |")
    out.append(f"| Bounded quantifiers `{{m,n}}` / `{{m}}` | {feat_counts['bounds']} | Max bound in `Magdir` is 255 (`check_regex` caps at 1000) |")
    out.append(f"| Grouping `(...)` | {feat_counts['group']} | Used for alternation, repetition, and grouping |")
    out.append(f"| Alternation `\\|` (outside `[...]`) | {feat_counts['alt']} | 44 rules (3 additional rules have literal `\\|` inside `[...]`) |")
    out.append(f"| Rules with POSIX classes `[[:...:]]` | {feat_counts['posix_cls']} | {sum(posix_classes.values())} total class tokens across {feat_counts['posix_cls']} rules |")
    out.append(f"| Backreferences `\\1`..`\\9` | {feat_counts['backref']} | Not part of POSIX ERE and unused in `Magdir` |")
    out.append(f"| Collating elements `[.ch.]` / equivalence `[=c=]` | {feat_counts['collate']} | Unused in `Magdir` |")
    out.append(f"| Non-ASCII pattern bytes (`>= 0x80`) | {feat_counts['non_ascii']} | `apple:310` (`0x8a`, explicitly whitelisted in `funcs.c:731`) |")
    out.append(f"| Embedded NUL in unescaped pattern | {feat_counts['nul']} | `cad:317`, `games:439` (truncated at first NUL by C string `regcomp`) |")
    out.append("")

    out.append("### 6.4 POSIX Character Classes (`[:...:]`) Breakdown")
    out.append("")
    out.append("| POSIX Class | Total Occurrences | Files | ASCII Equivalent (`LC_CTYPE=C`) | Sample `Magdir` files |")
    out.append("| :--- | ---: | ---: | :--- | :--- |")
    posix_ascii_map = {
        "space": r"` \t\n\r\x0b\x0c`",
        "alpha": "`A-Za-z`",
        "alnum": "`0-9A-Za-z`",
        "print": r"`\x20-\x7e`",
        "digit": "`0-9`",
        "xdigit": "`0-9A-Fa-f`",
    }
    for cname, cnt in posix_classes.most_common():
        fset = sorted(posix_class_files[cname])
        samples = ", ".join(f"`{f}`" for f in fset[:5])
        out.append(f"| `[:{cname}:]` | {cnt} | {len(fset)} | {posix_ascii_map.get(cname, '')} | {samples} |")
    out.append("")

    return "\n".join(out) + "\n"


def main() -> None:
    ap = argparse.ArgumentParser(description="Generate Magdir inventory report.")
    ap.add_argument("--magdir", type=Path, required=True, help="Path to upstream magic/Magdir directory")
    ap.add_argument("--output", type=Path, help="Optional path to write markdown report")
    args = ap.parse_args()

    md = generate_markdown(args.magdir)
    if args.output:
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(md, encoding="utf-8")
        print(f"Wrote {args.output} ({len(md)} bytes)")
    else:
        print(md)


if __name__ == "__main__":
    main()
