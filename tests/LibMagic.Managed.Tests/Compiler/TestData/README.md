# Test data

`oracle-fileorder.txt.gz` is the FILE5_48 parser dump documented in `UPSTREAM.md`.

`oracle-file-strength.txt.gz` is the complete ordered `Strength = ...` output of native
`file -l -m magic/Magdir` built from FILE5_48. It has 3,867 records and is the oracle for
`Compiler/MagicStrengthOracleTests`: description selection, `BINTEST`/`TEXTTEST`
classification, `file_magic_strength()` and the `apprentice_sort()` order must all match it
exactly.

Regenerate both with the pinned upstream sources:

```sh
tools/build-strength-oracle.sh
```

The script downloads `file/file` tag `FILE5_48`
(`eb754ace19fed5481d8142426543100a2d6bae4e`) from GitHub codeload, creates `src/magic.h`
from `magic.h.in`, and compiles the native `file` sources with GCC. The direct GCC build
avoids Autotools, which is not installed in the sandbox; optional compression-library
integrations are not enabled and are unrelated to `file -l` parsing, strength or order.

Two properties of the native output are worth knowing when comparing:

- The magic directory is passed as the **relative** path `-m magic/Magdir`, exactly like
  the script does. For rules without a description, `parse()` stores the file name in
  `desc[1..]` (`strlcpy(m->desc + 1, file, ...)`, `src/apprentice.c:2437-2441`), and
  `desc` is 64 bytes, so a long absolute prefix is truncated and the debug file names
  disappear from the `memcmp()` tie-break of `apprentice_sort()`. With the short relative
  path every entry keeps its base name, which is what this port reproduces.
- Ties in `apprentice_sort()` are resolved by `memcmp()` of the whole zero-filled
  `struct magic` (with `lineno` zeroed). Structurally identical entries (the corpus has 24
  such ties) keep their parse order because glibc's `qsort()` is a stable merge sort.
