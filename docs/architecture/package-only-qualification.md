# Package-only qualification

Generator v2 release candidates are qualified from packed artifacts in a temporary local feed. The package jobs do not use a project reference or external publishing credentials.

The BCL-only consumer exercises the three core families through the shipped Roslyn adapter:

- a rich catalog with invalid-default semantics, metadata, aliases, historical and authority identities, matching, search, and canonical JSON;
- atomic string, signed integer, Boolean, and GUID storage, including normalization and defined-state behavior;
- a multi-part composite with versioned delimited encoding, escaping, an optional part, parsing, and canonical JSON.

The consumer also compiles representative retained BCL legacy string, GUID, numeric-catalog, string-catalog, and multi-value definitions. DTO/FluentValidation and Entity Framework output are opt-in and run in a separate consumer that declares those runtime packages. The FastId integration remains excluded from public package qualification because no independently restorable public FastId package is part of this repository's release contract.

The local-feed tool test installs `Incursa.Generators.Tool`, materializes the same core-family definitions, and compiles the resulting `.cs` files without a generator or analyzer reference. Source-generated and materialized delivery execute the same semantic assertion source. This is the API-equivalence gate; internal file layout and catalog indexes are not compatibility contracts.

Both consumers treat warnings as errors. They reject generated references to CommunityToolkit Diagnostics, FluentValidation, Entity Framework Core, or FastId in the BCL-only profile and assert that no non-BCL runtime assembly is copied. Package inspection also requires the generator, engine, C# backend, code-fix provider, and their analyzer-host dependencies under `analyzers/dotnet/cs`, requires transitive definition discovery, rejects `lib`, `ref`, and runtime package assets, validates repository URL/commit metadata, and requires a nonempty portable-PDB symbol package for every release package.

Run the focused gates after packing both packages to a local directory:

```powershell
./scripts/test-generator-package-consumer.ps1 -PackageDirectory ./nupkgs -PackageVersion 4.0.0
./scripts/test-optional-integration-package-consumer.ps1 -PackageDirectory ./nupkgs -PackageVersion 4.0.0
./scripts/test-portable-tool-package-consumer.ps1 -PackageDirectory ./nupkgs -PackageVersion 4.0.0
```

The version argument must come from `eng/package-versions.json` in automation; the literal version above is illustrative.
