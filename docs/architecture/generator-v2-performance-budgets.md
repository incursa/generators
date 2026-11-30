# Generator v2 performance budgets

Generator v2 treats performance as a versioned compatibility contract. The machine-readable contract is
[`GeneratorV2PerformanceBudgets.json`](../../tests/Incursa.Generators.Tests/GeneratorV2PerformanceBudgets.json), and the advisory test lane records the measured values in its TRX artifact.

## Enforced signals

The budget suite uses deterministic or process-local signals instead of shared-runner wall-clock thresholds:

- UTF-8 definition and generated-source sizes
- bytes allocated by a warmed generation call on the current test thread
- downstream Release PE size after compiling the generated source
- generated-artifact equality for a no-op incremental run
- the number of artifacts changed by a one-definition edit
- the selected small-catalog versus bounded matching surface

CPU and wall-clock durations are still recorded for trend analysis. They are observational because hosted runner contention, JIT state, antivirus activity, and machine class make hard elapsed-time assertions fragile. The legacy large-enum and metadata-catalog tests remain in the advisory lane, but their timing is observational; the versioned resource and incremental budgets are the gates.

## Fixtures and thresholds

The catalog matrix contains:

- 25-member simple catalog: exhaustive typed `Switch`/`Map` surface
- 250-member metadata catalog: bounded matching surface
- 2,000-member metadata catalog: large generation and downstream compilation

Catalog metadata remains static and does not change instance size. The C# backend deliberately emits the exhaustive typed matching overloads only for catalogs with at most 25 members. Larger catalogs use `SwitchDefined` and `MapDefined`, preventing quadratic API and downstream compilation growth.

Representative legacy DTO and multi-value definitions retain output-size budgets so adjacent generator families cannot grow unnoticed while the v2 engine is introduced.

## Changing a budget

A budget change must include:

1. before-and-after advisory evidence from the same environment;
2. the source or fixture change that explains the delta;
3. confirmation that no-op generation remains cached and a one-file edit changes only the expected artifact;
4. an explicit manifest version increment when the meaning or scenario set changes.

Do not raise a budget solely to make a failing run green. First determine whether the change is expected product surface, a measurement defect, or a regression. Canonical generated content and diagnostics remain the compatibility contract; internal timings and catalog indexes do not.

