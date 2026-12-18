# openGauss ADO.NET Driver Development Progress

Updated 2026-12-18 · package version `0.1.0`

## Current state

| Area | Status | Evidence or pending |
| --- | --- | --- |
| Delivery and packaging | Done | Seven packages — core, DependencyInjection, GeoJSON, Json.NET, NetTopologySuite, NodaTime, OpenTelemetry — for `netstandard2.0`, `netstandard2.1`, `net8.0`, `net9.0` and `net10.0`. `dotnet build OpenGaussConnector.slnx -c Release` is 0 warnings / 0 errors. `EnablePackageValidation` passes on all seven; `eng/Verify-Packages.ps1` packs, inspects and consumes every asset (also `net48` on the Standard asset and the `netstandard2.1` assemblies on a `net10.0` host). [Import record](opengauss-connector-import.md) |
| Offline tests | Done | `eng/Test-Offline.ps1` runs 864 cases (288 per runtime): DependencyInjection 24, Extensions 16, core offline 248, on `net8.0`, `net9.0` and `net10.0`. |
| Core and source generators | Done | Upstream snapshot `ba5e8ba` ported: connections, authentication, commands, parameters, readers, transactions, batches, connection pooling, type mapping and metadata. The connection string builder and 43 type handler partial classes are generated. Six test projects target `net8.0;net9.0;net10.0`; benchmarks and the trimming probe stay `net10.0`. |
| DataSource, DI and logging | Done | `OpenGaussDataSource`/`OpenGaussDataSourceBuilder` (net8.0+): own connection source, data-source-owned `CreateCommand`/`CreateBatch` (connection opened per execution and closed after the reader; an explicit connection rebinds; `Prepare`/`DeriveParameters` throw `NotSupportedException`). DI: `AddOpenGaussConnection`, `AddOpenGaussDataSource`, `AddKeyedOpenGaussDataSource`, `AddOpenGaussLogging`. |
| Five extensions | Done | GeoJSON, Json.NET, NetTopologySuite, NodaTime, OpenTelemetry. Their offline registration and mapping tests pass. `AddOpenGauss(options)` applies `OpenGaussTracingOptions`: raw `db.statement`, `db.user`, `db.connection_string` and exception details are opt-in; the connection string tag is always password-free. |
| Server version and compatibility | Done | `Server Version` (`Auto` default) and `CompatibilityMode` (`Auto` default; `PG`/`A`/`B`/`C`/`D`). Product version comes from `SELECT version()`; `SHOW sql_compatibility` is probed per physical connection; a contradiction fails the connection; `OpenGaussConnection.OpenGaussVersion`/`LongServerVersion`/`CompatibilityMode` expose the result. In B mode `?` placeholders bind in collection order; PG/A/C/D keep `@name`/`:name` → `$n`. |
| Metadata (`GetSchema`) | Done | `DataTypes` (one `TypeName` restriction, wildcard, case-insensitive); `Columns` identity/generated/comment/key/extra; `Extensions` and `Sequences` collections; `Indexes` no longer joins `pg_user`; `Databases`/`Users` read `pg_roles`, so non-superusers work. |
| DataAdapter / CommandBuilder | Done | 21 `DataAdapterTests` pass live on PG and A. |
| Multiplexing | Done | Ambient `TransactionScope` enlistment on multiplexed connections; keepalive for idle and enlisted multiplexed connectors. |
| Vector types (T09) | Done | `vector`/`halfvec` → `float[]`, `sparsevec` → `OpenGaussSparseVector` (one-based indices and dimensions); `OpenGaussDbType.Vector`/`HalfVector`/`SparseVector`. |
| Batch INSERT rewriting (E05) | Done (live 7.0.0) | `ReWriteBatchedInserts=true` collapses compatible single-row `INSERT ... VALUES (...)` batch commands into one multi-row INSERT, renumbering placeholders and preserving `RETURNING`; incompatible shapes are left unchanged. 4 new tests × multiplexing on/off = 8 passed on `net8.0`, `net9.0` and `net10.0`. |
| Trimming (B07) | Partial | Trimmed publish has 0 trim warnings and a live query passes on PG and A; Native AOT is untested. Reflection-heavy paths remain limited: POCO JSON serialization, unmapped enum reflection, range `TypeConverter`. |
| CI | Done | `.github/workflows/ci-cd.yml` builds and runs the offline suites on Windows and Linux; package verification runs on pull requests and pushes; a version tag publishes the seven packages. |
| Standard-compiled library batch calls | Known limitation | A `netstandard2.0`-compiled library calling a batch API on .NET 6+ throws `TypeLoadException` (netstandard `DbBatch` shim); non-batch APIs bind. Multi-target or keep the batch calls in the application assembly. [M1 checklist](opengauss-connector-m1.md) |

Build environment: no `global.json` — the installed .NET SDK 10.0.403 is used (CI installs 8.0.x, 9.0.x, 10.0.x). Package versions come from central package management; the `System.Text.Json` floor is `[10.0.16,)` after NuGet audit flagged lower versions. Test connection strings come from `OPENGAUSS_TEST_DB` with `NPGSQL_TEST_DB` as legacy fallback (a missing value is a configuration error); `OPENGAUSS_TEST_CA` enables the trusted-root TLS cases.

## Remaining work (ordered, 2026-12-18)

| # | Feature | What remains | Environment |
| --- | --- | --- | --- |
| 1 | T05 (P1) Compatibility-mode type semantics | Measure type names, OIDs, precision, parameter inference and fallback in the supplied `appdb_a` (A) and `appdb_b` (B); no acceptance record yet. | Can start now |
| 2 | B07 (P2) Native AOT | Trimmed publish is verified; `-p:PublishAot=true` fails NETSDK1207 because the property reaches netstandard targets — make the probe net10.0-only and run it. | Can start now |
| 3 | E12 (P2) Large objects and LOB streaming | `LargeObjectTests.Test` is commented out (`//[Test]`); enable and run it. | Can start now |
| 4 | E04 (P1) Batch execution and generated keys | BatchTests pass 64 cases; there is no RETURNING/generated-key test yet. Add that coverage. | Can start now |
| 5 | E06, E07, E08, T04 (P1) COPY; sequential/cursor/streaming; functions/procedures; complex types | Core suites already pass most cases (CopyTests 81 pass/11 skip, ReaderTests 468 pass/8 skip, FunctionTests 6 pass/1 skip, complex-type tests pass except unsupported multirange); no per-item acceptance line exists yet. Re-check and close, or list the exact failed cases. | Can start now |
| 6 | C03 (P1) MD5, mixed authentication, SM3 | Only MD5 and SHA256 paths exist; auth request codes 11 (MD5_SHA256) and 13 (SM3) are not handled. `password_encryption_type` is initial-user-only (42501 as ogadmin) and `omm` is local-socket only. | Environment-blocked |
| 7 | C06, C09 (P1) Unix domain socket; primary/standby selection and failover | Needs a Linux client host; needs a standby instance (only one instance is supplied). | Environment-blocked |
| 8 | C05 mTLS, E11 replication, catalog/upgrade | Needs client-certificate configuration; `max_wal_senders=4`; no upgrade environment. | Environment-blocked |
| 9 | C04, C10, C11, C12 (P2) | Auth variants; dynamic topology/ATF; oGRAC; fully encrypted/TLCP — dedicated evaluation, no evidence in this round. | Evaluation |

## Milestones

| Stage | Status | Work and exit criteria |
| --- | --- | --- |
| M0 · Establish design baseline | Done | Upstream snapshot, references, scope and acceptance rules recorded. |
| M1 · Core, DI and five upstream extension ports | Done | Seven packages × five assets built, packed and consumed; offline tests pass. |
| M2 · 6.0.6 LTS core live runs | Environment unavailable (confirmed 2026-12-16) | The 6.0.6 matrix (C01, C02, C05, C07, C08, C13, E01–E03, E10, T01–T03, T06, T07 and the five-asset/DI live smoke) is unexecuted: no 6.0.6 LTS instance can be provided. |
| M3 · 7.0.0 LTS and cross-version regression | In progress (environment gaps recorded) | The 7.0.0 baseline passed — see the live verification record below. Missing: PostGIS-dependent GeoJSON/NetTopologySuite cases, catalog/upgrade scenarios and cross-version regression. |
| M4 · Priority features and pre-release | In progress (E05 done) | See the ordered Remaining work table above. |
| M5 · Specialized enhancements | To assess | oGRAC, ATF, TLCP, fully encrypted and replication output plugin — separate evaluation. |

## Live verification record

Environment (supplied 2026-12-18): one openGauss 7.0.0 LTS instance at 172.16.2.101:5432, build `2397a86f`, `ssl=on`, hosting `appdb` (PG), `appdb_a` (A) and `appdb_b` (B); `appuser` owns all three and `ogadmin` is SYSADMIN. The live suites ran as `ogadmin` after creating schema `gaussdb` in each database and setting its `search_path` to `gaussdb, public` (upstream expectations hard-code that schema). Driver probes: `SELECT version()` → `OpenGaussVersion=7.0.0`, `CompatibilityMode` PG/A/B for the three databases, `SHOW ssl` = `on`, SHA256 login over TCP. Client: Windows, .NET SDK 10.0.403, `net8.0`/`net9.0`/`net10.0`.

| Suite | net8.0 | net9.0 | net10.0 |
| --- | --- | --- | --- |
| Core (2026-12-18 re-run) | 2991 passed, 321 skipped, 0 failed | 2988 passed, 3 timeout, 321 skipped; the 3 passed on rerun | 2991 passed, 321 skipped, 0 failed |
| Plugin (GeoJSON + NetTopologySuite + Json.NET) | 20 passed, 58 skipped, 0 failed | same | same |
| NodaTime | 60 passed, 40 skipped, 0 failed | same | same |
| ADO.NET specification | 200 passed, 0 skipped, 0 failed | same | same |

`Core` is the 2026-12-18 re-run after the test-gate changes; the plugin, NodaTime and specification rows are the 2026-12-16 baseline and were not re-run after the test-only changes. On the net9.0 core run, three timeout cases failed in the first pass and all three passed on rerun.

Skips are not failures: core has the upstream `[Ignore]`/`[Explicit]`/multiplexing exclusions plus `No_ssl_renegotiation` (openGauss has no `DISCARD ALL`, SQLSTATE 0A000) and `Serialization` (`BinaryFormatter` disabled on .NET 8+); plugin skips include the 54 GeoJSON/NetTopologySuite cases gated by missing PostGIS and 4 upstream Json.NET ignores; NodaTime has its upstream ignored cases. The 78 plugin cases are discovered; all 20 Json.NET cases pass.

Test coverage gaps after the 2026-12-18 test changes (342 not-executed rows in the TRX; `dotnet test` reports 321 skipped): 109 remain gated by the upstream PostgreSQL-version check because the server reports `server_version` 9.2.4 (logical replication 66, PostgreSQL-13 features 24, multirange 10, error fields 3, arrays of domains 3, Unix socket 2, make_timestamp 1); 49 replication cases need `max_wal_senders` above 4; the rest are 31 multiplexing exclusions, 29 legacy DateTime AppContext, 25 RELEASE-only parameter collection, 16 local-only, 13 timing/flaky, 10 environment setup, 8 DateTimeInfinity AppContext, 6 requiring `NPGSQL_UNKNOWN_IP` and 46 unclassified. The JSONB and jsonpath gates now check type existence instead of the PostgreSQL version, enabling 40 previously skipped tests; the remaining version gates need openGauss capability probes before these areas can be counted as covered.

Additional live checks on the same instance: trusted-root `VerifyCA`/`VerifyFull` (with `OPENGAUSS_TEST_CA`), C13 version identification in PG/A/B, live `OpenGaussDataSource`, DataSource/DI smoke and data-source-owned command/batch tests, the five-asset package live smoke (including `net48` via the Standard asset and the `netstandard2.1` assemblies on a `net10.0` host), OpenTelemetry live spans, metadata/DataAdapter, TransactionScope, vector types, multiplexed keepalive and non-superuser metadata — all ran on `net8.0`, `net9.0` and `net10.0`. A-mode `net10.0` full core: 2859 passed / 363 skipped / 0 failed. B-mode `net10.0` exploratory core: 2516 passed / 344 failed / 362 skipped — dialect evidence only, not a support commitment. The trimming live query ran on `net10.0` `win-x64` (PG and A). TRX files are under `TestResults/Live/` (git-ignored). The live suites create and drop their own objects; the `gaussdb` schema added for this run remains in the three databases. No credentials are recorded.

## Gaps and known limitations

- openGauss 6.0.6 LTS: no instance available (confirmed 2026-12-16) — the M2 6.0.6 matrix (C01, C02, C05, C07, C08, C13, E01–E03, E10, T01–T03, T06, T07 and the five-asset/DI live smoke) is unexecuted.
- PostGIS: not installed on the 7.0.0 host — 54 GeoJSON/NetTopologySuite cases are skipped.
- Environment-blocked (confirmed 2026-12-18): C03 mixed authentication/SM3 — `password_encryption_type` can only be set by the initial user (42501 as ogadmin) and `omm` is local-socket only; C06 Unix domain socket — the client host is Windows; C09 primary/standby — one instance only; also client-certificate/mTLS, replication and catalog/upgrade.
- Native AOT publish/runtime is untested: `-p:PublishAot=true` flows to the netstandard target projects and fails with NETSDK1207, so the probe needs a net10.0-only project setup first; reflection-heavy trimming paths remain: POCO JSON serialization, unmapped enum reflection, range `TypeConverter`.
- M4 is in progress: E05 Batch INSERT rewriting is done; the ordered open list is in the Remaining work table above. M5 is to be assessed (oGRAC, ATF, TLCP, fully encrypted, replication output plugin).
- Known limitation: batch calls from a netstandard2.0-compiled library throw `TypeLoadException` on .NET 6+ — see the [M1 checklist](opengauss-connector-m1.md).

If an environment becomes available: use a disposable instance because the suites create and drop databases, roles and replication objects; set `OPENGAUSS_TEST_DB` (and optionally `OPENGAUSS_TEST_CA` for the trusted-root TLS cases); run `./eng/Test-Live.ps1 -Configuration Release`. Setting `OPENGAUSS_TEST_DB` while running `./eng/Verify-Packages.ps1 -Configuration Release` also runs the five-asset live smoke. The suites expect a `gaussdb` schema with `search_path` `gaussdb, public`.

## Acceptance log

Record one row per verification by feature and target combination: date; feature ID; driver commit or package version; server and build number; database mode and extensions; OS / host / asset TFM; auth / TLS / topology; result; log or case path. Record version-identification cases separately with explicit configuration, probed values, capability availability and the compatibility path taken. The results above are the current record; TRX files under `TestResults/Live/` hold per-case evidence. Redact credentials.
