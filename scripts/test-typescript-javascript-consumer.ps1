[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$consumerRoot = Join-Path $repositoryRoot 'tests\TypeScriptJavaScriptConsumer'
$generatedRoot = Join-Path $consumerRoot 'generated'
$definitionsRoot = Join-Path $repositoryRoot 'examples\materialization\definitions'
$toolProject = Join-Path $repositoryRoot 'src\Incursa.Generators.Tool\Incursa.Generators.Tool.csproj'

dotnet run --project $toolProject -c Release -- generate --input $definitionsRoot --output $generatedRoot --write --backend typescript-javascript
if ($LASTEXITCODE -ne 0) { throw 'TypeScript/JavaScript materialization failed.' }

Push-Location $consumerRoot
try {
    npm ci --ignore-scripts
    if ($LASTEXITCODE -ne 0) { throw 'npm ci failed.' }
    npm run check
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript compilation failed.' }
    npm test
    if ($LASTEXITCODE -ne 0) { throw 'JavaScript runtime consumer failed.' }
}
finally {
    Pop-Location
}
