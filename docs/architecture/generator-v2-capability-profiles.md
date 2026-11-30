# Generator v2 capability profiles

Status: accepted portable capability contract for schema and IR version 2.0.

Capability profiles describe which observable value-type behaviors a definition requests. They are semantic intent, not generated C# signatures. Every authoring frontend resolves the same profile before semantic IR construction, and every backend either implements the resolved contract or reports an unsupported-capability diagnostic. A backend may not silently weaken validation, canonical identity, numeric fidelity, overflow, rounding, or serialization behavior.

## Selection and versioning

Each family has one standard profile:

| Family | Profile | Default construction contract |
| --- | --- | --- |
| Catalog | `catalog.standard` | Declared values are obtained by named access or parsing; arbitrary creation is off. |
| Atomic | `atomic.standard` | `Create`/`TryCreate` and `Parse`/`TryParse` intent is on. Storage conversions are explicit in both directions. |
| Composite | `composite.standard` | `Create`/`TryCreate` and `Parse`/`TryParse` intent is on. Storage conversions are off because the canonical encoding is not the logical parts model. |

All profiles currently use version `2.0`. Omitting `capabilityProfile` selects the standard profile for the declared family, preserving concise definitions. An explicit selection has this portable shape:

```json
{
  "capabilityProfile": {
    "name": "atomic.standard",
    "version": "2.0",
    "overrides": {
      "operators.arithmetic": true,
      "operators.checkedArithmetic": true,
      "numeric.fidelity": "exact",
      "numeric.rounding": "toEven"
    }
  }
}
```

Profile names, setting names, and values are a bounded versioned vocabulary. Unknown settings are errors. C# authoring conveniences must pass the equivalent JSON-shaped value through `CapabilityProfileResolver`; they do not get a separate set of defaults.

The provisional unversioned `profiles` array from the initial v2 schema draft is removed. It was never given deterministic merge or precedence semantics. Inputs that contain it receive `GENV2209` and must select one versioned `capabilityProfile`; Generator v2 does not silently reinterpret the array.

## Standard defaults

All three standard profiles enable validation, normalization, throwing and nonthrowing parsing, canonical formatting, equality, ordering, scalar serialization, dictionary-property-name serialization, and JSON integration intent. Span formatting, TypeConverter, Entity Framework, arithmetic, checked arithmetic, generic math, transforms, and implicit conversions are off.

Catalog profiles additionally expose authority-qualified identities, deprecation/history, and provenance. Atomic and composite profiles enable throwing and nonthrowing factories. Only the atomic profile selects explicit storage conversions. No standard profile emits an implicit conversion.

The catalog standard profile also requires `catalog.matching`, `catalog.search`, and `catalog.history`. Backends must preserve role separation: search terms do not become parse aliases, historical identities do not become canonical output, and ambiguity cannot be resolved by catalog order.

Numeric atomic defaults are storage fidelity, checked overflow, and no rounding. Nonnumeric values use `backendDefault` as an inapplicable overflow placeholder. Numeric atomics may deliberately require exact or approximate fidelity, a rounding mode, fixed/affine/external transforms, arithmetic, checked operators, or generic math. The backend lowering profile chooses language-specific representations such as C# `decimal`/`BigInteger`, Java `BigDecimal`/`BigInteger`, JavaScript `BigInt`/string/decimal-library values, or SQL precision. Those representation names never appear in canonical definitions or semantic IR.

## Behavioral contracts

The pipeline order is fixed:

1. Parse external text or accept a typed construction value.
2. Normalize using declared semantic normalization rules.
3. Validate the normalized value.
4. Construct the value or return the canonical parse result.

`Create` and `Parse` are throwing contracts. `TryCreate` and `TryParse` are nonthrowing for invalid user input and return failure plus the backend's invalid/default result. Cancellation, resource exhaustion, and programmer errors are not converted into ordinary parse failures. A `Try` capability requires its throwing counterpart.

Canonical formatting is the source for scalar serialization and dictionary property names. Property-name serialization therefore requires both scalar serialization and canonical formatting. Deserialization follows the same validation and normalization contract and never changes canonical identity. Aliases may be accepted by catalog parsing but are never emitted.

Arithmetic and generic math are restricted to numeric atomic storage. Checked arithmetic and generic math require arithmetic to be enabled. Generator v2 does not infer unit semantics or forward every operator of a backend storage type. Consumers that model quantities remain responsible for domain rules; the profile only records deliberately requested generic value behavior.

## Diagnostics and backend negotiation

The resolver reports stable source-addressable diagnostics:

| ID | Meaning |
| --- | --- |
| `GENV2201` | Malformed profile selection. |
| `GENV2202` | Profile name does not match the definition family. |
| `GENV2203` | Unsupported profile version. |
| `GENV2204` | Unknown override. |
| `GENV2205` | Override value has the wrong type or is outside the bounded vocabulary. |
| `GENV2206` | A requested capability is missing a prerequisite. |
| `GENV2207` | Numeric behavior was requested for a nonnumeric or non-atomic value. |
| `GENV2208` | Catalog-only identity/history behavior was requested for another family. |
| `GENV2209` | The retired unversioned `profiles` array was used. |

The resolved profile is immutable, ordinally sorted, and has a canonical JSON representation used by capability-matrix snapshots and incremental equality. Backend support is negotiated after semantic validation. Unsupported precision, checked overflow, rounding, transforms, authority identities, history, provenance, scalar serialization, or property-name serialization is an error unless a future profile version explicitly defines optional omission.

## ReferenceData boundary

The profile vocabulary is sufficient for ReferenceData-produced definitions to preserve exact numeric literals, declared rounding and overflow requirements, transforms, authority-qualified identities, deprecation/history, and provenance across backends. Generator v2 owns these reusable contracts and their validation. ReferenceData retains ownership of standards catalogs, source acquisition, quantities, dimensions, units, currencies, conversion facts, precedence, and source-specific normalization.

Canonical persistence remains the declared scalar identity. Profile versions, internal indexes, emitted layouts, and backend representations are not persistence identities.
