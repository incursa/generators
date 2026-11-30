# Generator composition, trimming, and Native AOT

Generator v2 has three C# delivery paths with deliberately different composition guarantees.

| Path | Compilation-dependent generator visibility | Support policy |
|---|---|---|
| Standard incremental source generation | A generator's normal output is available to the final compilation but not to another generator's compilation-dependent phase in that same pass. | Stable default for ordinary consumers. |
| Pre-compilation source output | AdditionalFiles-driven source is added before compilation-dependent generator phases, so System.Text.Json and other generators can inspect it. | Experimental .NET 11/Roslyn 5.12 spike only; not shipped in the production package. |
| Deterministic materialized `.cs` | Generated types are ordinary input source before every generator runs. | Stable escape hatch for framework generators, design-time tools, trimming, and Native AOT. |

Canonical identities and validation semantics are identical across delivery paths. Internal indexes and compiler phase order are not persistence contracts.

## Standard phase boundary

Roslyn builds the compilation-dependent input before normal `RegisterSourceOutput` results are added. Generator output is therefore valid user source but cannot be assumed visible to System.Text.Json, EF tooling, OpenAPI tooling, or another generator during that same pass. Generator v2 does not infer generator ordering and does not retry or use process-global coordination.

When downstream tooling needs a complete semantic model, materialize the definitions first and compile the checked or ephemeral `.cs` output. `incursa-appdefs generate --write` and `--check` are deterministic and use the same backend as the Roslyn adapter.

## Experimental pre-compilation spike

Roslyn's [`RegisterPreCompilationSourceOutput`](https://github.com/dotnet/roslyn/blob/main/docs/features/incremental-generators.cookbook.md#pre-compilation-source-generation) runs before the compilation-dependent phase. It accepts only non-compilation providers and uses `PreCompilationSourceProductionContext`, which can add source and observe cancellation but cannot report diagnostics. Combining `CompilationProvider` or `SyntaxProvider` into this early phase is invalid.

`tests/Composition` is pinned to .NET SDK 11.0.100 and checks the compiler file version is at least Roslyn 5.12. It proves:

- an AdditionalFiles-driven type is visible through `CompilationProvider`;
- a normal output from another generator is not visible in that phase;
- the System.Text.Json source generator produces usable metadata for the pre-compilation type;
- command-line and design-time MSBuild builds succeed;
- clean and no-op builds stay within explicit budgets.

The experimental generator targets the compiler-host runtime and suppresses only `RSEXPERIMENTAL007` in its isolated test project. The production `Incursa.Generators` package continues to compile against its stable Roslyn baseline and does not reflection-call or conditionally bind the experimental API. Older hosts therefore remain supported, and pre-compilation is not the sole delivery path.

IDE validation is represented by a `DesignTimeBuild=true` MSBuild compilation on both hosted operating systems. Interactive completion timing remains observational because CI cannot automate a full Visual Studio editor session. A future production opt-in requires a stable Roslyn API, package compatibility evidence for every supported compiler host, and an explicit diagnostics channel.

## Framework composition

- System.Text.Json uses source-generated `JsonSerializerContext` metadata in the composition and materialized Native AOT fixtures.
- ASP.NET Core JSON and .NET 11 OpenAPI consume generated values in `tests/UnionInterop/AspNetOpenApi` and verify canonical payloads plus the emitted `anyOf` contract.
- Entity Framework Core and FluentValidation remain explicit optional integrations, qualified by the package-only optional-integration consumer. Tools that inspect symbols before their own generation phase must use materialized source.

Framework-specific reflection contracts do not enter the language-neutral schema or IR.

## Trimming and Native AOT

The materialized consumer contains no analyzer or generator runtime reference. It enables the trim and AOT analyzers, uses System.Text.Json source metadata, and treats linker and native compiler warnings as errors. Hosted Windows and Linux jobs publish and execute both a self-contained trimmed binary and a Native AOT binary.

The generated core uses direct tables, parsing code, and explicit converters. It performs no runtime assembly scanning, dynamic registration, expression compilation, or reflection-based construction. Any future integration that needs reflection must live behind a capability or companion package and carry appropriate trimming annotations plus a dedicated package fixture.
