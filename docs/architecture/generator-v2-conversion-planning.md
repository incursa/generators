# Generator v2 conversion planning runtime

Generator v2 provides backend-neutral conversion planning contracts in the subordinate `Incursa.Generators.Engine.Conversions` namespace. Generated quantity-specific APIs remain the everyday surface: a generated facade such as `MassConversions` owns one default `ConversionEnvironment<MassUnit>`, while `Mass.From(...).To(...)` delegates to that facade. The generic planner, descriptors, cache, diagnostics, and exact arithmetic do not add domain names to the ordinary generated namespace.

The runtime is domain neutral. It contains no unit, currency, measurement, ERP, or authority facts. Domain owners project sparse, provenance-bearing `ConversionDescriptor<TUnit>` instances from pinned source data. A compiled `ConversionPlan<TUnit>` preserves every selected descriptor identity, authority identity, source reference, direction, and exactness disposition. The composed plan is derived evidence and never represents itself as an original authority fact.

## Planning order and traversal rules

`ConversionPlanner<TUnit>` uses deterministic multi-criteria Dijkstra traversal. Input descriptors are copied, validated for unique identities, and ordered by ordinal descriptor identity before traversal. Viable paths are ranked in this order:

1. entirely exact paths before paths containing an approximate relationship;
2. the best authority-policy rank, considering both the worst rank and aggregate rank;
3. the fewest safely composable steps; and
4. ordinal descriptor-path identity only for deterministic selection among equivalent results.

Equal-ranked paths that produce different exact affine transforms are reported as `AmbiguousPath`; ordinal ordering never hides a semantic conflict. Equivalent tied paths select the ordinal descriptor path, making results independent of input enumeration order.

Reverse traversal requires an invertible descriptor and a nonzero resolved scale. A path containing more than one relationship requires every relationship in the path to be composable. Effective intervals, authority allowlists/rank overrides, exactness policy, required context keys, and contextual-provider applicability are enforced before an edge enters the search.

## Exact composition and evaluation

`ExactRational` normalizes arbitrary-precision integer numerator/denominator pairs. `ExactAffineTransform` composes `y = scale * x + offset` without converting coefficients to a bounded numeric representation. Decimal evaluation happens only after a complete plan has been selected. Overflow and other arithmetic failures therefore produce `NumericFailure`, distinct from graph resolution.

GEN-CONV-02 owns the richer significant-digit, stated-resolution, uncertainty, and rounding contract. GEN-CONV-01 preserves the exact-versus-approximate disposition and does not invent precision metadata.

## Cache and environment isolation

`ConversionEnvironment<TUnit>` owns a thread-safe lazy plan cache. Its immutable definition-set identity is part of every plan, and separate environments never share cache state. A semantic cache key includes source, target, policy identity, effective instant, stable context identity, and contextual-provider identity.

Context values without a stable cache identity bypass the shared cache. A contextual provider without a stable identity also bypasses it. This prevents transaction-local or mutable context from contaminating a default environment. `Precompute` resolves ordinary cache entries and is an optional idempotent startup optimization; automatic first-use resolution remains the default.

## Failure contract

Nonthrowing `TryResolve` and `TryConvert` return typed statuses for:

- no permitted path;
- conflicting equally preferred paths;
- missing context; and
- numeric evaluation failure.

Throwing `Resolve` and `Convert` use `ConversionPathNotFoundException`, `ConversionAmbiguousPathException`, `ConversionContextMissingException`, and `ConversionNumericEvaluationException`. The no-path exception records graph identity, source, target, and policy identity. It does not claim that either endpoint is invalid.

## Evidence boundary

The runtime design is informed by the Incursa-authored prototype pinned at commit `c839b88`, but the production implementation is independently tested against repository conventions. The prototype is implementation evidence, not an authority source. Generator 4.0.0 remains the single generator pipeline; this runtime does not introduce another generator or an external implementation dependency.
