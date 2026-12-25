#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Security gate for the tag-driven release workflow (.github/workflows/release.yml).

.DESCRIPTION
    Asserts that the package-producing / publishing pipelines keep their security posture:
      - every action is pinned to a full 40-char commit SHA (no floating tags);
      - the privileged attestation job (OIDC + attestation write) is isolated, depends on
        pack, and only downloads + attests artifacts (no source checkout / build / test);
      - the pack job does NOT carry OIDC/attestation write permissions;
      - publishing to NuGet.org is gated to the canonical repo on a real tag;
      - main-branch prerelease publishing is gated to green push runs of ci.yml on the
        canonical main branch and only publishes packages produced by that run;
      - both publish jobs use NuGet.org trusted publishing (OIDC, production environment),
        and ci.yml itself holds no publish credentials;
      - provenance attestation covers both .nupkg and .snupkg with a pinned action;
      - CI gates run the release-readiness checklist evidence gate in require-complete mode;
      - both pack jobs compare packages with the pinned baseline, enforce the license policy and
        upload the SBOM, and the release attests that SBOM;
      - the line-length guard is not abused to run local dotnet tools.

    Lives in eng/scripts/ (repo root is two levels up).
#>

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$workflowPath = Join-Path $root ".github/workflows/release.yml"
$ciWorkflowPath = Join-Path $root ".github/workflows/ci.yml"
$lineGuardPath = Join-Path $root "eng/scripts/check-csharp-file-lines.ps1"

if (-not (Test-Path -LiteralPath $workflowPath)) {
    throw "Release workflow file does not exist: $workflowPath"
}

if (-not (Test-Path -LiteralPath $ciWorkflowPath)) {
    throw "CI workflow file does not exist: $ciWorkflowPath"
}

if (-not (Test-Path -LiteralPath $lineGuardPath)) {
    throw "Line guard script does not exist: $lineGuardPath"
}

$workflow = Get-Content -Raw -LiteralPath $workflowPath
$ciWorkflow = Get-Content -Raw -LiteralPath $ciWorkflowPath
$lineGuard = Get-Content -Raw -LiteralPath $lineGuardPath

function Get-WorkflowJobBlock([string] $jobId) {
    $escaped = [regex]::Escape($jobId)
    $match = [regex]::Match($workflow, "(?ms)^  ${escaped}:\s*\r?\n.*?(?=^  [A-Za-z0-9_-]+:\s*\r?\n|\z)")
    if (-not $match.Success) {
        throw "Release workflow job '$jobId' does not exist."
    }

    return $match.Value
}

$packJob = Get-WorkflowJobBlock "pack"
$attestJob = Get-WorkflowJobBlock "attest"
$publishJob = Get-WorkflowJobBlock "publish"

function Get-CiWorkflowJobBlock([string] $jobId) {
    $escaped = [regex]::Escape($jobId)
    $match = [regex]::Match($ciWorkflow, "(?ms)^  ${escaped}:\s*\r?\n.*?(?=^  [A-Za-z0-9_-]+:\s*\r?\n|\z)")
    if (-not $match.Success) {
        throw "CI workflow job '$jobId' does not exist."
    }

    return $match.Value
}

$ciPackJob = Get-CiWorkflowJobBlock "pack-packages"
$ciPublishJob = Get-WorkflowJobBlock "publish-ci"
$ciGatesJob = Get-CiWorkflowJobBlock "gates"

# 1. Every action reference must be pinned to a full commit SHA.
function Assert-PinnedActions([string] $workflowText, [string] $description) {
    $usesMatches = [regex]::Matches($workflowText, "(?m)^\s*uses:\s*(?<action>[^@\s]+)@(?<ref>[^\s#]+)")
    foreach ($match in $usesMatches) {
        $action = $match.Groups["action"].Value
        $ref = $match.Groups["ref"].Value
        # Local reusable workflow references (./.github/...) have no @ref; the regex won't match
        # them. Any external action that does match must be SHA-pinned.
        if ($action.StartsWith("./", [StringComparison]::Ordinal)) {
            continue
        }
        if ($ref -notmatch "^[0-9a-fA-F]{40}$") {
            throw "$description action '$action@$ref' must be pinned to a full 40-character commit SHA."
        }
    }
}

Assert-PinnedActions $workflow "Release workflow"
$ciUsesMatches = [regex]::Matches($ciWorkflow, "(?m)^\s*uses:\s*(?<action>[^@\s]+)@(?<ref>[^\s#]+)")
foreach ($match in $ciUsesMatches) {
    $action = $match.Groups["action"].Value
    $ref = $match.Groups["ref"].Value
    if ($action.StartsWith("./", [StringComparison]::Ordinal)) {
        continue
    }
    if ($ref -notmatch "^[0-9a-fA-F]{40}$") {
        throw "CI workflow action '$action@$ref' must be pinned to a full 40-character commit SHA."
    }
}

# 2. The pack job must not receive OIDC or attestation write permissions, nor attest itself.
if ($packJob -match "(?m)^\s+(id-token|attestations):\s+write\s*$") {
    throw "Pack job must not receive OIDC or attestation write permissions."
}

if ($packJob -match "actions/attest-build-provenance@") {
    throw "Pack job must not perform release attestation."
}

# 3. The attestation job must be properly scoped and isolated.
if ($attestJob -notmatch "(?m)^\s{4}needs:\s+pack\s*$") {
    throw "Attestation job must depend on successful pack completion (needs: pack)."
}

if ($attestJob -notmatch "(?ms)^\s{4}permissions:\s*\r?\n(?:\s{6}[a-z-]+:\s+\S+\s*\r?\n)*\s{6}id-token:\s+write\s*\r?\n") {
    throw "Attestation job must declare id-token: write."
}

if ($attestJob -notmatch "(?m)^\s{6}attestations:\s+write\s*$") {
    throw "Attestation job must declare attestations: write."
}

# The attestation job must only download artifacts and attest them: no source checkout,
# no SDK setup, no arbitrary run steps that could tamper with the artifacts pre-attestation.
if ($attestJob -match "(?im)^\s+uses:\s+actions/(checkout|setup-dotnet)@") {
    throw "Attestation job must not check out source or set up the SDK; it must only download and attest artifacts."
}

if ($attestJob -match "(?im)^\s+run:\s*") {
    throw "Attestation job must not contain arbitrary run steps; it must only download and attest artifacts."
}

if ($attestJob -notmatch "actions/attest-build-provenance@[0-9a-fA-F]{40}") {
    throw "Release workflow must attest packages with a SHA-pinned attest-build-provenance action."
}

if ($attestJob -notmatch "artifacts/packages/\*\.nupkg") {
    throw "Package attestation must cover every .nupkg in artifacts/packages."
}

if ($attestJob -notmatch "artifacts/packages/\*\.snupkg") {
    throw "Package attestation must cover every .snupkg in artifacts/packages."
}

# 4. Publishing must be gated to the canonical repo on a real tag.
if ($publishJob -notmatch "github\.repository\s*==\s*'JKamsker/DotBoxD'") {
    throw "Publish job must be gated to the canonical repository (github.repository == 'JKamsker/DotBoxD')."
}

if ($publishJob -notmatch "github\.event_name\s*==\s*'push'") {
    throw "Publish job must be gated to push events."
}

if ($publishJob -notmatch "startsWith\(github\.ref,\s*'refs/tags/v'\)") {
    throw "Publish job must be gated to version tag refs (startsWith(github.ref, 'refs/tags/v'))."
}

# 5. The reused CI workflow must gate the release (verify job uses ci.yml).
if ($workflow -notmatch "(?m)^\s+uses:\s+\./\.github/workflows/ci\.yml\s*$") {
    throw "Release workflow must reuse ci.yml as a verification gate (uses: ./.github/workflows/ci.yml)."
}

# 6. CI must run release readiness before it can produce publishable package artifacts.
if ($ciGatesJob -notmatch "check-release-readiness\.ps1\s+-RequireComplete") {
    throw "CI gates job must run eng/scripts/check-release-readiness.ps1 -RequireComplete."
}

# 7. Main-branch CI publishing must consume pack artifacts and stay tightly gated.
if ($ciPackJob -notmatch "(?m)^\s{4}needs:\s+\[build-test,\s*gates,\s*coverage\]\s*$") {
    throw "CI pack job must depend on build-test, gates, and coverage before producing publishable packages."
}

if ($ciWorkflow -match "(?m)^\s+id-token:\s+write\s*$" -or $ciWorkflow -match "NuGet/login@" -or $ciWorkflow -match "dotnet\s+nuget\s+push") {
    throw "CI workflow must not obtain publish credentials or push packages; release.yml owns publishing."
}

foreach ($condition in @(
    "github.event_name == 'workflow_run' &&",
    "github.repository == 'JKamsker/DotBoxD' &&",
    "github.event.workflow_run.conclusion == 'success' &&",
    "github.event.workflow_run.event == 'push' &&",
    "github.event.workflow_run.head_branch == 'main' &&",
    "github.event.workflow_run.head_repository.full_name == github.repository"
)) {
    if (-not $ciPublishJob.Contains($condition)) {
        throw "CI publish job must be gated on: $condition"
    }
}

if (-not $ciPublishJob.Contains('run-id: ${{ github.event.workflow_run.id }}')) {
    throw "CI publish job must download packages from the ci run that triggered it."
}

if ($ciPublishJob -match "(?im)^\s+uses:\s+actions/checkout@") {
    throw "CI publish job must not check out source; it may only download package artifacts and publish them."
}

if ($ciPublishJob -notmatch "actions/download-artifact@[0-9a-fA-F]{40}") {
    throw "CI publish job must download packaged artifacts with a SHA-pinned action."
}

if ($ciPublishJob -notmatch "name:\s+nuget-packages") {
    throw "CI publish job must download the nuget-packages artifact produced by pack-packages."
}

if ($ciPublishJob -notmatch "dotnet\s+nuget\s+push\s+`"artifacts/packages/\*\.nupkg`"") {
    throw "CI publish job must push the downloaded .nupkg files from artifacts/packages."
}

# 8. Both publish jobs must use trusted publishing instead of a stored API key.
foreach ($job in @($publishJob, $ciPublishJob)) {
    if ($job -notmatch "(?m)^\s{4}environment:\s+production\s*$" -or
        $job -notmatch "(?m)^\s{6}id-token:\s+write\s*$" -or
        $job -notmatch "NuGet/login@[0-9a-fA-F]{40}") {
        throw "Publish jobs must use NuGet trusted publishing (environment: production, id-token: write, SHA-pinned NuGet/login)."
    }
    if ($job -match "secrets\.") {
        throw "Publish jobs must not read stored secrets; NuGet credentials come from OIDC."
    }
}

# 9. The line guard must not install, restore, or execute dotnet local tools.
if ($lineGuard -match "(?im)^\s*&?\s*dotnet\s+(tool\s+(install|restore|run)|new\s+tool-manifest)\b") {
    throw "Release line guard must not install, restore, or execute dotnet local tools."
}

# 10. Both pack jobs must run the package-compatibility and license gates and ship the SBOM.
foreach ($job in @($packJob, $ciPackJob, $attestJob)) {
    if ($job -match "(?m)^\s{6,}(?:-\s+)?if:") {
        throw "Pack and attestation steps must be unconditional; a skipped gate must not look like a passed one."
    }
}
foreach ($job in @($packJob, $ciPackJob)) {
    if ($job -notmatch "(?m)^\s+run:\s+dotnet restore DotBoxD\.Packages\.slnx -p:DotBoxDValidatePackages=true\s*$" -or
        $job -notmatch "dotnet pack DotBoxD\.Packages\.slnx (?:[^\r\n]+\r?\n)+?\s+-p:DotBoxDValidatePackages=true\s*\r?\n") {
        throw "Pack jobs must restore and pack with -p:DotBoxDValidatePackages=true so packages are compared with the pinned baseline."
    }
    if ($job -match "(?m)^\s+continue-on-error:") {
        throw "Pack jobs must not use continue-on-error; a failed gate has to stop the release."
    }
    if ($job -notmatch "(?m)^\s+run:\s+python3 eng/supply-chain/release_inventory\.py\s*$") {
        throw "Pack jobs must run eng/supply-chain/release_inventory.py to enforce the license policy and generate the SBOM."
    }
    if ($job -notmatch "(?m)^\s+artifacts/packages/sbom\.cdx\.json\s*$") {
        throw "Pack jobs must upload artifacts/packages/sbom.cdx.json with the packages."
    }
}

if ($attestJob -notmatch "actions/attest@[0-9a-fA-F]{40}[^\r\n]*\r?\n\s+with:\s*\r?\n\s+subject-path:\s+artifacts/packages/\*\.nupkg\s*\r?\n\s+sbom-path:\s+artifacts/packages/sbom\.cdx\.json") {
    throw "Attestation job must attest the SBOM for every .nupkg with a SHA-pinned actions/attest."
}

if ($attestJob -match "(?m)^\s+continue-on-error:") {
    throw "Attestation job must not use continue-on-error; packages may only ship attested."
}

$releaseJob = Get-WorkflowJobBlock "github-release"
foreach ($job in @($attestJob, $releaseJob)) {
    if ($job -notmatch "(?m)^\s+artifacts/packages/\*\.snupkg\s*\r?\n\s+artifacts/packages/sbom\.cdx\.json\s*$") {
        throw "Build provenance and the GitHub release must both include artifacts/packages/sbom.cdx.json."
    }
}
foreach ($job in @($publishJob, $releaseJob)) {
    if ($job -notmatch "(?m)^\s{4}needs:\s+\[pack,\s*attest\]\s*$") {
        throw "Publish and GitHub release jobs must wait for attestation (needs: [pack, attest])."
    }
    if ($job -match "always\(\)|cancelled\(\)|failure\(\)") {
        throw "Publish and GitHub release jobs must not run after a failed gate (no always(), cancelled() or failure())."
    }
}

Write-Host "Release workflow security check passed."
