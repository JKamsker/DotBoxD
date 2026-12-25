import hashlib
import json
from pathlib import Path
import shutil
import tempfile
import unittest
import zipfile

from release_inventory import InventoryError, inventory

LEGACY = '<licenseUrl>https://example.com/license</licenseUrl>'


def expression(value):
    return f'<license type="expression">{value}</license>'


def nuspec(name, version, license_xml, dependencies=()):
    items = ''.join(f'<dependency id="{item}" version="1.0.0" />' for item in dependencies)
    return (f'<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>{name}</id>'
            f'<version>{version}</version>{license_xml}<dependencies><group targetFramework="net10.0">{items}</group>'
            '</dependencies></metadata></package>')


class InventoryTests(unittest.TestCase):
    """App depends on the released package Core and builds with Tool. Core depends on Lib, Lib on Deep."""

    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.packages = self.root / 'packages'
        self.packages.mkdir()
        self.policy = {'allowedExpressions': ['MIT', 'ISC'], 'exceptions': {}}
        (self.root / 'DotBoxD.Packages.slnx').write_text(
            '<Solution><Project Path="App/App.csproj" /><Folder Name="/core/"><Project Path="Core/Core.csproj" />'
            '</Folder></Solution>', encoding='utf-8')
        self.cache('Lib', expression('ISC'))
        self.cache('Deep', expression('MIT'))
        self.cache('Tool', expression('MIT'))
        self.restore('App', {'Tool': [], 'Core': None})
        self.restore('Core', {'Lib': ['Deep', 'PrunedByFramework'], 'Deep': []})
        self.pack('App', ['Core'])
        self.pack('Core', ['Lib'])

    def cache(self, name, license_xml, version='1.0.0'):
        directory = self.root / 'cache' / name.lower() / version
        directory.mkdir(parents=True, exist_ok=True)
        (directory / f'{name}.nuspec').write_text(nuspec(name, version, license_xml), encoding='utf-8')
        (directory / f'{name}.nupkg').write_bytes(name.encode())

    def restore(self, project, packages):
        """Write a project's assets. Packages map to their dependencies, a project reference to None."""
        libraries = {}
        target = {}
        for name, dependencies in packages.items():
            kind = 'project' if dependencies is None else 'package'
            libraries[f'{name}/1.0.0'] = {'type': kind, 'path': f'{name.lower()}/1.0.0'}
            target[f'{name}/1.0.0'] = {'type': kind, 'dependencies': dict.fromkeys(dependencies or [], '1.0.0')}
        assets = self.root / project / 'obj/project.assets.json'
        assets.parent.mkdir(parents=True, exist_ok=True)
        assets.write_text(json.dumps({
            'project': {'restore': {'projectName': project}},
            'packageFolders': {str(self.root / 'cache'): {}},
            'libraries': libraries,
            'targets': {'net10.0': target},
        }), encoding='utf-8')

    def pack(self, name, dependencies=(), version='1.0.0', license_xml=expression('MIT')):
        with zipfile.ZipFile(self.packages / f'{name}.{version}.nupkg', 'w') as package:
            package.writestr(f'{name}.nuspec', nuspec(name, version, license_xml, dependencies))

    def run_inventory(self):
        return inventory(self.root, self.packages, self.policy)

    def assert_rejected(self, message):
        with self.assertRaisesRegex(InventoryError, message):
            self.run_inventory()

    def test_components_carry_role_license_and_hash(self):
        components = {item['name']: item for item in self.run_inventory()['components']}
        self.assertEqual({
            'App': ('required', 'release-artifact', 'MIT'), 'Core': ('required', 'release-artifact', 'MIT'),
            'Lib': ('required', 'runtime', 'ISC'), 'Deep': ('required', 'runtime', 'MIT'),
            'Tool': ('excluded', 'build', 'MIT'),
        }, {name: (item['scope'], item['properties'][0]['value'], item['licenses'][0]['expression'])
            for name, item in components.items()})
        app = (self.packages / 'App.1.0.0.nupkg').read_bytes()
        for name, content in (('App', app), ('Lib', b'Lib')):
            self.assertEqual([{'alg': 'SHA-256', 'content': hashlib.sha256(content).hexdigest()}],
                             components[name]['hashes'])

    def test_edges_cover_releases_projects_and_transitive_packages(self):
        document = self.run_inventory()
        edges = {item['ref']: item['dependsOn'] for item in document['dependencies']}
        refs = {name: f'pkg:nuget/{name}@1.0.0' for name in ('App', 'Core', 'Lib', 'Deep', 'Tool')}
        root = document['metadata']['component']
        self.assertEqual('1.0.0', root['version'])
        self.assertEqual({
            root['bom-ref']: [refs['App'], refs['Core']], refs['App']: [refs['Core']], refs['Core']: [refs['Lib']],
            refs['Lib']: [refs['Deep']], refs['Deep']: [], refs['Tool']: [],
        }, edges)

    def test_every_target_framework_counts_as_shipped(self):
        self.cache('Lib', expression('MIT'), '2.0.0')
        assets_path = self.root / 'Core/obj/project.assets.json'
        assets = json.loads(assets_path.read_text(encoding='utf-8'))
        assets['libraries']['Lib/2.0.0'] = {'type': 'package', 'path': 'lib/2.0.0'}
        assets['targets'] = {'net8.0': {'Lib/2.0.0': {'type': 'package'}}, **assets['targets']}
        assets_path.write_text(json.dumps(assets), encoding='utf-8')
        libs = {item['version']: item['scope'] for item in self.run_inventory()['components'] if item['name'] == 'Lib'}
        self.assertEqual({'1.0.0': 'required', '2.0.0': 'required'}, libs)

    def test_document_is_cyclonedx_1_6(self):
        document = self.run_inventory()
        self.assertEqual(('CycloneDX', '1.6', 1),
                         (document['bomFormat'], document['specVersion'], document['version']))
        self.assertRegex(document['serialNumber'], r'^urn:uuid:[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$')
        self.assertIn('pkg:nuget/Lib@1.0.0', [item['purl'] for item in document['components']])

    def test_sbom_is_reproducible_and_bound_to_the_package_bytes(self):
        first = self.run_inventory()
        self.assertEqual(first, self.run_inventory())
        (self.root / 'cache/lib/1.0.0/Lib.nupkg').write_bytes(b'tampered')
        self.assertNotEqual(first['serialNumber'], self.run_inventory()['serialNumber'])

    def test_unapproved_and_missing_licenses_are_all_reported(self):
        self.cache('Tool', expression('AGPL-3.0-only'))
        self.cache('Deep', LEGACY)
        self.assert_rejected(r'(?s)Deep/1\.0\.0: no SPDX.*Tool/1\.0\.0: unapproved')

    def test_released_package_needs_an_approved_license(self):
        self.pack('App', ['Core'], license_xml=expression('AGPL-3.0-only'))
        self.assert_rejected('App/1.0.0: unapproved')

    def test_exception_needs_the_exact_version_and_a_reason(self):
        self.cache('Deep', LEGACY)
        self.policy['exceptions'] = {'Deep/1.0.0': {'license': 'MIT', 'reason': 'Ships an MIT LICENSE'}}
        self.run_inventory()
        self.policy['exceptions']['Deep/1.0.0']['reason'] = ' '
        self.assert_rejected('no SPDX')
        self.policy['exceptions'] = {'Deep/2.0.0': {'license': 'MIT', 'reason': 'Ships an MIT LICENSE'}}
        self.assert_rejected('no SPDX')

    def test_unapproved_license_is_only_tolerated_for_build_tools(self):
        self.cache('Tool', LEGACY)
        exception = {'license': 'LicenseRef-Vendor', 'reason': 'Build tool'}
        self.policy['exceptions'] = {'Tool/1.0.0': exception}
        for flag in (None, False, 'true'):
            exception['buildOnly'] = flag
            self.assert_rejected('must be buildOnly')
        exception['buildOnly'] = True
        licenses = {item['name']: item['licenses'] for item in self.run_inventory()['components']}
        self.assertEqual([{'expression': 'LicenseRef-Vendor'}], licenses['Tool'])
        self.pack('App', ['Core', 'Tool'])
        self.assert_rejected('licensed for build use only')
        self.pack('App', ['Core'], license_xml='<license type="file">LICENSE.txt</license>')
        self.policy['exceptions']['App/1.0.0'] = exception
        self.assert_rejected('App/1.0.0: licensed for build use only')

    def test_unused_exception_is_rejected(self):
        self.policy['exceptions'] = {'Gone/1.0.0': {'license': 'MIT', 'reason': 'Was needed once'}}
        self.assert_rejected('no longer apply: Gone/1.0.0')

    def test_packages_that_do_not_belong_together_are_rejected(self):
        self.pack('App', ['Core', 'Unknown'])
        self.assert_rejected('Unknown is not in its restored graph')
        self.pack('App', ['Core'])
        self.pack('App', ['Core'], version='2.0.0')
        self.assert_rejected('mixes package versions')
        (self.packages / 'App.2.0.0.nupkg').unlink()
        self.pack('Stranger')
        self.assert_rejected('Stranger: packed package does not belong')

    def test_missing_inputs_are_rejected(self):
        shutil.rmtree(self.root / 'cache/deep')
        self.assert_rejected('Deep/1.0.0: restored package directory is missing')
        self.cache('Deep', expression('MIT'))
        for package in self.packages.iterdir():
            package.unlink()
        self.assert_rejected('no released packages found')
        (self.root / 'Core/obj/project.assets.json').unlink()
        self.assert_rejected('not restored')


if __name__ == '__main__':
    unittest.main()
