[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$PackageDirectory,

    [Parameter(Mandatory)]
    [string]$Version,

    [Parameter(Mandatory)]
    [string]$SourceRepository,

    [Parameter(Mandatory)]
    [string]$SourceCommitSha,

    [Parameter(Mandatory)]
    [ValidateSet("generator", "tool")]
    [string]$ReleaseGroup,

    [string]$BaselineVersion = "2026.9.10.210",
    [string]$OutputPath = ""
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = "Stop"

if ($Version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') {
    throw "Version '$Version' must be stable SemVer x.y.z."
}
if ($SourceRepository -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') {
    throw "Source repository '$SourceRepository' must use owner/repository form."
}
if ($SourceCommitSha -notmatch '^[0-9a-fA-F]{40}$') {
    throw "Source commit SHA must contain exactly 40 hexadecimal characters."
}

$packageRoot = (Resolve-Path -LiteralPath $PackageDirectory).Path
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $packageRoot "release-manifest.json"
}
$outputFullPath = [System.IO.Path]::GetFullPath($OutputPath)
if ([System.IO.Path]::GetDirectoryName($outputFullPath) -ne $packageRoot) {
    throw "Release manifest must be written directly inside the package directory."
}

$packages = @(Get-ChildItem -LiteralPath $packageRoot -Filter "*.nupkg" -File |
    Where-Object Name -NotLike "*.symbols.nupkg" |
    Sort-Object Name)
if ($packages.Count -lt 1 -or $packages.Count -gt 20) {
    throw "Expected 1-20 NuGet packages; found $($packages.Count)."
}

$suffix = ".$Version.nupkg"
$packageIds = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$artifacts = foreach ($package in $packages) {
    if (-not $package.Name.EndsWith($suffix, [StringComparison]::Ordinal)) {
        throw "Unexpected package filename '$($package.Name)'."
    }
    $packageId = $package.Name.Substring(0, $package.Name.Length - $suffix.Length)
    if ($packageId -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$' -or -not $packageIds.Add($packageId)) {
        throw "Invalid or duplicate package ID '$packageId'."
    }
    [ordered]@{
        file = $package.Name
        sha256 = (Get-FileHash -LiteralPath $package.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        metadata = [ordered]@{
            packageId = $packageId
            packageVersion = $Version
        }
    }
}

$manifest = [ordered]@{
    schemaVersion = 1
    artifactKind = "nuget-packages"
    sourceRepository = $SourceRepository
    sourceCommitSha = $SourceCommitSha.ToLowerInvariant()
    releaseVersion = $Version
    createdAt = [DateTimeOffset]::UtcNow.ToString("O")
    artifacts = @($artifacts)
    artifactMetadata = [ordered]@{
        configuration = "Release"
        requiredBump = "Major"
        changeKind = "Breaking"
        baselineTag = $BaselineVersion
        releaseGroup = $ReleaseGroup
        versioningPolicy = "semantic"
    }
    evidence = @()
}

[System.IO.File]::WriteAllText(
    $outputFullPath,
    ($manifest | ConvertTo-Json -Depth 8) + [Environment]::NewLine,
    [System.Text.UTF8Encoding]::new($false))

Write-Host "Wrote protected-promotion manifest for $($packages.Count) package(s) to '$outputFullPath'."
