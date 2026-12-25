import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from release_inventory import InventoryError, inventory

VERSION = '1.0.0'


def nuspec(name, version, license_xml, dependencies=()):
    items = ''.join(f'<dependency id="{item}" version="1.0.0" />' for item in dependencies)
    return (f'<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>{name}</id>'
            f'<version>{version}</version>{license_xml}<dependencies><group targetFramework="net10.0">{items}</group>'
            '</dependencies></metadata></package>')


def expression(value):
    return f'<license type="expression">{value}</license>'


LEGACY = '<licenseUrl>https://example.com/license</licenseUrl>'


class InventoryTests(unittest.TestCase):
    """One shipping package, App, that depends on Lib (which depends on Deep) and builds with Tool."""

    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.packages = self.root / 'packages'
        self.packages.mkdir()
        self.policy = {'allowedExpressions': ['MIT'], 'exceptions': {}}
        self.libraries = {}
        self.target = {}
        (self.root / 'DotBoxD.Packages.slnx').write_text(
            '<Solution><Project Path="App/App.csproj" /></Solution>', encoding='utf-8')
        self.restore('Lib', expression('MIT'), ['Deep', 'PrunedByFramework'])
        self.restore('Deep', expression('MIT'))
        self.restore('Tool', expression('MIT'))
        self.pack('App', dependencies=['Lib'])

    def restore(self, name, license_xml, dependencies=()):
        identity = f'{name}/1.0.0'
        path = f'{name.lower()}/1.0.0'
        directory = self.root / 'cache' / path
        directory.mkdir(parents=True, exist_ok=True)
        (directory / f'{name}.nuspec').write_text(nuspec(name, '1.0.0', license_xml), encoding='utf-8')
        (directory / f'{name}.nupkg').write_bytes(name.encode())
        self.libraries[identity] = {'type': 'package', 'path': path}
        self.target[identity] = {'type': 'package', 'dependencies': dict.fromkeys(dependencies, '1.0.0')}

    def pack(self, name, version=VERSION, dependencies=()):
        with zipfile.ZipFile(self.packages / f'{name}.{version}.nupkg', 'w') as package:
            package.writestr(f'{name}.nuspec', nuspec(name, version, expression('MIT'), dependencies))

    def run_inventory(self):
        assets = self.root / 'App/obj/project.assets.json'
        assets.parent.mkdir(parents=True, exist_ok=True)
        assets.write_text(json.dumps({
            'project': {'restore': {'projectName': 'App'}},
            'packageFolders': {str(self.root / 'cache'): {}},
            'libraries': self.libraries,
            'targets': {'net10.0': self.target},
        }), encoding='utf-8')
        return inventory(self.root, self.packages, self.policy)

    def assert_rejected(self, message):
        with self.assertRaisesRegex(InventoryError, message):
            self.run_inventory()

    def test_sbom_separates_shipped_dependencies_from_build_tools(self):
        document = self.run_inventory()
        roles = {item['name']: (item['scope'], item['properties'][0]['value']) for item in document['components']}
        self.assertEqual({
            'App': ('required', 'release-artifact'), 'Lib': ('required', 'runtime'),
            'Deep': ('required', 'runtime'), 'Tool': ('excluded', 'build'),
        }, roles)
        edges = {item['ref']: item['dependsOn'] for item in document['dependencies']}
        self.assertEqual(['pkg:nuget/Lib@1.0.0'], edges['pkg:nuget/App@1.0.0'])
        self.assertEqual(['pkg:nuget/Deep@1.0.0'], edges['pkg:nuget/Lib@1.0.0'])
        self.assertEqual(VERSION, document['metadata']['component']['version'])

    def test_sbom_is_reproducible_and_bound_to_the_package_bytes(self):
        first = self.run_inventory()
        self.assertEqual(first, self.run_inventory())
        (self.root / 'cache/lib/1.0.0/Lib.nupkg').write_bytes(b'tampered')
        second = self.run_inventory()
        self.assertNotEqual(first['serialNumber'], second['serialNumber'])

    def test_unapproved_and_missing_licences_are_all_reported(self):
        self.restore('Tool', expression('AGPL-3.0-only'))
        self.restore('Deep', LEGACY)
        self.assert_rejected(r'(?s)Deep/1\.0\.0: no SPDX.*Tool/1\.0\.0: unapproved')

    def test_exception_needs_the_exact_version_and_a_reason(self):
        self.restore('Deep', LEGACY)
        self.policy['exceptions'] = {'Deep/1.0.0': {'license': 'MIT', 'reason': 'Ships an MIT LICENSE'}}
        self.run_inventory()
        self.policy['exceptions']['Deep/1.0.0']['reason'] = ' '
        self.assert_rejected('no SPDX')
        self.policy['exceptions'] = {'Deep/2.0.0': {'license': 'MIT', 'reason': 'Ships an MIT LICENSE'}}
        self.assert_rejected('no SPDX')

    def test_unapproved_licence_is_only_tolerated_for_build_tools(self):
        self.restore('Tool', LEGACY)
        self.policy['exceptions'] = {'Tool/1.0.0': {'license': 'LicenseRef-Vendor', 'reason': 'Build tool'}}
        self.assert_rejected('must be buildOnly')
        self.policy['exceptions']['Tool/1.0.0']['buildOnly'] = True
        self.run_inventory()
        self.pack('App', dependencies=['Lib', 'Tool'])
        self.assert_rejected('licensed for build use only')

    def test_unused_exception_is_rejected(self):
        self.policy['exceptions'] = {'Gone/1.0.0': {'license': 'MIT', 'reason': 'Was needed once'}}
        self.assert_rejected('no longer apply: Gone/1.0.0')

    def test_incomplete_release_inputs_are_rejected(self):
        self.pack('App', dependencies=['Lib', 'Unknown'])
        self.assert_rejected('Unknown is not in its restored graph')
        self.pack('App', dependencies=['Lib'])
        self.pack('App', version='2.0.0')
        self.assert_rejected('mixes package versions')
        (self.packages / 'App.2.0.0.nupkg').unlink()
        self.pack('Stranger')
        self.assert_rejected('Stranger: packed package does not belong')


if __name__ == '__main__':
    unittest.main()
