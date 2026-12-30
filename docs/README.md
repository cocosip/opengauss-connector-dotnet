# OpenGaussConnector documentation

The root [README](../README.md) contains the package table with versions, target frameworks, quick start
examples and build commands. Current scope, implementation limits and verification evidence are maintained
in the documents below.

## Current status at a glance

- **0.2.3 release preparation** (version from `Directory.Build.props`) — seven packages: core,
  DependencyInjection, GeoJSON, Json.NET, NetTopologySuite, NodaTime and OpenTelemetry; five assets each
  (`netstandard2.0`, `netstandard2.1`, `net8.0`, `net9.0`, `net10.0`). Publishing is triggered by the
  matching `v0.2.3` tag after merge; see the [0.2.3 release notes](openGauss-expansion-plan.md#023-release-notes).
  0.2.3 corrects openGauss 7.0.0 `time` type metadata, `GetSchema` columns/sequences and collection
  metadata, constraint collection casing, B-mode `CommandBuilder` quoting and 64-bit large-object
  support. The [0.2.2 release notes](openGauss-expansion-plan.md#022-release-notes) record the xUnit
  migration and the [0.2.1 release notes](openGauss-expansion-plan.md#021-release-notes) record the SMP
  binary-result fix.
- **Build and offline gates pass (2026-12-30)** — Release build 0 warnings/0 errors; `Test-Offline.ps1`
  passed with core offline 262 cases per runtime plus DependencyInjection 24 and Extensions 16 (906 total);
  `Verify-Packages.ps1` 7 packages × 5 assets at 0.2.3 passed; `Verify-UpstreamFidelity.ps1` no unexpected
  differences.
- **Live evidence is openGauss 7.0.0 LTS, single node** — 0.2.3 reran the full core suite on `net10.0`
  (PG 3074 passed / 328 skipped / 0 failed; A 3070 / 332 / 0), focused PG fixtures on all three TFMs
  (133 / 7 / 0 each), unprivileged `appuser` metadata/LO/parameter checks (85 / 4 / 0) and B-mode
  targeted checks (15 / 0 / 0); see the
  [development progress](opengauss-connector-progress.md#live-verification-matrix) for the current
  verification record and the historical 0.2.2 per-runtime matrix, plugin/NodaTime/specification totals
  and focused PG/A/B SMP regression results. TLS trusted-root verification, CSV COPY, notifications/Wait
  and pgoutput insert/update/delete remain verified as recorded there; notifications and pgoutput require
  `enable_thread_pool=off` on port 5432.
- **Temporarily not done** — C04 auth variants, C06 Unix sockets, C09 real primary/standby, C10 ATF,
  C11 oGRAC, C12 TLCP/full encryption, E13 distributed transactions, physical replication/`test_decoding`,
  HA port 5433 under thread pool, PostGIS live cases, multirange/ltree/macaddr8/domain arrays, full B-mode
  coverage, 6.0.6 and Native AOT. Evidence and reopen conditions are in the
  [expansion plan](openGauss-expansion-plan.md#temporarily-not-done-server-environment-or-scope).
- **Known platform limit** — batch calls from a `netstandard2.0`-compiled library on .NET 6+ can throw
  `TypeLoadException` from the netstandard `DbBatch` shim; multi-target or keep batch calls in the
  application assembly.

## Documents

| Document | Purpose |
| --- | --- |
| [Development progress](opengauss-connector-progress.md) | Current release readiness, supported features, live verification matrix, known limitations and verification commands |
| [Remaining scope and release notes](openGauss-expansion-plan.md) | Verified additions, temporarily not done items with server evidence, HA-port limitation and release checklist |
| [Feature matrix](opengauss-connector-feature-matrix.md) | Item-by-item comparison of the old ADO.NET driver, JDBC and server evidence, with priority and verification conditions |
| [Driver design](opengauss-connector-design.md) | Porting strategy, packages and frameworks, protocol, data types, acceptance and release |
| [Import record](opengauss-connector-import.md) | Pinned upstream snapshot, path mapping, mechanical renames and recorded deviations from upstream |
| [References](references.md) | Source snapshots, relative paths and versioned official material |
| [CI/CD and package releases](ci-cd.md) | Workflow triggers, jobs, release notes generation, package verification and publishing |

## Package guides

| Package | Guide |
| --- | --- |
| `OpenGaussConnector` | [Core provider usage, server version, compatibility mode and batch rewriting](../src/OpenGaussConnector/README.md) |
| `OpenGaussConnector.DependencyInjection` | [Service registration, lifetimes, keyed data sources and logging](../src/OpenGaussConnector.DependencyInjection/README.md) |
| `OpenGaussConnector.GeoJSON` | [GeoJSON.NET mapping and options](../src/OpenGaussConnector.GeoJSON/README.md) |
| `OpenGaussConnector.Json.NET` | [Json.NET mapping, type lists and serializer settings](../src/OpenGaussConnector.Json.NET/README.md) |
| `OpenGaussConnector.NetTopologySuite` | [NetTopologySuite mapping and options](../src/OpenGaussConnector.NetTopologySuite/README.md) |
| `OpenGaussConnector.NodaTime` | [NodaTime date/time mapping](../src/OpenGaussConnector.NodaTime/README.md) |
| `OpenGaussConnector.OpenTelemetry` | [Tracing setup, options and sensitive-data defaults](../src/OpenGaussConnector.OpenTelemetry/README.md) |

The design baseline was updated on 2026-11-24; implementation and acceptance status was refreshed on
2026-12-30. The 0.2.3 release contains seven packages — core, dependency injection, GeoJSON, Json.NET,
NetTopologySuite, NodaTime and OpenTelemetry — each built for five target frameworks. JDBC release
differences and the server versions to verify are in the [feature matrix](opengauss-connector-feature-matrix.md).
Implementation and acceptance status is in [development progress](opengauss-connector-progress.md).
