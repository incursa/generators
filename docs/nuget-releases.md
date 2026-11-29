# NuGet releases

The two packages in this repository use ordinary semantic versions. Calendar- or date-based package versions are intentionally rejected by CI.

Package versions are declared in both the project file and `eng/package-versions.json`. The validation script requires them to match and rejects a major version in the range 2000 through 2099.

The one-time migration baseline is `3000.0.0`. NuGet already contains date-based releases through `2026.9.10.210`, so the first semantic version must sort above those immutable versions for normal upgrade discovery. `3000` is a migration epoch, not a year; later releases increment major, minor, or patch according to compatibility rather than the calendar. Existing date-based releases should be deprecated after the replacement package is verified on NuGet.org.

The packages release independently:

- `generator`: `Incursa.Generators`
- `tool`: `Incursa.Generators.Tool`

A normal push builds, packs, and validates both packages, but does not publish either one. Publishing requires one of these explicit actions:

1. Run the `Main/Release CI/CD` workflow manually, select a release group, and enable `publish_packages`.
2. Push a release-group tag named `generator-v<version>` or `tool-v<version>`.

Before requesting a release, update the selected package's project version and its matching entry in `eng/package-versions.json`. The workflow publishes only the selected release group. It creates a source-bound manifest containing the exact package identity and SHA-256, then calls the organization-owned `public-nuget-promote.yml` workflow pinned to a reviewed commit.

Public promotion uses the protected `public-nuget-publish` environment and the organization-managed NuGet credential. The shared workflow revalidates the immutable artifact before and after approval, requires the explicit package-ID allowlist, rejects an existing public version, publishes without `--skip-duplicate`, and verifies the version through NuGet's flat-container API. Repository workflows must not publish directly with a repository-level API key.

Local validation:

```powershell
./eng/Test-PackageVersions.ps1
dotnet restore Incursa.Generators.slnx
dotnet build Incursa.Generators.slnx --configuration Release --no-restore
./eng/Pack-Packages.ps1 -ReleaseGroup all -NoBuild -NoRestore
./eng/Test-PackageArtifacts.ps1 -ReleaseGroup all
```
