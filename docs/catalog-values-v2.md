# Generator v2 catalog values

Generator v2 rich catalogs are authored in portable `*.catalog.json` definitions. The C# backend emits a partial readonly value type whose only instance field is a four-byte catalog index. Canonical identities, display names, and metadata live in generated static tables; adding metadata fields does not enlarge each value.

```json
{
  "schemaVersion": "2.0",
  "family": "catalog",
  "id": "Example.ProductCode",
  "storage": "string",
  "defaultBehavior": "invalid",
  "parsing": { "comparison": "ordinalIgnoreCase", "trim": true },
  "metadata": {
    "numericCode": { "type": "int32", "required": true },
    "standard": { "type": "boolean", "required": true },
    "factor": { "type": "decimal", "required": true },
    "note": { "type": { "primitive": "string", "nullable": true } }
  },
  "values": {
    "Primary": {
      "identity": "A",
      "display": "Primary product",
      "properties": { "numericCode": 1, "standard": true, "factor": 1.25, "note": null }
    },
    "Local": {
      "identity": "example:LOCAL",
      "properties": { "numericCode": 0, "standard": false, "factor": 1.0 }
    }
  }
}
```

`storage` defaults to `string`. It may instead be one of the bounded signed or unsigned integral semantic types (`int8` through `uint64`); numeric identities are JSON integers and are range checked without floating-point conversion. Metadata supports string, Boolean, bounded integers, decimal, GUID, and nullable variants. Unsupported or incompatible literals fail before backend emission with a source-mapped diagnostic. Required metadata must be supplied by every member, and undeclared properties are rejected. An optional metadata field must use a nullable semantic type so absence is explicit rather than silently becoming a storage default.

The C# surface includes named members, `IsDefined`, `Value`, `DisplayName`, metadata getters, `AllValues`, `Parse`/`TryParse`, canonical formatting, equality and ordering, and scalar/property-name JSON conversion. `TypeConverter` is available through the `integrations.typeConverter` capability override. A partial declaration can add domain behavior without modifying the generator. `default(T)` is invalid, and accessing or serializing it fails deterministically. A declared zero/`None` member remains a distinct valid value.

Canonical identity is the persistence contract. Definition ordering and the generated internal index are implementation details and must never be persisted. Checked-in namespaced identities such as `example:LOCAL` are ordinary stable members; undeclared runtime values are rejected. Authority identities, deprecation/replacement data, and provenance remain backend-neutral semantic IR so later backends can expose them without changing the compact instance layout.

Aliases and exhaustive matching behavior are intentionally completed by the dependent rich-catalog behavior slice. Numeric catalogs currently accept only canonical identities; string aliases always serialize back to the canonical identity.
