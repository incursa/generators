[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$PackageDirectory,
    [Parameter(Mandatory = $true)][string]$PackageVersion,
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$packageRoot = (Resolve-Path $PackageDirectory).Path
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts'))
$workRoot = [System.IO.Path]::GetFullPath((Join-Path $artifactRoot 'package-consumers/portable-tool'))
$artifactPrefix = $artifactRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar, [System.IO.Path]::AltDirectorySeparatorChar) + [System.IO.Path]::DirectorySeparatorChar
if (-not $workRoot.StartsWith($artifactPrefix, [System.StringComparison]::OrdinalIgnoreCase)) { throw 'Package-consumer work path escaped the repository artifacts directory.' }
if (Test-Path -LiteralPath $workRoot) { Remove-Item -LiteralPath $workRoot -Recurse -Force }
New-Item -ItemType Directory -Path $workRoot | Out-Null
$toolPath = Join-Path $workRoot 'tools'
$outputPath = Join-Path $workRoot 'generated'
$configPath = Join-Path $workRoot 'NuGet.config'
$escapedSource = [System.Security.SecurityElement]::Escape($packageRoot)
[System.IO.File]::WriteAllText($configPath, "<?xml version=`"1.0`" encoding=`"utf-8`"?><configuration><packageSources><clear/><add key=`"local`" value=`"$escapedSource`" /></packageSources></configuration>")

& dotnet tool install Incursa.Generators.Tool --tool-path $toolPath --version $PackageVersion --configfile $configPath
if ($LASTEXITCODE -ne 0) { throw "Offline local tool installation failed with exit code $LASTEXITCODE." }
$executable = Join-Path $toolPath $(if ($IsWindows) { 'incursa-appdefs.exe' } else { 'incursa-appdefs' })
$inputPath = Join-Path $repoRoot 'examples/materialization/definitions'
& $executable generate --input $inputPath --output $outputPath --write
if ($LASTEXITCODE -ne 0) { throw "Installed tool write failed with exit code $LASTEXITCODE." }
& $executable generate --input $inputPath --output $outputPath --check
if ($LASTEXITCODE -ne 0) { throw "Installed tool check failed with exit code $LASTEXITCODE." }

$sources = @(Get-ChildItem -LiteralPath $outputPath -Filter '*.g.cs' -Recurse -File)
$definitionSuffixes = @('.catalog.json', '.atomic.json', '.composite.json')
$expectedSources = @(Get-ChildItem -LiteralPath $inputPath -File | Where-Object {
    $name = $_.Name
    $definitionSuffixes | Where-Object { $name.EndsWith($_, [System.StringComparison]::OrdinalIgnoreCase) }
}).Count
if ($sources.Count -ne $expectedSources) { throw "Installed tool emitted $($sources.Count) sources; expected $expectedSources from the checked-in definition set." }

$familyDefinitionSource = Join-Path $repoRoot 'tests/Incursa.Generators.PackageOnlyConsumer'
$familyInputPath = Join-Path $workRoot 'family-definitions'
$familyOutputPath = Join-Path $workRoot 'family-generated'
$materializedConsumerSource = Join-Path $repoRoot 'tests/Incursa.Generators.MaterializedPackageConsumer'
$materializedConsumerPath = Join-Path $workRoot 'materialized-consumer'
New-Item -ItemType Directory -Path $familyInputPath, $materializedConsumerPath | Out-Null

Get-ChildItem -LiteralPath $familyDefinitionSource -File |
    Where-Object {
        $_.Name.EndsWith('.catalog.json', [System.StringComparison]::OrdinalIgnoreCase) -or
        $_.Name.EndsWith('.atomic.json', [System.StringComparison]::OrdinalIgnoreCase) -or
        $_.Name.EndsWith('.composite.json', [System.StringComparison]::OrdinalIgnoreCase)
    } |
    Copy-Item -Destination $familyInputPath

& $executable generate --input $familyInputPath --output $familyOutputPath --write
if ($LASTEXITCODE -ne 0) { throw "Installed tool family materialization failed with exit code $LASTEXITCODE." }
& $executable generate --input $familyInputPath --output $familyOutputPath --check
if ($LASTEXITCODE -ne 0) { throw "Installed tool family drift check failed with exit code $LASTEXITCODE." }

Copy-Item -LiteralPath (Join-Path $materializedConsumerSource 'Incursa.Generators.MaterializedPackageConsumer.csproj') -Destination $materializedConsumerPath
Copy-Item -LiteralPath (Join-Path $materializedConsumerSource 'Program.cs') -Destination $materializedConsumerPath
Copy-Item -LiteralPath (Join-Path $familyDefinitionSource 'CoreFamilyAssertions.cs') -Destination $materializedConsumerPath
$materializedProject = Join-Path $materializedConsumerPath 'Incursa.Generators.MaterializedPackageConsumer.csproj'
& dotnet restore $materializedProject --configfile $configPath -p:ImportDirectoryBuildProps=false -p:ImportDirectoryBuildTargets=false
if ($LASTEXITCODE -ne 0) { throw "Materialized package-only consumer restore failed with exit code $LASTEXITCODE." }
& dotnet run --project $materializedProject --configuration $Configuration --no-restore `
    -p:ImportDirectoryBuildProps=false `
    -p:ImportDirectoryBuildTargets=false `
    "-p:MaterializedSourcesPath=$familyOutputPath"
if ($LASTEXITCODE -ne 0) { throw "Materialized package-only consumer failed with exit code $LASTEXITCODE." }

$forbiddenReferences = @('CommunityToolkit.Diagnostics', 'FluentValidation', 'Microsoft.EntityFrameworkCore', 'Incursa.FastId')
foreach ($forbiddenReference in $forbiddenReferences) {
    if (Get-ChildItem -LiteralPath $familyOutputPath -Filter '*.g.cs' -Recurse -File | Select-String -SimpleMatch $forbiddenReference) {
        throw "Materialized BCL-core output referenced optional runtime '$forbiddenReference'."
    }
}

$materializedOutput = Join-Path $materializedConsumerPath "bin/$Configuration/net10.0"
$unexpectedMaterializedAssemblies = Get-ChildItem -LiteralPath $materializedOutput -Filter '*.dll' |
    Where-Object { -not [string]::Equals($_.Name, 'Incursa.Generators.MaterializedPackageConsumer.dll', [System.StringComparison]::OrdinalIgnoreCase) }
if ($unexpectedMaterializedAssemblies) {
    throw "Materialized package-only consumer copied non-BCL runtime assemblies: $(($unexpectedMaterializedAssemblies.Name | Sort-Object) -join ', ')"
}

Write-Host "Portable tool package consumer passed offline install, write/check for $($sources.Count) examples, and source/materialized API-equivalence assertions."
