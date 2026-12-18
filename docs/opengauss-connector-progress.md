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
| Compatibility-mode types (T05) | Done (B-mode 7.0.0) | Measured PG/A/B catalogs and parameter inference; added read/write handlers for the 10 B-mode-only scalar types (`uint1`/`uint2`/`uint4`/`uint8`, `year`, `varbinary`, `binary`, `tinyblob`/`mediumblob`/`longblob`); arrays resolve through their element handlers. 3 live `CompatibilityModeTypeTests` pass on `appdb_b` for all three TFMs, skipped on `appdb`. |
| Large objects (E12) | Done (live 7.0.0) | Enabled `LargeObjectTests.Test` (create/open read-write, seek, length, block-size limit, unlink); passes on `appdb` for all three TFMs. |
| Batch INSERT rewriting (E05) | Done (live 7.0.0) | `ReWriteBatchedInserts=true` collapses compatible single-row `INSERT ... VALUES (...)` batch commands into one multi-row INSERT, renumbering placeholders and preserving `RETURNING`; incompatible shapes are left unchanged. 4 new tests × multiplexing on/off = 8 passed on `net8.0`, `net9.0` and `net10.0`. |
| Batch generated keys (E04) | Done (live 7.0.0) | `Returning_generated_keys_are_exposed_per_command` checks `RETURNING id` / `RETURNING id, name` on two `SERIAL` inserts in one batch across all four multiplexing/sequential fixtures and all three TFMs. |
| Trimming (B07) | Partial | Trimmed publish has 0 trim warnings and a live query passes on PG and A. Native AOT publish now has a net10.0-only probe switch (`EnableAotPublish=true`) and the native executable passes its live query on PG and A; the AOT analysis diagnostics are suppressed in the probe and reflection-heavy paths remain limited: POCO JSON serialization, unmapped enum reflection, range `TypeConverter`. |
| CI | Done | `.github/workflows/ci-cd.yml` builds and runs the offline suites on Windows and Linux; package verification runs on pull requests and pushes; a version tag publishes the seven packages. |
| Standard-compiled library batch calls | Known limitation | A `netstandard2.0`-compiled library calling a batch API on .NET 6+ throws `TypeLoadException` (netstandard `DbBatch` shim); non-batch APIs bind. Multi-target or keep the batch calls in the application assembly. [M1 checklist](opengauss-connector-m1.md) |

Build environment: no `global.json` — the installed .NET SDK 10.0.403 is used (CI installs 8.0.x, 9.0.x, 10.0.x). Package versions come from central package management; the `System.Text.Json` floor is `[10.0.16,)` after NuGet audit flagged lower versions. Test connection strings come from `OPENGAUSS_TEST_DB` with `NPGSQL_TEST_DB` as legacy fallback (a missing value is a configuration error); `OPENGAUSS_TEST_CA` enables the trusted-root TLS cases.

## Remaining work (reclassified 2026-12-18)

Completed and verified: T05, T04 P1/common types and P2 boundary triage, E12, E04, E05, E06, E07 large-payload tests and single-statement FetchSize portal batching, the E08 PG/A procedures and B-mode IN/OUT/INOUT procedures, C03 MD5_SHA256 + SM3 authentication, and the B07 Native AOT probe. The items below are split by cause; **environment-blocked verification is paused**, while development gaps continue.

### Development work still open (not environment-blocked)

| # | Feature | What is missing |
| --- | --- | --- |
| 1 | E07 (P1) multi-command batch FetchSize | Single-statement FetchSize is implemented and tested; `OpenGaussCommand.WriteExecute` still uses `maxRows=0` whenever `InternalBatchCommands.Count > 1`. Per-statement server cursors would need named portals or a sequential send/read design and are **not implemented**. This is a development gap, not environment-blocked. |
| 2 | B07 (P2) Native AOT completeness | The probe publishes and runs on PG/A only after suppressing 25 ILC diagnostics; POCO JSON, unmapped enums and range `TypeConverter` remain reflection-heavy and not AOT-safe. **Per the user's follow-up, Native AOT is not a driver requirement; B07 is no longer a target for this repository and is recorded here only as probe evidence.** |
| 3 | C04, C10, C11, C12 (P2) | Evaluated 2026-12-18: C04 cleartext, GSS/SSPI and legacy PostgreSQL SCRAM code exists upstream but is not live-verified here (MD5/SHA256/SM3 are verified); C10 ATF/dynamic topology, C11 oGRAC and C12 fully-encrypted/TLCP have **no implementation** in this repository (searches for `enable_atf`, `oGRAC`/`ORStream`, `enable_full_encryption`, `ssl_gm`/`tlcp` found no source support). These remain unimplemented development items requiring separate product design, not a config toggle. |

### Environment-blocked verification (paused, not worked on)

| Feature | Concrete environment limit |
| --- | --- |
| C06 Unix domain socket | Test client host is Windows; could not exercise the server Unix socket path. Source has a Unix socket implementation. |
| C09 primary/standby selection, load balancing, failover | Only one instance is available; no standby to validate the multi-host/pool code. |
| C05 mTLS | Client-certificate environment is not configured; trusted-root VerifyCA/VerifyFull passed. |
| E11 replication, catalog/upgrade | `max_wal_senders=4` and no dedicated replication/upgrade environment. |
| T04 multirange | openGauss 7.0.0 server has no multirange type (`int4multirange` probe absent), so those 6 cases cannot run. Other T04 skips are multiplexing `ReloadTypes` test exclusions, not environment limits; the two `RangeTests.TypeConverter` tests are now enabled and pass. |
| E08 B-mode refcursor | B-mode/Dolphin stored-procedure bodies in this 7.0.0 server are the single-query form; dollar-quoted/PL-pgSQL block bodies returned 42601 and the only refcursor cast probe (`SELECT 'cursor1'::refcursor`) returned a text value, then reading the stream failed and the instance stopped accepting connections. `OPEN`-cursor syntax is unavailable in the single-query body, so no valid B-mode cursor can be opened/returned for the driver to fetch. IN/OUT/INOUT procedure cases pass; refcursor is recorded as a server/dialect limitation, not a driver gap. |
| openGauss 6.0.6 LTS, PostGIS | No 6.0.6 instance; PostGIS is not installed. |

## T05 compatibility-mode measurement (2026-12-18)

Measured on the supplied `appdb` (PG), `appdb_a` (A) and `appdb_b` (B), same 7.0.0 build:

- **Catalog:** PG and A expose the same 477 `pg_catalog` types with identical OID, `typlen`, `typcategory`, `typispreferred` and `typcollation`. B exposes those 477 plus 20: `uint1` (OID 17248, typlen 1), `uint2` (17254, 2), `uint4` (17260, 4), `uint8` (17266, 8), `year` (16716, 2), `varbinary` (18433, -1), `binary` (18399, -1), `tinyblob` (18516, -1), `mediumblob` (18522, -1), `longblob` (18528, -1), plus their 10 array types.
- **Aliases:** `'varchar2'::regtype::oid` = 1043 (`varchar`) and `'number'::regtype::oid` = 1700 (`numeric`) in all three modes (parser aliases, not catalog differences).
- **Literal inference:** identical in all three: `pg_typeof(1)` = integer (23), `pg_typeof(1.5)` = numeric (1700), `pg_typeof('x')` = unknown (705), `pg_typeof(true)` = boolean (16), `pg_typeof(null)` = unknown (705).
- **Parameter inference:** identical in all three: `byte`/`short` → smallint, `int` → integer, `long` → bigint, `string` → text. `uint`/`ulong` have no CLR mapping (`NotSupportedException`); explicit `DataTypeName` is the fallback and now round-trips `uint1` and `varbinary`.
- **Wire quirk:** `pg_type.typlen` for `year` is 2, but `year_send('2024')` returns 4 bytes `\x000007e8`; the handler reads uint32.
- **Driver change:** `BuiltInTypeHandlerResolver` now resolves all 10 B-mode-only scalar names to `UInt8Handler` / `UInt16Handler` / existing `UInt32Handler`, `UInt64Handler` and `ByteaHandler`; arrays resolve through their element handler. `CompatibilityModeTypeTests` passes 3/3 on `appdb_b` and is skipped 3/3 on PG `appdb`.

## P1 acceptance close-out (2026-12-18)

Core `net10.0` run on `appdb` as `ogadmin` after the E08 and C03 additions (before the FetchSize change): 3002 passed, 327 skipped, 0 failed (3329 total). This includes the new large-payload, PG/A procedure and skipped-on-PG B-mode procedure tests (IN, OUT and INOUT uservar cases), the SM3 abc vector test, and the earlier batch returning and large-object cases. C03 was also verified live against the supplied 7.0.0 instance: a SHA256-stored temporary user with a user-specific `md5` HBA rule authenticated via auth code 11 (`MD5_SHA256`), and a temporary user stored with `password_encryption_type=3` and user-specific `sm3` HBA rule authenticated via auth code 13 (`SM3`). Both were removed, the HBA was restored from its backup, `password_encryption_type` was reset to 2 and the instance restarted. After FetchSize and Range TypeConverter changes, targeted `FetchSizeTests` passed 4/4 on `appdb` net10 (3/3 on net8/net9 before the fourth sequential test was added, and 3/3 on `appdb_b` net10), and `ReaderTests|BatchTests|ProcedureTests|ReaderLargePayloadTests|FetchSizeTests` passed 552 with 11 skipped on net10. Full net10 rerun after FetchSize: 3007 passed, 325 skipped, 1 failed (3333 total); the sole failure was `PoolTests.ConnectionLifetime` (connection identity assertion, timing-sensitive) and it passed on immediate single-test rerun; earlier full runs also had timing flakes rerun green.

| Item | Evidence | Decision |
| --- | --- | --- |
| E04 Batch/generated keys | `BatchTests` 68 pass/0 skip/0 fail; new `Returning_generated_keys_are_exposed_per_command` passes in all 4 multiplexing/sequential fixtures. | Closed |
| E06 COPY | `CopyTests` 81 pass/11 skip/0 fail; names cover text, binary and raw-binary import/export, cancellation, termination, commit/rollback and errors. Skips: 7 upstream multiplexing failures, 2 unreliable, 2 no message. | Closed |
| E07 Sequential/cursor | `ReaderTests` 468 pass/8 skip/0 fail (cancellation and sequential access); `ReaderLargePayloadTests` 2 pass/0 skip on PG and A all three TFMs (large text/binary and 5,000 rows). `OpenGaussCommand.FetchSize` now sends `Execute(maxRows)`, uses protocol `Flush` without `Sync` between batches, handles `PortalSuspended` by re-executing the unnamed portal, and sends deferred `Sync` on completion; `FetchSizeTests` cover completion, early-dispose draining, sequential access and validation. Single-statement commands opt in; multi-command batches keep full fetch. | Closed for single-statement commands; multi-command/batch cursor batching not enabled |
| E08 Functions/procedures | `FunctionTests` 6 pass/1 skip/0 fail (OUT, INOUT, result set, void). `ProcedureTests` 3 pass on PG and A all three TFMs (CALL OUT/INOUT/refcursor) and 3 pass on B all three TFMs (single-query IN, OUT via uservar, INOUT via uservar). E08 B-mode refcursor is recorded as a server/dialect limitation (no supported cursor-open form in the single-query procedure body). | Closed for driver-supported cases; B refcursor server-limited |
| T04 Complex types | Earlier wider run: PG and A net10 256 pass / 17 skip. After enabling the two `RangeTests.TypeConverter` tests, focused six-class run on `appdb` net10 as `ogadmin`: 220 pass / 15 skip (`RangeTests` 122 pass / 2 skip; remaining skips: arrays 5, domain 2, ranges 2 multiplexing `ReloadTypes`, multirange 6). Boundary triage closed: the 9 multiplexing skips use `ReloadTypes`/`Pooling=false`, which multiplexing rejects by design (`NotSupportedException: Connection-specific type mapping is unsupported` / `Pooling must be on to use multiplexing`); multirange is unavailable on the server; `TypeConverter` tests are enabled and pass. | P1 closed on PG/A; P2 boundary triage complete (multiplexing exclusions by design, multirange environment-limited) |

## Milestones

| Stage | Status | Work and exit criteria |
| --- | --- | --- |
| M0 · Establish design baseline | Done | Upstream snapshot, references, scope and acceptance rules recorded. |
| M1 · Core, DI and five upstream extension ports | Done | Seven packages × five assets built, packed and consumed; offline tests pass. |
| M2 · 6.0.6 LTS core live runs | Environment unavailable (confirmed 2026-12-16) | The 6.0.6 matrix (C01, C02, C05, C07, C08, C13, E01–E03, E10, T01–T03, T06, T07 and the five-asset/DI live smoke) is unexecuted: no 6.0.6 LTS instance can be provided. |
| M3 · 7.0.0 LTS and cross-version regression | In progress (environment gaps recorded) | The 7.0.0 baseline passed — see the live verification record below. Missing: PostGIS-dependent GeoJSON/NetTopologySuite cases, catalog/upgrade scenarios and cross-version regression. |
| M4 · Priority features and pre-release | E04, E05, E06, E07 FetchSize, E08 supported procedure paths, T04, T05, E12 done; B-mode refcursor server-limited | See the Remaining work table for the evaluated P2 items and environment-blocked P1 items. |
| M5 · Specialized enhancements | To assess | oGRAC, ATF, TLCP, fully encrypted and replication output plugin — separate evaluation. |

## Live verification record

Environment (supplied 2026-12-18): one openGauss 7.0.0 LTS instance at 172.16.2.101:5432, build `2397a86f`, `ssl=on`, hosting `appdb` (PG), `appdb_a` (A) and `appdb_b` (B); `appuser` owns all three and `ogadmin` is SYSADMIN. The live suites ran as `ogadmin` after creating schema `gaussdb` in each database and setting its `search_path` to `gaussdb, public` (upstream expectations hard-code that schema). Driver probes: `SELECT version()` → `OpenGaussVersion=7.0.0`, `CompatibilityMode` PG/A/B for the three databases, `SHOW ssl` = `on`, SHA256 login over TCP. Client: Windows, .NET SDK 10.0.403, `net8.0`/`net9.0`/`net10.0`.

| Suite | net8.0 | net9.0 | net10.0 |
| --- | --- | --- | --- |
| Core (2026-12-18) | 2991 passed, 321 skipped, 0 failed | 2988 passed, 3 timeouts, 321 skipped; the 3 passed on rerun | 3007 passed, 325 skipped, 1 timing flake (`PoolTests.ConnectionLifetime`, passed on rerun) |
| Plugin (GeoJSON + NetTopologySuite + Json.NET) | 20 passed, 58 skipped, 0 failed | same | same |
| NodaTime | 60 passed, 40 skipped, 0 failed | same | same |
| ADO.NET specification | 200 passed, 0 skipped, 0 failed | same | same |

`Core` net8.0/net9.0 are the first 2026-12-18 re-run after the test-gate changes; the net10.0 column is the latest run after T05/E12/E04 added 5 passing and 3 PG-skipped cases. Plugin, NodaTime and specification rows are the 2026-12-16 baseline and were not re-run. On the net9.0 core run, three timeout cases failed in the first pass and all three passed on rerun.

Skips are not failures: core has the upstream `[Ignore]`/`[Explicit]`/multiplexing exclusions plus `No_ssl_renegotiation` (openGauss has no `DISCARD ALL`, SQLSTATE 0A000) and `Serialization` (`BinaryFormatter` disabled on .NET 8+); plugin skips include the 54 GeoJSON/NetTopologySuite cases gated by missing PostGIS and 4 upstream Json.NET ignores; NodaTime has its upstream ignored cases. The 78 plugin cases are discovered; all 20 Json.NET cases pass.

Test coverage gaps after the 2026-12-18 test changes (348 not-executed rows in the latest TRX; `dotnet test` reports 327 skipped): 109 remain gated by the upstream PostgreSQL-version check because the server reports `server_version` 9.2.4 (logical replication 66, PostgreSQL-13 features 24, multirange 10, error fields 3, arrays of domains 3, Unix socket 2, make_timestamp 1); 49 replication cases need `max_wal_senders` above 4; the rest are 31 multiplexing exclusions, 29 legacy DateTime AppContext, 25 RELEASE-only parameter collection, 18 local-only, 15 timing/flaky, 10 environment setup, 8 DateTimeInfinity AppContext, 6 requiring `NPGSQL_UNKNOWN_IP`, 6 B-mode-only tests skipped on the PG `appdb` database, and 42 unclassified. The JSONB and jsonpath gates now check type existence instead of the PostgreSQL version, enabling 40 previously skipped tests; the remaining version gates need openGauss capability probes before these areas can be counted as covered.

Additional live checks on the same instance: trusted-root `VerifyCA`/`VerifyFull` (with `OPENGAUSS_TEST_CA`), C13 version identification in PG/A/B, live `OpenGaussDataSource`, DataSource/DI smoke and data-source-owned command/batch tests, the five-asset package live smoke (including `net48` via the Standard asset and the `netstandard2.1` assemblies on a `net10.0` host), OpenTelemetry live spans, metadata/DataAdapter, TransactionScope, vector types, multiplexed keepalive and non-superuser metadata — all ran on `net8.0`, `net9.0` and `net10.0`. A-mode `net10.0` full core: 2859 passed / 363 skipped / 0 failed. B-mode `net10.0` exploratory core: 2516 passed / 344 failed / 362 skipped — dialect evidence only, not a support commitment. The trimming live query ran on `net10.0` `win-x64` (PG and A). TRX files are under `TestResults/Live/` (git-ignored). The live suites create and drop their own objects; the `gaussdb` schema added for this run remains in the three databases. No credentials are recorded.

## Gaps and known limitations

- openGauss 6.0.6 LTS: no instance available (confirmed 2026-12-16) — the M2 6.0.6 matrix (C01, C02, C05, C07, C08, C13, E01–E03, E10, T01–T03, T06, T07 and the five-asset/DI live smoke) is unexecuted.
- PostGIS: not installed on the 7.0.0 host — 54 GeoJSON/NetTopologySuite cases are skipped.
- Environment-blocked verification only (confirmed 2026-12-18): C06 Unix domain socket — the client host is Windows; C09 primary/standby — one instance only; client-certificate/mTLS; replication; catalog/upgrade. C03 MD5_SHA256/SM3 authentication is implemented and was verified live with temporary users and user-specific HBA rules (see Live verification record); the temporary users and HBA/config changes were reverted.
- Environment outage (observed 2026-12-18 after a B-mode `refcursor` probe, resolved 14:19): TCP `172.16.2.101:5432` still accepted, but connections to `appdb` and `appdb_b` failed during Authentication with `Exception while reading from stream` / `EndOfStreamException`. On the host `gs_ctl status` reported `no server running`; root ran `/opt/opengauss-start.sh`, and `appuser` then connected successfully to `appdb`, `appdb_a` and `appdb_b` (7.0.0 build `2397a86f`). No configuration file, data directory or account was changed for the restart; the temporary `e08_ref_b` procedure was dropped. Afterwards `ALTER SCHEMA gaussdb OWNER TO appuser` was applied through `ogadmin` to `appdb`, `appdb_a` and `appdb_b` (the schema was created under a test account), so `appuser` can create test objects; `ProcedureTests` as `appuser` now passes 3 and skips 3 on each of `appdb`, `appdb_a` and `appdb_b` (net10.0). The deployment manual at `D:\db-install\openGauss-172.16.2.101-部署与账号手册.md` was updated to v1.1 with both the restart and schema-ownership records.
- Native AOT is partial: `dotnet publish tests/OpenGaussConnector.TrimmingTests -c Release -r win-x64 --self-contained true -p:EnableAotPublish=true` publishes and the native executable passes its live query on `appdb` (PG) and `appdb_a` (A). The probe sets `PublishAot` in the net10.0 project (a global `-p:PublishAot=true` still reaches netstandard targets and fails NETSDK1207) and suppresses 25 ILC diagnostics (IL3054 ×12, IL3050 ×8, IL2046 ×4, IL2093 ×1). Reflection-heavy paths remain unsafe: POCO JSON serialization, unmapped enum reflection, range `TypeConverter`.
- M4 is in progress: E04, E05, T05 and E12 are done; the ordered open list is in the Remaining work table above. M5 is to be assessed (oGRAC, ATF, TLCP, fully encrypted, replication output plugin).
- Known limitation: batch calls from a netstandard2.0-compiled library throw `TypeLoadException` on .NET 6+ — see the [M1 checklist](opengauss-connector-m1.md).

If an environment becomes available: use a disposable instance because the suites create and drop databases, roles and replication objects; set `OPENGAUSS_TEST_DB` (and optionally `OPENGAUSS_TEST_CA` for the trusted-root TLS cases); run `./eng/Test-Live.ps1 -Configuration Release`. Setting `OPENGAUSS_TEST_DB` while running `./eng/Verify-Packages.ps1 -Configuration Release` also runs the five-asset live smoke. The suites expect a `gaussdb` schema with `search_path` `gaussdb, public`.

## Acceptance log

Record one row per verification by feature and target combination: date; feature ID; driver commit or package version; server and build number; database mode and extensions; OS / host / asset TFM; auth / TLS / topology; result; log or case path. Record version-identification cases separately with explicit configuration, probed values, capability availability and the compatibility path taken. The results above are the current record; TRX files under `TestResults/Live/` hold per-case evidence. Redact credentials.
