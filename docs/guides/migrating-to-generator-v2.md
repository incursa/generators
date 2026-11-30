# Migrating to Generator v2 (4.0.0)

Generator v2 is the first release-qualified language-neutral definition compiler in this repository. `Incursa.Generators` and `Incursa.Generators.Tool` advance together to `4.0.0` because the already-published `3.0.0` packages are immutable and predate the completed v2 implementation. This is an intentional major release; it does not reinterpret an existing definition in place.

Canonical serialized identities remain persistence contracts unless a definition owner deliberately changes them. Package versions, emitted file names, catalog indexes, generated layout, and backend object identities are not persistence contracts.

## Before upgrading

1. Inventory every discovered generator definition and its persisted values.
2. Pin the existing package version and regenerate or retain a representative output/API baseline.
3. Decide which definitions remain on a retained legacy profile and which move to portable v2.
4. Run the migration command into a new file; never rename a legacy file and assume it became v2.
5. Review every reported manual step, especially default behavior, custom partial hooks, runtime integrations, and canonical identities.
6. Test the `4.0.0` packages from a local feed before changing a production restore.

## Intentional breaking changes

### Package and platform contract

- `4.0.0` is the v2 release line. The historical `3.0.0` packages remain immutable and cannot contain the subsequently completed v2 work.
- The minimum compiler host for the Roslyn package is the .NET 10 SDK / Roslyn 5.0. Supported v2 consumer rows are .NET 10 with C# 14 and .NET 11 with C# 15. Older targets are not inferred from the analyzer assembly's `netstandard2.0` host target.
- Package versions are ordinary semantic versions. Calendar/date versions are rejected by release validation.
- The generator package is analyzer-only: it has no `lib`, `ref`, or runtime assets. Its engine, C# backend, code-fix provider, and required analyzer-host dependencies ship under `analyzers/dotnet/cs`.
- Both packages now produce portable symbol packages and carry repository URL/commit source metadata.

### Portable definitions and discovery

- Portable v2 JSON is versioned with `schemaVersion: "2.0"` and an explicit `family`: `catalog`, `atomic`, or `composite`.
- File suffixes are part of discovery: `.catalog.json`, `.atomic.json`, and `.composite.json`. Legacy unversioned files keep their legacy parsers; they are never silently interpreted as v2.
- Unsupported historical `*.fast.json` and `*_generate.xml` AdditionalFiles discovery is removed. Migrate `*.fast.json` to an explicit legacy `*.fastid.json` profile or a v2 atomic definition. XML app definitions use `Incursa.Generators.Tool` explicitly.
- Canonical portable JSON and semantic IR contain no C# namespaces, attributes, CLR/Roslyn types, arbitrary code expressions, or target-language templates. Backend naming is derived during lowering.
- YAML and runtime schema/catalog downloads are not supported.

### Catalog behavior

- New catalogs use canonical identities and static catalog metadata. Metadata is not copied into each value instance; compact C# catalog values remain four bytes in the qualified profile.
- Invalid-default behavior is explicit. In the invalid-default profile, `default(T)` is undefined, does not alias the first member, is excluded from `AllValues`, and fails value/metadata/JSON access deterministically.
- A declared member named `None` is an ordinary valid member and remains distinct from an invalid default.
- Duplicate canonical identities are rejected according to the configured ordinal comparer. Case-sensitive versus ordinal-ignore-case parsing and optional surrounding trim are explicit.
- Aliases, search terms, historical identities, and authority identities have separate roles. Parsing never promotes search-only or historical text to canonical output, and ambiguity is diagnosed rather than resolved by declaration order.
- Number-backed legacy defects are corrected in v2: undeclared values are not accepted through first/default lookup, integral JSON is not routed through `double`, and default values do not accidentally alias the first member.

### Atomic and composite behavior

- Atomic values use the bounded portable primitive vocabulary. Validation runs after normalization; `Create`/`Parse` throw for invalid user input and `TryCreate`/`TryParse` return failure plus the configured invalid/default result.
- Numeric behavior is capability-selected. Overflow, rounding, fidelity, arithmetic, generic math, and transforms are never inherited implicitly from a backend storage type.
- Composite values define typed logical parts and one canonical persisted representation. Delimiter, escaping, optional-part, order, normalization, length, JSON representation, and encoding version are explicit; legacy multi-value custom CLR types, code expressions, aliases, regexes, or null-marker behavior require manual review.
- Canonical string output is the cross-backend persistence identity. Internal representation can differ between C# and TypeScript/JavaScript.

### Runtime and generated API dependencies

- Core catalog, atomic, and composite output is BCL/runtime-only for its supported target profile. Generated parsing no longer requires `CommunityToolkit.Diagnostics`.
- Entity Framework Core converter output is disabled unless `IncursaGenerateValueConverters=true` and a compatible EF Core reference is available.
- Legacy DTO/entity FluentValidation output is disabled unless `IncursaEnableFluentValidationIntegration=true` and FluentValidation is available.
- Legacy FastId output is disabled unless `IncursaEnableFastIdIntegration=true` and its runtime is available. Prefer a portable integer atomic value for new work.
- Missing integration authorization reports `BG008`; an authorized but unavailable dependency reports `BG009`. A missing dependency no longer produces source that fails later in compilation.
- Mutable process-global generator configuration is removed. MSBuild/analyzer options are immutable inputs to the current compilation.
- Modern span parsing/formatting is emitted only when the consumer's language and runtime symbols support it. C# 15 native unions remain consumer-owned; Generator v2 does not ship a competing union runtime.

### Diagnostics, analyzers, and delivery

- Generator diagnostics `BG001`–`BG009` and usage diagnostics `IGV1001`–`IGV1006` are released in `4.0.0`. `IGV1005` is an error; other default severities are recorded in `AnalyzerReleases.Shipped.md` and can be configured through `.editorconfig`.
- Code fixes cover semantics-preserving catalog switch, missing-`partial`, and simple v1 parse-call migrations. They do not rewrite persistence identities or behavior-bearing custom code.
- C# incremental generation and deterministic `.cs` materialization share the same semantic frontend and emitter. Materialized output includes an ownership/provenance header and manifest; `--check` fails on drift.
- The TypeScript/JavaScript backend emits dependency-free ES2022 `.g.mjs` plus NodeNext `.g.d.mts`. Wide integers use `bigint`; exact decimals/rationals use canonical strings rather than lossy JavaScript numbers.
- Capability negotiation is strict. A backend reports a source-located error when it cannot implement requested semantics; it does not silently omit behavior.

## Deterministic migration commands

Validate and explain a portable definition:

```powershell
incursa-appdefs validate --input definitions/example.atomic.json
incursa-appdefs explain --input definitions/example.atomic.json
```

Migrate one supported legacy definition to a new file:

```powershell
incursa-appdefs migrate --input definitions/legacy.string.json --output definitions/value.atomic.json
```

The bounded migrator handles supported string/number catalogs, simple string/GUID atomic values, and simple positional multi-values. It refuses custom code, unsupported CLR types, handwritten property processing, regex behavior it cannot preserve, ambiguous null/optional rules, and other behavior-bearing input. Resolve those cases manually from the diagnostics; do not use `--force` to claim semantic equivalence.

Materialize and then check deterministic output:

```powershell
incursa-appdefs generate --input definitions --output Generated --backend csharp --write
incursa-appdefs generate --input definitions --output Generated --backend csharp --check
```

Use `--backend typescript-javascript` for ES2022/NodeNext artifacts. Commit the generated files and `.incursa-generation.manifest.json` when materialized source is the chosen delivery mode.

## Local release-candidate qualification

Build packages into a local feed; these commands never publish:

```powershell
./eng/Test-PackageVersions.ps1
dotnet restore Incursa.Generators.slnx
dotnet build Incursa.Generators.slnx --configuration Release --no-restore
./eng/Pack-Packages.ps1 -ReleaseGroup all -Configuration Release -OutputPath ./nupkgs -NoBuild -NoRestore
./eng/Test-PackageArtifacts.ps1 -PackagePath ./nupkgs -ReleaseGroup all
./eng/Test-ReleaseQualification.ps1

$manifest = Get-Content ./eng/package-versions.json -Raw | ConvertFrom-Json
$generatorVersion = [string]($manifest.packages | Where-Object packageId -EQ 'Incursa.Generators').version
$toolVersion = [string]($manifest.packages | Where-Object packageId -EQ 'Incursa.Generators.Tool').version
./scripts/test-generator-package-consumer.ps1 -PackageDirectory ./nupkgs -PackageVersion $generatorVersion
./scripts/test-optional-integration-package-consumer.ps1 -PackageDirectory ./nupkgs -PackageVersion $generatorVersion
./scripts/test-portable-tool-package-consumer.ps1 -PackageDirectory ./nupkgs -PackageVersion $toolVersion
```

The source-generated and materialized consumers execute the same semantic assertions. That is the generated public-API/delivery-equivalence gate. Package inspection also verifies exact package identities, semantic versions, repository source metadata, embedded package assets, symbol packages, analyzer dependency placement, and the absence of generator runtime assets.

Publication remains a separate owner-authorized action through the protected NuGet.org trusted-publishing environment. Qualification does not publish, tag, unlist, or modify a downstream repository.
