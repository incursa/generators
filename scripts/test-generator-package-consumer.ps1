<#
.SYNOPSIS
    Builds and runs the BCL-only string-backed enum consumer against a packed generator.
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
$packagePath = Join-Path $resolvedPackageDirectory "Incursa.Generators.$PackageVersion.nupkg"
if (-not (Test-Path -LiteralPath $packagePath)) {
    throw "Generator package not found: $packagePath"
}

$packageArchive = [System.IO.Compression.ZipFile]::OpenRead($packagePath)
try {
    $nuspecEntries = @($packageArchive.Entries | Where-Object { $_.FullName.EndsWith('.nuspec', [System.StringComparison]::OrdinalIgnoreCase) })
    if ($nuspecEntries.Count -ne 1) {
        throw "Expected exactly one nuspec in the generator package; found $($nuspecEntries.Count)."
    }

    $nuspecEntry = $nuspecEntries[0]
    $nuspecReader = [System.IO.StreamReader]::new($nuspecEntry.Open())
    try {
        $nuspec = $nuspecReader.ReadToEnd()
    }
    finally {
        $nuspecReader.Dispose()
    }

    if ($nuspec.Contains('CommunityToolkit.Diagnostics', [System.StringComparison]::OrdinalIgnoreCase) -or
        $nuspec.Contains('FluentValidation', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw 'The generator package still declares CommunityToolkit.Diagnostics or FluentValidation.'
    }

    $requiredAnalyzerEntries = @(
        'analyzers/dotnet/cs/Incursa.Generators.dll',
        'analyzers/dotnet/cs/Incursa.Generators.Engine.dll',
        'analyzers/dotnet/cs/Incursa.Generators.CSharp.dll',
        'analyzers/dotnet/cs/Incursa.Generators.CodeFixes.dll',
        'analyzers/dotnet/cs/System.IO.Pipelines.dll',
        'analyzers/dotnet/cs/System.Text.Json.dll'
    )
    foreach ($requiredEntry in $requiredAnalyzerEntries) {
        $entry = $packageArchive.Entries |
            Where-Object { $_.FullName.Equals($requiredEntry, [System.StringComparison]::OrdinalIgnoreCase) } |
            Select-Object -First 1
        if ($null -eq $entry -or $entry.Length -eq 0) {
            throw "The generator package is missing required analyzer-host content: $requiredEntry"
        }
    }

    $runtimeEntries = @($packageArchive.Entries | Where-Object {
        $_.FullName.StartsWith('lib/', [System.StringComparison]::OrdinalIgnoreCase) -or
        $_.FullName.StartsWith('ref/', [System.StringComparison]::OrdinalIgnoreCase) -or
        $_.FullName.StartsWith('runtime/', [System.StringComparison]::OrdinalIgnoreCase) -or
        $_.FullName.StartsWith('runtimes/', [System.StringComparison]::OrdinalIgnoreCase)
    })
    if ($runtimeEntries.Count -ne 0) {
        throw "The analyzer-only generator package unexpectedly contains runtime assets: $(($runtimeEntries.FullName | Sort-Object) -join ', ')"
    }

    $propsEntry = $packageArchive.Entries |
        Where-Object { $_.FullName.Equals('buildTransitive/Incursa.Generators.props', [System.StringComparison]::OrdinalIgnoreCase) } |
        Select-Object -First 1
    if ($null -eq $propsEntry) {
        throw 'The generator package does not contain its transitive AdditionalFiles discovery props.'
    }

    $propsReader = [System.IO.StreamReader]::new($propsEntry.Open())
    try {
        $props = $propsReader.ReadToEnd()
    }
    finally {
        $propsReader.Dispose()
    }

    $discoveredDefinitionSuffixes = @(
        '*.enum.json', '*.string_enum.json', '*.number_enum.json',
        '*.guid.json', '*.string.json', '*.fastid.json',
        '*.multi.json', '*.dto.json', '*.entity.json',
        '*.catalog.json', '*.atomic.json', '*.composite.json'
    )
    foreach ($suffix in $discoveredDefinitionSuffixes) {
        if (-not $props.Contains($suffix, [System.StringComparison]::Ordinal)) {
            throw "The generator package does not discover Generator v2 '$suffix' inputs."
        }
    }

    [xml]$propsXml = $props
    $registeredDefinitionPatterns = @($propsXml.Project.ItemGroup.AdditionalFiles | ForEach-Object { $_.Include } | Sort-Object)
    $expectedDefinitionPatterns = @($discoveredDefinitionSuffixes | ForEach-Object { '$(ProjectDir)**\' + $_ } | Sort-Object)
    $registrationDifference = @(Compare-Object -ReferenceObject $expectedDefinitionPatterns -DifferenceObject $registeredDefinitionPatterns)
    if ($registrationDifference.Count -ne 0) {
        throw "The packaged AdditionalFiles inventory differs from the supported definition inventory: $(($registrationDifference | ForEach-Object { \"$($_.SideIndicator) $($_.InputObject)\" }) -join ', ')"
    }

    foreach ($unsupportedSuffix in @('*.fast.json', '_generate.xml')) {
        if ($props.Contains($unsupportedSuffix, [System.StringComparison]::Ordinal)) {
            throw "The generator package still auto-registers unsupported input '$unsupportedSuffix'."
        }
    }

    foreach ($propertyName in @('IncursaGenerateValueConverters', 'IncursaEnableFastIdIntegration', 'IncursaEnableFluentValidationIntegration')) {
        if (-not $props.Contains("CompilerVisibleProperty Include=`"$propertyName`"", [System.StringComparison]::Ordinal)) {
            throw "The generator package does not expose $propertyName to Roslyn."
        }
    }
}
finally {
    $packageArchive.Dispose()
}

$sourceProjectDirectory = Join-Path $repoRoot 'tests/Incursa.Generators.PackageOnlyConsumer'
$artifactRoot = [System.IO.Path]::GetFullPath((Join-Path ([System.IO.Path]::GetTempPath()) 'incursa-generators-package-consumer'))
$workingDirectory = [System.IO.Path]::GetFullPath((Join-Path $artifactRoot $PackageVersion))
if (-not $workingDirectory.StartsWith($artifactRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Consumer working directory escaped the artifact root: $workingDirectory"
}

if (Test-Path -LiteralPath $workingDirectory) {
    Remove-Item -LiteralPath $workingDirectory -Recurse -Force
}

New-Item -ItemType Directory -Path $workingDirectory | Out-Null
Get-ChildItem -LiteralPath $sourceProjectDirectory -File |
    Where-Object { $_.Extension -in @('.cs', '.json', '.csproj') } |
    Copy-Item -Destination $workingDirectory
$projectPath = Join-Path $workingDirectory 'Incursa.Generators.PackageOnlyConsumer.csproj'
$localPackageCache = Join-Path $workingDirectory '.packages'

dotnet restore $projectPath `
    "-p:RestoreSources=$resolvedPackageDirectory" `
    "-p:RestorePackagesPath=$localPackageCache" `
    -p:GeneratorPackageVersion=$PackageVersion
if ($LASTEXITCODE -ne 0) {
    throw "Package-only consumer restore failed with exit code $LASTEXITCODE."
}

$invalidOptionOutput = dotnet build $projectPath --configuration Release --no-restore `
    -p:GeneratorPackageVersion=$PackageVersion `
    -p:IncursaGenerateValueConverters=invalid 2>&1 | Out-String
if ($LASTEXITCODE -eq 0) {
    throw 'Package-only consumer unexpectedly accepted an invalid IncursaGenerateValueConverters value.'
}

if (-not $invalidOptionOutput.Contains('BG007', [System.StringComparison]::Ordinal)) {
    throw "Package-only consumer did not report BG007 for an invalid generator option.`n$invalidOptionOutput"
}

$analyzerBuildOutput = dotnet build $projectPath --configuration Release --no-restore `
    -p:GeneratorPackageVersion=$PackageVersion `
    -p:EnableAnalyzerProbe=true `
    -p:TreatWarningsAsErrors=false 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) {
    throw "Package-only analyzer-probe build failed with exit code $LASTEXITCODE.`n$analyzerBuildOutput"
}
if (-not $analyzerBuildOutput.Contains('IGV1001', [System.StringComparison]::Ordinal)) {
    throw "Package-only consumer did not run the Generator v2 usage analyzer.`n$analyzerBuildOutput"
}

$consumerBuildOutput = dotnet build $projectPath --configuration Release --no-restore -p:GeneratorPackageVersion=$PackageVersion 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) {
    throw "Warning-as-error package-only consumer build failed with exit code $LASTEXITCODE.`n$consumerBuildOutput"
}

dotnet run --project $projectPath --configuration Release --no-build --no-restore -p:GeneratorPackageVersion=$PackageVersion
if ($LASTEXITCODE -ne 0) {
    throw "Package-only consumer execution failed with exit code $LASTEXITCODE."
}

$generatedRoot = Join-Path $workingDirectory 'obj'
$forbiddenGeneratedReferences = @('CommunityToolkit.Diagnostics', 'FluentValidation', 'Microsoft.EntityFrameworkCore', 'Incursa.FastId')
foreach ($forbiddenReference in $forbiddenGeneratedReferences) {
    if (Get-ChildItem -Path $generatedRoot -Recurse -Filter '*.g.cs' | Select-String -SimpleMatch $forbiddenReference) {
        throw "BCL-core generated package-consumer source referenced optional runtime '$forbiddenReference'."
    }
}

$consumerOutputDirectory = Join-Path $workingDirectory 'bin/Release/net10.0'
$unexpectedRuntimeAssemblies = Get-ChildItem -LiteralPath $consumerOutputDirectory -Filter '*.dll' |
    Where-Object { -not [string]::Equals($_.Name, 'Incursa.Generators.PackageOnlyConsumer.dll', [System.StringComparison]::OrdinalIgnoreCase) }
if ($unexpectedRuntimeAssemblies) {
    $unexpectedNames = ($unexpectedRuntimeAssemblies.Name | Sort-Object) -join ', '
    throw "Package-only consumer copied non-BCL runtime assemblies: $unexpectedNames"
}

Write-Host 'Package-only generator consumer validation passed.' -ForegroundColor Green
