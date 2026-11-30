# Generator v2 adjacent product boundaries

Generator v2 is a language-neutral definition compiler for three semantic families: rich closed catalogs, atomic strongly typed values, and composite encoded values. This review classifies adjacent generator categories so that useful integration does not turn the product into a collection of unrelated C# boilerplate generators.

The classification is architectural, not a claim that the existing repository already implements every retained capability. Existing legacy surfaces remain unchanged until their own compatibility or retirement task is approved.

## Decision rules

A feature belongs in the core semantic model only when all of these are true:

1. It changes language-neutral validity, normalization, canonical identity, or composition semantics.
2. The same intent can be represented without CLR types, Roslyn symbols, source-language templates, or arbitrary code expressions.
3. At least two backends can implement meaningfully equivalent behavior, or the definition explicitly negotiates a backend capability without changing core meaning.
4. The behavior cannot be supplied more safely by the target platform or an established library at the application boundary.

Backend integrations may lower core intent into target-language APIs. They do not move framework attributes, serializer contracts, or package-specific configuration into the canonical schema or IR.

## Category decisions

| Category | Outcome | Generator v2 ownership | External or platform boundary |
| --- | --- | --- | --- |
| Ordinary enum helpers | **Existing-library integration** | None for ordinary CLR enum reflection acceleration. A definition enters the rich-catalog family only when it needs canonical external identities, metadata, aliases, invalid-default semantics, or cross-backend catalog behavior. | Use BCL `Enum` APIs, [NetEscapades.EnumGenerators](https://github.com/andrewlock/NetEscapades.EnumGenerators), or [Enums.NET](https://github.com/TylerBrinkley/Enums.NET) for ordinary enums. Generator v2 will not duplicate fast `ToString`, `GetValues`, or reflection-helper packages. |
| Flags and sets | **Separately versioned portable contract** | Ordinary rich catalogs are scalar and never infer bitwise behavior from integral storage. A future set/flags contract must declare atomic flags, permitted composites, canonical serialization, unknown-bit policy, ordering, and matching behavior explicitly. | C# lowering may use `[Flags]` and bitwise operators only after that portable contract exists. Ordinary enum `HasFlag` acceleration remains with the BCL or enum-helper libraries. Generator v2 will not create a general collection or immutable-set library. |
| Discriminated unions | **Optional backend/integration** | The IR may express that generated values participate in a result or choice shape only where another core semantic task requires it. It does not define an Incursa union syntax, storage model, or runtime. | .NET 11/C# 15 native unions and closed hierarchies are the primary C# path. Older consumers may choose an established library such as [OneOf](https://github.com/mcintyre321/OneOf) in application code. The prior [native-union decision](native-union-interoperability.md) is authoritative. |
| Constrained primitive values | **Core capability** | Atomic values own primitive storage selection, normalization, validation constraints, construction/parsing outcomes, canonical formatting, equality, ordering, and deliberately selected conversions/operators. Min/max and comparable constraints are semantic when they determine whether one persisted value is valid. | C# lowering can use symbol-gated generic math interfaces. [Vogen](https://github.com/SteveDunn/Vogen) and [StronglyTypedId](https://github.com/andrewlock/StronglyTypedId) remain valid alternatives for consumers that need C#-only value objects or IDs instead of language-neutral definitions. |
| General ranges and interval algebra | **Out of scope** | A composite value may contain lower/upper parts when its definition specifies canonical encoding and validation. Generator v2 does not own a reusable interval collection, overlap algebra, scheduling model, unit-aware quantity, or numeric-analysis framework. | Use target-language libraries or domain repositories. A new range feature requires a persisted composite-value use case that cannot be represented with existing part validation. |
| DTO generation | **Deferred watch item** for the legacy surface; **out of scope** for new v2 core design | The three v2 families do not include arbitrary object graphs, transport models, entities, validation frameworks, or mutable view models. Existing DTO/entity generation is frozen to compatibility and retirement decisions; this task does not remove it. | Application DTOs remain handwritten, serializer-generated, or owned by a deliberately selected framework. No v2 schema growth is justified merely to reproduce C# class boilerplate. |
| Object mapping | **Existing-library integration** | None. Mapping between arbitrary application object graphs is not definition compilation and has no language-neutral canonical identity. | Use explicit application mappings or an established mapper such as [Mapperly](https://mapperly.riok.app/docs/intro/), whose generated mappings are inspectable, trimming-safe, and Native-AOT-friendly. Generator v2 will not compete with mapping libraries. |
| Serialization contracts | **Core intent plus optional backend/integration** | The IR owns canonical persisted identity, field/part order, aliases versus canonical values, null/default policy, and versioning intent. | A backend owns framework-specific converters and attributes. The C# adapter may emit BCL `System.Text.Json` integration when negotiated; Native AOT profiles use [source-generated JSON metadata](https://learn.microsoft.com/dotnet/standard/serialization/system-text-json/source-generation). Other serializers require companion integrations with package-only tests. |
| General type-shape metadata | **Deferred watch item** | The IR is not a general reflection or object-shape system. It exposes only the semantic shape required by the three core families and backend capability negotiation. | [PolyType](https://github.com/eiriktsarpalis/PolyType) demonstrates AOT-capable generic type shapes, but Generator v2 will not adopt its model or package dependency without two concrete integrations that need one shared abstraction and cannot consume the semantic IR directly. |
| Diagnostics | **Core capability** | Stable diagnostic identities, precise external-definition locations, semantic validation errors, capability failures, and migration diagnostics are part of the compiler contract. | Every backend maps core diagnostics to its host. Diagnostic meaning remains backend-neutral even when a Roslyn adapter supplies C# locations. |
| Analyzers and code fixes | **Optional backend/integration** | Core IR may expose facts needed to detect invalid-default use, unsafe conversions, incomplete matches, or obsolete definition forms. | Roslyn analyzers and safe, deterministic code fixes belong in a C# companion surface. They follow the [Roslyn analyzer/code-fix model](https://learn.microsoft.com/dotnet/csharp/roslyn-sdk/tutorials/how-to-write-csharp-analyzer-code-fix), ship release tracking, and must never be required to make generated runtime behavior correct. General style analysis remains out of scope. |

## Overlap map

The boundaries reduce apparent overlap to the three semantic families:

- **Rich catalogs** own closed membership, named values, canonical identities, catalog metadata, aliases, matching, and optionally flag/set validity.
- **Atomic values** own one primitive value plus normalization, validation, creation, parsing, formatting, and selected operations. Strongly typed IDs are a profile of this family, not a fourth family.
- **Composite values** own multiple typed logical parts and one canonical encoded representation. A bounded pair is a composite only when its encoding and validation are part of persistence; it is not a general range library.

DTO graphs, object mapping, general reflection shapes, application result types, units, and reference catalogs do not become new core families.

## Domain ownership exclusions

Generator v2 may compile a generic definition that a domain repository supplies. It must not own or ship the domain facts themselves.

The following belong in `incursa/reference-data` or a downstream domain/runtime repository:

- ISO 4217 currencies and minor-unit facts;
- UCUM, QUDT, scientific units, dimensions, and conversion factors;
- UN/CEFACT, construction, ERP, tax, geography, or industry catalogs;
- Money, ExchangeRate, measurement arithmetic, or runtime conversion services; and
- domain-specific validation rules whose source of truth is an external standard or business policy.

Checked-in custom catalog members remain definition data supplied by the owning domain package. Their canonical strings are persistence identities; generator indexes and target-language layouts are not.

## Demand gate for new implementation tasks

This review creates no new implementation tasks. A proposal for an adjacent category must provide all of the following before entering the backlog:

1. Two concrete consumer scenarios, including at least one outside the proposing repository.
2. A statement of the language-neutral semantic gap in the existing catalog, atomic, or composite families.
3. Persistence and migration consequences, including canonical identity and default-value behavior.
4. A backend-capability analysis for C# and at least one additional backend.
5. Evidence that the BCL or an established library cannot satisfy the need at the application/integration boundary.
6. Package, trimming, Native AOT, deterministic materialization, diagnostics, and performance qualification plans.
7. An explicit owner and a bounded compatibility policy.

Without that evidence, the outcome remains existing-library integration, deferred watch item, or out of scope.

## Platform direction considered

- C# enums and `[Flags]` already provide the target-language bit-field representation: [C# enumeration types](https://learn.microsoft.com/dotnet/csharp/fundamentals/types/enums).
- .NET generic math supplies symbol-gated numeric interfaces rather than a reason to emit every operator: [Generic math](https://learn.microsoft.com/dotnet/standard/generics/math).
- .NET 11 provides native unions and union-aware JSON, covered by the repository's native-union decision.
- `System.Text.Json` source generation is the BCL path for reflection-free serialization and Native AOT.
- Roslyn provides analyzer and code-fix hosting; Generator v2 owns only semantic misuse and migrations for its generated contracts.
