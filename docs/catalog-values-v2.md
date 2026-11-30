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
      "parseAliases": ["primary-code"],
      "searchAliases": ["preferred product"],
      "historicalIdentities": ["OLD-A"],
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

The C# surface includes named members, `IsDefined`, `Value`, `DisplayName`, metadata getters, `AllValues`, `Parse`/`TryParse`, canonical formatting, equality and ordering, scalar/property-name JSON conversion, deprecation/replacement/unknown state, history and authority resolution, search, and bounded matching. `TypeConverter` is available through the `integrations.typeConverter` capability override. A partial declaration can add domain behavior without modifying the generator. `default(T)` is invalid, and accessing or serializing it fails deterministically. A declared zero/`None` member remains a distinct valid value.

Canonical identity is the persistence contract. Definition ordering and the generated internal index are implementation details and must never be persisted. Checked-in namespaced identities such as `example:LOCAL` are ordinary stable members; undeclared runtime values are rejected. Authority identities, deprecation/replacement data, and provenance remain backend-neutral semantic IR so later backends can expose them without changing the compact instance layout. `parseAliases` participate only in parsing, `searchAliases` participate only in search, and `historicalIdentities` participate only in explicit history resolution. The provisional `aliases` spelling remains a compatibility synonym for `parseAliases`; declaring both is an error. None can change canonical serialization.

For catalogs with at most 25 members, generated `Switch` and `Map` overloads require one handler per member. Adding a member therefore changes the method signature and produces a normal C# compile diagnostic at stale call sites. Larger catalogs avoid delegate explosion and expose `SwitchDefined`/`MapDefined`, where callers explicitly handle defined and undefined values and perform domain dispatch in partial code. Numeric catalogs currently accept only canonical identities for ordinary parsing.

Search returns every matching member so ambiguity cannot be silently collapsed; `TrySearchSingle` succeeds only for exactly one result. A member may opt into `unknown: true`, but at most one may do so and undeclared runtime input still fails parsing. Flags and sets are not ordinary catalogs: bitwise behavior is reserved for a separately versioned semantic contract and is never inferred from integral catalog storage.
