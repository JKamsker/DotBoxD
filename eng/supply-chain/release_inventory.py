"""Check the licenses of the shipping solution's NuGet closure and write its CycloneDX 1.6 SBOM.

Reads the restored assets graph of every project in DotBoxD.Packages.slnx and the packed .nupkg
files. Fails when a dependency has no approved license or when the inputs do not belong together.
check-package-metadata.ps1 owns the list of packages a release must contain and what they may embed.
"""
import argparse
import hashlib
import json
from pathlib import Path
import sys
from urllib.parse import quote
import uuid
import xml.etree.ElementTree as ET
import zipfile

ROLE = 'dotboxd:inventory-role'


class InventoryError(Exception):
    """The release inputs break the license policy or do not belong together."""


def approved_license(metadata, identity, policy, used_exceptions):
    node = metadata.find('{*}license')
    if node is not None and node.get('type') == 'expression':
        expression = (node.text or '').strip()
        if expression not in policy['allowedExpressions']:
            raise InventoryError(f'{identity}: unapproved license expression {expression!r}')
        return expression
    exception = policy['exceptions'].get(identity)
    if not exception or not exception.get('reason', '').strip():
        raise InventoryError(
            f'{identity}: no SPDX license expression; review its license and add an exception for this exact version')
    if exception['license'] not in policy['allowedExpressions'] and exception.get('buildOnly') is not True:
        raise InventoryError(f'{identity}: an exception for an unapproved license must be buildOnly')
    used_exceptions.add(identity)
    return exception['license']


def component(name, version, license_expression, package_bytes):
    ref = f'pkg:nuget/{quote(name, safe="")}@{quote(version, safe="")}'
    return {
        'type': 'library', 'bom-ref': ref, 'name': name, 'version': version, 'purl': ref,
        'hashes': [{'alg': 'SHA-256', 'content': hashlib.sha256(package_bytes).hexdigest()}],
        'licenses': [{'expression': license_expression}],
    }


def load_projects(root):
    """Return the restored assets of every shipping project, keyed by lower-case package id."""
    solution = ET.parse(root / 'DotBoxD.Packages.slnx').getroot()
    projects = {}
    for node in solution.iter('Project'):
        project = root / node.attrib['Path']
        assets_path = project.parent / 'obj/project.assets.json'
        if not assets_path.is_file():
            raise InventoryError(f'{project}: not restored')
        assets = json.loads(assets_path.read_text(encoding='utf-8-sig'))
        projects[assets['project']['restore']['projectName'].lower()] = assets
    if not projects:
        raise InventoryError('The shipping solution contains no projects')
    return projects


def restored_component(identity, library, folders, policy, used_exceptions):
    directory = next((path for path in (Path(folder) / library['path'] for folder in folders) if path.is_dir()), None)
    if directory is None:
        raise InventoryError(f'{identity}: restored package directory is missing')
    nuspecs = list(directory.glob('*.nuspec'))
    archives = list(directory.glob('*.nupkg'))
    if len(nuspecs) != 1 or len(archives) != 1:
        raise InventoryError(f'{identity}: expected one restored nuspec and one nupkg')
    metadata = ET.parse(nuspecs[0]).getroot().find('{*}metadata')
    name, version = identity.rsplit('/', 1)
    return component(name, version, approved_license(metadata, identity, policy, used_exceptions),
                     archives[0].read_bytes())


def packages_by_name(target):
    return {key.rsplit('/', 1)[0].lower(): key for key, value in target.items() if value['type'] == 'package'}


def third_party(projects, policy, used_exceptions):
    """Return the resolved third-party components and the dependency edges between them."""
    components = {}
    edges = {}
    refs = {}
    problems = {}
    for assets in projects.values():
        for identity, library in assets['libraries'].items():
            if library['type'] != 'package' or identity.lower() in refs or identity in problems:
                continue
            try:
                item = restored_component(identity, library, assets['packageFolders'], policy, used_exceptions)
            except InventoryError as error:
                problems[identity] = str(error)
                continue
            refs[identity.lower()] = item['bom-ref']
            components[item['bom-ref']] = item
            edges[item['bom-ref']] = set()
    if problems:
        raise InventoryError('\n  '.join(['dependency check failed', *sorted(problems.values())]))
    for assets in projects.values():
        for target in assets['targets'].values():
            selected = packages_by_name(target)
            for identity in selected.values():
                for dependency in target[identity].get('dependencies', {}):
                    # NuGet prunes packages that the target framework already provides. The
                    # resolved graph, not the version range a nuspec asks for, is authoritative.
                    if dependency.lower() in selected:
                        edges[refs[identity.lower()]].add(refs[selected[dependency.lower()].lower()])
    return components, edges, refs


def load_release(package_directory):
    """Return (id, version, nuspec metadata, bytes) of every packed package."""
    release = []
    for archive in sorted(package_directory.glob('*.nupkg')):
        with zipfile.ZipFile(archive) as package:
            nuspecs = [name for name in package.namelist() if '/' not in name and name.endswith('.nuspec')]
            if len(nuspecs) != 1:
                raise InventoryError(f'{archive}: expected one nuspec')
            metadata = ET.fromstring(package.read(nuspecs[0])).find('{*}metadata')
        release.append((metadata.findtext('{*}id'), metadata.findtext('{*}version'), metadata, archive.read_bytes()))
    if not release:
        raise InventoryError(f'{package_directory}: no released packages found')
    versions = {version for _, version, _, _ in release}
    if len(versions) != 1:
        raise InventoryError(f'{package_directory}: mixes package versions {sorted(versions)}')
    return release


def shipped_dependencies(name, metadata, assets, released, refs):
    """Resolve what a released package asks its consumers to install."""
    selected = {}
    for target in assets['targets'].values():
        for package, identity in packages_by_name(target).items():
            selected.setdefault(package, set()).add(refs[identity.lower()])
    result = set()
    for node in metadata.iterfind('.//{*}dependency'):
        dependency = node.attrib['id'].lower()
        if dependency in released:
            result.add(released[dependency])
        elif dependency in selected:
            result |= selected[dependency]
        else:
            raise InventoryError(f'{name}: dependency {node.attrib["id"]} is not in its restored graph')
    return result


def reachable(roots, edges):
    found = set()
    pending = list(roots)
    while pending:
        ref = pending.pop()
        if ref not in found:
            found.add(ref)
            pending.extend(edges.get(ref, ()))
    return found


def inventory(root, package_directory, policy):
    projects = load_projects(root)
    used_exceptions = set()
    components, edges, refs = third_party(projects, policy, used_exceptions)
    release = load_release(package_directory)
    released = {}
    for name, version, metadata, package_bytes in release:
        if name.lower() not in projects:
            raise InventoryError(f'{name}: packed package does not belong to the shipping solution')
        item = component(name, version, approved_license(metadata, f'{name}/{version}', policy, used_exceptions),
                         package_bytes)
        released[name.lower()] = item['bom-ref']
        components[item['bom-ref']] = item
    for name, _, metadata, _ in release:
        edges[released[name.lower()]] = shipped_dependencies(
            name, metadata, projects[name.lower()], released, refs)

    unused = sorted(set(policy['exceptions']) - used_exceptions)
    if unused:
        raise InventoryError(f'Remove license exceptions that no longer apply: {", ".join(unused)}')

    release_refs = set(released.values())
    runtime = reachable(release_refs, edges)
    for identity in sorted(used_exceptions):
        ref = refs.get(identity.lower()) or released[identity.rsplit('/', 1)[0].lower()]
        if policy['exceptions'][identity].get('buildOnly') is True and ref in runtime:
            raise InventoryError(f'{identity}: licensed for build use only, but a released package depends on it')
    for ref, item in components.items():
        role = 'release-artifact' if ref in release_refs else 'runtime' if ref in runtime else 'build'
        item['scope'] = 'excluded' if role == 'build' else 'required'
        item['properties'] = [{'name': ROLE, 'value': role}]

    version = release[0][1]
    root_ref = f'dotboxd-release@{version}'
    ordered = sorted(components.values(), key=lambda item: item['bom-ref'])
    digest = '\n'.join(f'{item["bom-ref"]} {item["hashes"][0]["content"]}' for item in ordered)
    edges[root_ref] = release_refs
    return {
        'bomFormat': 'CycloneDX', 'specVersion': '1.6', 'version': 1,
        'serialNumber': f'urn:uuid:{uuid.uuid5(uuid.NAMESPACE_URL, digest)}',
        'metadata': {'component': {
            'type': 'framework', 'bom-ref': root_ref, 'name': 'DotBoxD', 'version': version}},
        'components': ordered,
        'dependencies': [{'ref': ref, 'dependsOn': sorted(edges[ref])} for ref in sorted(edges)],
    }


def main():
    root = Path(__file__).resolve().parents[2]
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--packages', type=Path, default=root / 'artifacts/packages')
    parser.add_argument('--output', type=Path, help='defaults to sbom.cdx.json next to the packages')
    args = parser.parse_args()
    policy = json.loads((root / 'eng/supply-chain/policy.json').read_text(encoding='utf-8'))
    try:
        document = inventory(root, args.packages, policy)
    except InventoryError as error:
        sys.exit(f'error: {error}')
    output = args.output or args.packages / 'sbom.cdx.json'
    output.write_text(json.dumps(document, indent=2) + '\n', encoding='utf-8')
    print(f'License policy passed. The SBOM lists {len(document["components"])} components: {output}')


if __name__ == '__main__':
    main()
