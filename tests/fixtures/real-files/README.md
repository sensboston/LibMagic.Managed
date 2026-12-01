# Real-file fixtures: sources and redistribution notices

`files/<id>` is the unmodified byte stream at `repo`, `commit`, `path` in
[manifest.tsv](manifest.tsv). Only the local filenames differ. IDs rather than
extensions are used so the test reads bytes, not names or content-type hints.
The manifest gives the original filename, byte length, SHA-256, credit and
pinned source of the terms for **each file**. Keep these notices with the files.
They are test data only, not included in either LibMagic.Managed NuGet package.
No endorsement or rights to the subjects' likenesses, logos or marks are implied.

| IDs | Work, credit and applicable terms |
| --- | --- |
| `astronaut-png` | NASA Great Images portrait of Eileen Collins, distributed by scikit-image. The [data documentation](https://github.com/scikit-image/scikit-image/blob/a160f384523ac70173d069954b7084bee79fb68e/skimage/data/_fetchers.py#L382-L401) identifies this photograph as public domain. |
| `hopper-jpeg` | Grace Murray Hopper, 20 January 1984. Photograph by James S. Davis, US Navy, Naval Historical Center NH 96919-KN. [Matplotlib's import notice](https://github.com/matplotlib/matplotlib/commit/5da2608950866c9e821177b20b6cfadfd76d3b7a) identifies it as a US federal government work in the public domain. |
| `whale-ogg` | Glacier Bay humpback whale song, November 2020, recorded by Chris Gabriele, US National Park Service. The [recording credit](https://github.com/librosa/data/blob/5285c94e33c74bbe97501f5c9fa95e5e2ce55d48/audio/glacier-bay-humpback.toml) marks it public domain (PDM 1.0). |
| `countries-shp`, `countries-dbf`, `countries-prj` | Made with Natural Earth. Tom Patterson, Nathaniel Vaughn Kelso and contributors; 1:110m Admin 0 - Tiny Countries. [Natural Earth's public domain dedication, credits and notices](licenses/Natural-Earth.txt). |
| `awesome-otf`, `awesome-woff2` | Font Awesome 4.7 by Dave Gandy. Copyright Dave Gandy 2016. All rights reserved. The [font license](licenses/Font-Awesome-OFL-1.1.txt) is SIL OFL 1.1, not the license for the CSS. Both fonts are unchanged; brand icons are trademarks of their respective owners. |
| `car-webp` | Car Concept, [`Dash_E.webp`](https://github.com/KhronosGroup/glTF-Sample-Assets/blob/e124e8d8d7330a5372bc2b4d00d39a4a9d7997ea/Models/CarConcept/glTF-WEBP/Dash_E.webp) texture by Eric Chadwick, Darmstadt Graphics Group GmbH, 2024 ([model credits](https://github.com/KhronosGroup/glTF-Sample-Assets/blob/e124e8d8d7330a5372bc2b4d00d39a4a9d7997ea/Models/CarConcept/metadata.json)). [CC BY 4.0](licenses/CC-BY-4.0.txt); logos and trademarks are excluded. See the [Khronos legal mark notice](licenses/Khronos-trademark.txt). |
| `morph-glb` | Animated Morph Cube, Microsoft, 2017 ([model credits](https://github.com/KhronosGroup/glTF-Sample-Assets/blob/e124e8d8d7330a5372bc2b4d00d39a4a9d7997ea/Models/AnimatedMorphCube/metadata.json)). The binary model is [CC0 1.0](licenses/CC0-1.0.txt), distinct from the model's metadata license. |
| `display-p3` | `DisplayP3-v4.icc`, Compact ICC Profiles / saucecontrol; [CC0 1.0](licenses/CC0-1.0.txt). |
| `minimal-pdf` | [`minimal-document.pdf`](https://github.com/py-pdf/sample-files/blob/80d67b91f3e28909756ca7807bbe8f43b599d12f/001-trivial/minimal-document.pdf), Martin Thoma, py-pdf/sample-files. The original PDF remains under [CC BY-SA 4.0](licenses/CC-BY-SA-4.0.txt). |
| `default-docx`, `default-pptx` | Templates bundled by python-docx and python-pptx, respectively. Both projects supply the same [MIT notice](licenses/OpenXML-templates-MIT.txt), copyright (c) 2013 Steve Canny. |
| `chinook-sqlite` | Chinook sample database, copyright (c) 2008-2024 Luis Rocha. [MIT notice](licenses/Chinook-MIT.txt). |
| `resize-mp4`, `resize-webm` | WPT video resize clips [contributed by guest271314](https://github.com/web-platform-tests/wpt/pull/19030). Copyright web-platform-tests contributors; [BSD 3-Clause notice](licenses/WPT-BSD-3-Clause.txt). |

The license texts and notices in `licenses/` come from the pinned sources in
the manifest, except the standard [SIL OFL 1.1 text](https://github.com/spdx/license-list-data/blob/cc4fe1ac462bd3ad3c81a07234baf7d9541ee871/text/OFL-1.1.txt)
paired with the font's copyright notice. These terms apply to the respective
fixtures, not to the port as a whole.

[native.tsv](native.tsv) is the independent FILE5_48 capture for these exact
bytes. See [parity](../../../docs/PARITY.md).
