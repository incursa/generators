# NuGet releases

The two packages in this repository use ordinary semantic versions. Calendar- or date-based package versions are intentionally rejected by CI.

Package versions are declared in both the project file and `eng/package-versions.json`. The validation script requires them to match and rejects a major version in the range 2000 through 2099.

The replacement version line started at `3.0.0`, an explicitly approved breaking reset from historical date-based releases. Those immutable historical versions were unlisted after the `3.0.0` packages were published and verified; exact-version restores remain available under NuGet.org's unlisting model. The completed Generator v2 implementation advances both packages to `4.0.0` because the already-published `3.0.0` artifacts predate that work and cannot be replaced.

The packages release independently:

- `generator`: `Incursa.Generators`
- `tool`: `Incursa.Generators.Tool`

A normal push builds, packs, and validates both packages, but does not publish either one. Publishing requires one of these explicit actions:

1. Run the `Main/Release CI/CD` workflow manually, select a release group, and enable `publish_packages`.
2. Push a release-group tag named `generator-v<version>` or `tool-v<version>`.

Before requesting a release, update the selected package's project version and its matching entry in `eng/package-versions.json`. The workflow publishes only the selected release group. It calls the organization-owned `publish-nuget-trusted` action from the public `incursa/public-workflows` repository, pinned to a reviewed commit.

Public promotion uses the protected `public-nuget-publish` environment and a short-lived NuGet.org API key issued through GitHub OIDC. The shared action requires an explicit package-ID allowlist, records package identities and SHA-256 values, publishes the validated package and its symbol package to NuGet.org, and verifies package content after NuGet.org applies its repository signature. A partial retry resumes only when existing public content matches. The release does not read the Incursa-feed publishing token or any stored NuGet.org API key.

Historical unlisting was a one-time `3.0.0` migration and is not part of the active release workflow. New releases never enumerate or derive date-based versions.

Local validation:

```powershell
./eng/Test-PackageVersions.ps1
dotnet restore Incursa.Generators.slnx
dotnet build Incursa.Generators.slnx --configuration Release --no-restore
./eng/Pack-Packages.ps1 -ReleaseGroup all -NoBuild -NoRestore
./eng/Test-PackageArtifacts.ps1 -ReleaseGroup all
./eng/Test-ReleaseQualification.ps1
```

These commands build local release candidates only. Publication remains an explicit, protected, owner-authorized action.
