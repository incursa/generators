# Quantity conversion API prototype

This runnable spike tests the proposed consumer API before adding a new portable
Generator contract.

```csharp
var source = Mass.Create(180m, MassUnit.Pound);
var kilograms = source.ConvertTo(MassUnit.Kilogram);

var detailed = source.ConvertToDetailed(
    MassUnit.Kilogram,
    new ConversionOptions { AsOf = new DateOnly(2026, 12, 1) });
```

The current Generator materializes `MassUnit` and `Mass` from the files under
`definitions/`. A partial declaration adds the generic
`IQuantityValue<Mass, MassUnit, decimal>` contract and the two conversion
methods.

The immutable `MassConversionData` table represents the intended generated
projection of canonical ReferenceData conversion facts. It is deliberately
hand-authored in this spike: the goal is to approve the API and runtime behavior
before standardizing a portable transform-set schema.

The resolver is data-driven. Three edges make every supported mass unit
reachable without pairwise methods. Reverse traversal and multi-edge paths are
used only when their descriptors permit inversion and composition.

Run the prototype:

```powershell
dotnet run --project src/Incursa.Generators.Tool -- generate `
  --input examples/quantity-conversion-prototype/definitions `
  --output examples/quantity-conversion-prototype/generated --write

dotnet run --project examples/quantity-conversion-prototype/QuantityConversionPrototype.csproj
```

Questions for review:

- Should the ordinary API return `Mass` or a result object?
- Are `ConvertTo` and `ConvertToDetailed` the right names?
- Should the built-in converter be implicit, injectable, or both?
- Should exact-number evaluation be a separate API from decimal evaluation?
- Which contextual conversions should require an asynchronous provider?
