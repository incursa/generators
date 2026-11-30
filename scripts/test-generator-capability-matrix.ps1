<#
.SYNOPSIS
    Compile generated-code consumers for every supported Generator v2 C# row.
#>

[CmdletBinding()]
param(
    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$net10Project = Join-Path $repoRoot 'tests/CapabilityMatrix/Net10/Incursa.Generators.CapabilityMatrix.Net10.csproj'
$net11Directory = Join-Path $repoRoot 'tests/CapabilityMatrix/Net11'
$net11Project = Join-Path $net11Directory 'Incursa.Generators.CapabilityMatrix.Net11.csproj'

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

Write-Host 'Compiling Generator v2 .NET 10 / C# 14 capability fixture...' -ForegroundColor Cyan
Invoke-DotNet -WorkingDirectory $repoRoot -Arguments @('restore', $net10Project)
Invoke-DotNet -WorkingDirectory $repoRoot -Arguments @('build', $net10Project, '--configuration', $Configuration, '--no-restore')

Write-Host 'Compiling Generator v2 .NET 11 / C# 15 capability fixture...' -ForegroundColor Cyan
Invoke-DotNet -WorkingDirectory $net11Directory -Arguments @('restore', $net11Project)
Invoke-DotNet -WorkingDirectory $net11Directory -Arguments @('build', $net11Project, '--configuration', $Configuration, '--no-restore')

Write-Host 'Generator v2 capability matrix compiled successfully.' -ForegroundColor Green
