# Generator v2 TypeScript and JavaScript backend

Generator v2 can lower the same validated semantic IR used by the C# backend into dependency-free ES2022 modules and matching TypeScript declarations. The backend is selected explicitly:

```text
incursa-appdefs generate --input definitions --output generated --write --backend typescript-javascript
incursa-appdefs generate --input definitions --output generated --check --backend typescript-javascript
```

Each definition produces an ES module (`*.g.mjs`) and an ESM declaration file (`*.g.d.mts`). The `.d.mts` suffix is intentional: it lets TypeScript's `NodeNext` module resolver associate the declaration with the `.mjs` runtime without a shim or TypeScript runtime package. Generated JavaScript targets ES2022 and has no npm runtime dependencies.

## Family mapping

- Closed catalogs expose frozen named members, `allValues`, canonical parse/format and JSON functions, defined checks, search, historical and authority resolution, deprecation replacement, aliases, provenance, and typed static metadata.
- Atomic definitions expose branded TypeScript scalar types plus create/try-create, parse/try-parse, format, compare, equality, and JSON functions. Validation and normalization run in the JavaScript module.
- Composite definitions expose typed parts and immutable values with the canonical delimiter, escape, optional-part, length, and version rules from semantic IR. References to generated atomic definitions use ESM imports.

Catalog canonical identities and composite canonical text remain the persistence contracts. Generated paths, array positions, and object identity are backend details.

## Exact numeric lowering

The backend avoids silent JavaScript precision loss:

| Semantic primitive | JavaScript / TypeScript representation |
| --- | --- |
| 8-, 16-, and 32-bit integers | `number`, validated as safe integers and within semantic bounds |
| 64-bit signed/unsigned and arbitrary integers | `bigint` |
| Decimal and rational | canonical `string` |
| Boolean | `boolean` |
| String, GUID, date/time, duration | canonical `string` |

`toJSONText` and `fromJSONText` operate on serialized text so wide integers and exact decimals do not pass through a lossy `number`. Exact integer, decimal, rational, and approximate-number transform operands are emitted as immutable descriptors. Fixed, affine, and external transforms are described faithfully; the generic backend does not invent domain execution policy.

Quantity dimensions, semantic kinds, compatibility declarations, authority identities, deprecation/history, and provenance are emitted as immutable language-neutral descriptors or catalog data. Reference-data standards and domain facts remain outside this repository.

## Capability boundary

The backend identifies itself as `typescript-javascript.es2022@2.0` and participates in the same capability negotiation as C#. Unsupported semantic profiles fail before any artifact is returned. Backend-specific names are derived only during lowering and collisions produce a source-located diagnostic.

The package-only proving consumer is under `tests/TypeScriptJavaScriptConsumer`. Run:

```powershell
./scripts/test-typescript-javascript-consumer.ps1
```

The script materializes all three families, installs the pinned TypeScript compiler with `npm ci`, performs strict `NodeNext` type checking, and runs the generated modules in Node.js.
