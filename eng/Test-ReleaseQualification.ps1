[CmdletBinding()]
param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path,
    [string]$VersionsPath = (Join-Path $PSScriptRoot "package-versions.json")
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = "Stop"

& (Join-Path $PSScriptRoot "Test-PackageVersions.ps1") -RepoRoot $RepoRoot -VersionsPath $VersionsPath

$manifest = Get-Content -LiteralPath $VersionsPath -Raw | ConvertFrom-Json
$packages = @($manifest.packages)
$generator = $packages | Where-Object packageId -EQ "Incursa.Generators"
$tool = $packages | Where-Object packageId -EQ "Incursa.Generators.Tool"
if ($null -eq $generator -or $null -eq $tool) {
    throw "Both Generator v2 release packages must be present in the version manifest."
}
if ([string]$generator.version -ne [string]$tool.version) {
    throw "The coordinated Generator v2 release requires the generator and tool to use the same version."
}
$releaseVersion = [string]$generator.version

$expectedDiagnosticIds = @(
    "BG001", "BG002", "BG003", "BG004", "BG005", "BG006", "BG007", "BG008", "BG009",
    "IGV1001", "IGV1002", "IGV1003", "IGV1004", "IGV1005", "IGV1006"
)
$shippedPath = Join-Path $RepoRoot "src/Incursa.Generators/AnalyzerReleases.Shipped.md"
$unshippedPath = Join-Path $RepoRoot "src/Incursa.Generators/AnalyzerReleases.Unshipped.md"
$shipped = Get-Content -LiteralPath $shippedPath -Raw
$unshipped = Get-Content -LiteralPath $unshippedPath -Raw
if (-not $shipped.Contains("## Release $releaseVersion", [System.StringComparison]::Ordinal)) {
    throw "Analyzer release tracking does not contain the coordinated release '$releaseVersion'."
}
$trackedDiagnosticIds = @([regex]::Matches($shipped, '(?m)^(BG[0-9]{3}|IGV[0-9]{4})\s*\|') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
if ([string]::Join(";", $trackedDiagnosticIds) -ne [string]::Join(";", ($expectedDiagnosticIds | Sort-Object))) {
    throw "Shipped analyzer diagnostics do not exactly match the Generator v2 release contract."
}
if ([regex]::IsMatch($unshipped, '(?m)^(BG[0-9]{3}|IGV[0-9]{4})\s*\|')) {
    throw "AnalyzerReleases.Unshipped.md still contains rules assigned to the qualified release."
}

$migrationGuidePath = Join-Path $RepoRoot "docs/guides/migrating-to-generator-v2.md"
if (-not (Test-Path -LiteralPath $migrationGuidePath)) {
    throw "The Generator v2 migration guide is missing."
}
$migrationGuide = Get-Content -LiteralPath $migrationGuidePath -Raw
foreach ($requiredText in @(
    "Migrating to Generator v2 ($releaseVersion)",
    "Intentional breaking changes",
    "Deterministic migration commands",
    "Local release-candidate qualification",
    "Canonical serialized identities remain persistence contracts",
    "Qualification does not publish"
)) {
    if (-not $migrationGuide.Contains($requiredText, [System.StringComparison]::Ordinal)) {
        throw "The migration guide is missing required release content: '$requiredText'."
    }
}

foreach ($project in $packages) {
    $projectPath = Join-Path $RepoRoot ([string]$project.projectPath)
    [xml]$projectXml = Get-Content -LiteralPath $projectPath -Raw
    $properties = $projectXml.SelectSingleNode("/*[local-name()='Project']/*[local-name()='PropertyGroup'][*[local-name()='PackageId' and text()='$($project.packageId)']]")
    if ($null -eq $properties -or
        $properties.IncludeSymbols -ne "true" -or
        $properties.SymbolPackageFormat -ne "snupkg") {
        throw "Package '$($project.packageId)' must produce a portable-PDB .snupkg symbol package."
    }
}

foreach ($workflowRelativePath in @(".github/workflows/pr-ci.yml", ".github/workflows/main-release-ci-cd.yml")) {
    $workflowPath = Join-Path $RepoRoot $workflowRelativePath
    $workflow = Get-Content -LiteralPath $workflowPath -Raw
    foreach ($requiredText in @("test-portable-tool-package-consumer.ps1", "Test-ReleaseQualification.ps1", "*.snupkg")) {
        if (-not $workflow.Contains($requiredText, [System.StringComparison]::Ordinal)) {
            throw "Workflow '$workflowRelativePath' is missing the release gate '$requiredText'."
        }
    }
    if ([regex]::IsMatch($workflow, '(?<![0-9])20[0-9]{2}\.[0-9]{1,2}\.[0-9]{1,2}(?:\.[0-9]+)?(?![0-9])')) {
        throw "Workflow '$workflowRelativePath' still contains a date-based package version in the active release path."
    }
}

Write-Host "Validated the Generator v2 $releaseVersion release contract: semantic versions, shipped diagnostics, migration evidence, symbol configuration, and package workflow gates."
