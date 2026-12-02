# Quantity conversion API prototype

This runnable spike tests a static everyday API backed by a sparse conversion
graph, exact transform composition, deterministic path planning, and a shared
plan cache.

## Everyday API

`MassUnit` is the enum-like unit catalog. `Mass` is a measured amount paired
with one of those units.

```csharp
var source = Mass.From(16m, MassUnit.Ounce);
var kilograms = source.To(MassUnit.Kilogram);

decimal directValue = MassConversions.Convert(
    180m,
    MassUnit.Pound,
    MassUnit.Kilogram);
```

The generated composite still owns the portable `Create` contract. The partial
quantity declaration adds `From` as the intended consumer-facing factory.

## Precomputation

Applications can populate the shared default cache during startup. Repeating a
profile is safe and does not compile the same plan twice.

```csharp
MassConversions.Precompute(MassConversions.Profiles.UnitedStates);
```

The profile compiles pound-to-kilogram, ounce-to-kilogram, and the reverse
kilogram-to-ounce plan. The latter two are derived from the sparse authoritative
edges rather than stored as additional source facts.

## Advanced API

Infrastructure that ordinary consumers should not need is under the
`QuantityConversionPrototype.Conversion` namespace:

- `ConversionDescriptor<TUnit>` represents a sparse source relationship.
- `ConversionPlan<TUnit>` preserves the selected steps and composed transform.
- `ConversionEnvironment<TQuantity, TUnit>` isolates a custom definition set.
- `ConversionOptions` supplies as-of, context, and approximation policy.

A consumer with local definitions can opt out of the static default:

```csharp
using QuantityConversionPrototype.Conversion;

ConversionEnvironment<Mass, MassUnit> custom =
    MassConversions.CreateEnvironment(localExtensions);
```

This factory combines the immutable generated definitions with the supplied
local extensions. Advanced consumers that need to replace the entire edition
can call `ConversionEnvironment<Mass, MassUnit>.Create(...)` directly.

The default environment uses a thread-safe `Lazy<ConversionPlan<TUnit>>` cache.
Contextual requests without a stable `ContextCacheKey` deliberately bypass the
cache so mutable or transaction-specific context cannot leak between calls.

## Planning behavior

The planner uses deterministic multi-criteria Dijkstra traversal. It rejects
inapplicable edges before searching and ranks viable paths by:

1. exact before approximate;
2. authority rank;
3. hop count;
4. stable descriptor identity.

Reverse traversal is available only for invertible definitions. Multi-edge
paths are available only when every traversed definition is composable. Exact
rational and affine transforms are composed into one executable plan, while
the original descriptor path remains available for provenance.

The immutable `MassConversionData` table represents the desired generated
projection of canonical ReferenceData conversion facts. It remains
hand-authored in this spike: the API and behavior should be approved before a
portable transform-set schema is standardized.

## Run the prototype

```powershell
dotnet run --project src/Incursa.Generators.Tool -- generate `
  --input examples/quantity-conversion-prototype/definitions `
  --output examples/quantity-conversion-prototype/generated --write

dotnet run --project examples/quantity-conversion-prototype/QuantityConversionPrototype.csproj
```
