# Generator definition schemas v2

JSON is the canonical external format. Version 2.0 separates portable semantics from backend profiles:

- `catalog.schema.json` defines rich declared catalogs.
- `atomic.schema.json` defines single-storage values.
- `composite.schema.json` defines typed parts and canonical encoding.
- `common.schema.json` contains portable types, identities, provenance references, exact numbers, and declarative transforms.
- `backend-profile.schema.json` is the only v2 schema in which target naming and representation settings belong.

Every definition declares `schemaVersion: "2.0"` and a `family`. Schema IDs are canonical HTTPS identifiers under `https://schemas.incursa.com/generator/v2/` and references are relative so validation works offline from a pinned checkout.

The existing unversioned schemas and suffixes remain legacy inputs. They are not silently interpreted as v2. Future shared parsers must report unversioned inputs as legacy migration candidates and reject unsupported future major versions with a source-mapped diagnostic.

Canonical definitions must not contain namespaces, CLR types, C# attributes, Roslyn symbols, executable expressions, imports, or target-language member names. YAML is not a canonical format and is not supported by this schema release; an optional YAML frontend may be added only if it normalizes deterministically to these JSON semantics.

Exact numbers use strings for digits so a JSON parser cannot lose precision. Backend profiles declare representation limits. Unsupported precision or transforms are diagnostics, never implicit rounding or truncation.
