# Generator v2 semantic IR and validation pipeline

Status: implemented language-neutral IR baseline, version 2.0.

Target-specific source safety is applied after semantic validation. For the reference backend, see [Generator v2 C# emission safety](generator-v2-csharp-emission-safety.md).

Generator v2 uses one compiler pipeline:

```text
definition discovery
  -> strict frontend parsing
  -> portable normalization
  -> capability-profile resolution
  -> semantic IR construction and validation
  -> backend capability negotiation and explicit type lowering
  -> deterministic emission
```

`SemanticIrFrontend` composes the canonical JSON frontend with `SemanticIrCompiler`. Generator-family backends consume only `SemanticDocument<SemanticIrModel>` after semantic validation succeeds. They do not reparse authoring files, infer omitted defaults, or use mutable process-global configuration.

## Version and identity

The semantic IR version is `2.0` and is independent of source schema versions, backend profile versions, package versions, and artifact formats. A backend explicitly declares the IR versions it accepts. An unsupported IR version is `GENV2401`; it is never treated as a nearby compatible version.

Definitions and compilations are immutable and use stable ordinal equality. Definition order is normalized by portable ID. Canonical IR JSON includes resolved defaults and capabilities, so an omitted standard capability profile and the equivalent explicit selection produce the same semantic hash. Source paths and locations participate in incremental equality but are excluded from the semantic persistence hash.

Canonical catalog identities and canonical composite encodings are persistence identities. Definition ordering, catalog indexes, backend names, emitted layouts, and source locations are not.

## Model

`SemanticIrDefinition` represents all three core families without target-language syntax:

- family, portable ID, default behavior, openness, and parsing policy;
- resolved validation, normalization, construction, parsing, formatting, conversion, operator, serialization, integration, and metadata capabilities;
- portable primitive or generated-definition type references;
- catalog metadata declarations, named members, canonical identities, aliases, authority-qualified identities, deprecation/replacement links, metadata values, and provenance;
- distinct parse aliases, search aliases, historical identities, display labels, explicit unknown state, and ambiguity-preserving resolution intent;
- atomic storage, validation rules, and the optional canonical explicit-default value; and
- ordered composite parts plus delimiter, escaping, version, and maximum-length intent.

Reusable `SemanticExactNumber`, `SemanticNumericInterval`, and `SemanticTransform` contracts model arbitrary integers, exact decimals, reduced rationals, approximate values with explicit precision/error metadata, fixed/affine/external transforms, direction, exactness, overflow, rounding, inverse/composition permissions, and context requirements. `SemanticQuantityContract` adds an optional language-neutral dimension vector, semantic kind, and directional kind compatibility to numeric atomic definitions. Atomic transform declarations are validated as relationships between numeric generated definitions. See `generator-v2-exact-numbers-and-transforms.md` and `generator-v2-quantity-semantics.md`; these contracts do not introduce units or currencies as Generator concepts.

No IR contract contains a namespace, CLR reflection type, Roslyn symbol, C# attribute/expression, Java/TypeScript type name, SQL type, import, or executable transform.

## Source maps and diagnostics

The JSON frontend builds an immutable `SourceMap` while reading UTF-8 tokens. It preserves normalized source artifact path, RFC 6901-style pointer, one-based line, and one-based Unicode column for root properties, members, array items, and nested properties. A lookup for a synthesized child pointer inherits the nearest known parent coordinates while retaining the requested pointer.

Diagnostics retain primary and related locations through semantic validation and backend negotiation. Duplicate or ambiguous catalog tokens and duplicate composite parts identify the conflicting declarations rather than only the file root.

Semantic diagnostics:

| ID | Meaning |
| --- | --- |
| `GENV2301` | Malformed or unknown semantic property/value. |
| `GENV2302` | Required semantic shape is missing or empty. |
| `GENV2303` | Unsupported semantic type. |
| `GENV2304` | Catalog identity or alias is ambiguous under the declared parser normalization. |
| `GENV2305` | Catalog replacement identity does not resolve. |
| `GENV2306` | Normalization is duplicated, contradictory, or incompatible with storage. |
| `GENV2307` | Composite part name is duplicated. |
| `GENV2308` | A required positional part follows an optional part. |
| `GENV2309` | Exact-number shape is incomplete or incompatible. |
| `GENV2323` | Composite encoding or nullability is malformed or ambiguous. |
| `GENV2310` | Generated-definition type reference does not resolve in the compilation. |
| `GENV2311` | A transform declaration is malformed, contains an unknown property, or uses unsupported vocabulary. |
| `GENV2312` | A transform interval is malformed, empty, or not deterministically orderable. |
| `GENV2313` | An exact or approximate number is incomplete or noncanonical. |
| `GENV2314` | A transform name is duplicated. |
| `GENV2315` | A transform lacks its definition capability opt-in. |
| `GENV2316` | Transform coefficients, exactness, direction, or inversion semantics are incompatible. |
| `GENV2317` | A transform target does not resolve in the compilation. |
| `GENV2318` | A transform source or target is not a numeric atomic definition. |
| `GENV2319` | Catalog metadata is missing, unknown, or incompatible with its declared semantic type. |
| `GENV2320` | Catalog storage or a member identity is incompatible with the bounded catalog identity contract. |
| `GENV2321` | Catalog parse, historical, or authority identity roles are malformed or ambiguous. |
| `GENV2322` | A catalog declares multiple explicit unknown members. |
| `GENV2324` | A quantity contract is malformed, empty, noncanonical, or used with nonnumeric storage. |
| `GENV2325` | A fixed or affine transform violates quantity dimension or semantic-kind compatibility. |

Backend negotiation diagnostics:

| ID | Meaning |
| --- | --- |
| `GENV2401` | Backend does not support the semantic IR version. |
| `GENV2402` | Backend has no explicit representation for a used primitive. |
| `GENV2403` | Backend does not support a resolved semantic capability. |
| `GENV2404` | An exact number exceeds declared backend integer/decimal limits. |
| `GENV2405` | Backend does not support a required exact-number kind. |
| `GENV2406` | Backend does not support a required transform form. |
| `GENV2407` | Backend cannot preserve a required exactness, rounding, overflow, inversion, or composition policy. |
| `GENV2408` | Backend does not advertise a named external transform evaluator. |

## Backend boundary

`SemanticBackendProfile` declares the backend ID/version, supported semantic IR versions, explicit primitive representations, supported resolved capability tokens, exact-number kinds, transform forms and policies, and numeric integer-bit/decimal precision/scale limits. `SemanticIrBackend` negotiates the validated model before calling `EmitValidated`. Missing mappings or capabilities stop emission.

Language-specific representations such as C# `decimal`/`BigInteger`, Java `BigDecimal`/`BigInteger`, JavaScript `BigInt`/string/decimal-library values, and SQL precision exist only in lowering profiles. A backend cannot silently substitute a weaker representation.

The conformance fixture runs representative catalog, atomic, and composite definitions through two independent backend instances and proves identical semantic hashes and projected behavior. This is an infrastructure proof, not the future TypeScript/JavaScript backend; that backend remains a separate backlog slice over the same IR.

## ReferenceData boundary

The IR preserves authority-qualified identity, aliases and ambiguity, deprecation/replacement history, provenance, exact numeric bounds, capability requirements, and source locations needed by a future ReferenceData adapter. Generators owns these reusable contracts, validation, negotiation, and lowering.

ReferenceData continues to own standards data, dimension and semantic-kind vocabularies, units, currencies, source acquisition and licensing, source-specific normalization, domain crosswalks, authority precedence, compatibility declarations, and conversion facts. Generator v2 owns only the generic quantity contract and validation mechanics. This repository contains only synthetic proving definitions and performs no network or catalog acquisition.
