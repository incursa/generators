# Catalog-backed string enums

String-backed enums keep their historical behavior unless a definition opts into the catalog profile. Existing definitions therefore continue to use a zero-based internal index, case-insensitive parsing without trimming, and the handwritten `ProcessValue` extension for additional per-instance properties.

## Catalog profile

Use the catalog profile when every value and its metadata are checked into the definition:

```json
{
  "$schema": "../schemas/string-backed-enum.schema.json",
  "name": "SettlementAssetCode",
  "namespace": "Example.Catalogs",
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
      "properties": {
        "NumericCode": 840,
        "MinorUnit": 2,
        "IsStandard": true
      }
    },
    "IncursaCredits": {
      "value": "incursa:CREDITS",
      "display": "Incursa Credits",
      "properties": {
        "NumericCode": 0,
        "MinorUnit": 2,
        "IsStandard": false
      }
    }
  }
}
```

The active JSON shape is an object map under `values`. Array-shaped examples are invalid because member names are the object keys.

### Settings

| Setting | Values | Default | Effect |
| --- | --- | --- | --- |
| `defaultBehavior` | `legacy`, `invalid` | `legacy` | `invalid` reserves identity zero for an undefined `default(T)` and assigns nonzero identities to members. |
| `propertyStorage` | `legacy`, `catalog` | `legacy` | `catalog` generates static metadata tables and computed instance getters. |
| `stringComparison` | `ordinalIgnoreCase`, `ordinal` | `ordinalIgnoreCase` | Selects an ordinal identity comparer. Culture-sensitive comparison is not supported. |
| `trimInput` | `true`, `false` | `false` | Trims surrounding input whitespace before lookup; output remains canonical. |

Catalog property types are deliberately bounded to `string`, `bool`, signed and unsigned integral aliases, `decimal`, and their nullable variants. Metadata is emitted from validated JSON literals, not arbitrary C# expressions.

## Invalid default behavior

With `defaultBehavior: "invalid"`:

- `default(T).IsDefined` is `false`.
- declared members, including a member named `None`, have nonzero identities and remain distinct from `default`.
- `Value`, `DisplayName`, and catalog metadata getters throw `InvalidOperationException` for an undefined value.
- `TryParse` failure returns the undefined default through its `out` result.
- `Parse`, JSON deserialization, and invalid `TypeConverter` input fail instead of selecting the first member.
- JSON serialization and property-name serialization reject an undefined value.
- `AllValues` contains only declared members.

The raw `Index` remains an implementation identity. Do not persist it or depend on definition order.

## Compact metadata storage

Catalog values contain one `int` field. Strings, display names, and metadata live in generated static arrays. Adding catalog properties therefore does not add instance fields. The representative currency fixture asserts `Unsafe.SizeOf<GeneratedCurrencyCode>() == 4`.

Legacy definitions with additional properties still generate per-instance `init` properties and the existing `ProcessValue` partial signature. The generator does not reinterpret those definitions as catalogs.

## Parsing and persistence

Parsing always rejects null, empty, and whitespace-only input. Optional trimming happens before ordinal lookup. Case behavior follows `stringComparison`, while `Value`, `ToString()`, JSON output, and type conversion always use the declared canonical string.

Checked-in values such as `incursa:CREDITS` are normal generated members. They participate in parsing, equality, metadata, JSON, and `AllValues`. Undeclared runtime strings are rejected. The canonical string is the persistence identity; generated indexes, ordering, process-local handles, and hashes are not persistence contracts.

## Generated API and partial extensions

The catalog profile preserves named members, `AllValues`, `Parse`, `TryParse`, equality, ordering, hashing, `ToString()`, JSON conversion, `TypeConverter`, and the partial type declaration. Domain helpers belong in a handwritten partial declaration:

```csharp
public readonly partial record struct SettlementAssetCode
{
    public bool IsCustom => !IsStandard;
}
```

Generated string-backed enum source uses only BCL APIs. The generator package does not declare `CommunityToolkit.Diagnostics` or `FluentValidation` dependencies. Use `IncludeAssets="analyzers;build;buildTransitive;contentFiles"` with `PrivateAssets="all"`, as shown in the Types adoption handoff, to keep the generator strictly build-time.

## XML model

The legacy XML entry point accepts the same opt-ins as root attributes and member metadata as nested property elements:

```xml
<StringEnum name="SettlementAssetCode"
            namespace="Example.Catalogs"
            defaultBehavior="invalid"
            propertyStorage="catalog"
            stringComparison="ordinalIgnoreCase"
            trimInput="true">
  <Property name="MinorUnit" type="int" required="true" />
  <Value name="USD" value="USD" display="US Dollar">
    <Property name="MinorUnit" value="2" />
  </Value>
</StringEnum>
```

The Roslyn AdditionalFiles integration discovers JSON suffixes. The XML parser is retained for direct generator integrations.

## Diagnostics

Generation rejects malformed definitions, invalid identifiers, duplicate member names, normalized duplicate canonical values, unknown metadata names, missing required metadata, incompatible literals, and unsupported metadata types. Diagnostics include the source path plus the affected member or property.

## Formatting follow-up

Modern span and UTF-8 APIs are opt-in. Set `capabilityProfile.overrides["formatting.span"]` to `true`; the Roslyn adapter then inspects the consumer compilation and emits only interfaces whose BCL symbols are available: `ISpanFormattable`, `ISpanParsable<T>`, `IUtf8SpanFormattable`, and `IUtf8SpanParsable<T>`. Catalog `TryFormat` copies the canonical identity directly and catalog character-span parsing compares against static identities without allocating. The canonical string remains the persistence identity. Portable materialization profiles that do not declare this target capability reject the opt-in with `GENV2403` instead of emitting uncompilable source.
