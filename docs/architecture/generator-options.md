# Immutable generator options

Generator configuration is part of the Roslyn incremental input graph. It is never stored in mutable process-global state, so concurrent compilations in the same compiler server cannot influence one another.

## MSBuild properties

| Property | Default | Accepted values | Effect |
| --- | --- | --- | --- |
| `GeneratedCodeLicenseHeader` | empty | any string | Adds the supplied header to generated C# output. |
| `IncursaGenerateValueConverters` | `false` | `true` or `false`, case-insensitive | Emits Entity Framework Core `ValueConverter` source for supported legacy backed-type definitions. |

The package's transitive props declare both properties as `CompilerVisibleProperty` items. Roslyn therefore receives their values through `AnalyzerConfigOptionsProvider`, and the immutable option value participates in incremental equality.

An empty or omitted `IncursaGenerateValueConverters` value means `false`, preserving existing generated output. Any other value reports error `BG007`; affected converter-capable generators emit no source for that invalid configuration. Enabling converters requires the consuming project to reference the Entity Framework Core APIs used by the emitted source. The generator package does not add that runtime dependency.

```xml
<PropertyGroup>
  <GeneratedCodeLicenseHeader>// Copyright (c) Example</GeneratedCodeLicenseHeader>
  <IncursaGenerateValueConverters>true</IncursaGenerateValueConverters>
</PropertyGroup>
```

## Compatibility and migration

The former public `ValueConverterConfig.IsEnabled` process-global switch was unsafe under compiler-server concurrency and has been removed. Projects that attempted to mutate it must use the MSBuild property above. The default remains converter generation disabled.

Direct CLI/test wrappers such as `GenerateFromFiles` retain deterministic converter-disabled behavior. Backend or materialization frontends that need converter generation should model the choice as an explicit request/profile input rather than recreating ambient state.
