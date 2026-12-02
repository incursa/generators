# Generator v2 quantity dimensions and semantic kinds

Generator v2 can attach an optional, language-neutral quantity contract to a numeric atomic definition. The contract records dimensional shape, semantic kind, and deliberately permitted kind compatibility without embedding units, conversion data, CLR types, or target-language expressions.

```json
{
  "schemaVersion": "2.0",
  "family": "atomic",
  "id": "Example.SpatialLength",
  "storage": "decimal",
  "quantity": {
    "kind": "spatial.length",
    "dimension": {
      "space": { "kind": "integer", "value": "1" }
    },
    "compatibleKinds": ["spatial.distance"]
  }
}
```

`kind` is an application- or authority-defined stable semantic identifier. Generator v2 does not ship a registry of kind names. `dimension` is a non-empty map from stable component identifiers to nonzero integer or reduced rational exponents. Dimension components and compatible kinds are sorted in canonical IR, so authoring order does not affect the semantic hash. Quantity contracts are valid only on numeric atomic storage.

`compatibleKinds` is directional. A fixed or affine source-to-target transform between distinct kinds requires the source to name the target kind. A target-to-source transform requires the target to name the source kind. A bidirectional transform requires both declarations. Transforms within the same kind need no declaration. Fixed and affine transforms require identical dimensions and reject a mixture of quantity-aware and quantity-unaware endpoints.

External contextual transforms may cross dimensions because their meaning is supplied by an explicitly named evaluator capability. They remain context-required and are never treated as fixed conversion facts by the generator.

Backends must explicitly advertise `value.quantity.dimensions`, `value.quantity.kinds`, and `value.quantity.compatibility`. The reference C# atomic backend accepts all three because its emitted value representation is unchanged; the contracts constrain validated semantic relationships rather than adding per-instance fields. A backend that cannot preserve these semantics fails negotiation with `GENV2403`.

Generator v2 owns the generic contract, validation, canonicalization, diagnostics, and backend negotiation. ReferenceData or another domain owner supplies the vocabulary of dimensions and kinds, units and currencies, compatibility declarations, provenance, and conversion facts. Internal indexes and generated layout are not persistence contracts.

Sparse conversion relationships can be resolved by the domain-neutral runtime described in [Generator v2 conversion planning](generator-v2-conversion-planning.md). That runtime keeps source descriptors separate from derived plans and does not turn dimension or kind declarations into authority facts.

Diagnostics are source mapped:

| ID | Meaning |
| --- | --- |
| `GENV2324` | A quantity contract is malformed, noncanonical, empty, or attached to nonnumeric storage. |
| `GENV2325` | A fixed or affine transform violates quantity-awareness, dimension, kind, or direction compatibility. |
