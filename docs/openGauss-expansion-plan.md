# openGauss Connector — Remaining Scope and Release Notes

Updated 2026-12-30. Current verified status is in [opengauss-connector-progress.md](opengauss-connector-progress.md); deployment and account details are kept in the deployment manual outside this repository.

## Release position

The current preview release covers the capabilities verified on the supplied openGauss 7.0.0 single-node instance. It does not claim full openGauss 6.0.6/7.0.0 compatibility. The release checklist is: Release build with 0 warnings/errors, offline tests, seven-package verification, the current live core results, and these documented limitations.

Some capabilities only work with a non-default server setting. Notifications/Wait and logical replication are verified with `enable_thread_pool=off` on port 5432; the default `enable_thread_pool=on` deployment rejects `LISTEN` with SQLSTATE 0A000 and requires HA port 5433 for replication. Those default-mode paths are marked **temporarily not done** below.

## 0.2.3 release notes

Prepared 2026-12-30. The version is single-sourced from `<Version>` in `Directory.Build.props`; pushing the matching `v0.2.3` tag after merging is the publication trigger. No tag or NuGet publication is performed by this preparation.

- Fixed `time` / `time without time zone` parameter metadata so `OpenGaussParameter.DataTypeName` reports the canonical `time without time zone` name instead of `timeout time zone`.
- Made unrestricted `GetSchema("Columns")` safe against openGauss's `pg_node_tree` cast limitation, and made unrestricted `GetSchema("Sequences")` filter by readable schema/sequence privileges and skip per-sequence `42501` errors. The metadata contract now lists all 20 supported collections in `MetaDataCollections`, completes `Restrictions` (including `Schemata`, constraint collections and canonical `Databases`), and matches constraint collection names case-insensitively while returning canonical table names.
- Updated `OpenGaussCommandBuilder` to use backtick identifier quoting in B compatibility mode, including generated `DataAdapter.Update` INSERT/UPDATE/DELETE commands, while builders without an attached connection keep double-quote quoting. `OpenGaussConnection` caches the resolved compatibility mode so command generation does not require re-opening the connection.
- Reported 64-bit large-object support on openGauss 7.0.0 (`OpenGaussLargeObjectManager.Has64BitSupport` and `OpenGaussLargeObjectStream.Has64BitSupport`) despite the server reporting PostgreSQL compatibility 9.2.4, enabling 64-bit offsets, seeks and truncation.
- Added offline parameter mapping tests and live schema, DataAdapter/CommandBuilder, large-object and parameter regression tests. Upstream fidelity records these changes as deviation D43.

Verification for this release is recorded in the [development progress](opengauss-connector-progress.md): Release build 0 warnings / 0 errors, 906 offline cases, seven-package verification for 0.2.3, upstream fidelity `no unexpected differences`, full live core on openGauss 7.0.0 net10.0 (PG 3074 passed / 328 skipped / 0 failed; A 3070 / 332 / 0), focused PG fixtures 133 / 7 / 0 on each of net8.0, net9.0 and net10.0, unprivileged `appuser` metadata/LO/parameter checks 85 / 4 / 0, A targeted 14 / 1 / 0 and B targeted 15 / 0 / 0. Live tests remain manual; CI runs only offline build, tests and package verification.

## 0.2.2 release notes

Prepared 2026-12-23. The version is single-sourced from `<Version>` in `Directory.Build.props`; pushing the matching `v0.2.2` tag after merging is the publication trigger. No tag or NuGet publication is performed by this preparation.

- Migrated all test projects from NUnit to xUnit (`xunit` 2.9.3, `xunit.runner.visualstudio` 2.8.2 and `Xunit.SkippableFact` 1.4.13). NUnit and NUnit3TestAdapter are removed; assertions, parameterized tests, fixture cases, setup/teardown and dynamic skips use xUnit equivalents. Test execution is serialized per assembly to preserve the live-suite database isolation.
- No public API, package content or runtime behavior changes from 0.2.1. The package version is bumped to publish the verified test infrastructure.
- Restored `CS1591` as non-fatal in `src/Directory.Build.props` after the repository-level `.editorconfig` was removed, so the existing incomplete XML documentation does not break Release builds.

Verification for this release is recorded in the [development progress](opengauss-connector-progress.md); it includes the Release build, 900 offline cases, seven-package verification and the live openGauss 7.0.0 matrix.

## 0.2.1 release notes

Prepared 2026-12-22. The version is single-sourced from `<Version>` in `Directory.Build.props`; pushing the matching `v0.2.1` tag after merging is the publication trigger. No tag or NuGet publication is performed by this preparation.

- Fixed corrupted binary results (`integer`, `bigint` and other non-text columns) on openGauss 7.0.0 single-node SMP Streaming plans (openGauss-server issue #8553). When `SHOW query_dop` reports a value greater than 1, the connector pins `query_dop = 1` for its physical session at open and re-applies it after pooled `RESET ALL`; an explicit `query_dop` in `Options` is left untouched. The cause is a server-side format mismatch: openGauss's Streaming top consumer emits text DataRow values while RowDescription still reports binary. Upstream fixed it on master (commit `7a6ccb474b`); the openGauss-server `7.0.0` branch did not contain that fix at verification time.
- Verified live on openGauss 7.0.0 (PG/A/B, net10.0): `OpenGaussSmpBinaryResultTests` 2 passed / 0 failed / 0 skipped per mode, covering cross-join `integer`/`bigint` decoding and preservation of the setting across a pooled close/reopen.
- Upstream fidelity records this intentional change as deviation D40.

Protocol and server boundaries:

- The workaround trades SMP parallelism for correctness on affected servers: a session opened by the connector uses `query_dop = 1`. On a server that already contains the upstream fix, pass `Options=-c query_dop=<n>` (or set `query_dop` explicitly after open) to keep the server's parallel setting.
- Remove the workaround once fixed openGauss releases are the verified server baseline.

## 0.2.0 release notes

Prepared 2026-12-21. The version is single-sourced from `<Version>` in `Directory.Build.props`; pushing the matching `v0.2.0` tag after merging is the publication trigger. No tag or NuGet publication is performed by this preparation.

- Fixed-length `DbType.StringFixedLength` / `AnsiStringFixedLength` parameters now map to `character` instead of `text`.
- `OpenGaussParameter.DataTypeName` accepts common bundled aliases, `(n)` / `(p,s)` modifiers, time-zone modifiers and array suffixes for handler selection. Explicit `DataTypeName`, `DbType` and `OpenGaussDbType` are mutually exclusive and the getters agree with the last explicit setting; unknown or invalid names throw `NotSupportedException` (or report `Object` / `Unknown` before binding, as documented).
- Added public `OpenGaussDbType` values and bidirectional mappings for B-mode `uint1/2/4/8`, `year`, `varbinary`, `binary`, `tinyblob`, `mediumblob` and `longblob`.
- Added cross-mode `DbType.SByte/UInt16/UInt32/UInt64` mappings and unsigned CLR handling (`sbyte`, `ushort`, `uint`, `ulong`) in the numeric handlers.
- `GetColumnSchema` and `GetSchemaTable` now set `IsIdentity` and `IsAutoIncrement` for openGauss identity columns in PG, A and B modes via `information_schema.columns`.
- Savepoint names now use mode-aware quoting: backticks in B mode and double quotes elsewhere. openGauss 7.0.0 B mode cannot represent an embedded backtick in an identifier (verified directly with `gsql`); the connector rejects that name with a clear `NotSupportedException` before sending SQL.
- Upstream fidelity verification records these intentional changes as deviation D38.

Protocol and server boundaries that remain intentionally unchanged:

- PostgreSQL Parse/Bind carries parameter type OIDs but not typmods. Explicit `(n)` / `(p,s)` names select the right base handler; exact length/precision enforcement remains dependent on the target column or an explicit SQL cast. The connector does not rewrite SQL to emulate typmod.
- B-mode-only types remain explicit `OpenGaussDbType` / `DataTypeName` choices; standard unsigned `DbType` mappings are cross-mode safe.
- EF Core provider features such as native arrays / `EF.Parameter(array)` are provider-side work; the connector already supports array parameters.

## Completed in the current scope

- C03 weak-hash/mixed authentication: MD5/SHA256/MD5_SHA256 and SM3 live-verified with temporary users/HBA; C05 mTLS live-verified with a temporary `cert` HBA and client certificate. Standard TLS (`ssl=on`, TLSv1.3) passes VerifyCA/VerifyFull with `OPENGAUSS_TEST_CA` (8 passed, 11 skipped in the focused 2026-12-21 run).
- E11 logical replication: `pgoutput` slot create/query/stream/drop and cleanup work with `enable_thread_pool=off` on port 5432. The smoke suite now verifies InsertMessage and UpdateMessage/DeleteMessage (including openGauss's old+new update tuple and key delete); both cases passed on 2026-12-21. Cleanup no longer uses PostgreSQL-only `pg_replication_slots.active_pid`. Two wire differences remain handled in the driver: extended keepalive CopyData padding and 64-bit Begin transaction xid.
- E06 COPY: text, binary, raw binary and the new CSV import/export cases pass live (89 passed / 11 skipped in the 2026-12-21 full core run; the skips are upstream explicit/multiplexing exclusions). CSV tests cover `FORMAT csv`, `HEADER true`, quoting, embedded commas and NULL.
- E10 notifications: `NotificationTests` is restored. `OpenGaussConnection.Wait`/`WaitAsync` now probe openGauss idle connections with a Sync at the keepalive interval (1 second fallback when KeepAlive is unset), which flushes pending LISTEN/NOTIFY frames. With `enable_thread_pool=off` all 6 cases pass (sync/async receive, timeout, cancellation, multiplexing rejection). Under the default `enable_thread_pool=on`, the two receive cases are skipped because the server rejects LISTEN (0A000); timeout/cancellation/multiplexing cases pass.
- JSON and text handlers: `ArraySegment<char>` reading is implemented and the previously ignored JSON/Json.NET round-trip tests now pass live (4 core + 2 Json.NET cases). `OpenGaussTsQuery.GetHashCode` no longer throws.
- Legacy/infinity behavior: the AppContext-opt-in tests that are compiled out in RELEASE were run in the Debug configuration on 2026-12-21: core `LegacyDateTimeTests` + `DateTimeInfinityTests` 45 passed; NodaTime `LegacyNodaTimeTests` + `NodaTimeInfinityTests` (both switches) 38 passed. The Release matrix remains the default-mode baseline.
- B-mode focused: `CompatibilityModeTypeTests`, `ProcedureTests`, `FetchSizeTests` and `OpenGaussSmpBinaryResultTests` passed 15 / skipped 3 / failed 0 on `appdb_b` (0.2.2 rerun, 2026-12-23). The skips are the three PG/A stored-procedure `CALL` cases that do not apply to the B dialect. D43 added B-mode metadata, CommandBuilder, large-object and `TimeOnly` coverage, which passed 15 / 0 / 0 (2026-12-30).
- CI live database testing is intentionally not part of this repository: CI has no database environment. `.github/workflows/ci-cd.yml` runs only offline build/tests/packages; live suites run manually with `OPENGAUSS_TEST_DB`.

## Temporarily not done (server, environment or scope)

These items are intentionally not being implemented or claimed for the current release. They stay recorded so they can be reopened when the server/environment supports them.

| Item | Server/environment evidence | Current decision |
| --- | --- | --- |
| C04 cleartext, GSS/SSPI, legacy PostgreSQL SCRAM | openGauss 7.0.0 HBA has no cleartext/password method (it uses openGauss sha256); GSS/SSPI needs a KDC/domain; legacy SCRAM needs a standard PostgreSQL instance | Temporarily not done; not claimed as supported |
| C06 Unix domain socket | Test client is Windows; server is a single Linux instance and Windows cannot reach the server-side socket path | Temporarily not done; code path retained, no acceptance claim |
| C09 primary/standby selection, failover, switchover | Supplied deployment is a minimal single-node install with no standby, CM/OM, or second host | Temporarily not done; mock multi-host tests remain as unit coverage only |
| C10 ATF, C11 oGRAC, C12 TLCP/full encryption | Need a CM-managed ATF cluster, separate oGRAC protocol/server, or a tassl server plus native TLCP stack | Temporarily not done; separate designs/projects if required |
| E11 physical replication, `test_decoding`, HA 5433 under thread pool | Single-node instance has no standby; `test_decoding` is not in `pg_available_extensions`; port 5433 with `enable_thread_pool=on` fails the same way with official Java JDBC (`EOFException`), and port 5432 returns 22023 | Temporarily not done; pgoutput logical insert/update/delete is verified only with `enable_thread_pool=off` + 5432 |
| E10 LISTEN/NOTIFY under default thread-pool mode | `enable_thread_pool=on` rejects `LISTEN` with 0A000 `LISTEN is not supported in thread pool mode`; with `enable_thread_pool=off` notifications, Wait and WaitAsync pass | Temporarily not done for the default deployment; verified alternative is documented |
| E13 distributed transactions | `DistributedTransactionTests` is compiled only under `DISTRIBUTED_TRANSACTIONS`; modern .NET `System.Transactions` does not support distributed promotion, and the flag is not defined for any target | Temporarily not done; only local `TransactionScope` enlistment is verified |
| T04 multirange, ltree/lquery/ltxtquery, macaddr8, domains over arrays/arrays of domains | `multirange` types absent; `ltree`/`lquery`/`ltxtquery`/`macaddr8` types do not exist; `DOMAIN` array construction fails with `DOMAIN is not yet supported`; those extensions are not in `pg_available_extensions` | Temporarily not done; base range/composite/enum/domain cases stay verified |
| T05 full B-mode suite and B refcursor | Only focused B tests are accepted (15 passed / 3 skipped for the focused fixture set and 15 passed / 0 failed for D43 B-mode checks); the exploratory full B run is not a support commitment; single-query B procedure bodies reject cursor-open syntax and refcursor | Temporarily not done beyond the focused B path |
| T06 named function arguments | openGauss 7.0.0 has `make_timestamp` but does not support named function argument notation (`:=`/`=>`), which the named stored-procedure parameter test uses | Temporarily not done; test skips with an explicit openGauss reason |
| X01 GeoJSON / X03 NetTopologySuite live acceptance | Server has no `postgis` extension in `pg_available_extensions`; GeoJSON/NTS live cases are skipped (22 Json.NET cases pass; 54 PostGIS-dependent cases skip) | Temporarily not done; offline registration/mapping tests remain |
| X04 NodaTime multirange | openGauss 7.0.0 has no multirange types (11 cases skipped); legacy/infinity opt-in tests were verified in Debug | Multirange temporarily not done; other NodaTime paths verified |
| 6.0.6 LTS matrix, catalog/upgrade | No 6.0.6 instance, old version, or upgrade environment provided | Temporarily not done; 7.0.0 results cannot substitute |
| B07 Native AOT / trimming completeness | Native AOT is not a project target; trimming is probe evidence only and reflection-heavy POCO JSON, unmapped enums and range `TypeConverter` remain unsafe | Temporarily not done; no AOT support claim |
| `netstandard2.0` batch calls on .NET 6+ | `TypeLoadException` from the netstandard `DbBatch` shim; non-batch APIs bind | Known platform limit; multi-target or keep batch calls in the application assembly |

## Manual verification commands

```powershell
./eng/Test-ReleaseNotes.ps1
./eng/Test-Offline.ps1 -Configuration Release
./eng/Verify-Packages.ps1 -Configuration Release
./eng/Verify-UpstreamFidelity.ps1

$env:OPENGAUSS_TEST_DB = 'Host=...;Port=5432;Database=appdb;Username=...;Password=...;SslMode=Disable'
dotnet test tests/OpenGaussConnector.Tests/OpenGaussConnector.Tests.csproj -c Release -f net10.0 --no-build --nologo
```

Set `OPENGAUSS_TEST_CA` to the server CA file to run trusted-root `VerifyCA`/`VerifyFull` cases. To run notifications/replication, temporarily use a disposable configuration with `enable_thread_pool=off` on port 5432, `enable_subscription=on`, `max_wal_senders>=50`, a REPLICATION role plus `host replication` HBA; set `OPENGAUSS_TEST_REPLICATION=1` for the replication smoke tests and run the `NotificationTests` fixture. Restore all server settings and drop slots/publications/tables after the run. The legacy/infinity opt-in tests require `-c Debug` on `net10.0` and the `LegacyDateTimeTests`/`DateTimeInfinityTests` (core) or `LegacyNodaTimeTests`/`NodaTimeInfinityTests` (NodaTime) filters.
