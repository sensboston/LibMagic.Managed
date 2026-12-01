"""Verify both nupkgs as consumers see them, not only the build output folders."""
from pathlib import Path
import sys
from xml.etree import ElementTree as ET
from zipfile import ZipFile

feed = Path(sys.argv[1])
core = 'LibMagic.Managed'
database = core + '.Database'
version = sys.argv[2] if len(sys.argv) > 2 else '0.0.0-smoke'
tfms = {'net8.0', 'net10.0'}
packages = {p.name for p in feed.glob('*.nupkg')}
if packages != {f'{id}.{version}.nupkg' for id in (core, database)}:
    raise ValueError(f'unexpected packages: {packages}')
for id in (database, core):
    with ZipFile(feed / f'{id}.{version}.nupkg') as z:
        expected = {f'lib/{tfm}/{id}.{ext}' for tfm in tfms for ext in ('dll', 'xml')}
        if id == database:
            expected.update(f'runtimes/browser-wasm/lib/{tfm}/{id}.dll' for tfm in tfms)
        expected.update(('README.md', 'THIRD-PARTY-NOTICES.md', 'icon.png'))
        files = {f for f in z.namelist() if f not in (id + '.nuspec', '[Content_Types].xml', '_rels/.rels')
                 and not f.startswith('package/services/metadata/core-properties/')}
        if files != expected:
            raise ValueError(f'{id}: unexpected or missing payload: {files ^ expected}')
        if b'Ian F. Darwin' not in z.read('THIRD-PARTY-NOTICES.md'):
            raise ValueError(f'{id}: missing upstream notice')
        xml = ET.fromstring(z.read(id + '.nuspec'))
        if xml.findtext('.//{*}icon') != 'icon.png' or len(z.read('icon.png')) < 1000:
            raise ValueError(f'{id}: missing package icon')
        groups = {g.attrib['targetFramework']: [(d.attrib['id'], d.attrib['version']) for d in g]
                  for g in xml.findall('.//{*}dependencies/{*}group')}
        deps = [(database, version)] if id == core else []
        if groups != {tfm: deps for tfm in tfms}:
            raise ValueError(f'{id}: wrong dependency groups: {groups}')
