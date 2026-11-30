[CmdletBinding()]
param(
    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$definitions = Join-Path $repositoryRoot 'examples\materialization\definitions'
$csharpGenerated = Join-Path $repositoryRoot 'examples\materialization\generated'
$javascriptGenerated = Join-Path $repositoryRoot 'tests\CrossBackendConformance\JavaScriptConsumer\generated'
$tool = Join-Path $repositoryRoot 'src\Incursa.Generators.Tool\Incursa.Generators.Tool.csproj'
$results = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'TestResults\cross-backend-conformance'))
$oracle = Join-Path $repositoryRoot 'examples\cross-backend-conformance\expected-results.json'
$csharpReport = Join-Path $results 'csharp.json'
$javascriptReport = Join-Path $results 'javascript.json'

$expectedResultsRoot = [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot 'TestResults')) + [System.IO.Path]::DirectorySeparatorChar
if (-not $results.StartsWith($expectedResultsRoot, [System.StringComparison]::OrdinalIgnoreCase) -or [System.IO.Path]::GetFileName($results) -ne 'cross-backend-conformance') {
    throw "Refusing to clean unexpected results path '$results'."
}
if (Test-Path -LiteralPath $results) { Remove-Item -LiteralPath $results -Recurse -Force }
New-Item -ItemType Directory -Path $results | Out-Null

dotnet run --project $tool --configuration $Configuration -- generate --input $definitions --output $csharpGenerated --check --backend csharp
if ($LASTEXITCODE -ne 0) { throw 'C# golden artifacts drifted.' }
dotnet run --project $tool --configuration $Configuration -- generate --input $definitions --output $javascriptGenerated --check --backend typescript-javascript
if ($LASTEXITCODE -ne 0) { throw 'TypeScript/JavaScript golden artifacts drifted.' }

dotnet run --project (Join-Path $repositoryRoot 'tests\CrossBackendConformance\CSharpConsumer\CSharpConsumer.csproj') --configuration $Configuration -- $csharpReport
if ($LASTEXITCODE -ne 0) { throw 'C# conformance consumer failed.' }
node (Join-Path $repositoryRoot 'tests\CrossBackendConformance\JavaScriptConsumer\run.mjs') $javascriptReport
if ($LASTEXITCODE -ne 0) { throw 'JavaScript conformance consumer failed.' }
node (Join-Path $repositoryRoot 'tests\CrossBackendConformance\compare.mjs') $oracle $csharpReport $javascriptReport
if ($LASTEXITCODE -ne 0) { throw 'Cross-backend semantic comparison failed.' }
