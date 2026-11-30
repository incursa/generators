<#
.SYNOPSIS
    Qualifies Generator v2 cross-generator composition boundaries on the .NET 11 compiler host.
#>

[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [int]$MaximumCleanBuildSeconds = 60,
    [int]$MaximumNoOpBuildSeconds = 20
)

$ErrorActionPreference = 'Stop'
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$compositionRoot = Join-Path $repoRoot 'tests/Composition'
$consumerProject = Join-Path $compositionRoot 'Consumer/Incursa.Generators.Composition.Consumer.csproj'
$sdkLine = (& dotnet --list-sdks | Where-Object { $_.StartsWith('11.0.100 ', [System.StringComparison]::Ordinal) } | Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($sdkLine) -or $sdkLine -notmatch '^11\.0\.100 \[(.+)\]$') {
    throw 'The gated composition spike requires the .NET 11.0.100 SDK.'
}
$roslynAssembly = Join-Path $Matches[1] '11.0.100/Roslyn/bincore/Microsoft.CodeAnalysis.dll'

if (-not (Test-Path -LiteralPath $roslynAssembly)) {
    throw "The gated composition spike requires the .NET 11.0.100 SDK and Roslyn assembly: $roslynAssembly"
}

$roslynVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($roslynAssembly).FileVersion
if ([version]$roslynVersion -lt [version]'5.12.0.0') {
    throw "RegisterPreCompilationSourceOutput qualification requires Roslyn 5.12 or newer; found $roslynVersion."
}

Push-Location $compositionRoot
try {
    & dotnet restore $consumerProject
    if ($LASTEXITCODE -ne 0) { throw "Composition restore failed with exit code $LASTEXITCODE." }

    $clean = Measure-Command {
        & dotnet run --project $consumerProject --configuration $Configuration --no-restore
        if ($LASTEXITCODE -ne 0) { throw "Composition execution failed with exit code $LASTEXITCODE." }
    }
    if ($clean.TotalSeconds -gt $MaximumCleanBuildSeconds) {
        throw "Composition clean build exceeded $MaximumCleanBuildSeconds seconds: $($clean.TotalSeconds.ToString('F2'))."
    }

    $noOp = Measure-Command {
        & dotnet build $consumerProject --configuration $Configuration --no-restore --verbosity minimal
        if ($LASTEXITCODE -ne 0) { throw "Composition no-op build failed with exit code $LASTEXITCODE." }
    }
    if ($noOp.TotalSeconds -gt $MaximumNoOpBuildSeconds) {
        throw "Composition no-op build exceeded $MaximumNoOpBuildSeconds seconds: $($noOp.TotalSeconds.ToString('F2'))."
    }

    & dotnet build $consumerProject --configuration $Configuration --no-restore --verbosity minimal -p:DesignTimeBuild=true
    if ($LASTEXITCODE -ne 0) { throw "Composition design-time build failed with exit code $LASTEXITCODE." }

    Write-Host "Generator composition passed with Roslyn $roslynVersion (clean $($clean.TotalSeconds.ToString('F2'))s; no-op $($noOp.TotalSeconds.ToString('F2'))s)." -ForegroundColor Green
}
finally {
    Pop-Location
}
