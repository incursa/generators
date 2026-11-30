<#
.SYNOPSIS
    Builds and runs explicit FluentValidation and Entity Framework Core integrations against a packed generator.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$PackageDirectory,

    [Parameter(Mandatory)]
    [string]$PackageVersion
)

$ErrorActionPreference = 'Stop'
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$resolvedPackageDirectory = [System.IO.Path]::GetFullPath($PackageDirectory)
$sourceProjectDirectory = Join-Path $repoRoot 'tests/Incursa.Generators.OptionalIntegrationsConsumer'
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path ([System.IO.Path]::GetTempPath()) 'incursa-generators-optional-integration-consumer'))
$workingDirectory = [System.IO.Path]::GetFullPath((Join-Path $artifactRoot $PackageVersion))
if (-not $workingDirectory.StartsWith($artifactRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Consumer working directory escaped the artifact root: $workingDirectory"
}

if (Test-Path -LiteralPath $workingDirectory) {
    Remove-Item -LiteralPath $workingDirectory -Recurse -Force
}

New-Item -ItemType Directory -Path $workingDirectory | Out-Null
Copy-Item -Path (Join-Path $sourceProjectDirectory '*') -Destination $workingDirectory -Recurse
$projectPath = Join-Path $workingDirectory 'Incursa.Generators.OptionalIntegrationsConsumer.csproj'
$localPackageCache = Join-Path $workingDirectory '.packages'

dotnet restore $projectPath `
    "-p:RestoreAdditionalProjectSources=$resolvedPackageDirectory" `
    "-p:RestorePackagesPath=$localPackageCache" `
    -p:GeneratorPackageVersion=$PackageVersion
if ($LASTEXITCODE -ne 0) {
    throw "Optional integration consumer restore failed with exit code $LASTEXITCODE."
}

dotnet run --project $projectPath --configuration Release --no-restore -p:GeneratorPackageVersion=$PackageVersion
if ($LASTEXITCODE -ne 0) {
    throw "Optional integration consumer execution failed with exit code $LASTEXITCODE."
}

$outputDirectory = Join-Path $workingDirectory 'bin/Release/net10.0'
$runtimeAssemblies = @(Get-ChildItem -LiteralPath $outputDirectory -Filter '*.dll' | Select-Object -ExpandProperty Name)
foreach ($required in @('FluentValidation.dll', 'Microsoft.EntityFrameworkCore.dll')) {
    if ($required -notin $runtimeAssemblies) {
        throw "Optional integration dependency was not present in runtime closure: $required"
    }
}

if ('Incursa.Generators.dll' -in $runtimeAssemblies) {
    throw 'The build-time generator assembly leaked into the optional integration runtime closure.'
}

Write-Host 'Optional runtime integration package consumer validation passed.' -ForegroundColor Green
