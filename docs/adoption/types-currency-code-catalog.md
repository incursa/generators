# Types adoption handoff: CurrencyCode catalog

This generator change enables a future `CurrencyCode` catalog in `incursa/types`; it does not modify Types, Financial Calculations, Money, or exchange-rate behavior.

## Dependency

The completed Generator v2 catalog is assigned to `Incursa.Generators` `4.0.0`. The already-published `3.0.0` artifact predates the completed v2 implementation and cannot be replaced. Types must consume v2 only after `4.0.0` is published and verified on NuGet.org; do not point production builds at an unpublished branch artifact.

Reference the generator as analyzer/build content only so its legacy generator dependencies do not enter the Types runtime closure:

```xml
<PackageReference Include="Incursa.Generators"
                  Version="4.0.0"
                  IncludeAssets="analyzers;build;buildTransitive;contentFiles"
                  PrivateAssets="all" />
```

## Definition profile

Use:

```json
{
  "name": "CurrencyCode",
  "namespace": "Incursa",
  "defaultBehavior": "invalid",
  "propertyStorage": "catalog",
  "stringComparison": "ordinalIgnoreCase",
  "trimInput": true,
  "properties": {
    "NumericCode": { "type": "int", "required": true },
    "MinorUnit": { "type": "int", "required": true },
    "IsStandard": { "type": "bool", "required": true }
  },
  "values": {
    "USD": {
      "value": "USD",
      "display": "US Dollar",
      "properties": { "NumericCode": 840, "MinorUnit": 2, "IsStandard": true }
    },
    "IncursaCredits": {
      "value": "incursa:CREDITS",
      "display": "Incursa Credits",
      "properties": { "NumericCode": 0, "MinorUnit": 2, "IsStandard": false }
    }
  }
}
```

The complete qualification fixture also includes JPY with 0 digits, KWD with 3, CLF with 4, and BRL with 2.

## Generated contract

Consumers can use `CurrencyCode.USD`, `.Value`, `.DisplayName`, `.NumericCode`, `.MinorUnit`, `.IsStandard`, `.IsDefined`, `AllValues`, `Parse`, `TryParse`, JSON conversion, `TypeConverter`, equality, ordering, hashing, and `ToString()`.

`default(CurrencyCode)` is intentionally invalid and distinct from every declared member, including a declared `None`. Access to its string or metadata properties fails deterministically; JSON serialization fails; `AllValues` excludes it. `TryParse` failure can return default through its `out` parameter, so callers must respect the Boolean result or check `IsDefined`.

Parsing accepts configured case and surrounding-whitespace normalization, but output always uses the canonical checked-in string. Custom values such as `incursa:CREDITS` must be declared in the definition. Runtime registration, process-local handles, truncated hashes, and persistence of `Index` are unsupported. Persist the canonical string only.

Catalog metadata is static. The generated value stores one `int`, and the fixture proves a four-byte instance with all metadata enabled. A handwritten partial declaration can add Types-owned helpers without changing the generator.

Generated string-backed enum code has BCL-only runtime closure. No `CommunityToolkit.Diagnostics` reference is emitted. The package-only consumer fixture uses the analyzer-only package reference above, builds and runs, scans emitted source, and verifies that its output contains no non-BCL runtime assemblies.

## Coordination boundary

Adopt this catalog before the planned breaking currency-required Money redesign. Types owns the CurrencyCode definition and Money API decision. Financial Calculations should update only after the released Types contract is available. This generator PR enables that sequence but does not implement the future Types PR #26 design.
