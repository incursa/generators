# Immutable generator options

Generator configuration is part of the Roslyn incremental input graph. It is never stored in mutable process-global state, so concurrent compilations in the same compiler server cannot influence one another.

## MSBuild properties

| Property | Default | Accepted values | Effect |
| --- | --- | --- | --- |
| `GeneratedCodeLicenseHeader` | empty | any string | Adds the supplied header to generated C# output. |
| `IncursaGenerateValueConverters` | `false` | `true` or `false`, case-insensitive | Emits Entity Framework Core `ValueConverter` source for supported legacy backed-type definitions. |
| `IncursaEnableFluentValidationIntegration` | `false` | `true` or `false`, case-insensitive | Enables legacy DTO/entity generation, which emits FluentValidation APIs. |
| `IncursaEnableFastIdIntegration` | `false` | `true` or `false`, case-insensitive | Enables legacy FastId-backed generation, which emits `Incursa.FastId` APIs. |

The package's transitive props declare all properties as `CompilerVisibleProperty` items. Roslyn therefore receives their values through `AnalyzerConfigOptionsProvider`, and the immutable option value participates in incremental equality.

An empty or omitted Boolean property means `false`. Any other value reports error `BG007`; affected generators emit no source for that invalid configuration. A definition that requires an optional legacy integration without its opt-in reports `BG008`. An enabled integration whose required type is absent from the compilation reports `BG009` and emits no integration-dependent source.

The generator package never supplies these runtime dependencies. Consumers that opt in must reference Entity Framework Core, FluentValidation, or the legacy `Incursa.FastId` assembly themselves. Core catalog, atomic, and composite profiles do not use those integrations and remain BCL-only.

```xml
<PropertyGroup>
  <GeneratedCodeLicenseHeader>// Copyright (c) Example</GeneratedCodeLicenseHeader>
  <IncursaGenerateValueConverters>true</IncursaGenerateValueConverters>
  <IncursaEnableFluentValidationIntegration>true</IncursaEnableFluentValidationIntegration>
</PropertyGroup>
```

## Compatibility and migration

The former public `ValueConverterConfig.IsEnabled` process-global switch was unsafe under compiler-server concurrency and has been removed. Projects that attempted to mutate it must use the MSBuild property above. The default remains converter generation disabled.

DTO/entity and FastId definitions are legacy integration surfaces. They now require explicit opt-in so an unrelated definition cannot introduce a runtime package requirement. New value definitions should use the Generator v2 type families. See [Runtime integration boundary](runtime-integration-boundary.md) for retention and migration decisions.

Direct CLI/test wrappers such as `GenerateFromFiles` retain deterministic converter-disabled behavior. Backend or materialization frontends that need converter generation should model the choice as an explicit request/profile input rather than recreating ambient state.
