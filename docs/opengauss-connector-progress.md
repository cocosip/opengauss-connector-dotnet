# openGauss ADO.NET Driver Development Progress

Updated 2026-12-18 · package version `0.1.0` (preview scope)

This is the current implementation and verification status. The historical feature matrix is in [opengauss-connector-feature-matrix.md](opengauss-connector-feature-matrix.md), upstream deviations in [opengauss-connector-import.md](opengauss-connector-import.md), and remaining actions/limits in [openGauss-expansion-plan.md](openGauss-expansion-plan.md).

## Release readiness

The `0.1.0` preview scope is technically ready for the capabilities listed under “Supported and verified” below. Release notes must keep the known limitations in this document; it is not a claim of complete openGauss 6.0.6/7.0.0 compatibility.

Latest checks:

- `dotnet build OpenGaussConnector.slnx -c Release`: 0 warnings / 0 errors.
- `eng/Test-Offline.ps1 -Configuration Release`: passed; 864 cases across net8.0/net9.0/net10.0 (DependencyInjection 24, Extensions 16, core offline 248 per runtime).
- `eng/Verify-Packages.ps1 -Configuration Release`: passed; 7 packages, 5 assets each, netstandard2.0/2.1/net8.0/net9.0/net10.0 consumers and net48 via the netstandard2.0 asset.
- `eng/Verify-UpstreamFidelity.ps1`: `no unexpected differences`.
- Live core tests on the supplied openGauss 7.0.0 single-node instance are recorded below.

## Supported and verified

| Area | Status | Evidence |
| --- | --- | --- |
| Packaging | Done | Seven packages: core, DependencyInjection, GeoJSON, Json.NET, NetTopologySuite, NodaTime, OpenTelemetry; five target frameworks each. |
| Core driver | Done | Connections, commands, parameters, readers, transactions, batches, pooling, type mapping, metadata, DataSource/DI, server version and compatibility mode (`Auto`, PG/A/B/C/D). |
| Extensions | Done | GeoJSON, Json.NET, NetTopologySuite, NodaTime and OpenTelemetry; trace statement/user/connection-string/exception details are opt-in and passwords are redacted. |
| Metadata / DataAdapter | Done | `GetSchema` `DataTypes`/`Columns`/`Extensions`/`Sequences`/`Indexes`/`Databases`/`Users`; 21 `DataAdapterTests` pass live on PG and A. |
| Multiplexing / pooling | Done | Ambient `TransactionScope` enlistment and idle keepalive; standard connection pooling. |
| Types | Done | Built-in handlers, vector/halfvec/sparsevec (T09), complex types (T04 P1), and B-mode-only scalar types `uint1/2/4/8`, `year`, `varbinary`, `binary`, `tinyblob/mediumblob/longblob` with arrays (T05). |
| Large objects | Done (live 7.0.0) | `LargeObjectTests` create/open/read-write/seek/length/block-size/unlink pass on `appdb` for all three TFMs. |
| Batch features | Done (live 7.0.0) | E04 generated keys (`RETURNING`) and E05 `ReWriteBatchedInserts`; E07 FetchSize portal batching for single and multiple commands via `OpenGaussCommand.FetchSize` / `OpenGaussBatch.FetchSize`. |
| Procedures / functions | Done for supported paths | E08 PG/A `CALL` OUT/INOUT/refcursor and B-mode single-query IN/OUT/INOUT uservar cases; B-mode `refcursor` is a server/dialect limitation. |
| Authentication | Done for implemented methods | C03 MD5/SHA256/MD5_SHA256 (auth code 11) and SM3 (auth code 13) verified live with temporary users/HBA; C05 mTLS verified live with a temporary `cert` HBA and client certificate. Standard TLS (`ssl=on`, TLSv1.3) was already enabled and passes VerifyCA/VerifyFull with a trusted root. |
| E11 logical replication | Done with configuration caveat | `LogicalReplicationConnection.CreatePgOutputReplicationSlot`, `pg_replication_slots` query and cleanup pass; `PgOutput_slot_streams_insert` receives `InsertMessage` and reads `id=1`, `name=e11` under `enable_thread_pool=off` on port 5432. |
| CI | Offline only | `.github/workflows/ci-cd.yml` builds, runs offline tests and verifies packages. Live database tests are manual because CI has no database; no live workflow is included. |

### E11 openGauss protocol details

The driver handles two openGauss 7.0.0 pgoutput wire differences (deviation D34):

- Primary keepalive CopyData payload is 33 bytes instead of PostgreSQL's 18; trailing bytes are skipped to keep backend frames aligned.
- Begin carries a 64-bit transaction xid (24-byte fixed body vs PostgreSQL 20); it is read and cast to the existing `uint TransactionXid` (high bits truncated; see the code comment).

With `enable_thread_pool=on`, openGauss requires logical replication connections to use HA port 5433. On the supplied single-node instance:

- port 5432 returns SQLSTATE 22023 `replication should connect HA port in thread_pool`;
- gsql and both the C# driver and official Java openGauss JDBC 7.0.0 fail or time out on port 5433 (`EndOfStreamException` / inner `EOFException`);
- a raw TCP startup with `replication=database` receives no bytes and is closed after about 5 seconds; SSLRequest is also ignored.

This HA-port failure is reproducible with the official Java driver, so it is not a C#-only missing feature. It is a server/deployment limitation of this openGauss 7.0.0 single-node instance. Streaming currently requires `enable_thread_pool=off`; thread-pool HA-port client compatibility remains a documented limitation. Authentication/network details are recorded in `D:\db-install\openGauss-172.16.2.101-部署与账号手册.md`.

## Live verification matrix

Environment: one openGauss 7.0.0 LTS build `2397a86f` instance at `172.16.2.101:5432`, `ssl=on`; databases `appdb` (PG), `appdb_a` (A), `appdb_b` (B); `appuser` owns all three, `ogadmin` is SYSADMIN; schema `gaussdb` with `search_path=gaussdb, public`; Windows client with .NET SDK 10.0.403.

| Target (core suite, ogadmin unless noted) | net8.0 | net9.0 | net10.0 |
| --- | --- | --- | --- |
| `appdb` (PG) | 3010 passed / 326 skipped / 0 failed | 3009 passed / 326 skipped / 1 timing flake (`CommandTests.Cancel_async_soft`, passed on immediate rerun) | 3010 passed / 326 skipped / 0 failed |
| `appdb_a` (A) | not rerun after A-mode JsonPath skip | not rerun after A-mode JsonPath skip | 3006 passed / 330 skipped / 0 failed |
| `appdb_b` (B) focused | not run | not run | 12 passed / 3 skipped / 0 failed (`CompatibilityModeTypeTests`, `ProcedureTests`, `FetchSizeTests`) |

A-mode JsonPath quoted-member syntax (`'$."varname"'`, SQLSTATE 22P02) is rejected by openGauss A mode. `JsonPathTests` skips only those quoted-member cases in A mode (deviation D33); PG still passes 8/8 and A runs the unquoted case.

E11 live verification uses `OPENGAUSS_TEST_REPLICATION=1`, temporary `appuser` REPLICATION, `host replication` HBA, `enable_subscription=on`, `max_wal_senders=50`, and `enable_thread_pool=off`; slot creation/streaming/cleanup passed on net10 (`PgOutput_slot_streams_insert`). The test is skipped by default. All temporary server settings, slots and objects were restored/cleaned; no diagnostic driver code remains.

Other live categories on the same instance: plugin `GeoJSON + NetTopologySuite + Json.NET` 20 passed / 58 skipped; NodaTime 60 passed / 40 skipped; ADO.NET specification 200 passed / 0 skipped (2026-12-16 baseline; not rerun after the last replication-only changes). Skips include missing PostGIS (54), upstream ignores/multiplexing exclusions and server capability gates. B-mode exploratory full core was 2516 passed / 344 failed / 362 skipped; it is dialect evidence only, not a support commitment.

## Known limitations and deferred scope

- **E11 HA port:** `enable_thread_pool=on` + port 5433 is not supported by this deployment/driver combination; use `enable_thread_pool=off` on 5432 for logical replication streaming. Logical slot creation/query/cleanup and pgoutput streaming work in that configuration.
- **C04 cleartext:** openGauss 7.0.0 HBA has no `password`/cleartext auth method (supports md5/sha256/sm3/trust/cert/gss/sspi/pam/ldap/ident/peer/krb5/IAM/reject), so the upstream cleartext path cannot be live-verified here; it would need a standard PostgreSQL server. GSS/SSPI and legacy PostgreSQL SCRAM are also not live-verified.
- **E08 B-mode refcursor:** server single-query procedure bodies lack `OPEN`/PL-pgSQL cursor syntax; recorded as server/dialect limitation. B-mode IN/OUT/INOUT uservar paths pass.
- **T04:** multirange is absent on openGauss 7.0.0 (6 cases skipped); multiplexing `ReloadTypes` skips (arrays/domain/ranges) are design exclusions (`Pooling=false` vs multiplexing), not driver bugs. `RangeTests.TypeConverter` is enabled and passes.
- **Environment/deferred:** no openGauss 6.0.6 instance (6.0.6 matrix unexecuted); PostGIS not installed; only one instance (no C09 standby/failover); client is Windows (C06 Unix socket unverified); catalog/upgrade not verified. Native AOT is not a project target; the trimming/AOT probe is evidence only (reflection-heavy POCO JSON, unmapped enums and range `TypeConverter` remain unsafe).
- **Out of scope for this release:** C10 ATF/dynamic topology (requires CM-managed cluster + ATF component + driver cache/replay), C11 oGRAC (separate protocol/driver/service), C12 TLCP/full encryption (tassl server + native TLS stack; .NET SslStream lacks TLCP). These are evaluated, not implemented; see [opengauss-connector-import.md](opengauss-connector-import.md) and the expansion plan.
- **Known platform limit:** a `netstandard2.0`-compiled library calling batch APIs on .NET 6+ can throw `TypeLoadException` (netstandard `DbBatch` shim); multi-target or keep batch calls in the application assembly. See [opengauss-connector-m1.md](opengauss-connector-m1.md).

## Running verification

Set `OPENGAUSS_TEST_DB` (legacy `NPGSQL_TEST_DB` fallback is accepted) to a dedicated instance; the live suites create/drop objects and expect schema `gaussdb` with `search_path=gaussdb, public`.

```powershell
# Offline
./eng/Test-Offline.ps1 -Configuration Release

# Packages (live five-asset smoke is also run when OPENGAUSS_TEST_DB is set)
./eng/Verify-Packages.ps1 -Configuration Release

# Live core; repeat per TFM/database as needed
$env:OPENGAUSS_TEST_DB = 'Host=...;Port=5432;Database=appdb;Username=...;Password=...;SslMode=Disable'
dotnet test tests/OpenGaussConnector.Tests/OpenGaussConnector.Tests.csproj -c Release -f net10.0 --no-build --nologo
```

Set `OPENGAUSS_TEST_CA` to the server CA file to run trusted-root `VerifyCA`/`VerifyFull` cases. For E11, use a temporary dedicated instance with `enable_thread_pool=off`, `enable_subscription=on`, `max_wal_senders>=50`, a REPLICATION role/HBA, then set `OPENGAUSS_TEST_REPLICATION=1` and run the replication fixture; restore the instance afterwards.
