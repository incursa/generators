# NuGet releases

The two packages in this repository use ordinary semantic versions. Calendar- or date-based package versions are intentionally rejected by CI.

Package versions are declared in both the project file and `eng/package-versions.json`. The validation script requires them to match and rejects a major version in the range 2000 through 2099.

The replacement version line starts at `3.0.0`. This is an explicitly approved breaking reset from the historical date-based releases through `2026.9.10.210`; it intentionally does not preserve version precedence with those immutable versions. Once both `3.0.0` replacement packages are published and verified, the release jobs unlist every historical date-based version from NuGet.org search. Exact-version restores remain available, as required by NuGet.org's unlisting model.

The packages release independently:

- `generator`: `Incursa.Generators`
- `tool`: `Incursa.Generators.Tool`

A normal push builds, packs, and validates both packages, but does not publish either one. Publishing requires one of these explicit actions:

1. Run the `Main/Release CI/CD` workflow manually, select a release group, and enable `publish_packages`.
2. Push a release-group tag named `generator-v<version>` or `tool-v<version>`.

Before requesting a release, update the selected package's project version and its matching entry in `eng/package-versions.json`. The workflow publishes only the selected release group. It calls the organization-owned `publish-nuget-dual` action from the public `incursa/public-workflows` repository, pinned to a reviewed commit.

Public promotion uses the protected `public-nuget-publish` environment, a short-lived NuGet.org API key issued through GitHub OIDC, and the organization-managed Incursa public-feed credential. The shared action requires an explicit package-ID allowlist, records package identities and SHA-256 values, publishes first to the Incursa public feed and then to NuGet.org, and verifies byte-equivalent content from both feeds. A partial retry resumes only when existing public content matches. Repository workflows must not publish directly with a long-lived repository-level NuGet key.

The `generator-v3.0.0` and `tool-v3.0.0` release jobs perform a one-time, explicit unlisting of their recorded date-based NuGet.org versions only after the matching `3.0.0` package has been published and verified. Unlisting is intentionally scoped to those two tags and does not run for later releases.

Local validation:

```powershell
./eng/Test-PackageVersions.ps1
dotnet restore Incursa.Generators.slnx
dotnet build Incursa.Generators.slnx --configuration Release --no-restore
./eng/Pack-Packages.ps1 -ReleaseGroup all -NoBuild -NoRestore
./eng/Test-PackageArtifacts.ps1 -ReleaseGroup all
```
