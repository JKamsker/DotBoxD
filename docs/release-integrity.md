# Release integrity

Packages pass the same gates wherever they are packed: in the `pack-packages` job of `ci.yml`, which also
runs on pull requests and builds the main prereleases, and in the `pack` job of `release.yml` for tagged
releases.

## Vulnerabilities

`NuGetAudit=true` and `NuGetAuditMode=all` check direct and transitive packages at restore. CI treats
the findings as errors. See [restore reproducibility](restore-reproducibility.md) for why restore is
not locked.

## Dependency licenses

`eng/supply-chain/release_inventory.py` reads the resolved package graph of every project in
`DotBoxD.Packages.slnx` and applies `eng/supply-chain/policy.json`:

- A package that declares an SPDX expression must match `allowedExpressions` exactly.
- Any other package needs an entry in `exceptions` for that exact version, with the license found in the
  package and a reason. Updating the package does not carry the exception over.
- A license outside `allowedExpressions` is accepted only with `"buildOnly": true`, and the check fails
  if a released package starts to depend on that package.
- Exceptions that no longer match a resolved package fail the check, so remove them.

Test, sample and benchmark dependencies are outside this policy because they are not in the shipping
solution.

## SBOM

The same script writes `artifacts/packages/sbom.cdx.json` in CycloneDX 1.6 format. It lists the released
packages and their third-party closure with SHA-256 hashes. The `dotboxd:inventory-role` property is
`release-artifact`, `runtime` (a consumer restores it) or `build` (used only to build DotBoxD, scope
`excluded`). One SBOM covers the whole release. Its `dependencies` section shows what each package needs.

Tagged releases attach the SBOM to the GitHub release and attest it, next to the build provenance
attestation. Main prereleases (`-ci.N`) have the SBOM only in the `nuget-packages` artifact of their CI
run and are not attested.

Verify a package downloaded from the **GitHub release**:

```sh
gh attestation verify DotBoxD.1.0.0.nupkg --repo JKamsker/DotBoxD
gh attestation verify DotBoxD.1.0.0.nupkg --repo JKamsker/DotBoxD --predicate-type https://cyclonedx.org/bom
```

NuGet.org adds its own signature to each uploaded package. That changes the file hash, so these commands
do not match the copy downloaded from NuGet.org.

## Package compatibility

CI restores and packs with `-p:DotBoxDValidatePackages=true`. This turns on
[.NET package validation](https://learn.microsoft.com/dotnet/fundamentals/apicompat/package-validation/overview)
against the published version pinned in `eng/package-compatibility.props`, and pack fails on a binary
breaking change. The text baselines in `docs/api-baselines` show API changes in review. This gate
additionally compares the compiled packages.

Run it and the license check locally:

```sh
dotnet restore DotBoxD.Packages.slnx -p:DotBoxDValidatePackages=true
dotnet pack DotBoxD.Packages.slnx -c Release -o artifacts/packages -p:DotBoxDValidatePackages=true
python3 eng/supply-chain/release_inventory.py
```

- **Intended break:** add `-p:ApiCompatGenerateSuppressionFile=true` to the pack command and commit the
  `CompatibilitySuppressions.xml` it writes next to the project. Describe the break in `CHANGELOG.md`.
- **Moving the baseline:** pin a version that is already on NuGet.org and delete the suppressions it
  makes obsolete. Pack does not notice a deleted suppression file on an incremental run, so check from a
  clean `obj`. No stable version exists yet, so the baseline is a main prerelease. Once a stable
  version ships, pin that and raise `VersionPrefix` in `Directory.Build.props` to the next planned version
  in the same pull request, because CI packs `<VersionPrefix>-ci.N`. Update the
  versions pinned in `templates/` too (see `templates/README.md`), and remove `DotBoxDNewPackage` from
  packages that exist at the new baseline.
- **New package:** set `<DotBoxDNewPackage>true</DotBoxDNewPackage>` in its project until its first
  version is on NuGet.org and the baseline has moved to that version or a later one.
