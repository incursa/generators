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
Write-Host "Portable tool package consumer passed offline local install, write, and check with $($sources.Count) generated sources."
