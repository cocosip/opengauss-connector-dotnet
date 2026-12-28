# CI/CD and package releases

The [workflow](../.github/workflows/ci-cd.yml) follows the shared connector conventions used by
`obconnector-dotnet` and `kbconnector-dotnet`. The version comes only from `Directory.Build.props`;
use a standard `major.minor.patch` version with an optional prerelease suffix such as
`0.3.0-preview.1`. The repository has no `global.json`; the default SDK line is .NET 10. CI installs
the .NET 8, 9 and 10 SDK lines on both operating systems, whose runtimes run the tests and package
consumers. `global.json` only selects `Microsoft.Testing.Platform` as the `dotnet test` runner; it does
not pin an SDK version.

| Trigger | Validation | Publication |
| --- | --- | --- |
| Push to `master` | Full Windows/Linux matrix; Windows also packs and verifies the packages | None |
| Pull request targeting `master` | Full Windows/Linux matrix, tests only | None |
| Manual workflow dispatch | Full Windows/Linux matrix, tests only (even when dispatched on a tag) | None |
| Push `v<Version>` or `<Version>` tag | Validate tag/version/HEAD and a clean tree, generate notes, then the full matrix | NuGet packages (and symbol packages), then GitHub Release (marked prerelease for a prerelease version) |

Other branches and non-version tags do not trigger the workflow. Concurrent pull-request runs replace
older runs for the same pull request; `master` and tag runs are never cancelled.

## What each job does

`build-and-test` runs on `windows-latest` and `ubuntu-latest`:

1. Resolve the version with `eng/Resolve-Version.ps1` and, on a version tag push, validate the tag and
   generate `artifacts/packages/RELEASE_NOTES.md` with `eng/New-ReleaseNotes.ps1`.
2. Run the release-tooling self-test `eng/Test-ReleaseNotes.ps1`.
3. Set up the .NET 8, 9 and 10 SDK lines (providing the runtimes the tests and consumers need), cache
   and restore.
4. Build `OpenGaussConnector.slnx` in Release once.
5. Run `eng/Test-Offline.ps1 -Configuration Release -NoBuild`: dependency injection, extensions and the
   offline core fixtures on the `net8.0`, `net9.0` and `net10.0` assets. TRX files go to
   `artifacts/test-results` (per project and target framework) and are uploaded for each OS, including
   failed runs.
6. Only on a `master` push or a version tag push, and only on Windows: `eng/Verify-Packages.ps1 -NoBuild`
   packs the seven packages and their symbol packages into `artifacts/packages`, inspects every asset,
   dependency group and symbol file, and builds and runs throwaway consumers (including a net48 one).
   `eng/Assert-PackageVersions.ps1` then checks the packages against the configuration, and the checker
   plus `release.json` are staged into `artifacts/packages`. The `nuget-packages` artifact keeps the
   packages, notes, checker and configuration for 30 days.

Suites that need a database server are not part of the pipeline because the runners have no openGauss
instance; run them locally with `OPENGAUSS_TEST_DB` as described in
[development progress](opengauss-connector-progress.md).

## Publishing

`publish` runs only for a `push` of a version tag, after the whole OS matrix succeeds. It never checks
out, restores, builds or packs source. It downloads `nuget-packages`, runs the artifact's own
`Assert-PackageVersions.ps1` against the tag, version, repository, license, README, icon and five
assemblies, then:

1. Exchanges the GitHub OIDC token for a NuGet temporary key (`NuGet/login@v1`; no long-lived secret).
2. Pushes every `*.nupkg` to nuget.org with `--skip-duplicate`; pushing a `.nupkg` publishes the matching
   `.snupkg` symbol package.
3. Creates the GitHub Release from the tag with `RELEASE_NOTES.md` as its notes and the packages as
   assets. Prerelease versions are marked as prereleases.

Only the tag-push `publish` job has `contents: write` and `id-token: write`; every other job is
read-only. Configure a nuget.org trusted publishing policy for GitHub owner `cocosip`, repository
`opengauss-connector-dotnet`, workflow file `ci-cd.yml` and no GitHub Environment. The publisher profile
defaults to `virtual`; override the repository variable `NUGET_USER` if that profile name differs.

## Release notes and shared scripts

`eng/release.json` is the per-repository configuration: product name, repository URL, package list,
license, icon, required package documents and footer lines. `eng/New-ReleaseNotes.ps1` validates the tag
against `Directory.Build.props`, requires the tag to point at HEAD and the tracked tree to be clean,
compares against the previous **final** release (checkpoints and prerelease tags are skipped), excludes
merge commits and writes the install commands, an optional `docs/release-notes/<version>.md`, the commit
list and the footer lines. `eng/Resolve-Version.ps1`, `eng/New-ReleaseNotes.ps1`,
`eng/Test-ReleaseNotes.ps1` and `eng/Assert-PackageVersions.ps1` are the same in the sibling connector
repositories; only `release.json` differs.

## Preparing a release

1. Update `<Version>` in `Directory.Build.props`.
2. Run `./eng/Test-ReleaseNotes.ps1` and `./eng/Verify-Packages.ps1 -NoBuild` after a Release build.
3. Commit on `master` and wait for the `master` push workflow to pass (it packs and verifies the
   packages).
4. Create and push an annotated or lightweight tag equal to the version, optionally prefixed with a
   lowercase `v`, at that commit. Publishing the tag runs the workflow; a version with a prerelease
   suffix produces a GitHub prerelease.

## Local checks and limits

```powershell
./eng/Test-ReleaseNotes.ps1
dotnet restore OpenGaussConnector.slnx
dotnet build OpenGaussConnector.slnx -c Release --no-restore
./eng/Test-Offline.ps1 -Configuration Release -NoBuild
./eng/Verify-Packages.ps1 -Configuration Release -NoBuild
./eng/Assert-PackageVersions.ps1 -PackageDirectory artifacts/packages -Version 0.2.2
```

These checks and the hosted workflow automate engineering verification and publication mechanics; they
do not replace live database acceptance. Real openGauss server evidence is recorded in
[development progress](opengauss-connector-progress.md).
