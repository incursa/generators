# Retired generator surfaces

The generator package registers only file patterns that have a supported parser, validator, emitter, documentation contract, and test path. The following historical surfaces were dormant or unsupported and are deliberately not discovered.

## `*.fast.json`

The package previously added `*.fast.json` files to Roslyn `AdditionalFiles`, but no source generator accepted that suffix. Builds therefore appeared to opt into generation while producing nothing.

There is no automatic reinterpretation:

- use `*.fastid.json` only when the definition intentionally targets the optional `Incursa.FastId` integration, enable `IncursaEnableFastIdIntegration`, and reference its runtime assembly;
- otherwise migrate the value to a Generator v2 `*.atomic.json` definition with an explicit portable storage type.

Renaming a file without choosing one of those contracts is not a valid migration.

## `*_generate.xml`

The package previously added `_generate.xml` files to Roslyn `AdditionalFiles`, but no active incremental generator selected them. Roslyn discovery has been removed.

Supported XML application-definition workflows use `Incursa.Generators.Tool` with an explicit application-definition configuration and deterministic `generate --write` or `generate --check` commands. Legacy XML parsing entry points retained inside specific generators are direct integration/test seams; they do not make arbitrary XML files supported AdditionalFiles.

## Generic-backed generator types

`GenericBackedTypeSourceGenerator` had an empty candidate-suffix set and its direct wrapper always returned no output. `GenericBackedTypeGenerator` was reachable only as an uncontracted implementation class. Both types have been removed.

Choose a supported definition family instead:

- `*.atomic.json` for one primitive-backed validated value;
- `*.composite.json` for multiple logical parts with one canonical representation;
- a documented legacy suffix only when its retained contract is required.

## Value-converter configuration

The former mutable process-global `ValueConverterConfig.IsEnabled` switch was already removed. Use the immutable per-compilation MSBuild property instead:

```xml
<PropertyGroup>
  <IncursaGenerateValueConverters>true</IncursaGenerateValueConverters>
</PropertyGroup>
```

The default remains `false`. Generator behavior must not depend on mutable process-global state because compiler-server processes can host concurrent builds.
