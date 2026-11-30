<#
.SYNOPSIS
    Verifies Generator v2 values compose with native C# 15 unions.
#>

[CmdletBinding()]
param(
    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [Parameter()]
    [switch]$SkipNativeAot
)

$ErrorActionPreference = 'Stop'
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$net11Directory = Join-Path $repoRoot 'tests/CapabilityMatrix/Net11'
$net11Project = Join-Path $net11Directory 'Incursa.Generators.CapabilityMatrix.Net11.csproj'
$aspNetDirectory = Join-Path $repoRoot 'tests/UnionInterop/AspNetOpenApi'
$aspNetProject = Join-Path $aspNetDirectory 'Incursa.Generators.UnionInterop.AspNetOpenApi.csproj'
$materializedDirectory = Join-Path $repoRoot 'tests/UnionInterop/Materialized'
$materializedProject = Join-Path $materializedDirectory 'Incursa.Generators.UnionInterop.Materialized.csproj'
$scratchRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("incursa-generator-union-" + [Guid]::NewGuid().ToString('N'))
$generatedPath = Join-Path $scratchRoot 'generated'
$trimmedPath = Join-Path $scratchRoot 'trimmed'
$aotPath = Join-Path $scratchRoot 'aot'

function Invoke-DotNet {
    param(
        [Parameter(Mandatory)]
        [string]$WorkingDirectory,

        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    Push-Location $WorkingDirectory
    try {
        & dotnet @Arguments
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        Pop-Location
    }
}

function Invoke-PublishedApplication {
    param(
        [Parameter(Mandatory)]
        [string]$OutputDirectory
    )

    $applicationName = if ($IsWindows) { 'Incursa.Generators.UnionInterop.Materialized.exe' } else { 'Incursa.Generators.UnionInterop.Materialized' }
    $applicationPath = Join-Path $OutputDirectory $applicationName
    & $applicationPath
    if ($LASTEXITCODE -ne 0) {
        throw "$applicationPath failed with exit code $LASTEXITCODE."
    }
}

New-Item -ItemType Directory -Path $generatedPath -Force | Out-Null

try {
    Write-Host 'Running generated-source native union and JSON checks...' -ForegroundColor Cyan
    Invoke-DotNet -WorkingDirectory $net11Directory -Arguments @('run', '--project', $net11Project, '--configuration', $Configuration)

    Write-Host 'Running ASP.NET JSON and OpenAPI native union checks...' -ForegroundColor Cyan
    Invoke-DotNet -WorkingDirectory $aspNetDirectory -Arguments @('run', '--project', $aspNetProject, '--configuration', $Configuration)

    Write-Host 'Materializing generated C# for an analyzer-free consumer...' -ForegroundColor Cyan
    Invoke-DotNet -WorkingDirectory $net11Directory -Arguments @(
        'build', $net11Project,
        '--configuration', $Configuration,
        '--no-incremental',
        '-p:EmitCompilerGeneratedFiles=true',
        "-p:CompilerGeneratedFilesOutputPath=$generatedPath"
    )

    $materializedFiles = @(Get-ChildItem -LiteralPath $generatedPath -Recurse -Filter '*.cs' -File)
    if ($materializedFiles.Count -eq 0) {
        throw 'The source generator emitted no materialized C# files.'
    }

    $reflectionPatterns = @('System.Reflection', 'Activator.CreateInstance', 'Assembly.Load', 'Type.GetType')
    foreach ($pattern in $reflectionPatterns) {
        if ($materializedFiles | Select-String -SimpleMatch $pattern) {
            throw "Generated core output contains reflection-restricted API '$pattern'."
        }
    }

    Write-Host 'Building the analyzer-free materialized-source consumer...' -ForegroundColor Cyan
    Invoke-DotNet -WorkingDirectory $materializedDirectory -Arguments @(
        'build', $materializedProject,
        '--configuration', $Configuration,
        "-p:MaterializedSourcesPath=$generatedPath"
    )

    Write-Host 'Publishing and running the trimmed materialized-source consumer...' -ForegroundColor Cyan
    Invoke-DotNet -WorkingDirectory $materializedDirectory -Arguments @(
        'publish', $materializedProject,
        '--configuration', $Configuration,
        '--self-contained', 'true',
        '--output', $trimmedPath,
        '-p:PublishTrimmed=true',
        '-p:ILLinkTreatWarningsAsErrors=true',
        '-p:TrimmerSingleWarn=false',
        "-p:MaterializedSourcesPath=$generatedPath"
    )
    Invoke-PublishedApplication -OutputDirectory $trimmedPath

    if (-not $SkipNativeAot) {
        Write-Host 'Publishing and running the Native AOT materialized-source consumer...' -ForegroundColor Cyan
        Invoke-DotNet -WorkingDirectory $materializedDirectory -Arguments @(
            'publish', $materializedProject,
            '--configuration', $Configuration,
            '--self-contained', 'true',
            '--output', $aotPath,
            '-p:PublishAot=true',
            '-p:IlcTreatWarningsAsErrors=true',
            "-p:MaterializedSourcesPath=$generatedPath"
        )
        Invoke-PublishedApplication -OutputDirectory $aotPath
    }

    Write-Host "Native union interoperability passed with $($materializedFiles.Count) materialized generated files." -ForegroundColor Green
}
finally {
    if (Test-Path -LiteralPath $scratchRoot) {
        Remove-Item -LiteralPath $scratchRoot -Recurse -Force
    }
}
