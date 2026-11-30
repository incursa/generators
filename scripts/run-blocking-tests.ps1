<#
.SYNOPSIS
    Run the required blocking validation lane.
#>

[CmdletBinding()]
param(
    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [Parameter()]
    [string]$Solution = 'Incursa.Generators.slnx',

    [Parameter()]
    [string]$Runsettings = 'runsettings/blocking.runsettings',

    [Parameter()]
    [string]$ResultsDirectory = 'TestResults/blocking',

    [Parameter()]
    [string]$AppDefinitionsConfig = 'examples/AppDefinitions/app-definitions.json',

    [Parameter()]
    [switch]$NoRestore,

    [Parameter()]
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestLane.Common.ps1')

$projects = @(
    'tests/Incursa.Generators.Tests/Incursa.Generators.Tests.csproj',
    'tests/Incursa.Generators.AppDefinitions.Tests/Incursa.Generators.AppDefinitions.Tests.csproj'
)

$resolvedResultsDirectory = New-CleanDirectory $ResultsDirectory
$toolProject = Resolve-RepoPath 'src/Incursa.Generators.Tool/Incursa.Generators.Tool.csproj'
$appDefinitionsConfigPath = Resolve-RepoPath $AppDefinitionsConfig
$portableDefinitionsPath = Resolve-RepoPath 'examples/materialization/definitions'
$portableCommittedOutputPath = Resolve-RepoPath 'examples/materialization/generated'

Write-Host '=== Blocking Lane ===' -ForegroundColor Cyan
Write-Host "Configuration: $Configuration" -ForegroundColor Yellow
Write-Host "Solution: $(Get-RelativeRepoPath $Solution)" -ForegroundColor Yellow
Write-Host "Runsettings: $(Get-RelativeRepoPath $Runsettings)" -ForegroundColor Yellow
Write-Host "App definitions check: $(Get-RelativeRepoPath $appDefinitionsConfigPath)" -ForegroundColor Yellow
Write-Host "Results directory: $(Get-RelativeRepoPath $resolvedResultsDirectory)" -ForegroundColor Yellow
Write-Host ''

Invoke-RepositoryBuild -Solution $Solution -Configuration $Configuration -NoRestore:$NoRestore -NoBuild:$NoBuild

Write-Host 'Checking committed portable Generator v2 outputs for drift...' -ForegroundColor Cyan
& dotnet run --project $toolProject --configuration $Configuration --no-build -- generate --input $portableDefinitionsPath --output $portableCommittedOutputPath --check
if ($LASTEXITCODE -ne 0) {
    throw "Portable committed-output drift check failed with exit code $LASTEXITCODE."
}

$portableEphemeralOutputPath = New-CleanDirectory (Join-Path $resolvedResultsDirectory 'portable-generated')
Write-Host 'Writing and checking ephemeral portable Generator v2 outputs...' -ForegroundColor Cyan
& dotnet run --project $toolProject --configuration $Configuration --no-build -- generate --input $portableDefinitionsPath --output $portableEphemeralOutputPath --write
if ($LASTEXITCODE -ne 0) { throw "Portable ephemeral write failed with exit code $LASTEXITCODE." }
& dotnet run --project $toolProject --configuration $Configuration --no-build -- generate --input $portableDefinitionsPath --output $portableEphemeralOutputPath --check
if ($LASTEXITCODE -ne 0) { throw "Portable ephemeral check failed with exit code $LASTEXITCODE." }

Write-Host ''

Write-Host 'Running cross-backend semantic conformance...' -ForegroundColor Cyan
& (Join-Path $PSScriptRoot 'test-cross-backend-conformance.ps1') -Configuration $Configuration
if ($LASTEXITCODE -ne 0) {
    throw "Cross-backend semantic conformance failed with exit code $LASTEXITCODE."
}

Write-Host ''

Write-Host 'Checking generated app-definition outputs for drift...' -ForegroundColor Cyan
$checkArgs = @(
    'run',
    '--project', $toolProject,
    '--configuration', $Configuration,
    '--no-build',
    '--',
    'generate',
    '--config', $appDefinitionsConfigPath,
    '--check'
)

& dotnet @checkArgs
if ($LASTEXITCODE -ne 0) {
    throw "App-definition drift check failed with exit code $LASTEXITCODE."
}

Write-Host ''

$failures = New-Object System.Collections.Generic.List[string]

foreach ($project in $projects) {
    $projectName = [System.IO.Path]::GetFileNameWithoutExtension($project)
    $exitCode = Invoke-TestRun `
        -Target $project `
        -Configuration $Configuration `
        -ResultsDirectory $resolvedResultsDirectory `
        -Runsettings $Runsettings `
        -LogFileName "$projectName.trx" `
        -NoRestore `
        -NoBuild

    if ($exitCode -ne 0) {
        $failures.Add($projectName)
    }

    Write-Host ''
}

Write-LaneSummary -Title 'Blocking Lane' -ResultsDirectory $resolvedResultsDirectory -Notes @(
    'Blocking excludes `ExtendedTest`, `Explicit`, and `KnownIssue` tests.',
    "App-definition drift check passed for ``$(Get-RelativeRepoPath $appDefinitionsConfigPath)``.",
    'Portable committed and ephemeral materialization drift checks passed.'
)

if ($failures.Count -gt 0) {
    throw "Blocking lane failed for: $($failures -join ', ')."
}

Write-Host 'Blocking lane completed successfully.' -ForegroundColor Green
