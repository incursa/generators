# Catalog enum metadata qualification — 2026-11-29

## Scope and provenance

- Repository: `incursa/generators`
- Base: `origin/main` at `8c4a544ac4e989f2b006c4baf6d128d61cf32a62`
- Branch: `users/samuelmcaravey/generator-catalog-enum-metadata`
- SDK: repository-pinned .NET SDK `10.0.103`
- The catalog proof used the local `1.0.0-catalog.4` candidate. The coordinated release decision subsequently assigned the explicitly breaking package version `3.0.0`; no package was published during this qualification.
- The isolated worktree was created directly from the observed `origin/main`. The stale primary checkout was not modified.

## Local verification

All commands ran in Release from the isolated worktree with the repository-pinned SDK.

| Check | Command or lane | Result |
| --- | --- | --- |
| Restore | `dotnet restore Incursa.Generators.slnx --locked-mode` | Passed |
| Release build | `dotnet build Incursa.Generators.slnx --configuration Release --no-restore -p:GeneratePackageOnBuild=false` | Passed, 0 warnings, 0 errors |
| Catalog-focused tests | `dotnet test ... --filter FullyQualifiedName~StringBackedEnumCatalogTests` | 19 passed, 0 failed, 0 skipped |
| Smoke lane | `./scripts/run-smoke-tests.ps1 -Configuration Release` | 9 passed: generator 4, AppDefinitions 5 |
| Blocking lane | `./scripts/run-blocking-tests.ps1 -Configuration Release` | 44 passed: generator 22, AppDefinitions 22 |
| Observational lane | `./scripts/run-observational-tests.ps1 -Configuration Release` | No matching known-issue tests; both projects exited 0 |
| Advisory lane | `./scripts/run-advisory-quality-tests.ps1 -Configuration Release` | 48 passed: AppDefinitions 22, generator 22, extended/performance 4 |
| Package-only consumer | `./scripts/test-generator-package-consumer.ps1 -PackageDirectory ./artifacts/nupkgs -PackageVersion 1.0.0-catalog.4` | Passed restore, compile, execution, generated-source, nuspec, and output-closure checks |
| JSON inputs | PowerShell `ConvertFrom-Json` over both schemas and representative definitions | Passed |
| Patch hygiene | `git diff --check` | Passed |

The repository already had analyzer debt on the base commit. A forced rebuild of the base produced 118 warnings and 0 errors; a forced rebuild of this branch produced 100 warnings and 0 errors. The ordinary restored Release build completed with 0 warnings and 0 errors. The smoke lane's first recompilation surfaced 11 existing warnings in `StringBackedEnumPerformanceTests`; its tests passed, and the following observational and advisory lane builds completed with 0 warnings and 0 errors. None of the new catalog implementation diagnostics are left unresolved. The branch also removes both requested package dependencies and updates SourceLink from 8.0.0 to 10.0.303.

## Package and dependency evidence

The local proof package `Incursa.Generators.1.0.0-catalog.4.nupkg` was not published. Its contents were inspected and include:

- `analyzers/dotnet/cs/Incursa.Generators.dll`
- the analyzer-host copies of `System.Text.Json.dll` and `System.IO.Pipelines.dll`
- `build` and `buildTransitive` props
- documentation, icon, and content stub

The nuspec declares neither `CommunityToolkit.Diagnostics` nor `FluentValidation`. The package-only consumer runs outside the repository so it cannot inherit repository-wide build packages. Its runtime output contains only the consumer assembly; no generator, CommunityToolkit, FluentValidation, or other non-BCL runtime assembly is copied.

DTO/entity generator output continues to expose FluentValidation types as part of that existing opt-in generated API. DTO consumers must reference FluentValidation directly. This preserves that public contract while removing FluentValidation from the generator package dependency graph. String-backed enum output is BCL-only.

## Catalog proof

The `GeneratedCurrencyCode` fixture verifies:

- a four-byte instance with only one integer identity field;
- catalog-backed `string`, `bool`, signed and unsigned integral, `decimal`, and coherent nullable metadata literals;
- invalid `default`, deterministic invalid access failures, and invalid JSON rejection;
- named `None` distinct from invalid `default`;
- USD, JPY, KWD, CLF, BRL, and `incursa:CREDITS` as valid distinct members;
- canonical parsing, formatting, JSON, TypeConverter, metadata, equality, ordering, hashing, and `AllValues` behavior;
- configured ordinal/ordinal-ignore-case and trim behavior;
- JSON and XML definitions, malformed inputs, duplicates, missing/unknown/incompatible metadata, identifier validation, escaping, and deterministic regeneration;
- preservation of the legacy public tuple-based `GeneratorParams` fields and legacy default/storage semantics;
- a 1,000-member metadata-bearing catalog generation and compilation case.

The canonical string is the persistence identity. Internal identity and definition order are explicitly not persistence contracts.

## Hosted verification

Hosted pull-request results are recorded on the draft PR. No merge, release, or publication is part of this qualification.
