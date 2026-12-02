# Generator v2 conversion planning runtime

Generator v2 provides backend-neutral conversion planning contracts in the subordinate `Incursa.Generators.Engine.Conversions` namespace. Generated quantity-specific APIs remain the everyday surface: a generated facade such as `MassConversions` owns one default `ConversionEnvironment<MassUnit>`, while `Mass.From(...).To(...)` delegates to that facade. The generic planner, descriptors, cache, diagnostics, and exact arithmetic do not add domain names to the ordinary generated namespace.

The runtime is domain neutral. It contains no unit, currency, measurement, ERP, or authority facts. Domain owners project sparse, provenance-bearing `ConversionDescriptor<TUnit>` instances from pinned source data. A compiled `ConversionPlan<TUnit>` preserves every selected descriptor identity, authority identity, source reference, direction, and exactness disposition. The composed plan is derived evidence and never represents itself as an original authority fact.

## Planning order and traversal rules

`ConversionPlanner<TUnit>` uses deterministic multi-criteria Dijkstra traversal. Input descriptors are copied, validated for unique identities, and ordered by ordinal descriptor identity before traversal. Viable paths are ranked in this order:

1. entirely exact paths before paths containing an approximate relationship;
2. the best authority-policy rank, considering both the worst rank and aggregate rank;
3. the fewest safely composable steps; and
4. ordinal descriptor-path identity only for deterministic selection among equivalent results.

Equal-ranked paths that produce different exact affine transforms, precision dispositions, or ordered precision-boundary behavior are reported as `AmbiguousPath`; ordinal ordering never hides a semantic conflict. Equivalent tied paths select the ordinal descriptor path, making results independent of input enumeration order.

Reverse traversal requires an invertible descriptor and a nonzero resolved scale. A path containing more than one relationship requires every relationship in the path to be composable. Effective intervals, authority allowlists/rank overrides, exactness policy, required context keys, and contextual-provider applicability are enforced before an edge enters the search.

## Exact composition and evaluation

`ExactRational` normalizes arbitrary-precision integer numerator/denominator pairs. `ExactAffineTransform` composes `y = scale * x + offset` without converting coefficients to a bounded numeric representation. Decimal evaluation happens only after a complete plan has been selected. Overflow and other arithmetic failures therefore produce `NumericFailure`, distinct from graph resolution.

Mathematical exactness, decimal representability, source-stated precision, and output rounding are separate contracts:

- `ConversionExactness.Exact` means the authority relationship and its rational or affine coefficients are mathematically exact. A finite decimal spelling does not limit an exact definition; for example, an exact rational scale remains exact through composition even when its eventual decimal evaluation is non-terminating.
- `ConversionPrecision` describes an approximate source relationship. It is either `Stated`, with one or more positive significant-digit, decimal-resolution, absolute-uncertainty, relative-uncertainty, or evaluation-boundary rounding declarations, or explicitly `Unknown`. An approximate descriptor cannot claim exact precision, and an exact descriptor cannot silently acquire approximate limitations.
- `ConversionPrecisionDisposition` is derived with the plan. It preserves the limiting significant digits, conservatively propagates output resolution and absolute uncertainty through later scale factors, includes the cross-term when a later relative bound amplifies earlier absolute uncertainty, and combines relative uncertainty for purely multiplicative paths. Relative uncertainty across an affine offset or an inverse interval that reaches zero is reported as unsupported instead of being converted into a false bound; when the inverse interval is unbounded, the aggregate does not expose a partial finite absolute bound either.
- `ConversionEvaluationPolicy` is the only place that requests output rounding. Plan selection and caching do not depend on the rounding mode. If a source requires rounding, evaluation without an explicit policy fails as `UnsupportedPrecision`. Unknown source precision also cannot be rounded by assumption.

Precision is carried by every `ConversionStep<TUnit>` with its descriptor identity, authority, source reference, and direction. Inversion preserves approximation. Absolute resolution and uncertainty are mapped into the reversed output unit; relative uncertainty uses the conservative reciprocal bound when it is below one and is otherwise reported as unsupported. Caching and precomputation preserve the `Exact`, `Stated`, or `Unknown` disposition. `ConversionPrecision` and its exact-rational components also preserve that disposition in ordinary `System.Text.Json` envelopes; the runtime does not define a canonical wire format for a complete generic descriptor or compiled plan.

When precision rounding is requested, the evaluator computes the exact affine result first and rounds once. Each significant-digit quantum is derived at its relationship's intermediate output magnitude and propagated through later scales; the final boundary is the coarser of those propagated quanta and the derived decimal resolution. Exact later offsets therefore cannot invent precision that an earlier approximate source did not provide. A zero-scale relationship eliminates earlier significant-digit, resolution, uncertainty, and rounding limitations because its constant output no longer depends on the earlier value; approximation provenance remains part of the selected path. An exact zero is already valid at any significant-digit boundary. Supported modes are to-even, midpoint-away-from-zero, toward zero, floor, and ceiling. A final nonzero result below the `decimal` representation boundary is `Underflow`; a result above it is `Overflow`. Unsupported precision and general arithmetic failures have separate `ConversionNumericFailureKind` values. The decimal evaluator cannot produce a non-finite value; a future backend with a non-finite representation must use the reserved `NonFinite` classification rather than folding it into overflow.

For example, a caller that deliberately accepts approximate paths and applies the plan's stated precision can use:

```csharp
var options = ConversionOptions.ForEvaluation(
    new ConversionEvaluationPolicy(
        applyPrecisionRounding: true,
        ConversionRoundingMode.ToEven),
    new ConversionPolicy(allowApproximate: true));

var evaluation = environment.TryConvert(value, source, target, options);
```

Leaving `applyPrecisionRounding` false preserves the unrounded decimal evaluation unless a selected source relationship explicitly requires boundary rounding. No default invents significant digits, uncertainty, or a rounding mode.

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
