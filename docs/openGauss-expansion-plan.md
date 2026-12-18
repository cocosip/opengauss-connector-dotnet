# openGauss Connector — Remaining Scope and Release Notes

Updated 2026-12-18. Current verified status is in [opengauss-connector-progress.md](opengauss-connector-progress.md); deployment details are in `D:\db-install\openGauss-172.16.2.101-部署与账号手册.md`.

## Release position

`0.1.0` is a preview release for the capabilities verified on the supplied openGauss 7.0.0 single-node instance. It does not claim full openGauss 6.0.6/7.0.0 compatibility. The release checklist is: Release build with 0 warnings/errors, offline tests, seven-package verification, the current live core results, and these documented limitations.

## Completed in the current scope

- C03 weak-hash/mixed authentication: MD5/SHA256/MD5_SHA256 and SM3 live-verified with temporary users/HBA; C05 mTLS live-verified with a temporary `cert` HBA and client certificate. Standard TLS was already enabled (TLSv1.3) and does not require server redeployment.
- E11 logical replication: `pgoutput` slot create/query/drop and streaming `InsertMessage` with `id=1`, `name=e11` verified on `appdb` net10 with `enable_thread_pool=off` on port 5432. Two openGauss wire differences are handled in the driver: extended keepalive CopyData padding and 64-bit Begin transaction xid.
- Final regression: `appdb` net8/net10 3010 passed / 326 skipped / 0 failed; net9 3009/326/1 timing flake rerun green; `appdb_a` net10 3006/330/0 after the A-mode JsonPath quoted-member skip; B focused net10 12/3/0. `JsonPathTests` keeps PG coverage at 8/8.
- CI live database testing is intentionally not part of this repository: CI has no database environment. `.github/workflows/ci-cd.yml` runs only offline build/tests/packages; live suites run manually with `OPENGAUSS_TEST_DB`.

## Remaining/known limitations

| Item | Conclusion | Action if it becomes required |
| --- | --- | --- |
| E11 HA port with `enable_thread_pool=on` | Not supported in this deployment: port 5432 returns `22023 replication should connect HA port in thread_pool`; port 5433 closes after ~5s with no response. Official Java openGauss JDBC 7.0.0 also gets `PSQLException`/inner `EOFException` on 5433 and the same 5432 error, so this is not a C#-only gap. Use `enable_thread_pool=off` + 5432 for streaming. | If HA-port streaming under thread_pool is required, reopen server-side investigation with openGauss 7.0.0 source/HA endpoint behavior. Do not describe it as a C# missing feature unless the server protocol is confirmed publicly usable. |
| C04 cleartext, GSS/SSPI, legacy PostgreSQL SCRAM | Not live-verified. openGauss 7.0.0 HBA has no cleartext/password method; cleartext needs a standard PostgreSQL instance; GSS needs KDC/domain; SSPI needs a Windows domain. Implemented MD5/SHA256/MD5_SHA256/SM3 are verified. | Provide the corresponding server/identity environment before claiming support. |
| E08 B-mode refcursor | Server/dialect limitation on openGauss 7.0.0 single-query procedure bodies; no cursor-open syntax. IN/OUT/INOUT pass. | Use PG/A mode for refcursor, or retest after a server version with documented B-mode cursor support. |
| T04 multirange / multiplexing reload | openGauss 7.0.0 has no multirange type (6 skipped); `ReloadTypes`/`Pooling=false` with multiplexing is rejected by design. `RangeTests.TypeConverter` is enabled and passes. | New server version for multirange; no driver change for multiplexing by design. |
| openGauss 6.0.6 LTS matrix | No instance; explicitly deferred by the user. | Provision a separate 6.0.6 instance; current 7.0.0 settings cannot substitute. |
| PostGIS, catalog/upgrade, C06 Unix socket, C09 primary/standby | Environment not available: PostGIS missing; no upgrade/old version; Windows client for UDS; one instance only. | Add dedicated disposable environments; do not claim verified. |
| Native AOT/trimming completeness | Probe only; not a project target. POCO JSON, unmapped enums and range `TypeConverter` remain reflection-heavy. | Out of release scope. |
| C10 ATF, C11 oGRAC, C12 TLCP/full encryption | Evaluated and not implemented. ATF needs a CM-managed cluster/ATF component plus driver replay; oGRAC is a separate protocol/server; TLCP needs a tassl server plus native TLS support. | Separate design/projects/environments if required. |
| netstandard2.0 batch calls on .NET 6+ | `TypeLoadException` from the netstandard `DbBatch` shim; non-batch APIs bind. | Multi-target or keep batch calls in the application assembly. |

## Manual verification commands

```powershell
./eng/Test-Offline.ps1 -Configuration Release
./eng/Verify-Packages.ps1 -Configuration Release
./eng/Verify-UpstreamFidelity.ps1

$env:OPENGAUSS_TEST_DB = 'Host=...;Port=5432;Database=appdb;Username=...;Password=...;SslMode=Disable'
dotnet test tests/OpenGaussConnector.Tests/OpenGaussConnector.Tests.csproj -c Release -f net10.0 --no-build --nologo
```

For E11 streaming on a disposable instance, temporarily set `enable_thread_pool=off`, `enable_subscription=on`, `max_wal_senders>=50`, grant REPLICATION and add a `host replication` HBA rule; set `OPENGAUSS_TEST_REPLICATION=1` and run the replication fixture. Restore all settings and drop slots/objects after the run. The normal baseline for the supplied instance remains `enable_thread_pool=on`, `enable_subscription=off`, `max_wal_senders=4`, `appuser` without REPLICATION, and the original HBA.
