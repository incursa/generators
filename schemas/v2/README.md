# Generator definition schemas v2

JSON is the canonical external format. Version 2.0 separates portable semantics from backend profiles:

- `catalog.schema.json` defines rich declared catalogs.
- `atomic.schema.json` defines single-storage values.
- `composite.schema.json` defines typed parts and canonical encoding.
- `common.schema.json` contains portable types, identities, provenance references, exact numbers, and declarative transforms.
- `backend-profile.schema.json` is the only v2 schema in which target naming and representation settings belong.

Every definition declares `schemaVersion: "2.0"` and a `family`. Schema IDs are canonical HTTPS identifiers under `https://schemas.incursa.com/generator/v2/` and references are relative so validation works offline from a pinned checkout.

Portable behavior is selected through the versioned `capabilityProfile` object. The family defaults are `catalog.standard`, `atomic.standard`, and `composite.standard`, all at profile version `2.0`. Omitting the object selects the matching standard profile. Overrides use the bounded keys and values in `common.schema.json`; unknown keys are rejected rather than being forwarded as backend code or options. The provisional unversioned `profiles` array is rejected and is not silently reinterpreted. See `docs/architecture/generator-v2-capability-profiles.md` for defaults, prerequisites, construction/parsing contracts, and the backend negotiation boundary.

Catalog members distinguish canonical `identity`, `display`, `parseAliases`, `searchAliases`, `historicalIdentities`, authority-qualified identities, deprecation/replacement links, and an optional explicit `unknown` member. The older `aliases` property remains a compatibility spelling for parse aliases; it cannot be combined with `parseAliases`. Alias and search behavior never changes the canonical serialized identity.

Canonical family files use explicit discovery suffixes: `.catalog.json`, `.atomic.json`, and `.composite.json`. The declared family and suffix must agree. The shared JSON frontend rejects duplicate object keys, comments, trailing commas, unsupported schema versions, target-language keys, and duplicate definition IDs across authoring inputs before semantic lowering.

The existing unversioned schemas and suffixes remain legacy inputs. They are not silently interpreted as v2. Future shared parsers must report unversioned inputs as legacy migration candidates and reject unsupported future major versions with a source-mapped diagnostic.

Canonical definitions must not contain namespaces, CLR types, C# attributes, Roslyn symbols, executable expressions, imports, or target-language member names. YAML is not a canonical format and is not supported by this schema release; an optional YAML frontend may be added only if it normalizes deterministically to these JSON semantics.

See `docs/architecture/generator-v2-authoring-frontends.md` for frontend precedence, optional C# authoring boundaries, offline input rules, and the decision not to support YAML in v2. All frontends resolve the identical capability-profile contract.

Exact numbers use strings for digits so a JSON parser cannot lose precision. Integers, decimals, reduced rationals, and approximate values with explicit error metadata have one canonical semantic form. Atomic definitions may declare bounded scale, affine, or named external transforms with explicit direction, exactness, overflow, rounding, inverse/composition, domain, and range policies. Arbitrary executable expressions are prohibited. Backend profiles declare representation limits and supported numeric/transform policies; unsupported precision or behavior is diagnosed, never rounded, truncated, or weakened implicitly. See `docs/architecture/generator-v2-exact-numbers-and-transforms.md`.

Numeric atomic definitions may also declare a language-neutral `quantity` contract with a stable semantic kind, a non-empty dimensional exponent map, and directional compatible kinds. Exponents are nonzero integers or reduced rationals. Fixed and affine transforms require compatible quantity contracts and identical dimensions; external contextual transforms remain the explicit cross-dimension escape hatch. See `docs/architecture/generator-v2-quantity-semantics.md`.

Atomic `defaultBehavior` is `invalid`, `storageDefault`, or `explicit`. The explicit form requires `defaultValue`, encoded as canonical text so GUID, date/time, integer, decimal, and arbitrary-precision values never pass through a lossy JSON number. Other default behaviors reject `defaultValue` rather than ignoring it.

Composite parts are positional in definition order. Required parts must precede a contiguous optional suffix, and nullable part types are rejected in favor of the single `optional` mechanism. Encoding selects `none`, `backslash`, or UTF-8 `percent` escaping, optional leading version, whole-value maximum length, `none` or `trim` string normalization, and scalar or structured JSON representation. Parsing accepts only the exact canonical spelling produced from the typed logical parts. See `docs/composite-values.md`.

Catalog `storage` defaults to `string` and may select a bounded signed or unsigned integral primitive. Per-member metadata literals are checked against declared portable types before lowering; nullable primitives use an object such as `{ "primitive": "string", "nullable": true }`. The generated internal index is never a persistence identity.
