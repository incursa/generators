# Runtime integration boundary

Generator v2 core output is runtime-light and BCL-only. Catalog, atomic, and composite semantics define canonical identity, parsing, validation, equality, ordering, formatting, and serialization intent without taking dependencies on application frameworks. A selected backend may emit platform APIs already included in its supported runtime profile, such as `System.Text.Json` for the supported .NET profile, but an optional framework never becomes an implicit core dependency.

## C# integration decisions

| Surface | Decision | Opt-in | Consumer dependency | Compatibility direction |
|---|---|---|---|---|
| Entity Framework Core `ValueConverter` | Keep as an explicit legacy integration | `IncursaGenerateValueConverters` | A compatible `Microsoft.EntityFrameworkCore` reference | Move to a separately versioned adapter or companion package after the v2 C# backend contract stabilizes. |
| FluentValidation DTO/entity output | Freeze and migrate | `IncursaEnableFluentValidationIntegration` | A compatible `FluentValidation` reference | Existing definitions remain available behind the opt-in. New domain models should use v2 families plus application-owned validation. Retirement is tracked by the legacy-surface migration task. |
| `Incursa.FastId` backed output | Quarantine and migrate | `IncursaEnableFastIdIntegration` | The legacy `Incursa.FastId` assembly | No public package closure is assumed. Migrate stable persisted values to an atomic signed-integer definition before retirement. |
| `System.ComponentModel.TypeConverter` | Keep in BCL C# profiles where declared | none beyond the profile capability | BCL | It is a platform conversion surface, not a third-party integration. |
| `System.Text.Json` scalar and property-name conversion | Keep in the supported modern .NET C# profile | profile capability | Supported .NET runtime | Scalar values and dictionary keys use the same canonical identity. Other serializers require separate integrations. |

The generator checks both authorization and availability. A legacy definition without its opt-in reports `BG008`. An enabled integration whose required type is absent from the consumer compilation reports `BG009`. No source that references the missing integration is emitted.

## Packaging and versioning

`Incursa.Generators` carries analyzers, build assets, schemas, and the backend-neutral engine. It declares no Entity Framework Core, FluentValidation, or FastId runtime dependency. Integration package versions are selected and upgraded by the consuming application because their compatibility follows the host framework, not the generator package.

The package qualification lane builds one consumer with only runtime/BCL dependencies and a second consumer that explicitly references current supported Entity Framework Core and FluentValidation packages. The latter proves that opt-in integration output compiles and executes without leaking the analyzer assembly into the runtime closure. FastId remains locally qualified by generator tests because no independently restorable public package is part of this repository's release contract.

## Identity invariant

Adding or removing an integration cannot change a generated value's canonical serialized identity, normalization, equality, or hash behavior. Framework adapters translate the already-defined core contract; they do not define it. Internal indexes and generated layout are never persistence identities.

Arbitrary target-language code injection is not an integration mechanism. New integrations must negotiate explicit backend capabilities, have deterministic output, identify their runtime dependency, and include package-only compatibility tests.
