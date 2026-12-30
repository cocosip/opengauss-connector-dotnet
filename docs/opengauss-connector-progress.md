# openGauss ADO.NET Driver Development Progress

Updated 2026-12-30 · 0.2.3 release preparation (D43 openGauss 7.0.0 contract fixes; package version single-sourced from `Directory.Build.props`)

This is the current implementation and verification status. The historical feature matrix is in [opengauss-connector-feature-matrix.md](opengauss-connector-feature-matrix.md), upstream deviations in [opengauss-connector-import.md](opengauss-connector-import.md), and remaining actions/limits in [openGauss-expansion-plan.md](openGauss-expansion-plan.md).

## Release readiness

The 0.2.2 release was a test-infrastructure release: the runtime libraries were unchanged from 0.2.1. The 0.2.3 release adds the D43 runtime contract fixes on top of 0.2.2, so the runtime libraries now differ from 0.2.1. Release notes must keep the known limitations in this document; it is not a claim of complete openGauss 6.0.6/7.0.0 compatibility. Items the server or environment does not support are recorded as **temporarily not done** in the expansion plan; the user-facing change list is in the [0.2.3 release notes](openGauss-expansion-plan.md#023-release-notes).

Latest checks (2026-12-30):

- `dotnet build OpenGaussConnector.slnx -c Release`: 0 warnings / 0 errors.
- `eng/Test-Offline.ps1 -Configuration Release`: passed; 906 offline cases across net8.0/net9.0/net10.0 (DependencyInjection 24, Extensions 16, core offline 262 per runtime including 12 SMP workaround unit cases and 2 parameter type mapping cases).
- `eng/Test-ReleaseNotes.ps1`: passed (release-tooling self-test; no repository tag is created).
- `eng/Resolve-Version.ps1`: reports `0.2.3`; `eng/Assert-PackageVersions.ps1 -PackageDirectory artifacts/packages -Version 0.2.3`: PASS for all seven packages.
- `eng/Verify-Packages.ps1 -Configuration Release`: passed for version `0.2.3`; 7 packages, 5 assets each, netstandard2.0/2.1/net8.0/net9.0/net10.0 consumers and net48 via the netstandard2.0 asset.
- `eng/Verify-UpstreamFidelity.ps1`: `no unexpected differences`.
- SMP binary-result regression (`OpenGaussSmpBinaryResultTests`, net10.0, openGauss 7.0.0): 2 passed / 0 failed / 0 skipped on PG (`appdb`), A (`appdb_a`) and B (`appdb_b`). Covers `SHOW query_dop = 1` after open, cross-join `integer`/`bigint` values and pooled close/reopen reset persistence.
- D43 full live core rerun (2026-12-30, openGauss 7.0.0, `ogadmin`, net10.0): PG (`appdb`) 3074 passed / 328 skipped / 0 failed; A (`appdb_a`) 3070 passed / 332 skipped / 0 failed. B (`appdb_b`) full core was not rerun; B targeted 15 passed / 0 failed.
- D43 focused live verification (2026-12-30, openGauss 7.0.0, `ogadmin` unless noted): PG (`appdb`) `SchemaTests_Case0/1`, `LargeObjectTests`, `OpenGaussParameterTest`, `DataAdapterTests` and `CommandBuilderTests` 133 passed / 7 skipped / 0 failed on each of net8.0, net9.0 and net10.0; PG as `appuser` (metadata/LO/parameter) 85 passed / 4 skipped / 0 failed (net10.0); A (`appdb_a`) targeted 14 passed / 1 skipped / 0 failed; B (`appdb_b`) targeted 15 passed / 0 failed. Covers canonical `time` type name, unrestricted `Columns`/`Sequences`, all 20 metadata collections, case-insensitive constraint collections, B-mode CommandBuilder quoting/DataAdapter updates, and 64-bit large-object support/seek.
- Live xUnit matrix (2026-12-23, openGauss 7.0.0, ogadmin): PG core 3060 passed / 326 skipped / 0 failed on net8.0, net9.0 and net10.0; A core net10.0 3056 / 330 / 0; B focused net10.0 15 / 3 / 0. Plugin 22 / 56 / 0, NodaTime 60 / 44 / 0 and ADO.NET specification 200 / 0 / 0 per runtime.
- The full live matrix below is the 0.2.2 xUnit record from 2026-12-23; the 0.2.3 D43 live reruns are listed above and in the focused-verification note below.

## Supported and verified

| Area | Status | Evidence |
| --- | --- | --- |
| Packaging | Done | Seven packages: core, DependencyInjection, GeoJSON, Json.NET, NetTopologySuite, NodaTime, OpenTelemetry; five target frameworks each. |
| Core driver | Done | Connections, commands, parameters, readers, transactions, batches, pooling, type mapping, metadata, DataSource/DI, server version and compatibility mode (`Auto`, PG/A/B/C/D). |
| Extensions | Partially verified | Json.NET 22 live cases pass (2 skipped for upstream issue 2568 across json/jsonb); NodaTime 60 passed / 44 skipped; OpenTelemetry offline registration/redaction and live tracing tests pass. GeoJSON and NetTopologySuite have offline registration/mapping tests only because the server has no PostGIS. |
| Metadata / DataAdapter | Done | `GetSchema` lists and serves all 20 collections; unrestricted `Columns`/`Sequences` are safe on openGauss (including as unprivileged `appuser`), constraint collections are case-insensitive with canonical names, and `Databases` restriction metadata is complete. `OpenGaussCommandBuilder` uses backtick quoting in B mode, including `DataAdapter.Update` insert/update/delete. `GetColumnSchema`/`GetSchemaTable` report `IsIdentity` and `IsAutoIncrement` for openGauss identity columns in PG/A/B. Named stored-procedure arguments remain temporarily not done (server behaviour below). |
| Multiplexing / pooling | Done with documented exclusions | Ambient `TransactionScope` enlistment and idle keepalive; standard connection pooling. Upstream exclusions such as `ReloadTypes`, keepalive and explicit prepare under multiplexing remain skipped and are not claimed. |
| Types | Done for server-supported types | Built-in handlers, vector/halfvec/sparsevec (T09), range/composite/enum/domain (T04), and B-mode-only scalar types `uint1/2/4/8`, `year`, `varbinary`, `binary`, `tinyblob/mediumblob/longblob` with arrays (T05). B-mode types now also have public `OpenGaussDbType` values and type-name mappings; fixed-length types map to `character`; explicit `DataTypeName` modifiers/aliases/arrays resolve; standard unsigned `DbType` values and CLR values map to cross-mode types. `ArraySegment<char>` reading is implemented; JSON core cases 36/36 pass. Multirange, ltree/lquery/ltxtquery, macaddr8 and domain arrays are temporarily not done because the server lacks the types/extensions. |
| SMP binary results | Worked around on openGauss 7.0.0 | Single-node SMP Streaming top consumers emitted text DataRow values while RowDescription declared binary (openGauss-server issue #8553, fixed on master commit `7a6ccb474b` but not in the `7.0.0` branch at verification). The connector pins `query_dop = 1` for its session at open and after pooled `RESET ALL` when the server configured >1; explicit `query_dop` in `Options` is left untouched. Live `OpenGaussSmpBinaryResultTests` net10.0 2/2 on PG, A and B. |
| Large objects | Done (live 7.0.0) | `LargeObjectTests` create/open/read-write/seek/length/block-size/unlink pass on `appdb` for all three TFMs; `Has64BitSupport` is true on openGauss 7.0.0 and a 3,000,000,000-byte seek succeeds (D43). |
| Batch features | Done (live 7.0.0) | E04 generated keys (`RETURNING`), E05 `ReWriteBatchedInserts`, E07 FetchSize portal batching for single and multiple commands via `OpenGaussCommand.FetchSize` / `OpenGaussBatch.FetchSize`. |
| COPY | Done (live 7.0.0) | E06 text, binary, raw binary and CSV import/export pass live: 89 passed / 11 skipped in the 2026-12-21 full core run. CSV cases cover `FORMAT csv`, `HEADER true`, quoting, embedded commas and NULL; remaining skips are upstream explicit/multiplexing exclusions. |
| Procedures / functions | Done for supported paths | E08 PG/A `CALL` OUT/INOUT/refcursor and B-mode single-query IN/OUT/INOUT uservar cases; B-mode `refcursor` is a server/dialect limitation. Named stored-procedure arguments are temporarily not done because openGauss lacks named function argument notation. |
| Notifications / Wait | Done with configuration caveat | Restored `NotificationTests`: 6/6 pass with `enable_thread_pool=off` (sync/async `Wait`, timeout, cancellation, multiplexing rejection). `Wait` probes openGauss idle connections so pending LISTEN/NOTIFY frames are flushed. Default `enable_thread_pool=on` rejects LISTEN with 0A000, so the two receive cases skip in the default matrix. |
| Authentication / TLS | Done for implemented methods; C04 temporarily not done | C03 MD5/SHA256/MD5_SHA256 (auth code 11) and SM3 (auth code 13) verified live with temporary users/HBA; C05 mTLS verified live with a temporary `cert` HBA and client certificate. Standard TLS (`ssl=on`, TLSv1.3) passes VerifyCA/VerifyFull with `OPENGAUSS_TEST_CA` (focused run 8 passed / 11 skipped / 0 failed on 2026-12-21). C04 cleartext/GSS/SSPI/legacy SCRAM is temporarily not done. |
| E11 logical replication | Done with configuration caveat | With `enable_thread_pool=off`, `enable_subscription=on`, `max_wal_senders=50` and a REPLICATION role/HBA on port 5432: slot create/query/cleanup, `PgOutput_slot_streams_insert` and `PgOutput_slot_streams_update_and_delete` (InsertMessage, UpdateMessage, DeleteMessage) pass on 2026-12-21. Physical replication, `test_decoding` and HA-port 5433 under thread pool are temporarily not done. |
| Legacy / infinity types | Verified in Debug opt-in mode | Debug `net10.0` focused runs on 2026-12-21: core `LegacyDateTimeTests` + `DateTimeInfinityTests` 45 passed; NodaTime `LegacyNodaTimeTests` + `NodaTimeInfinityTests` (both switch values) 38 passed. The Release matrix remains the default-mode baseline and skips these opt-in fixtures. |
| CI | Offline only | `.github/workflows/ci-cd.yml` builds, runs offline tests and verifies packages. Live database tests are manual because CI has no database; no live workflow is included. |
| Test infrastructure | Migrated to xUnit v3 | All test projects use `xunit.v3` 4.0.4 (Microsoft Testing Platform v2, selected for `dotnet test` by `global.json`) and `xunit.runner.visualstudio` 4.0.2; `Xunit.SkippableFact` is removed. Dynamic skips use `Assert.Skip` and `IAsyncLifetime` uses `ValueTask`; NUnit and NUnit3TestAdapter are removed. Offline 906 cases pass; the full live PG/A/B matrix below is the 0.2.2 record from before the v3 upgrade. |

### E11 openGauss protocol details

The driver handles two openGauss 7.0.0 pgoutput wire differences (deviation D34):

- Primary keepalive CopyData payload is 33 bytes instead of PostgreSQL's 18; trailing bytes are skipped to keep backend frames aligned.
- Begin carries a 64-bit transaction xid (24-byte fixed body vs PostgreSQL 20); it is read and cast to the existing `uint TransactionXid` (high bits truncated; see the code comment).

With `enable_thread_pool=on`, openGauss requires logical replication connections to use HA port 5433. On the supplied single-node instance:

- port 5432 returns SQLSTATE 22023 `replication should connect HA port in thread_pool`;
- gsql and both the C# driver and official Java openGauss JDBC 7.0.0 fail or time out on port 5433 (`EndOfStreamException` / inner `EOFException`);
- a raw TCP startup with `replication=database` receives no bytes and is closed after about 5 seconds; SSLRequest is also ignored.

This HA-port failure is reproducible with the official Java driver, so it is not a C#-only missing feature. It is a server/deployment limitation of this openGauss 7.0.0 single-node instance. Streaming currently requires `enable_thread_pool=off`; thread-pool HA-port client compatibility is marked temporarily not done. `pg_replication_slots` on openGauss has no `active_pid` column, so slot cleanup retries `pg_drop_replication_slot` instead of querying that PostgreSQL-only column. Authentication/network details are kept in the deployment manual outside this repository.

## Live verification matrix

Environment: one openGauss 7.0.0 LTS instance at `172.16.2.101:5432`, `ssl=on`; databases `appdb` (PG), `appdb_a` (A), `appdb_b` (B); `appuser` owns all three, `ogadmin` is SYSADMIN; schema `gaussdb` with `search_path=gaussdb, public`; Windows client with .NET SDK 10.0.403.

| Target (core suite, ogadmin unless noted) | net8.0 | net9.0 | net10.0 |
| --- | --- | --- | --- |
| `appdb` (PG) | full core suite: 3060 passed / 326 skipped / 0 failed | full core suite: 3060 passed / 326 skipped / 0 failed | full core suite: 3060 passed / 326 skipped / 0 failed |
| `appdb_a` (A) | not run in this increment | not run in this increment | full core suite: 3056 passed / 330 skipped / 0 failed |
| `appdb_b` (B) focused or targeted | not run in this increment | not run in this increment | focused fixtures: 15 passed / 3 skipped / 0 failed (`CompatibilityModeTypeTests`, `ProcedureTests`, `FetchSizeTests`, `OpenGaussSmpBinaryResultTests`) |

The table uses the `dotnet test` console totals. The TRX files list explicit/ignored definitions as `NotExecuted` in addition to the console skipped count — both describe the same run; use TRX results when enumerating individual cases.

A-mode JsonPath quoted-member syntax (`'$."varname"'`, SQLSTATE 22P02) is rejected by openGauss A mode. `JsonPathTests` skips only those quoted-member cases in A mode (deviation D33); PG still passes 8/8 and A runs the unquoted case.

E11 live verification uses `OPENGAUSS_TEST_REPLICATION=1`, temporary `appuser` REPLICATION, `host replication` HBA, `enable_subscription=on`, `max_wal_senders=50`, and `enable_thread_pool=off`. The two smoke tests (`PgOutput_slot_streams_insert`, `PgOutput_slot_streams_update_and_delete`) passed on net10 on 2026-12-21 and are skipped by default; the optional E11/TLS/notification/Debug runs were not repeated for 0.2.2. All temporary server settings, slots and objects were restored/cleaned on 2026-12-21; the original HBA and `postgresql.conf` were verified byte-identical to their backups.

Other live categories on the same instance (0.2.2 rerun on 2026-12-23, all three TFMs unless noted):

- Plugin suite: 22 passed / 56 skipped / 0 failed per runtime (Json.NET 22 pass, 2 upstream issue-2568 skips; 54 PostGIS-dependent GeoJSON/NTS cases skip).
- NodaTime: 60 passed / 44 skipped / 0 failed per runtime (24 legacy opt-in, 9 infinity opt-in and 11 multirange skips).
- ADO.NET specification: 200 passed / 0 skipped / 0 failed per runtime.
- TLS trusted-root focused run (2026-12-21, net10, `OPENGAUSS_TEST_CA` set): 8 passed / 11 skipped / 0 failed; `VerifyCA_accepts_certificate_with_trusted_root` and `VerifyFull_accepts_certificate_with_trusted_root` both pass.
- Notification focused run (2026-12-21, net10, `enable_thread_pool=off`): 6 passed / 0 skipped / 0 failed.
- Debug legacy/infinity focused runs (2026-12-23, net10): core 45 passed / 0 skipped; NodaTime 38 passed / 4 skipped (the four timestamp cases disabled upstream).
- B-mode exploratory full core run was not repeated on 2026-12-21; the earlier 2516 passed / 344 failed / 362 skipped run remains dialect evidence only, not a support commitment.
- D43 follow-up verification (2026-12-30, net10.0 unless noted) used the focused fixtures listed under "Latest checks": PG core metadata/LO/parameter/DataAdapter/CommandBuilder on net8.0/net9.0/net10.0, PG as `appuser`, A targeted and B targeted. Full core was rerun on PG and A at net10.0; full net8.0/net9.0 core and full B core were not rerun for D43.

## Temporarily not done and known limitations

The complete evidence table is in [openGauss-expansion-plan.md](openGauss-expansion-plan.md#temporarily-not-done-server-environment-or-scope). Summary:

- **E10 notifications in default thread-pool mode:** `enable_thread_pool=on` rejects LISTEN (0A000); verified with `enable_thread_pool=off`. Default-mode support is temporarily not done.
- **E11 replication:** thread-pool HA port 5433 remains a deployment limitation (reproduced with official Java JDBC); physical replication, `test_decoding` and HA-port streaming are temporarily not done. Logical pgoutput insert/update/delete works with `enable_thread_pool=off` on 5432.
- **C04 cleartext/GSS/SSPI/legacy SCRAM:** no matching server/KDC/domain environment; temporarily not done.
- **C06 Unix socket, C09 real standby/failover:** Windows test client and single-node minimal deployment respectively; temporarily not done (C09 mock tests remain unit coverage only).
- **C10 ATF, C11 oGRAC, C12 TLCP/full encryption:** evaluated only; temporarily not done and out of this preview's scope.
- **E13 distributed transactions:** `DistributedTransactionTests` is compiled out on all current targets (`DISTRIBUTED_TRANSACTIONS` is not defined); modern .NET `System.Transactions` lacks distributed promotion. Only local `TransactionScope` enlistment is verified.
- **T04/T05/T06 server gaps:** multirange, ltree/lquery/ltxtquery, macaddr8 and domain arrays are absent/unsupported; full B-mode suite and B refcursor are not claimed beyond the focused B-mode path; named stored-procedure argument notation is temporarily not done.
- **X01/X03 PostGIS:** server has no `postgis` extension; GeoJSON and NetTopologySuite live acceptance is temporarily not done (offline registration tests remain). Json.NET and NodaTime live behavior is recorded above; NodaTime multirange waits for server support.
- **Environment/deferred:** no openGauss 6.0.6 instance (6.0.6 matrix unexecuted); catalog/upgrade not verified; Native AOT is not a project target and trimming is probe-only evidence (reflection-heavy POCO JSON, unmapped enums and range `TypeConverter` remain unsafe).
- **Known platform limit:** a `netstandard2.0`-compiled library calling batch APIs on .NET 6+ can throw `TypeLoadException` (netstandard `DbBatch` shim); multi-target or keep batch calls in the application assembly. See the [known platform limit](openGauss-expansion-plan.md#temporarily-not-done-server-environment-or-scope) in the expansion plan.
- **SMP binary-result workaround:** on openGauss releases before the upstream printtup fix, a session opened by the connector uses `query_dop = 1` (losing SMP parallelism) whenever the server configured a value greater than 1. Explicit `Options=-c query_dop=<n>` opts out on a fixed server; otherwise the setting is re-applied after pooled `RESET ALL`.

## Running verification

Set `OPENGAUSS_TEST_DB` (legacy `NPGSQL_TEST_DB` fallback is accepted) to a dedicated instance; the live suites create/drop objects and expect schema `gaussdb` with `search_path=gaussdb, public`.

Without either variable, plain `dotnet test OpenGaussConnector.slnx` runs the offline fixtures only (906 cases in Release or Debug) and exits successfully; it does not attempt live connections. Setting the variable runs the live suites normally; narrow a run with the Microsoft Testing Platform filter options (for example `--filter-class` or `--filter-method`).

```powershell
# Offline
./eng/Test-Offline.ps1 -Configuration Release

# Packages (live five-asset smoke is also run when OPENGAUSS_TEST_DB is set)
./eng/Verify-Packages.ps1 -Configuration Release
./eng/Verify-UpstreamFidelity.ps1

# Live core; repeat per TFM/database as needed
$env:OPENGAUSS_TEST_DB = 'Host=...;Port=5432;Database=appdb;Username=...;Password=...;SslMode=Disable'
dotnet test --project tests/OpenGaussConnector.Tests/OpenGaussConnector.Tests.csproj -c Release -f net10.0 --no-build --nologo
```

Set `OPENGAUSS_TEST_CA` to the server CA file to run trusted-root `VerifyCA`/`VerifyFull` cases. For notifications and E11, use a disposable configuration with `enable_thread_pool=off` on port 5432, `enable_subscription=on`, `max_wal_senders>=50`, a REPLICATION role/HBA, then set `OPENGAUSS_TEST_REPLICATION=1` for the replication smoke tests and run `NotificationTests`; restore all temporary settings and drop temporary slots/publications immediately afterwards. Legacy/infinity opt-in fixtures require `-c Debug` on `net10.0` with the `LegacyDateTimeTests`/`DateTimeInfinityTests` (core) or `LegacyNodaTimeTests`/`NodaTimeInfinityTests` (NodaTime) filters.
