# Upstream Reference

This project ports `libmagic` from the upstream `file` project to managed C#.

## Pinned Upstream Release

- Repository: https://github.com/file/file
- Release tarballs: https://www.astron.com/pub/file/
- Bug tracker: https://bugs.astron.com/
- Release tag: `FILE5_48`
- Version: `5.48` (`MAGIC_VERSION` = `548`)
- Commit hash: `eb754ace19fed5481d8142426543100a2d6bae4e`
- Commit date: `2026-06-07 23:44:12 +0000`
- Commit subject: `welcome to 5.48`

## Upstream Layout Covered by the Port

- Library sources (`src/Makefile.am`, `libmagic_la_SOURCES`):
  - C files: `buffer.c`, `magic.c`, `apprentice.c`, `softmagic.c`, `ascmagic.c`,
    `encoding.c`, `compress.c`, `is_csv.c`, `is_json.c`, `is_simh.c`, `is_tar.c`,
    `readelf.c`, `print.c`, `fsmagic.c`, `funcs.c`, `apptype.c`, `der.c`,
    `cdf.c`, `cdf_time.c`, `readcdf.c`, `swap.c`
  - Headers: `magic.h.in`, `file.h`, `readelf.h`, `tar.h`, `der.h`, `file_opts.h`,
    `elfclass.h`, `mygetopt.h`, `cdf.h`, `swap.h`
- Magic database source files: `magic/Magdir/*` (357 files at `FILE5_48`)
- Regression test suite: `tests/*.testfile` and `tests/*.result` (88 test pairs at `FILE5_48`)
- License file: `COPYING` (reproduced in `THIRD-PARTY-NOTICES.md`)

## Vendored Sources

### `third_party/file/magic/Magdir/` (from `FILE5_48`)

`third_party/file/magic/Magdir/` holds the 357 `magic/Magdir/*` text rule files
exactly as shipped in tag `FILE5_48` (`eb754ace19fed5481d8142426543100a2d6bae4e`),
byte for byte, with no edits. They are needed by:

- the compiler tests (`tests/LibMagic.Managed.Tests`), which parse the whole
  corpus and assert zero parse errors plus the rule and directive counts from
  `docs/INVENTORY.md`;
- `tools/MagicCompiler`, which compiles the corpus into the binary database
  shipped by `LibMagic.Managed.Database`.

`.gitattributes` marks the tree `-text`: Git must not rewrite line endings or
apply text conversions, because the parser (like upstream `getline()`) reads the
files byte for byte and treats `\r` as rule data, not as a line separator.

To re-import or verify the corpus against upstream:

```sh
curl -sSL -o file-5.48.tar.gz \
  https://codeload.github.com/file/file/tar.gz/refs/tags/FILE5_48
tar xzf file-5.48.tar.gz
diff -r file-FILE5_48/magic/Magdir third_party/file/magic/Magdir
```

`third_party/file/COPYING` is the upstream license text (also reproduced in
`THIRD-PARTY-NOTICES.md`).

## Parser Oracle (`tests/LibMagic.Managed.Tests/Compiler/TestData/oracle-fileorder.txt.gz`)

The magic-text parser (`parse()` and `load_1()` in `src/apprentice.c`) writes about
forty fields per rule, so unit tests over hand-picked rules cannot show that the port
matches upstream; the field values interact (`num_mask` aliases `str_range`/`str_flags`,
the `u` prefix decides the type *and* the `UNSIGNED` flag, `!:strength` edits the level 0
rule while `!:mime` edits the last one, and so on).

The oracle closes that gap. The `FILE5_48` tree was configured and compiled with
`load_1()` patched to print every `struct magic` it stores, in file order, right before
`addentry()` - both at the normal path and at the `parse()` retry. The dump has one line
per rule:

```
F <file> <flag> Ft <factor> R <reln> V <vallen> T <type> IT <in_type> IO <in_op>
  MO <mask_op> CD <cond> FO <factor_op> O <offset> Io <in_offset> L <lineno>
  M <num_mask> SR <str_range> SF <str_flags> Q <value.q in hex>
  D [<value bytes>] Dx [<desc>] [<mimetype>] [<apple>] [<ext>] C <cont_level>
```

Byte fields (`flag`, `reln`, `type`, ...) print as their numeric value, `[..]` blocks
print as lowercase hex and stop at the first NUL, which is what makes the empty
description fallback (`strlcpy(m->desc + 1, file, ...)`) show up as `[]` on both sides.

`Compiler/MagicTextParserGoldenTests` parses the vendored corpus with this port, renders
the same format through `Compiler/RuleDumper`, and compares the two streams byte for
byte (25,013 lines). A one-line difference anywhere in any field fails the test and
reports the first diverging rule.

### Reproducing the oracle

The patched `load_1()` and the dumping helper are not part of the repository (they are
C scaffolding, not something the port needs). To regenerate after a corpus update:

```sh
curl -sSL -o file-5.48.tar.gz \
  https://codeload.github.com/file/file/tar.gz/refs/tags/FILE5_48
tar xzf file-5.48.tar.gz
cd file-FILE5_48 && ./configure && make          # build the reference library
# patch src/apprentice.c: call the dump helper before both addentry() sites
# in load_1(), then rebuild and run over magic/Magdir
```

The dump helper is ~90 lines of C that prints the fields listed above from
`struct magic` (`src/file.h:220-400`).

## Strength Oracle (`tests/LibMagic.Managed.Tests/Compiler/TestData/oracle-file-strength.txt.gz`)

`file -l` prints one `Strength = <strength>@<lineno>: <desc> [<mime>]` record per top-level
entry that `apprentice_list()` lists, in `apprentice_sort()` order. The committed oracle is
the complete output of native FILE5_48 (`3,867` records) built from the vendored corpus; it
is regenerated by `tools/build-strength-oracle.sh` and compared record by record by
`Compiler/MagicStrengthOracleTests`.

Because `apprentice_list()` filters entries by the `BINTEST`/`TEXTTEST` flags that
`set_text_binary()` assigns, the oracle also pins the test classification, and because
`apprentice_sort()` breaks strength ties with `memcmp()` over the whole `struct magic`, it
pins the field-level equivalence of `struct magic` as well.
