# openGauss ADO.NET Driver Development Progress

Updated 2026-12-16

## Current State

| Item | Status | Evidence or pending |
| --- | --- | --- |
| Upstream research | Done for this round | Pinned the ADO.NET and OB reference commits, checked the four JDBC release tags and the local development line, openGauss release materials and DI package metadata. [References](references.md) |
| Design, feature matrix | Reviewed and updated | Project list and functional acceptance for the first seven packages, five TFMs and five upstream extensions; JDBC version differences and in-driver server version selection. [Driver design](opengauss-connector-design.md) · [Feature matrix](opengauss-connector-feature-matrix.md) |
| M1 kickoff checklist | Completed | Records the execution order for upstream import, first build, test entry points and package consumption. [M1 kickoff checklist](opengauss-connector-m1.md) |
| Upstream import and rename | Done | Pinned the `ba5e8ba` snapshot; seven product projects and six test projects imported under new paths; mechanical renames and 13 explicit deviations recorded item by item. [Import record](opengauss-connector-import.md) |
| Core source and source generators | Done (five targets compile) | The five assets of `OpenGaussConnector` build successfully, 0 warnings 0 errors; the connection string generator and 43 type handler partial classes generate normally. |
| Core DataSource/Builder and DI package | Done (five targets compile) | `OpenGaussDataSource`/`OpenGaussDataSourceBuilder` provided per .NET 8/9/10 and holding an independent connection source; the DI package compiles for the five assets, 15 registration, lifetime and disposal tests pass. |
| Five upstream extensions | Done (five targets compile) | Each of the five packages produces five assets, 0 warnings 0 errors; `tests/OpenGaussConnector.Extensions.Tests` 8 pass (plugin registration and OpenTelemetry subscription). The upstream plugins' missing object-level write members were added to `OpenGaussSimpleTypeHandler` following Npgsql semantics. |
| Test project integration and offline tests | Done | Six test projects target `net8.0;net9.0;net10.0` + CPM and are wired into the SLNX; benchmarks and the trimming probe stay `net10.0`. `eng/Test-Offline.ps1` runs 714 cases (238 per runtime) that need no server with a fixed fixture whitelist; cases that need a server are driven by `OPENGAUSS_TEST_DB` and also discover on net8.0/net9.0/net10.0. |
| Dependency audit floor | Fixed 2026-12-16 | `System.Text.Json` floor raised from `10.0.0` to `[10.0.16,)` after NuGet audit reported GHSA-jhxf-6qff-p2jg and GHSA-mr7c-36pq-2g89 as high severity (NU1903 failed restore under `TreatWarningsAsErrors`). Solution restore and full build now succeed with 0 warnings 0 errors. |
| Test harness configuration | Done 2026-12-16 | Shared `tests/Shared/TestEnvironment.cs` resolves `OPENGAUSS_TEST_DB` with `NPGSQL_TEST_DB` as legacy fallback and throws a configuration error when both are missing. Hard-coded hosts/passwords were removed from core, specification, benchmark and trimming-probe helpers; 3 offline tests cover precedence and the error. |
| OpenTelemetry redaction | Done (offline) | `AddOpenGauss(options)` now applies `OpenGaussTracingOptions`; raw `db.statement`, `db.user`, `db.connection_string` and exception details are opt-in and omitted by default. The connection string tag is always password-free. 4 offline tests cover secure defaults, opt-in tags, exception details and resetting to safe defaults. Live command span verification remains in M2/M3. |
| GIS plugin test enablement | Done (compile/discovery) | `TestGeoJSONTests` and `NetTopologySuiteTest` are now defined for `PluginTests`; the project discovers 78 cases including the GeoJSON and NetTopologySuite suites. Execution requires a live server with PostGIS and is part of M2/M3. |
| Offline plugin mapping tests | Done 2026-12-16 | 4 offline tests verify the GeoJSON, NetTopologySuite, Json.NET and NodaTime resolver factories map their CLR types and data type names, including the geography-as-default switch for both GIS packages. |
| Package API validation | Done 2026-12-16 | `EnablePackageValidation` is set for the seven packable projects, so `dotnet pack` compares the public API surface of compatible target frameworks. All seven packages pass; the core package has six documented suppressions for types that exist in the Standard asset as BCL shims/polyfills and in modern assets from the framework (`DbBatch`, `DbBatchCommand`, `DbBatchCommandCollection`, `RequiresPreviewFeaturesAttribute`, and the `IsTransient` virtual/override shape). |
| Five assets and package consumption | Done | `dotnet pack` produces the seven packages and their symbol packages for `0.1.0`. `eng/Verify-Packages.ps1` inspects each one (five `lib/<TFM>/` assets with XML docs, license, icon, README, dependency ranges, symbol files), then restores, builds and runs throwaway consumers from the produced folder: `netstandard2.0` and `netstandard2.1` libraries resolve their own asset, `net8.0`/`net9.0`/`net10.0` console programs exercise the factory, connection string builder, data source, DI registrations, the four type-mapping plugins and the OpenTelemetry subscription, a `netstandard2.0` class library binds on a `net10.0` host, a `net48` console program runs on the `netstandard2.0` asset, and the exact `netstandard2.1` DLLs of all seven packages are loaded directly on a `net10.0` host (hash-compared with the packaged assets) to exercise core, DI connection registration, plugin registrations and OpenTelemetry subscription. |
| Server version identification | Done (live 7.0.0) | `Server Version` connection string setting (`Auto` by default, or e.g. `6.0.6`); the openGauss product version is parsed from `SELECT version()`, `SHOW sql_compatibility` is probed only when the marker is present, and a contradicting configuration fails the physical connection. `OpenGaussConnection.OpenGaussVersion`/`LongServerVersion`/`CompatibilityMode` expose the result; 29 offline tests cover parsing, comparison and the connection string round trip. Three live tests (auto identification and mode match, explicit matching/wildcard versions, conflict rejection with cached database info) pass on 7.0.0 in sequentially and multiplexed fixtures, `net8.0`/`net9.0`/`net10.0`, and PG/A/B databases. |
| DI logging integration | Done (offline) | `AddOpenGaussLogging()` bridges the driver's logging abstraction to the container's `ILoggerFactory` (category, level, connection id); the bridge resolves categories lazily and stays silent after the factory is disposed. 8 offline tests. |
| Trimming and Native AOT (B07) | Measured, not supported | `dotnet publish tests/OpenGaussConnector.TrimmingTests -r win-x64 --self-contained true` fails trim analysis with IL2026, IL2060, IL2070, IL2087 and IL2093 in 8 files: `JsonHandler` uses the reflection-based `JsonSerializer` overloads, `ArrayHandler`/`NullableHandler` call `MakeGenericMethod`, `ConnectorTypeMapper` reflects over `ImplementedInterfaces`, `UnmappedEnumHandler`/`OpenGaussRange` pass unannotated type arguments, and `GetFieldType` disagrees with the base annotation. The legacy project had the same publish settings and no suppressions, so the gap is inherited. Closing it needs `JsonTypeInfo`/`JsonSerializerContext` support plus annotations validated against a live server, so it is an M4 item. |
| Continuous integration | Done | `.github/workflows/ci-cd.yml` builds and runs the offline suites on Windows and Linux for every push to `master` and every pull request. Pull requests to `master`, pushes to `master`, manual dispatches and version tags run `eng/Verify-Packages.ps1` on Windows (the net48 consumer needs it), which includes the package-validation API compatibility check; a tag publishes the seven packages through NuGet trusted publishing and creates the GitHub release. `<Version>` stays the single version source and a mismatched tag fails the run. Live-server suites stay out of the pipeline because the runners have no openGauss instance. |
| Batch usage from a Standard-compiled library | Known limitation, recorded | Virtual batch members resolve through the netstandard `DbBatch` shim, so a library compiled against the Standard asset that calls a batch fails on .NET 6+ with `TypeLoadException`; non-batch APIs bind normally. A library that needs batches must multi-target or keep the calls in the application assembly. [M1 checklist](opengauss-connector-m1.md) |
| Server live runs | 7.0.0 baseline passed 2026-12-16 | Against the provided openGauss 7.0.0 LTS instance (build `2397a86f`), the core, plugin, NodaTime and ADO.NET specification suites pass on `net8.0`, `net9.0` and `net10.0` with 0 failures. GeoJSON/NetTopologySuite remain skipped because the host has no PostGIS extension. The 6.0.6 M2 instance is still pending. See the Live Verification Record below. |
| Actual deployment version and upgrade status | 7.0.0 LTS observed 2026-12-16 | Driver identified `OpenGaussVersion=7.0.0`, `LongServerVersion=(openGauss 7.0.0 build 2397a86f) ...`; `CompatibilityMode=PG` on the scratch PG database and `A` on maintenance `postgres`. The manual records 7.0.0 LTS minimal single-node, openEuler 22.03 x86_64, `ssl=on`; 6.0.6 remains unavailable for M2. |
| Development machine SDK and runtime | Inventoried | Detected 10.0.403 SDK and .NET 8/9/10 runtimes; the repository sets no `global.json` and uses the installed SDK directly. The exact versions used by CI are to be recorded. |

## Milestones

| Stage | Status | Work and exit criteria |
| --- | --- | --- |
| M0 · Establish design baseline | Done this round | Record upstream snapshot, versioned materials, scope and capability acceptance rules. |
| M1 · Core, DI and five upstream extension ports | Done | Core, generator, DataSource, DI, the five extension packages, test project integration, packing and independent consumption verification are done: seven packages, five assets each, consumers on all five TFM sets. [M1 kickoff checklist](opengauss-connector-m1.md) |
| M2 · 6.0.6 LTS core live runs | Blocked on 6.0.6 instance | The provided host is 7.0.0 LTS, so the 6.0.6 matrix (C01, C02, C05, C07, C08, C13, E01–E03, E10, T01–T03, T06, T07 and the five-asset/DI live smoke) still needs a 6.0.6 LTS test instance. |
| M3 · 7.0.0 LTS and cross-version regression | In progress | Baseline live suites passed on 7.0.0 build `2397a86f` for `net8.0`/`net9.0`/`net10.0` (core 2850 passed/363 skipped, plugins 20/58, NodaTime 60/40, specification 200/0 per runtime, 0 failed). Additional live checks passed on all three runtimes: trusted-root VerifyCA and VerifyFull, version identification and explicit conflict rejection in PG/A/B modes, live `OpenGaussDataSource` query, and DataSource/DI smoke. `eng/Verify-Packages.ps1` live smoke passed on all five package assets (see below). Remaining: PostGIS-dependent GeoJSON/NetTopologySuite cases (host lacks PostGIS), catalog/upgrade scenarios and cross-version regression against 6.0.6. |
| M4 · Priority features and pre-release | Not started | Advance P1 items such as mixed authentication, SM3, primary/standby, batching, COPY, procedures and extension metadata per test results. Validate the consumption reports of the seven packages and the corresponding environment capabilities, and record known limitations and skip reasons. |
| M5 · Specialized enhancements | To assess | Track the oGRAC, ATF, TLCP, fully encrypted and replication output plugins separately. |

## M1 Staged Delivery Record

Each stage closes with "build → test → review → update this file → commit". The stage order corresponds to steps 1–5 of the [M1 kickoff checklist](opengauss-connector-m1.md).

| Stage | Scope | Status | Evidence |
| --- | --- | --- | --- |
| A | Repository skeleton (`slnx`, CPM, build properties) and upstream core import | Done | 465 imported files; `dotnet build OpenGaussConnector.slnx -c Release` succeeds, the five assets 0 warnings 0 errors; generator output checked; offline smoke test passes. [Import record](opengauss-connector-import.md) |
| B | Core DataSource/Builder and `OpenGaussConnector.DependencyInjection` | Done | Five assets 0 warnings 0 errors; `tests/OpenGaussConnector.DependencyInjection.Tests` 15 pass (transient connection, alias precedence, duplicate registration, singleton disposal, keyed isolation, data source connection string fixed). Logging factory integration is recorded as a follow-up M1 item per the [driver design](opengauss-connector-design.md). |
| C | `OpenGaussConnector.Json.NET` | Done | Five assets 0 warnings 0 errors; `UseJsonNet` registers `JsonNetTypeHandlerResolverFactory`, covered by tests. Dependency declared as the range `Newtonsoft.Json [13.0.4,14.0.0)`. |
| D | `OpenGaussConnector.NodaTime` | Done | Five assets 0 warnings 0 errors; `UseNodaTime` registers `NodaTimeTypeHandlerResolverFactory`, dependency range `NodaTime [3.3.7,4.0.0)`. The upstream `net6.0` target changed to the five TFMs. |
| E | `OpenGaussConnector.NetTopologySuite` | Done | Five assets 0 warnings 0 errors; `UseNetTopologySuite` registers `NetTopologySuiteTypeHandlerResolverFactory`; object-level write members added. |
| F | `OpenGaussConnector.GeoJSON` | Done | Five assets 0 warnings 0 errors; `UseGeoJson` registers `GeoJSONTypeHandlerResolverFactory`; object-level write members added. Dependency range `GeoJSON.Net [1.4.1,2.0.0)`, raised from 1.2.19 to shed a vulnerable transitive dependency. |
| G | `OpenGaussConnector.OpenTelemetry` | Done | Five assets 0 warnings 0 errors; `AddOpenGauss` subscribes to the `OpenGauss` source, and a capturing processor verifies that only that source's activities are collected. Dependency range `OpenTelemetry [1.20.1,2.0.0)`; 1.21.0 pulls `Microsoft.Extensions.*` 11.0.0, which this repository does not target. |
| H | Upstream test project integration and offline test entry point | Done | Six test projects compile for `net8.0;net9.0;net10.0` (CPM, project reference fixes); `eng/Test-Offline.ps1`: DI 23, extensions 16, upstream offline fixture 199 per runtime, 714 total pass across the three runtimes. The test connection string now uses `OPENGAUSS_TEST_DB`, with `NPGSQL_TEST_DB` kept as fallback; a missing variable is an explicit configuration error. |
| I | Packing, `eng/Verify-Packages.ps1` and independent consumption verification | Done | Seven `.nupkg` plus seven `.snupkg` at `0.1.0`, 0 warnings 0 errors. Each package inspected for five `lib/<TFM>/` assemblies and XML docs, license, icon, README, symbol files and dependency ranges; `netstandard2.0`/`netstandard2.1` consumers resolve their own asset, and `net8.0`/`net9.0`/`net10.0` programs load all seven assemblies at `0.1.0.0` from the application directory and exercise core, data source, DI, the four type-mapping plugins and tracing. Three packages gained a README, and every packaged dependency is now a NuGet range. The consumer set also measures a `netstandard2.0` class library on a `net10.0` host and a `net48` console program on the Standard asset. |

### Continuation Verification Record (2026-12-16)

| Check | Result |
| --- | --- |
| `dotnet restore OpenGaussConnector.slnx` | Succeeded after raising the `System.Text.Json` floor; exit 0. |
| `dotnet build OpenGaussConnector.slnx -c Release --no-restore` | Succeeded, 0 warnings 0 errors across all target frameworks. |
| `eng/Test-Offline.ps1 -Configuration Release` | Passed on net8.0, net9.0 and net10.0: DI 23×3, extensions 16×3, core offline 199×3; 714 total, 0 failed, 0 skipped. |
| `dotnet test tests/OpenGaussConnector.PluginTests --list-tests` | 78 test cases discovered after enabling the two GIS compilation switches. |
| `eng/Verify-Packages.ps1 -Configuration Release` | Passed: 7 packages, 5 assets each; throwaway consumers ran on netstandard2.0, netstandard2.1, net8.0, net9.0, net10.0 and net48 (via the Standard asset); all seven exact netstandard2.1 DLLs also ran together on a net10.0 host. |
| `dotnet pack` with `EnablePackageValidation=true` | Passed for all seven product projects; only the core package needed the documented compatibility suppressions. |
| `eng/Verify-UpstreamFidelity.ps1` | No unexpected differences after recording tracing and test-harness deviations D20–D21. |
| Live-server suites | Ran 2026-12-16 against openGauss 7.0.0 LTS build `2397a86f`; all four suites pass on `net8.0`, `net9.0`, `net10.0` with 0 failures. See the Live Verification Record below for counts, skips and the 6.0.6/PostGIS gaps. |

## Live Verification Record (2026-12-16, openGauss 7.0.0 build 2397a86f)

Environment supplied by the project owner; no credentials are recorded here.

| Item | Value |
| --- | --- |
| Server | openGauss 7.0.0 LTS, build `2397a86f`, minimal single-node, x86_64 openEuler 22.03, port 5432, `ssl=on` |
| Driver probes | `SELECT version()` parsed as `OpenGaussVersion=7.0.0`; `LongServerVersion` stored the full version string; `CompatibilityMode=PG` on the scratch database (`A` on maintenance `postgres`); `SHOW ssl` = `on`; Remote TCP SHA256 login worked with `ogadmin` (SYSADMIN) |
| Scratch database | `og_connector_live`, `TEMPLATE template0 DBCOMPATIBILITY 'PG'`, owner `ogadmin`; created schema `gaussdb` and set database `search_path` to `gaussdb, public` because the upstream test expectations hard-code the `gaussdb` schema while this 7.0.0 instance defaults to `public` |
| Extensions | `pg_available_extensions` contains `age`, `dolphin`, `postgres_fdw`, `timescaledb` only; **no PostGIS** |
| Live command | `$env:OPENGAUSS_TEST_DB = '...'; ./eng/Test-Live.ps1 -Configuration Release` (fixtures create and drop temporary databases, functions, roles and replication objects; use a disposable instance only) |
| TLS | Default suite connection string used `SslMode=Prefer` (matching the upstream mock tests); explicit `SSL Mode=Require;Trust Server Certificate=true` connection to 7.0.0 succeeded in the initial probe. Full VerifyCA/VerifyFull remains for the C05 matrix |

| Suite | `net8.0` | `net9.0` | `net10.0` |
| --- | --- | --- | --- |
| Core | 2850 passed, 363 skipped, 0 failed | 2850 passed, 363 skipped, 0 failed | 2850 passed, 363 skipped, 0 failed |
| Plugin (GeoJSON + NetTopologySuite + Json.NET) | 20 passed, 58 skipped, 0 failed | 20 passed, 58 skipped, 0 failed | 20 passed, 58 skipped, 0 failed |
| NodaTime | 60 passed, 40 skipped, 0 failed | 60 passed, 40 skipped, 0 failed | 60 passed, 40 skipped, 0 failed |
| ADO.NET specification | 200 passed, 0 skipped, 0 failed | 200 passed, 0 skipped, 0 failed | 200 passed, 0 skipped, 0 failed |

Skips are not new failures: core has the upstream `[Ignore]`/`[Explicit]`/multiplexing exclusions plus `No_ssl_renegotiation` (openGauss does not implement `DISCARD ALL`, SQLSTATE 0A000) and `Serialization` (`BinaryFormatter` disabled on .NET 8+); plugin skips include 54 GeoJSON/NetTopologySuite cases gated by missing PostGIS and 4 upstream Json.NET ignores; NodaTime has its upstream ignored cases. The 78 plugin cases are discovered, and all 20 Json.NET cases run and pass. TRX files are under `TestResults/Live/`.

Fixes required by the live runs:

1. **NodaTime plugin source generator**: added the source-generator analyzer reference to `OpenGaussConnector.NodaTime.csproj`. Its handlers implement additional `IOpenGaussSimpleTypeHandler<T>` interfaces; without generated object-level dispatch, writes failed with `Can't write CLR type ... with handler type ...` (32 NodaTime failures reduced to 0).
2. **openGauss pool reset**: openGauss rejects `DISCARD ALL`/`DISCARD TEMP`/`DISCARD PLANS` with 0A000. The reset message now drops the session temp schema via a `DO` block when the server identifies as openGauss, preventing temporary tables/types/domains leaking into the next logical pooled connection.
3. **Array parameter CLR type resolution**: accepts arrays and `List<T>` (including subclasses such as `IntList`) while rejecting other `IEnumerable` values, including .NET 10's `Enumerable.Range` iterator which now implements `IList<T>`, with the friendly `"IEnumerable parameters are not supported, pass an array or List instead"` exception.
4. **ADO.NET contracts**: `DbCommand.Connection` setter now routes through command state validation (throws while a reader is open, including for null/same replacement); empty/null `OpenGaussConnection.ConnectionString` is accepted; closed or disposed readers throw `InvalidOperationException` as the specification's exact exception type; `OpenAsync`, `GetFieldValueAsync` and `IsDBNullAsync` return canceled tasks for already-canceled tokens on non-sequential paths; `OpenGaussOperationInProgressException` now derives `InvalidOperationException`.
5. **Test harness and live runner**: pinned `xunit` 2.4.1 for `AdoNet.Specification.Tests 2.0.0-alpha8`; PostGIS unavailable now skips the GIS fixture instead of failing with a broken-connection error; environment-dependent fixtures use `OPENGAUSS_TEST_DB` (spec override for Npgsql null-text behavior, localhost closed port for physical failure, `pg_backend_pid()` for lifetime, `No_ssl_renegotiation` skipped on openGauss, `Serialization` skipped on .NET 8+); `eng/Test-Live.ps1` runs each target framework sequentially because `dotnet test` multi-targets TFMs concurrently and deterministic fixture names collide in the shared `gaussdb` schema.

Post-change verification: `dotnet build OpenGaussConnector.slnx -c Release` passed with 0 warnings/0 errors; `eng/Test-Offline.ps1 -Configuration Release` passed 714 cases; `eng/Verify-Packages.ps1 -Configuration Release` passed all 7 packages × 5 assets including Package Validation and all consumers; `eng/Verify-UpstreamFidelity.ps1` reported no unexpected differences. The scratch `og_connector_live` database and test-residue database were dropped after the run.

Additional live checks after the baseline run (all three test runtimes `net8.0`/`net9.0`/`net10.0`):

| Check | Result |
| --- | --- |
| `SecurityTests.VerifyCA_accepts_certificate_with_trusted_root` and `VerifyFull_accepts_certificate_with_trusted_root` | Passed 2/2 per runtime using `OPENGAUSS_TEST_CA` pointing at the server's `ca.crt` copied read-only from the host; `Reject_self_signed_certificate(VerifyCA/VerifyFull)` also passed 2/2 per runtime |
| `OpenGaussDataSourceTests.DataSource_opens_connection_and_executes_query` | Passed per runtime against `postgres`; `OpenGaussDataSource` returns a closed `OpenGaussConnection`, opens it, executes `SELECT 42` and closes it |
| Live DataSource + DI smoke probe | Passed on all three runtimes using `OpenGaussDataSourceBuilder` and `ServiceCollection.AddOpenGaussDataSource` / `AddOpenGaussConnection`: opened connections and executed scalar queries (`42`, `current_database()`, `7`) |
| Compatibility mode probes | `appdb` reports `CompatibilityMode=PG`, `appdb_a` reports `A`, `appdb_b` reports `B` with `OpenGaussVersion=7.0.0`; `SELECT 1` succeeded in all three |
| Five-asset package live smoke | `OPENGAUSS_TEST_DB=... ./eng/Verify-Packages.ps1 -Configuration Release` passed: seven packages packed/inspected and consumed; `netstandard2.0` asset ran on .NET Framework 4.8 and queried `SELECT 42`; `netstandard2.1` assets loaded directly on a `net10.0` host and queried `SELECT 42`; the `net8.0`/`net9.0`/`net10.0` consumers opened live connections through `OpenGaussDataSourceBuilder` and DI and executed scalar queries |
| C13 version identification live tests | `OpenGaussVersion_auto_identifies_product_and_mode`, `ServerVersion_explicit_matching_version_connects` and `ServerVersion_conflicting_version_fails_even_with_cached_info` passed 6/6 per runtime (three tests × sequential/multiplexing fixtures) in all four `net8.0`/`net9.0`/`net10.0` runs against `postgres` (A), `appdb_a` (A), `appdb_b` (B) and `appdb` (PG); 72 executions total. Automatic mode observations matched `SHOW sql_compatibility`; a conflicting explicit version failed with the expected `OpenGaussException` and later valid connections still worked |

The trusted-root TLS tests skip when `OPENGAUSS_TEST_CA` is not set; `eng/Test-Live.ps1` documents this optional variable. No private key or credential was copied.

Remaining gaps: a 6.0.6 LTS instance for M2; a PostGIS-enabled instance (or installing PostGIS on the 7.0.0 host) for the 54 GIS cases; and the full TLS/version/catalog matrix for M3.

## Requested Live-Server Environment for M2

The offline baseline is complete. On 2026-12-16 an openGauss 7.0.0 LTS host (`172.16.2.101:5432`) was provided and its baseline live suites passed; see the Live Verification Record above. M2's openGauss 6.0.6 LTS matrix still needs a dedicated 6.0.6 instance. The project owner can provide a dedicated test instance with:

| Input | Needed for |
| --- | --- |
| Reachable host, port, database, user and password (or a connection string kept outside the repository) | Running the core, plugin, NodaTime and specification suites with `OPENGAUSS_TEST_DB` |
| Server build number (`SELECT version()`) and distribution form | Recording the acceptance log per environment |
| A test account allowed to create/drop test databases, users and objects (superuser preferred, or CREATEDB + CREATEROLE) | Upstream fixtures that create temporary databases, roles, publications and replication slots; record any skipped case if privileges are narrower |
| Ability to create or provide databases in A, B and PG compatibility modes | Compatibility matrix coverage; other modes are recorded as unavailable if the instance cannot create them |
| PostGIS extension available and installable (`CREATE EXTENSION postgis`), with its version | GeoJSON and NetTopologySuite live suites (78 plugin test cases are discovered; GIS execution still needs PostGIS) |
| TLS server certificate/CA and configuration for Require, VerifyCA and VerifyFull cases | C05 acceptance; can be scheduled after the plaintext single-node pass |
| Respectively an openGauss 7.0.0 LTS instance with the same access for M3 | Cross-version and upgrade regression after M2 |

A disposable or dedicated test environment is preferred: the suites create and drop databases, tables, roles and replication objects, and may change session settings. Credentials should not be committed to the repository; they can be supplied locally through `OPENGAUSS_TEST_DB`.

Once the variable is set, `eng/Test-Live.ps1` is the live entry point: it builds once and runs the core, plugin, NodaTime and specification suites on `net8.0`, `net9.0` and `net10.0`, recording TRX files in `TestResults/Live`. Without the variable it stops with a configuration error before building.

### Order for live-server runs

1. Prepare single-node environments for 6.0.6 and 7.0.0, and record the release form, build number, database modes that can be created, test account privileges and authentication configuration.
2. For both server versions first do startup, SHA256, basic SQL and transaction smoke tests. Record the product version, startup parameters and actual compatibility mode identified by the driver, then extend to parameters, types, version-related catalog, pool, cancellation and TLS.
3. Establish a mapping table between compatibility modes and feature cases. For failing items, reproduce with the fixed-version JDBC, legacy ADO.NET or server-side SQL, choosing the comparison per scenario.
4. Establish the environments needed for the 6.0.6/7.0.0 primary/standby and TLS specialty items, arranged per actual deployment conditions. For what to advance, see the [feature matrix](opengauss-connector-feature-matrix.md).
5. In both environments check PostGIS and extension type availability, and record the actual extension versions. Run the applicable GIS, Json.NET, NodaTime and OpenTelemetry end-to-end tests, and record the packages and assets consumed.

## Acceptance Log

Record one row per verification, by feature and target combination. Record driver version identification cases separately with explicit configuration, probed values, capability availability and the compatibility path taken. Record specific gaps when the environment is missing. After a case runs, annotate the result and reproduction location; redact outputs that involve credentials.

Offline results go into the staged delivery record above; the table below records only cases that need a real server.

| Date | Feature ID | Driver commit or package version | Server and build number | Database mode and extensions | OS / host / asset TFM | Auth / TLS / topology | Result | Log or case path |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 2026-12-16 | Live baseline suites (C01/C02 and ADO core coverage; C05 partial) | 0.1.0 + live-fix commits | openGauss 7.0.0 LTS build `2397a86f` | Scratch `og_connector_live`, PG mode with schema `gaussdb`; `postgres` A mode probed; no PostGIS (available: age, dolphin, postgres_fdw, timescaledb) | Windows / .NET SDK 10.0.403 / `net8.0`, `net9.0`, `net10.0` | SHA256 password / TCP / `ssl=on`; suite default `SslMode=Prefer`, explicit `Require` + trust probe passed | Core 2850 pass / 363 skip / 0 fail per runtime; Plugin 20 / 58 / 0; NodaTime 60 / 40 / 0; Specification 200 / 0 / 0; `eng/Test-Live.ps1` all suites passed (net8 core rerun after Serialization skip) | `TestResults/Live/` TRX files; `docs/opengauss-connector-progress.md` Live Verification Record; openGauss 6.0.6 M2 and PostGIS GIS cases pending |
| 2026-12-16 | C13 version identification; C05 trusted-root TLS; live DataSource/DI; five-asset package smoke | 0.1.0 + `54affe9`, `cebfc03` | openGauss 7.0.0 LTS build `2397a86f` | `appdb` PG, `appdb_a` A, `appdb_b` B, `postgres` A; scratch `og_connector_live` PG for baseline; no PostGIS | Windows / .NET SDK 10.0.403 / `net8.0`, `net9.0`, `net10.0`; net48; netstandard2.1 assets on net10.0 host | SHA256 password / TCP / `ssl=on`; VerifyCA and VerifyFull with copied server CA passed, self-signed root rejected; no private key copied | Version/C13 6/6 per runtime and mode; TLS 5/5 per runtime; five package assets live scalar queries passed; A/B/PG identification matched; scratch DBs dropped | [progress](opengauss-connector-progress.md#live-verification-record-2026-12-16-opengauss-700-build-2397a86f) |
