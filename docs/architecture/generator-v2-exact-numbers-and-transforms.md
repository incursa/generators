# Generator v2 exact numbers and declarative transforms

Generator v2 represents portable numeric intent without passing values through binary floating point. Exact integers, decimal coefficients and scales, and rational numerators and denominators are base-10 strings in external definitions and immutable semantic IR. Approximate values carry a canonical value, positive precision, and exactly one positive absolute or relative error. This makes approximation explicit instead of silently weakening an exact value.

Integers use canonical base-10 digits. Exact decimals may not retain redundant trailing coefficient zeroes when the scale is positive. Rational denominators are positive and numerator/denominator pairs must be reduced to lowest terms. These rules make one semantic value produce one deterministic IR representation. Invalid, noncanonical, or incomplete values stop semantic compilation with source-mapped diagnostics.

Atomic definitions may declare named transforms to another generated atomic definition. A transform is one of:

- `scale`: multiplication by a nonzero exact or explicitly approximate scale;
- `affine`: multiplication by a nonzero scale followed by an offset; or
- `external`: a named, context-required evaluator capability.

Every transform declares its target, direction, exactness, inverse and composition permissions. Fixed and affine transforms also declare overflow and rounding behavior. Optional domain and range intervals use exact-number endpoints and inclusive/exclusive bounds. Empty or nondeterministically ordered intervals are rejected. Bidirectional transforms cannot forbid inversion, and an exact transform cannot use approximate coefficients.

Executable expressions, snippets, reflection types, and target-language templates are not transform semantics. External transforms name a bounded capability such as `example.context`; a backend must explicitly advertise `transform.external.example.context`. Generator v2 does not execute it.

Capability-profile overrides opt definitions into fixed, affine, or external transforms. Backend profiles independently declare exact-number kinds, transform forms, exactness modes, overflow and rounding policies, inverse/composition policies, numeric limits, and external evaluator capabilities. Lowering fails with `GENV24xx` diagnostics when a target cannot preserve the contract. It never truncates, rounds, substitutes a process-local handle, or changes a canonical identity implicitly.

When numeric atomic definitions carry quantity contracts, fixed and affine transforms additionally require identical dimensions and directionally compatible semantic kinds. A quantity-aware endpoint cannot use such a transform with a quantity-unaware endpoint. Named external contextual transforms may deliberately cross dimensions. See `generator-v2-quantity-semantics.md`.

This substrate is deliberately domain-neutral. Generator v2 owns representation, validation, negotiation, and deterministic IR. ReferenceData and downstream repositories retain ownership of dimension and semantic-kind vocabularies, units, currencies, exchange rates, catalog provenance acquisition, compatibility facts, and runtime contextual conversion services.
