# Sound samples

`sndhdr.aiff`, `sndhdr.au`, `sndhdr.voc` and `sndhdr.8svx` are unmodified from
[CPython v3.12.0, Lib/test/sndhdrdata](https://github.com/python/cpython/tree/0fb18b02c8ad56299d6a2910be0bab8ad601ef24/Lib/test/sndhdrdata).
CPython's README there describes their creation: SoX encoded twenty zero bytes
of stereo PCM in each format. They are complete files, not magic signatures.
See `CPython-LICENSE.txt`. The copies here and their bytes in the native output
oracle are test data only. They are not included in either runtime package.
