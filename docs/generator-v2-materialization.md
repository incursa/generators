# Generator v2 materialized C#

Portable catalog, atomic, and composite definitions can use the same C# emitter through either Roslyn incremental generation or deterministic checked-in source. Materialization is useful when generated code must be reviewed, consumed without an analyzer, or verified for drift.

## Commands

```powershell
incursa-appdefs generate --input definitions --output Generated --write
incursa-appdefs generate --input definitions --output Generated --check
```

`--write` creates or updates generated files and `.incursa-generation.manifest.json`. It deletes only stale files carrying the Incursa materialization ownership header. `--check` performs no writes and exits with code `1` for a missing, edited, stale, unexpected owned, manifest, or selection-scope artifact.

Large definition sets can repeat `--include`; logical paths are relative to the input directory and use `/` separators:

```powershell
incursa-appdefs generate --input definitions --output Generated --write `
  --include catalogs/core.catalog.json `
  --include values/code.atomic.json
```

The manifest pins selected logical paths, normalized input hashes, schema and IR versions, definition profiles, semantic hashes, backend version, output hashes, and artifacts. It deliberately contains no timestamps, absolute paths, machine names, or internal indexes. Canonical serialized values—not internal layout or definition ordering—remain persistence identities.

Generated files carry deterministic review metadata: logical definition source, engine/schema/IR/profile/backend versions, and a SHA-256 hash of the emitter payload. The materialization header is comments only; switching delivery modes does not change the generated public API or canonical serialization behavior.

## Repository and CI policy

For committed source, commit both `*.g.cs` files and the manifest, then run `--check` in CI. For ephemeral verification, write to a temporary directory and immediately run `--check`. If generated files should remain local, ignore the chosen output directory rather than globally ignoring all `*.g.cs`; broad ignores hide intentional committed output from review.

Materialization performs no network access after the tool and declared inputs are available. The tool references the runtime-light C# backend, not Roslyn.

The repository keeps a reviewable example under `examples/materialization/generated`. Equivalent CI steps are:

```yaml
- run: dotnet tool restore
- run: incursa-appdefs generate --input examples/materialization/definitions --output examples/materialization/generated --check
- run: incursa-appdefs generate --input examples/materialization/definitions --output ${{ runner.temp }}/incursa-generated --write
- run: incursa-appdefs generate --input examples/materialization/definitions --output ${{ runner.temp }}/incursa-generated --check
```

Visual Studio and Rider treat the outputs as ordinary compiler inputs and support navigation into them. Ownership and provenance headers make generated files recognizable without IDE-specific generated-file folders.
