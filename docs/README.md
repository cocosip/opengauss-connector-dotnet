# OpenGaussConnector documentation

The root [README](../README.md) contains the package table with versions, target frameworks, quick start
examples and build commands. Current scope, implementation limits and verification evidence are maintained
in the documents below.

## Current status at a glance

- **0.2.1 release preparation** (version from `Directory.Build.props`) — seven packages: core,
  DependencyInjection, GeoJSON, Json.NET, NetTopologySuite, NodaTime and OpenTelemetry; five assets each
  (`netstandard2.0`, `netstandard2.1`, `net8.0`, `net9.0`, `net10.0`). Publishing is triggered by the
  matching `v0.2.1` tag after merge; see the [0.2.1 release notes](openGauss-expansion-plan.md#021-release-notes).
  0.2.1 fixes corrupted binary results on single-node SMP Streaming plans by pinning `query_dop = 1` for
  the connector session (explicit `query_dop` in `Options` is left untouched).
- **Build and offline gates pass (2026-12-22)** — Release build 0 warnings/0 errors; `Test-Offline.ps1`
  passed with core offline 260 cases per runtime plus DependencyInjection 24 and Extensions 16 (900 total);
  `Verify-Packages.ps1` 7 packages × 5 assets at 0.2.1 passed; `Verify-UpstreamFidelity.ps1` no unexpected
  differences.
- **Live evidence is openGauss 7.0.0 LTS, single node** — 0.2.1 `OpenGaussSmpBinaryResultTests` (net10.0)
  passed 2/2 on PG, A and B, covering `query_dop = 1`, pooled reset persistence and cross-join
  `integer`/`bigint` decodes. The 0.2.0 full-core matrix remains the last full-suite record: PG full core
  3046 passed / 324 skipped / 0 failed
  on net8.0, net9.0 and net10.0; A full core net10.0 3042 / 328 / 0; B focused net10.0 13 / 3 / 0;
  Json.NET 22 passed / 2 skipped, NodaTime 60 / 40, ADO.NET specification 200 / 0 per runtime. Focused
  runs also pass for TLS trusted-root verification, CSV COPY, notifications/Wait and pgoutput
  insert/update/delete (the last two require `enable_thread_pool=off` on port 5432).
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
| [M1 starter checklist](opengauss-connector-m1.md) | Upstream import order, build entry points, test environment and acceptance of the seven packages |
| [Import record](opengauss-connector-import.md) | Pinned upstream snapshot, path mapping, mechanical renames and recorded deviations from upstream |
| [References](references.md) | Source snapshots, relative paths and versioned official material |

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
2026-12-22. The 0.2.1 release contains seven packages — core, dependency injection, GeoJSON, Json.NET,
NetTopologySuite, NodaTime and OpenTelemetry — each built for five target frameworks. JDBC release
differences and the server versions to verify are in the [feature matrix](opengauss-connector-feature-matrix.md).
Implementation and acceptance status is in [development progress](opengauss-connector-progress.md).
