# Generator v2 composite values

A `*.composite.json` definition declares multiple typed logical parts and one canonical string identity. The portable definition is the persistence contract; generated field layout and target-language names are not.

```json
{
  "schemaVersion": "2.0",
  "family": "composite",
  "id": "Example.QualifiedCode",
  "parts": [
    { "name": "authority", "type": "string" },
    { "name": "code", "type": "string" },
    { "name": "edition", "type": "int32", "optional": true }
  ],
  "encoding": {
    "kind": "delimited",
    "delimiter": ":",
    "escape": "percent",
    "version": "1",
    "ordering": "definition",
    "normalization": "trim",
    "maximumLength": 128,
    "jsonRepresentation": "scalar"
  }
}
```

Parts use portable primitives or a generated atomic definition reference such as `{ "definition": "Example.RegionCode" }`. Required parts precede optional parts. Optional values form a contiguous trailing suffix: a later optional value cannot be present when an earlier optional value is absent. Empty strings remain values and are distinct from omitted optional parts. Use `optional`; nullable semantic types are rejected because two missing-value mechanisms would make the positional encoding ambiguous.

The only v2 ordering is definition order. If `version` is present, its escaped value is the first segment and an unknown version is rejected. `maximumLength` limits the complete canonical identity. `normalization: "trim"` trims string parts when creating a value; parsing still accepts only the resulting canonical spelling.

Escape modes are deterministic:

- `none` rejects a part containing the delimiter.
- `backslash` escapes the delimiter and backslash. Unknown or trailing escape sequences are invalid.
- `percent` encodes UTF-8 bytes with uppercase hexadecimal and also escapes otherwise-safe delimiter characters. Alternative percent spellings and malformed sequences are not canonical.

`Create` and `TryCreate` build a value from typed parts. `Parse` and `TryParse` decode the canonical identity. Parsing decodes, validates each typed part, rebuilds the value, and compares the rebuilt identity byte-for-byte with the input; leading zeros, alternate boolean or GUID spellings, normalization variants, and other noncanonical forms therefore fail. `default(T).IsDefined` is false, and accessing or serializing its `Value` fails deterministically.

The generated readonly partial struct exposes typed part properties, `Value`, `IsDefined`, equality, ordering, hashing, canonical `ToString`, and BCL `System.Text.Json` integration. `jsonRepresentation: "scalar"` writes the canonical string. `structured` writes named logical parts while dictionary property names remain canonical strings. Structured JSON is an API representation only; it does not replace the canonical persisted identity.

The C# core output uses only BCL/runtime APIs. A partial declaration may add domain helpers without changing the portable definition. Legacy `*.multi.json` definitions continue through their existing generator and are not silently reinterpreted as v2 composites.
