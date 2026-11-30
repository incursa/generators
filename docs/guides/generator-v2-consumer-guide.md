# Generator v2 consumer guide

Generator v2 turns a versioned, language-neutral definition into strongly typed values. Start with a portable JSON definition, choose a backend, and then choose whether generated files exist only during a build or are materialized as reviewable source. The definition—not an emitted file, CLR type, or internal index—is the durable contract.

## Choose the right type family

| Need | Choose | Checked-in example |
| --- | --- | --- |
| A closed set of named values with canonical identities, aliases, history, provenance, or static metadata | `catalog` | [`CurrencyLike.catalog.json`](../../examples/v2/CurrencyLike.catalog.json) |
| One validated primitive value with normalization, parsing, factories, conversions, or deliberately selected operators | `atomic` | [`PositiveLength.atomic.json`](../../examples/v2/PositiveLength.atomic.json) |
| Several typed logical parts encoded as one canonical persisted string | `composite` | [`QualifiedCode.composite.json`](../../examples/v2/QualifiedCode.composite.json) |
| A result or choice shape in a .NET 11/C# 15 application | A consumer-owned native C# union containing generated values | [Native union interoperability](../architecture/native-union-interoperability.md) |
| A small language-local type whose behavior is mostly handwritten and has no cross-backend or schema value | Handwritten/native code | No generator definition is necessary. |

Do not use a catalog for values that applications may create at runtime, an atomic value when the persisted representation has independently meaningful parts, or a composite value as a substitute for a domain object with lifecycle and behavior.

## Author a portable definition

Canonical definitions use JSON Schema version 2.0 and one of the suffixes `.catalog.json`, `.atomic.json`, or `.composite.json`. A minimal atomic definition is:

```json
{
  "schemaVersion": "2.0",
  "family": "atomic",
  "id": "example.order-id",
  "storage": "int64"
}
```

Use the complete checked-in examples above for family-specific behavior. They are validated and lowered by CI through both reference backends. The schemas in [`schemas/v2`](../../schemas/v2) define the supported fields.

Portable definitions and semantic IR must not contain C# namespaces, attributes, CLR type names, Roslyn symbols, arbitrary expressions, or target-language templates. The portable `id`, primitive vocabulary, validation rules, normalization, capability profile, and canonical serialized identity are shared by every backend. Backend lowering derives target-language names and representations.

JSON is the canonical frontend. C# partial declarations remain useful for adding application-local helpers to an emitted partial type. A future C# declaration frontend may provide authoring convenience for small definitions, but it is not a second portable format and cannot change the shared semantic contract. See [authoring frontends](../architecture/generator-v2-authoring-frontends.md).

## Select a backend and delivery mode

| Backend / delivery | Use it when | Output and verification |
| --- | --- | --- |
| C# incremental Roslyn generation | The consuming project references `Incursa.Generators` and wants source emitted during compilation | `.g.cs` exists in the compiler pipeline; build diagnostics identify the definition location. |
| C# materialization | Source must be reviewed, committed, consumed without an analyzer, or checked for drift | `incursa-appdefs generate ... --backend csharp --write`; CI repeats the command with `--check`. |
| TypeScript/JavaScript materialization | An ES2022/NodeNext consumer needs the same validated semantics | `incursa-appdefs generate ... --backend typescript-javascript --write`; commit `.g.mjs`, `.g.d.mts`, and the manifest when desired, then use `--check`. |

The C# incremental adapter and C# materializer use the same semantic frontend and C# emitter. Delivery mode therefore does not change public behavior or canonical serialization.

Example materialization commands:

```powershell
incursa-appdefs generate --input definitions --output Generated --backend csharp --write
incursa-appdefs generate --input definitions --output Generated --backend csharp --check

incursa-appdefs generate --input definitions --output generated --backend typescript-javascript --write
incursa-appdefs generate --input definitions --output generated --backend typescript-javascript --check
```

`--write` creates deterministic artifacts and `.incursa-generation.manifest.json`. `--check` performs no writes and fails for missing, edited, stale, unexpected owned, manifest, or selection-scope artifacts. The manifest records semantic and output hashes without timestamps, machine names, or absolute paths. See [materialized C#](../generator-v2-materialization.md) and [TypeScript/JavaScript](../generator-v2-typescript-javascript.md).

## Capability negotiation

Each family has a versioned standard capability profile. A definition can request bounded overrides such as arithmetic, exact numeric fidelity, rounding, or transforms. The semantic pipeline resolves that request before lowering. A backend must implement it faithfully or return a stable, source-located diagnostic; it cannot silently omit or weaken requested behavior.

This matters when representations differ. For example, the TypeScript/JavaScript backend uses `bigint` for wide integers and canonical strings for exact decimals, while a C# backend can use BCL numeric types. Those are backend representations of the same semantic intent, not portable type names. Review [capability profiles](../architecture/generator-v2-capability-profiles.md) and the [C# capability matrix](../architecture/generator-v2-capability-matrix.md) before enabling nonstandard behavior.

## Core output and integrations

The catalog, atomic, and composite core is runtime-light and BCL-only where the target platform permits it. Core contracts cover canonical identity, normalization, validation, parsing, formatting, equality, ordering, and serialization intent.

Framework integrations are explicit:

| Integration | Opt-in | Consumer responsibility |
| --- | --- | --- |
| Entity Framework Core converters | `IncursaGenerateValueConverters=true` | Reference a compatible Entity Framework Core package. |
| Legacy FluentValidation DTO/entity output | `IncursaEnableFluentValidationIntegration=true` | Reference FluentValidation; prefer v2 families for new values. |
| Legacy FastId-backed output | `IncursaEnableFastIdIntegration=true` | Supply the legacy runtime dependency and plan a portable atomic migration. |

Missing authorization or dependencies produce diagnostics instead of generated source that fails later. Optional integrations never redefine a value's identity, equality, or normalization. See [runtime integration boundary](../architecture/runtime-integration-boundary.md).

## Persistence and ReferenceData boundary

Persist the declared canonical scalar identity. Do not persist catalog array positions, internal indexes, generated layout, backend object identity, or emitted file names. Aliases and historical identities may be accepted according to the profile but canonical formatting and serialization always emit the declared identity.

Generator v2 owns generic schemas, parsing, validation, semantic IR, capability negotiation, diagnostics, emitters, delivery adapters, and drift checking. It does **not** own ISO 4217, UCUM, QUDT, UN/CEFACT, construction/ERP catalogs, currencies, units, conversion facts, or source precedence. Those facts belong in external, pinned inputs produced by a domain/reference-data repository. Fixtures here are synthetic proofs of generator capability, not authoritative reference data. See [ReferenceData-readiness fixtures](../reference-data-readiness-fixtures.md).

## What CI proves for this guide

The `GeneratorV2DocumentationExamplesTests` lane loads the three examples named in the family table as one portable batch and proves:

- schema-versioned definitions remain target-language-neutral;
- C# and TypeScript/JavaScript lowering both succeed from the same semantic inputs;
- both backends are deterministic across repeated generation;
- one C# artifact and one JavaScript/declaration pair are produced per family.

Broader lanes compile generated C#, execute the package-only Node/TypeScript consumer, compare cross-backend semantic hashes, validate materialized-source drift, and qualify package-only BCL/runtime closure. The [testing operating model](../testing-operating-model.md) identifies blocking versus observational lanes.
