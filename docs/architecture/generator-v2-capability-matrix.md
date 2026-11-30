# Generator v2 C# capability matrix

Generator v2 separates three independent inputs:

1. The SDK and Roslyn host that loads and runs the generator.
2. The consumer compilation's target framework reference assemblies.
3. The consumer compilation's effective C# language version.

The generator must inspect symbols and language capabilities from the compilation. A target-framework moniker is build metadata, not proof that a particular interface or integration is available.

## Supported rows

| Profile | Compiler host | Consumer target | Language | Contract |
| --- | --- | --- | --- | --- |
| Baseline | .NET 10 SDK, Roslyn 5.0 or newer | `net10.0` | C# 14 | Required v2 baseline. BCL-only core output, ordinary parsing/formatting, span and UTF-8 interfaces when their symbols are present, and generic math only when selected by the semantic profile. |
| Modern | .NET 11 SDK / compatible Visual Studio 2026 | `net11.0` | C# 15 | Baseline plus native unions, closed hierarchies, and .NET 11 union-aware `System.Text.Json` integration when the required language and runtime symbols are present. |

The analyzer assembly remains `netstandard2.0` so supported compiler hosts can load it. That target does not promise that generated v2 source compiles for a `netstandard2.0` consumer.

.NET 8 and .NET 9 reached end of support on November 10, 2026. They are migration inputs, not supported v2 rows. .NET Framework, `netstandard2.0` consumers, and other older targets require a separately named compatibility profile with package-only qualification before support can be claimed. Until such a profile exists, v2 emits a diagnostic for a requested capability it cannot prove instead of guessing from the TFM.

## Capability negotiation

The C# lowering stage receives an immutable capability value derived from the consumer `Compilation` and effective parse options. The initial detector probes these metadata names:

| Capability | Required evidence |
| --- | --- |
| Span formatting | `System.ISpanFormattable` |
| Span parsing | `System.ISpanParsable<TSelf>` |
| UTF-8 formatting | `System.IUtf8SpanFormattable` |
| UTF-8 parsing | `System.IUtf8SpanParsable<TSelf>` |
| Generic math | `System.Numerics.INumber<TSelf>` (or a narrower selected operator interface in later lowering) |
| Native unions | Effective C# 15 or newer plus `System.Runtime.CompilerServices.IUnion` and `UnionAttribute` |
| Closed hierarchies | Effective C# 15 or newer |
| Built-in JSON union support | Native-union capability plus `System.Text.Json.JsonSerializer` |

Backend-neutral definitions and semantic IR never contain these CLR metadata names. They express intent such as `spanFormatting` or `unionParticipation`; the C# backend negotiates whether that intent can be emitted for the current compilation.

## Capability outcomes

Each requested capability has one explicit outcome:

- **Emit:** every required symbol and language feature is available.
- **Omit:** the capability is optional and its absence does not change canonical identity or validation semantics.
- **Companion integration:** a separately referenced package owns the framework-specific surface.
- **Diagnose:** a required capability is unavailable or would change semantics.
- **Migrate:** the definition requests a legacy surface that v2 intentionally replaces.

Generator v2 does not inject framework polyfills into consumer compilations. A compatibility adapter is permitted only as a separately versioned package with a direct migration path to the native capability.

## Feature classification

| Feature | Classification |
| --- | --- |
| Native C# 15 unions and closed hierarchies | Modern-profile language capability; never backported as an Incursa union language or runtime. |
| `ISpanFormattable` / `ISpanParsable<T>` | Opt-in through `formatting.span`; independently symbol-gated by the consumer compilation. |
| `IUtf8SpanFormattable` / `IUtf8SpanParsable<T>` | Same opt-in; independently symbol-gated so older targets never receive uncompilable interfaces. |
| `IUtf8SpanFormattable` / `IUtf8SpanParsable<T>` | Symbol-gated C# backend capability; optional unless a profile requires it. |
| Generic math | Symbol-gated and semantic-profile-gated; no blanket operator emission. |
| `System.Text.Json` union support | .NET 11 integration; separate from canonical scalar serialization intent. |
| Pre-compilation source output | Generator-host capability. `RegisterPreCompilationSourceOutput` remains experimental and requires `RSEXPERIMENTAL007`; it is not part of the baseline pipeline. |

## Verification contract

`scripts/test-generator-capability-matrix.ps1` restores and compiles real source-generator consumers for both supported rows. The .NET 11 fixture additionally places a generated catalog type inside a native C# union. Pull-request and main CI run these fixtures on Windows and Linux. The ordinary solution lanes remain pinned to the minimum .NET 10 SDK so using a newer compiler accidentally cannot raise the package's minimum host.

Official platform references:

- [.NET releases and support](https://learn.microsoft.com/dotnet/core/releases-and-support)
- [What's new in C# 15](https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-15/)
- [Target frameworks in SDK-style projects](https://learn.microsoft.com/dotnet/standard/frameworks/)
- [Generic math](https://learn.microsoft.com/dotnet/standard/generics/math)
- [Serialize union types with System.Text.Json](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/union-types)
- [Roslyn incremental generator cookbook: pre-compilation source generation](https://github.com/dotnet/roslyn/blob/main/docs/features/incremental-generators.cookbook.md#pre-compilation-source-generation)
