# Generator v2 atomic values

Portable `*.atomic.json` definitions compile through the shared semantic IR and the reference C# backend. They describe one strongly typed scalar without embedding C# namespaces, CLR type names, attributes, or executable validation expressions.

```json
{
  "schemaVersion": "2.0",
  "family": "atomic",
  "id": "Example.Orders.OrderId",
  "storage": "int64",
  "defaultBehavior": "invalid",
  "validation": {
    "minimum": { "kind": "integer", "value": "1" }
  }
}
```

The C# backend lowers the final identifier segment to the type name and the preceding segments to the namespace. A single-segment ID uses `Incursa.Generated`. Hyphens lower to underscores; a collision is error `GENV2501` rather than an order-dependent rename.

## Storage and canonical formatting

| Semantic storage | C# storage | Canonical text | JSON scalar |
| --- | --- | --- | --- |
| `string` | `string` | normalized string | string |
| `boolean` | `bool` | `true` or `false` | Boolean |
| `int8`–`int64`, `uint8`–`uint64` | matching fixed-width integer | invariant base-10 | number |
| `decimal` | `decimal` | invariant `G29` | number |
| `bigInteger` | `System.Numerics.BigInteger` | invariant base-10 | string, preserving arbitrary precision |
| `guid` | `System.Guid` | `D` | string |
| `date` | `System.DateOnly` | `yyyy-MM-dd` | string |
| `time` | `System.TimeOnly` | round-trip `O` | string |
| `dateTime` | `System.DateTimeOffset` | round-trip `O` | string |
| `duration` | `System.TimeSpan` | constant `c` | string |

`rational` remains a valid language-neutral semantic kind but the reference C# atomic backend has no lossless BCL representation and reports `GENV2402`. A future exact-number companion may add one without changing the core definition.

## Defaults and representation

- `invalid` reserves `default(T)` as undefined. `IsDefined` is false and `Value`, formatting, conversion, and JSON serialization fail deterministically. A valid numeric zero remains distinct from the sentinel.
- `storageDefault` makes `default(T)` the backing type's default and avoids a validity field. For example, an `int32` wrapper remains four bytes. It is rejected for non-nullable string storage because the CLR storage default is null.
- `explicit` requires a canonical string `defaultValue`. `default(T)` resolves to that normalized, validated value while explicitly created storage-default values remain distinct.

Invalid-default value storage may require one state byte and normal CLR alignment. This is a deliberate correctness cost: representing every backing value, including zero, cannot also encode an invalid sentinel in the same bits. Invalid string values use the null reference as their sentinel and require no additional field.

## Generated API

The standard profile emits a partial readonly struct with `IsDefined`, `Value`, `Create`/`TryCreate`, `Parse`/`TryParse`, canonical `ToString`, equality, ordering, explicit storage conversions, and a `System.Text.Json` converter. The converter uses the same canonical contract for scalar values and dictionary keys. A handwritten `partial struct` declaration can add domain helpers without modifying the generator.

String normalization is bounded to trim, invariant case conversion, and Unicode NFC. String validation supports minimum length, maximum length, and a culture-invariant regular expression with a timeout. Numeric minimum and maximum use exact-number definitions; numeric JSON is never parsed through a floating-point intermediate.

Capability overrides may remove APIs or select implicit storage conversions. `"formatting.span": true` opts into target-aware modern parsing and formatting. The Roslyn adapter emits `ISpanFormattable`, `ISpanParsable<T>`, `IUtf8SpanFormattable`, and `IUtf8SpanParsable<T>` only when the consumer compilation exposes the corresponding BCL symbols; canonical formatting is unchanged. Unsupported arithmetic, generic math, span formatting in a portable materialization profile, framework integrations, transforms, or numeric policies fail backend negotiation with `GENV2403`; the backend never silently emits weaker semantics. Core output uses only the supported .NET runtime/BCL and `System.Text.Json`.

Numeric atomic definitions may declare a portable `quantity` contract. It records a semantic kind, a dimension vector of nonzero integer or reduced-rational exponents, and directional compatibility with other kinds. This metadata validates fixed and affine transform relationships but does not add fields to generated values or make the generator a source of unit/currency facts. See [quantity dimensions and semantic kinds](architecture/generator-v2-quantity-semantics.md).

Definition order and generated layout are not persistence contracts. Canonical formatted scalar content is the persistence identity.
