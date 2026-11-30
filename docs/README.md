# Incursa.Generators Documentation

Generator v2 is a language-neutral definition compiler with C# and TypeScript/JavaScript backends. The Roslyn package is one delivery adapter; deterministic materialization is another.

## Start Here

Use the [Generator v2 consumer guide](guides/generator-v2-consumer-guide.md) to choose a type family, author a portable definition, select a backend, and decide between build-time and materialized output. Its catalog, atomic, and composite examples are exercised by CI through both reference backends.

Use the [Generator v2 4.0.0 migration guide](guides/migrating-to-generator-v2.md) for the complete breaking-change inventory, deterministic/manual migration steps, and local release-candidate qualification commands.

The portable JSON definition is canonical. C# partial declarations are an extension convenience, not the language-neutral interchange format. Canonical serialized identities are persistent; internal indexes and generated layouts are not.

## Testing And Quality Lanes

The repository now uses explicit quality lanes instead of a single undifferentiated test pass.

- Operating model: [`testing-operating-model.md`](testing-operating-model.md)
- Known-issue policy: [`testing-known-issues.md`](testing-known-issues.md)
- Quality contract: [`test-gate.contract.yaml`](test-gate.contract.yaml)

## Repository Scope

Implemented JSON generators in this repository:

| Generator | File suffix | Required JSON keys |
| --- | --- | --- |
| String-backed enum | `*.enum.json`, `*.string_enum.json` | `name`, `namespace`, object-map `values`; optional invalid-default and catalog metadata profile |
| Number-backed enum | `*.number_enum.json` | `name`, `namespace`, `values` |
| String-backed type | `*.string.json` | `name`, `namespace` |
| FastId-backed type | `*.fastid.json` | `name`, `namespace` |
| Guid-backed type | `*.guid.json` | `name`, `namespace` |
| Multi-value backed type | `*.multi.json` | `name`, `namespace` |
| DTO/entity | `*.dto.json`, `*.entity.json` | `name`, `namespace` |
| Generator v2 atomic value | `*.atomic.json` | `schemaVersion`, `family`, portable `id`, semantic `storage` |
| Generator v2 rich catalog | `*.catalog.json` | `schemaVersion`, `family`, portable `id`, object-map `values`; optional identity `storage` and typed `metadata` |
| Generator v2 composite value | `*.composite.json` | `schemaVersion`, `family`, portable `id`, typed `parts`, canonical `encoding` |

Notes:

- `Incursa.Generators.Tool` is the maintained CLI for portable validation/explanation/migration and retained app-definition materialization.
- Legacy ERP/SQL schema docs exist in `docs/schemas`, but they are not consumed by the generators in this codebase snapshot.

## How Input Files Are Discovered

`Incursa.Generators.props` auto-registers these files under `AdditionalFiles` for SDK-style projects:

- `**\*.enum.json`
- `**\*.string_enum.json`
- `**\*.number_enum.json`
- `**\*.guid.json`
- `**\*.string.json`
- `**\*.fastid.json`
- `**\*.multi.json`
- `**\*.dto.json`
- `**\*.entity.json`
- `**\*.atomic.json`
- `**\*.catalog.json`
- `**\*.composite.json`

Unsupported historical patterns `**\*.fast.json` and `**\_generate.xml` are not registered. See [Retired generator surfaces](guides/retired-generator-surfaces.md) for deterministic migration paths.

See [Generator v2 atomic values](atomic-values.md) for the portable definition, supported BCL mappings, default semantics, generated API, and persistence rules.

See [Generator v2 catalog values](catalog-values-v2.md) for string/integer identities, static typed metadata, compact layout, parsing, serialization, and persistence rules.

See [Generator v2 rich-catalog behavior](architecture/generator-v2-rich-catalog-behavior.md) for alias roles, ambiguity, history and authority resolution, deprecation, matching thresholds, explicit unknown members, and the flags/set boundary.

See [Generator v2 composite values](composite-values.md) for typed parts, canonical encoding, escaping, versioning, and serialization.

See [Generator v2 definition CLI](generator-v2-cli.md) for portable `validate`, `explain`, bounded legacy migration, and stable exit codes.

See [Generator v2 materialized C#](generator-v2-materialization.md) for deterministic source export, selective scope, committed output, and CI drift checking.

See [Generator v2 TypeScript and JavaScript](generator-v2-typescript-javascript.md) for ES2022 modules, ESM declarations, exact numeric lowering, and the package-only Node/TypeScript consumer.

See [Generator v2 cross-backend conformance](generator-v2-cross-backend-conformance.md) for the backend-neutral oracle, executable C#/JavaScript comparison, deterministic golden artifacts, and future-backend admission contract.

See [Generator composition, trimming, and Native AOT](architecture/generator-composition-and-aot.md) for standard and experimental phase visibility, materialized-source escape hatches, and warning-as-error deployment qualification.

See [Package-only qualification](architecture/package-only-qualification.md) for local-feed core-family coverage, source/materialized API equivalence, optional integration closure, and package-content assertions.

See [Generator v2 performance budgets](architecture/generator-v2-performance-budgets.md) for versioned catalog and adjacent-family resource limits, incremental invalidation gates, and the policy for observational timing evidence.

See [Generator v2 analyzers and code fixes](guides/analyzers-and-code-fixes.md) for consumer misuse diagnostics, safe automated repairs, severity configuration, and suppression guidance.

See [ReferenceData-readiness fixtures](reference-data-readiness-fixtures.md) for the synthetic cross-delivery proving slice and its explicit numeric-transform capability boundary.

See [quantity dimensions and semantic kinds](architecture/generator-v2-quantity-semantics.md) for language-neutral dimensional contracts, directional kind compatibility, and the ReferenceData ownership boundary.

See [Generated value semantics](value-semantics.md) for the legacy closed-catalog and open-value profiles, invalid/default behavior, conversion rules, and persistence identities shared by the current C# generators.

## Quick Start (Package)

```xml
<ItemGroup>
  <PackageReference Include="Incursa.Generators"
                    Version="x.x.x"
                    IncludeAssets="analyzers;build;buildTransitive;contentFiles"
                    PrivateAssets="all" />
</ItemGroup>
```

1. Add JSON definition files in your project using supported suffixes.
2. Build the project.
3. Consume generated types from emitted `.g.cs` files.

## JSON Authoring Rules

- Use exact property names from the contract below.
- Keep type names C#-valid (`PascalCase` identifiers are recommended).
- Keep namespace values valid C# namespaces.
- Avoid unknown keys even when parser ignores them.
- Prefer validating with schemas in `docs/schemas` before build.

## DTO/Entity JSON (Detailed)

Source of truth: `src/Incursa.Generators/DtoEntitySourceGenerator.cs` and `src/Incursa.Generators/CoreGenerators/DtoEntityGenerator.cs`.

The generator package does not carry FluentValidation as a transitive dependency. Projects that compile generated DTO/entity validators must reference the compatible `FluentValidation` package directly. Projects that use only the other generators do not inherit that runtime dependency.

### Top-Level Fields

| Field | Type | Default | Notes |
| --- | --- | --- | --- |
| `name` | string | required | DTO/entity type name |
| `namespace` | string | required for root | Optional for nested entities; inherited from parent |
| `documentation` | string | null | XML summary text |
| `inherits` | string | null | Base type / interfaces string used as-is |
| `accessibility` | string | `"public"` | Recommended: `public`, `internal`, `protected`, `private` |
| `abstract` | bool | `false` | Invalid with `strict: true` |
| `classOnly` | bool | `false` | Generates class content form used for nesting scenarios |
| `strict` | bool | `false` | Enforces strict DTO constraints |
| `useParentValidator` | bool | `true` | Validator inheritance behavior |
| `noCreateMethod` | bool | `false` | Suppresses `Create(...)` factory generation |
| `isRecordStruct` | bool | `false` | Invalid with `abstract: true` or non-empty `inherits` |
| `properties` | array | empty | Property definitions |
| `nestedEntities` | array | empty | Recursive nested DTO/entity definitions |

### Property Fields

| Field | Type | Default | Notes |
| --- | --- | --- | --- |
| `name` | string | required | Property name |
| `type` | string | required | C# type string |
| `required` | bool | `true` | If omitted and `defaultValue` exists, effective required becomes `false` |
| `nullable` | bool | `false` | Adds nullable marker when needed |
| `settable` | bool | `false` | `false` => `init`; `true` => `set` |
| `noDefault` | bool | `false` | Prevents default initializer usage |
| `max` | string | null | Validation attribute input |
| `min` | string | null | Validation attribute input |
| `regex` | string | null | Validation attribute input |
| `jsonProperty` | string | null | Emits `[JsonPropertyName]` |
| `defaultValue` | string | null | C# initializer expression |
| `expression` | string | null | Computed property expression |
| `documentation` | string | null | Property XML docs |

### DTO Validation Semantics

Validation logic runs during source generation diagnostics (`BG004`, `BG006`) and is skipped for expression properties.

Hard errors (`BG004`):

- `strict: true` with any property using `settable: true`
- `required: false`, `nullable: false`, no effective default, for reference types
- `required: true`, `nullable: true`, with effective default

Warnings (`BG006`):

- `required: true`, `nullable: false`, with effective default
- `required: true`, `nullable: true`, without effective default

Effective default means `defaultValue` exists and `noDefault` is not true.

### DTO Example (Valid)

```json
{
  "name": "CreateUserDto",
  "namespace": "MyApp.Contracts.Users",
  "strict": true,
  "properties": [
    {
      "name": "Id",
      "type": "Guid",
      "required": true,
      "settable": false,
      "documentation": "User identifier"
    },
    {
      "name": "Email",
      "type": "string",
      "required": true,
      "regex": "^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$",
      "jsonProperty": "email"
    },
    {
      "name": "DisplayName",
      "type": "string",
      "defaultValue": "\"Unknown\""
    },
    {
      "name": "NormalizedEmail",
      "type": "string",
      "expression": "Email.ToUpperInvariant()",
      "jsonProperty": "normalized_email"
    }
  ],
  "nestedEntities": [
    {
      "name": "Metadata",
      "properties": [
        {
          "name": "CreatedBy",
          "type": "string",
          "required": true
        }
      ]
    }
  ]
}
```

### DTO Invalid Examples

`strict` + mutable property:

```json
{
  "name": "BadStrict",
  "namespace": "MyApp.Contracts",
  "strict": true,
  "properties": [
    {
      "name": "Name",
      "type": "string",
      "settable": true
    }
  ]
}
```

Optional non-nullable reference without default:

```json
{
  "name": "BadOptional",
  "namespace": "MyApp.Contracts",
  "properties": [
    {
      "name": "Name",
      "type": "string",
      "required": false,
      "nullable": false
    }
  ]
}
```

## String-Backed Type JSON (Detailed)

Source of truth: `src/Incursa.Generators/StringBackedTypeSourceGenerator.cs` and `src/Incursa.Generators/CoreGenerators/StringBackedTypeGenerator.cs`.

### Fields

| Field | Type | Default | Notes |
| --- | --- | --- | --- |
| `name` | string | required | Type name |
| `namespace` | string | required | Namespace |
| `regex` | string | null | Inline regex pattern |
| `regexConst` | string | null | Name/expression of regex constant in generated code |
| `properties` | array | empty | Additional parsed properties; each requires both `name` and `type` |

Branch behavior:

- If `regexConst` is present, generator uses regex-constant branch.
- Else if `regex` is present, generator uses inline regex branch.
- Else generator uses non-regex branch.

### String-Backed Example (Regex)

```json
{
  "name": "EmailAddress",
  "namespace": "MyApp.Domain.Types",
  "regex": "[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\\.[a-zA-Z]{2,}"
}
```

### String-Backed Example (Regex Constant)

```json
{
  "name": "PhoneNumber",
  "namespace": "MyApp.Domain.Types",
  "regexConst": "PhoneValidationPatterns.E164",
  "properties": [
    {
      "name": "CountryCode",
      "type": "string"
    }
  ]
}
```

### String-Backed Invalid Example

Incomplete additional property (fails parsing):

```json
{
  "name": "BadType",
  "namespace": "MyApp.Domain.Types",
  "properties": [
    {
      "name": "OnlyName"
    }
  ]
}
```

## Other JSON Types (Concise Templates)

### String-Backed Enum (`*.enum.json`, `*.string_enum.json`)

```json
{
  "name": "AssetCode",
  "namespace": "MyApp.Domain.Catalogs",
  "defaultBehavior": "invalid",
  "propertyStorage": "catalog",
  "stringComparison": "ordinalIgnoreCase",
  "trimInput": true,
  "properties": {
    "NumericCode": { "type": "int", "required": true },
    "IsStandard": { "type": "bool", "required": true }
  },
  "values": {
    "USD": {
      "value": "USD",
      "properties": { "NumericCode": 840, "IsStandard": true }
    },
    "CustomCredits": {
      "value": "example:CREDITS",
      "properties": { "NumericCode": 0, "IsStandard": false }
    }
  }
}
```

The legacy profile remains the default. Catalog mode keeps metadata in static tables, and invalid-default mode reserves `default(T)` as undefined. See [Catalog-backed string enums](string-backed-enum-catalogs.md) for the compatibility contract, supported literal types, XML shape, persistence rules, and diagnostics.

### Number-Backed Enum (`*.number_enum.json`)

```json
{
  "name": "Priority",
  "namespace": "MyApp.Domain.Enums",
  "type": "int",
  "values": {
    "Low": { "value": 1 },
    "High": { "value": 2, "display": "High" }
  }
}
```

### FastId-Backed Type (`*.fastid.json`)

```json
{
  "name": "OrderId",
  "namespace": "MyApp.Domain.Ids"
}
```

### Guid-Backed Type (`*.guid.json`)

```json
{
  "name": "CustomerId",
  "namespace": "MyApp.Domain.Ids",
  "defaultFormat": true
}
```

### Multi-Value Backed Type (`*.multi.json`)

This is the legacy compatibility format. New portable composites use `*.composite.json`; see [Generator v2 composite values](composite-values.md).

```json
{
  "name": "CompositeCode",
  "namespace": "MyApp.Domain.Types",
  "separator": "|",
  "parts": [
    { "name": "Region", "type": "string" },
    { "name": "Sequence", "type": "int" }
  ]
}
```

## Diagnostics

| ID | Severity | Meaning |
| --- | --- | --- |
| `BG001` | Error | Generator error/exception |
| `BG002` | Warning | Generation skipped for a file |
| `BG003` | Warning | Duplicate hint name detected |
| `BG004` | Error | Validation error |
| `BG005` | Error | Missing required property |
| `BG006` | Warning | Validation warning |
| `BG007` | Error | Invalid compiler-visible generator option |
| `BG008` | Error | Required optional runtime integration not enabled |
| `BG009` | Error | Enabled runtime integration dependency missing |

## Schema Validation

Use the schemas in `docs/schemas` for authoring and pre-build validation.

- Schema index: `docs/schemas/README.md`
- LLM JSON contract: `docs/LLM_Natural_Natural_Writing_Guide.md`

