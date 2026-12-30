# OpenGaussConnector

[![CI/CD](https://github.com/cocosip/opengauss-connector-dotnet/actions/workflows/ci-cd.yml/badge.svg)](https://github.com/cocosip/opengauss-connector-dotnet/actions/workflows/ci-cd.yml)
[![NuGet](https://img.shields.io/nuget/v/OpenGaussConnector.svg)](https://www.nuget.org/packages/OpenGaussConnector/)
[![License](https://img.shields.io/badge/license-MulanPSL--2.0-blue.svg)](LICENSE)

`OpenGaussConnector` is the managed ADO.NET data provider for [openGauss](https://www.opengauss.org), the
open-source relational database. It implements the ADO.NET provider model — connections, commands, data
readers, transactions, batches, data sources and a connection string builder — and ships the plugin
packages the upstream driver is known for.

The provider is a port of the openGauss ADO.NET driver onto a new package identity and the modern .NET
target set. All public ADO.NET type names are preserved
(`OpenGaussConnection`, `OpenGaussCommand`, `OpenGaussDataReader`, `OpenGaussParameter`,
`OpenGaussConnectionStringBuilder`, `OpenGaussFactory`, `PostgresException`, …) and live in the
`OpenGaussConnector` namespace.

Start with the [documentation index](docs/README.md):

- [Development progress](docs/opengauss-connector-progress.md): current release readiness, live verification matrix and known limitations.
- [Feature matrix](docs/opengauss-connector-feature-matrix.md): item-by-item comparison of the old ADO.NET driver, JDBC and server evidence.
- [Remaining scope and release notes](docs/openGauss-expansion-plan.md): verified additions, temporarily deferred items and release checklist.
- [Driver design](docs/opengauss-connector-design.md): porting strategy, packages, protocol, data types and acceptance.

## Status

The `0.2.3` release preparation covers the capabilities verified on the supplied openGauss 7.0.0 LTS
single-node instance. The core provider, data source and dependency injection integration, the five
extension packages and the migrated test suites build and pass the offline tests.
0.2.3 is a runtime contract-fix release: it corrects openGauss 7.0.0 behavior in `time` type metadata,
`GetSchema` columns/sequences and collection metadata, constraint collection casing, B-mode
`OpenGaussCommandBuilder` quoting and 64-bit large-object support. The 0.2.2 release was a
test-infrastructure release that migrated the suites to xUnit.
Live verification for 0.2.3 covers full core on `net10.0` (PG and A), focused PG fixtures on `net8.0`,
`net9.0` and `net10.0`, unprivileged `appuser` metadata checks and targeted B-mode checks. Historical
coverage also includes CSV COPY, notifications/Wait, TLS trusted-root verification and logical
replication insert/update/delete; the notification receive tests and logical replication smoke tests
require `enable_thread_pool=off` on port 5432, and the default thread-pool mode is recorded as
temporarily not done.

The release is not a claim of complete openGauss 6.0.6/7.0.0 compatibility. The 6.0.6 matrix, PostGIS
live cases, real primary/standby failover, Unix sockets, C04 authentication variants, distributed
transactions, physical replication and other server/environment-limited items are listed with evidence
under **Temporarily not done** in the [expansion plan](docs/openGauss-expansion-plan.md). The [0.2.3 release
notes](docs/openGauss-expansion-plan.md#023-release-notes) record these openGauss 7.0.0 contract fixes;
the [0.2.2 release notes](docs/openGauss-expansion-plan.md#022-release-notes) record the xUnit migration;
the [0.2.1 release notes](docs/openGauss-expansion-plan.md#021-release-notes) record the SMP binary-result
fix; the [0.2.0 release notes](docs/openGauss-expansion-plan.md#020-release-notes) record the earlier
parameter, type, metadata and savepoint fixes. Publication is triggered only by pushing the matching
`v0.2.3` tag; see the [development progress](docs/opengauss-connector-progress.md) for exactly what has and
has not been verified.

### What changed in 0.2.3

- `time` and `time without time zone` parameters now report the canonical `time without time zone`
  data type name instead of the malformed `timeout time zone`.
- Unrestricted `GetSchema("Columns")` no longer fails on `pg_node_tree`; unrestricted
  `GetSchema("Sequences")` skips sequences in unreadable schemas or without SELECT privileges and handles
  permission errors per sequence.
- `MetaDataCollections` now lists all 20 supported collections and `Restrictions` describes them; the
  `Database` restriction row was corrected to `Databases`. Constraint collection names are
  case-insensitive and return canonical table names.
- `OpenGaussCommandBuilder` uses backtick identifier quoting for B-mode connections, including generated
  `DataAdapter.Update` INSERT/UPDATE/DELETE commands; builders without a connection keep double quotes.
- `OpenGaussLargeObjectManager` and `OpenGaussLargeObjectStream` report 64-bit support on openGauss
  7.0.0, allowing large offsets/seeks and truncation despite the reported PostgreSQL 9.2.4 version.
- Added offline parameter-mapping tests and live schema, CommandBuilder, large-object and parameter
  regression tests. Upstream deviation D43 records the code changes.

### What changed in 0.2.2

- Migrated the test suites from NUnit to xUnit (`xunit` 2.9.3, `xunit.runner.visualstudio` 2.8.2 and
  `Xunit.SkippableFact` 1.4.13); removed NUnit and NUnit3TestAdapter from the test projects.
- Converted assertions, theories, fixture parameterization, setup/teardown and dynamic skips; tests run
  serially per assembly and the live/offline verification matrix was rerun against openGauss 7.0.0.
- No public API, package content or runtime behavior changes from 0.2.1; the package version is bumped
  only to publish the verified test infrastructure.

### What changed in 0.2.1

- Fixed corrupted binary results (`integer`, `bigint` and other non-text columns) on openGauss 7.0.0
  single-node SMP Streaming plans (openGauss-server issue #8553). When the server's configured `query_dop`
  is greater than 1, the connector pins `query_dop = 1` for its session at physical open and re-applies it
  after pooled `RESET ALL`; an explicit `query_dop` in `Options` is left untouched. Upstream fixed the server
  on master (commit `7a6ccb474b`); the openGauss 7.0.0 branch did not contain that fix at verification time.

### What changed in 0.2.0

- Fixed-length `DbType` parameters select `character`, and explicit `DataTypeName` values accept aliases,
  modifiers and array suffixes for handler selection.
- Standard unsigned values and B-mode public enum/type mappings are available; identity columns now report
  `IsIdentity`/`IsAutoIncrement` in column schema metadata.
- B-mode savepoints use backtick quoting and reject names containing an embedded backtick with a clear
  `NotSupportedException`; PG/A keep double-quote quoting.
- Parse/Bind does not carry typmods: length/precision constraints still come from target columns or explicit
  SQL casts, not from the connector.

## Packages

| Package | Version | Purpose |
| --- | --- | --- |
| `OpenGaussConnector` | [![NuGet](https://img.shields.io/nuget/v/OpenGaussConnector.svg)](https://www.nuget.org/packages/OpenGaussConnector/) | The ADO.NET provider: connections, commands, readers, transactions, batches and data sources. |
| `OpenGaussConnector.DependencyInjection` | [![NuGet](https://img.shields.io/nuget/v/OpenGaussConnector.DependencyInjection.svg)](https://www.nuget.org/packages/OpenGaussConnector.DependencyInjection/) | `IServiceCollection` integration (`AddOpenGaussConnection`, `AddOpenGaussDataSource`, keyed data sources). |
| `OpenGaussConnector.GeoJSON` | [![NuGet](https://img.shields.io/nuget/v/OpenGaussConnector.GeoJSON.svg)](https://www.nuget.org/packages/OpenGaussConnector.GeoJSON/) | PostGIS `geometry`/`geography` mapped to GeoJSON.NET types. |
| `OpenGaussConnector.Json.NET` | [![NuGet](https://img.shields.io/nuget/v/OpenGaussConnector.Json.NET.svg)](https://www.nuget.org/packages/OpenGaussConnector.Json.NET/) | `json`/`jsonb` serialized with Newtonsoft.Json. |
| `OpenGaussConnector.NetTopologySuite` | [![NuGet](https://img.shields.io/nuget/v/OpenGaussConnector.NetTopologySuite.svg)](https://www.nuget.org/packages/OpenGaussConnector.NetTopologySuite/) | PostGIS `geometry`/`geography` mapped to NetTopologySuite types. |
| `OpenGaussConnector.NodaTime` | [![NuGet](https://img.shields.io/nuget/v/OpenGaussConnector.NodaTime.svg)](https://www.nuget.org/packages/OpenGaussConnector.NodaTime/) | Date and time types mapped to NodaTime types. |
| `OpenGaussConnector.OpenTelemetry` | [![NuGet](https://img.shields.io/nuget/v/OpenGaussConnector.OpenTelemetry.svg)](https://www.nuget.org/packages/OpenGaussConnector.OpenTelemetry/) | Command tracing through the provider's `OpenGauss` `ActivitySource`. |

All seven packages share the `0.2.3` version defined in `Directory.Build.props` and target `netstandard2.0`,
`netstandard2.1`, `net8.0`, `net9.0` and `net10.0`. Data sources and batches are available on the
.NET 8/9/10 assets. A matching version tag publishes all packages through the release workflow. Each package
also has its own usage notes under [src](src/).

## Requirements

- .NET SDK 10.0 or later for building (the repository has no `global.json` and uses the installed SDK).
- `net8.0`, `net9.0` or `net10.0` runtime for modern hosts; the `netstandard2.0`/`netstandard2.1` assets
  support older hosts such as .NET Framework 4.8.
- openGauss 7.0.0 is the verified server (single node, PG mode is the full baseline). See the
  [feature matrix](docs/opengauss-connector-feature-matrix.md) for other versions and compatibility modes.

## Usage

```csharp
using OpenGaussConnector;

var connectionString =
    "Host=db.example;Port=5432;Database=appdb;Username=appuser;Password=replace-me";

await using var connection = new OpenGaussConnection(connectionString);
await connection.OpenAsync();

using var command = new OpenGaussCommand(
    "SELECT name FROM cities WHERE population > @min", connection);
command.Parameters.AddWithValue("min", 100000);

await using var reader = await command.ExecuteReaderAsync();
while (await reader.ReadAsync())
{
    Console.WriteLine(reader.GetString(0));
}
```

Use `ExecuteScalarAsync` for a single value and `ExecuteNonQueryAsync` for a statement that returns an
affected-row count.

### TLS

`SslMode` defaults to `Prefer`, inherited from the upstream driver. For certificate-validated TLS use
`VerifyCA` or `VerifyFull` with a trusted `RootCertificate`; `Require` without
`TrustServerCertificate=true` is rejected:

```csharp
var csb = new OpenGaussConnectionStringBuilder
{
    Host = "db.example",
    Port = 5432,
    Database = "appdb",
    Username = "appuser",
    Password = "replace-me",
    SslMode = SslMode.VerifyFull,
    RootCertificate = "/path/to/ca.crt"
};

var connectionString = csb.ConnectionString;
```

Set `SslCertificate` and `SslPassword` for a client certificate when the server uses mTLS. The progress
document records the verified TLS/mTLS configuration and its limits.

### DataSource and dependency injection

On .NET 8 and later, `OpenGaussDataSource` owns its own connection pool and returns closed connections
whose connection string cannot change:

```csharp
using OpenGaussConnector;

using var dataSource = new OpenGaussDataSourceBuilder(connectionString).Build();
await using var connection = await dataSource.OpenConnectionAsync();
```

The optional `OpenGaussConnector.DependencyInjection` package registers transient connections or singleton
data sources:

```csharp
using Microsoft.Extensions.DependencyInjection;
using OpenGaussConnector;

var services = new ServiceCollection();
services.AddOpenGaussDataSource(connectionString); // singleton data source, .NET 8+
// services.AddOpenGaussConnection(connectionString); // transient connections, all targets

await using var provider = services.BuildServiceProvider();
var dataSource = provider.GetRequiredService<OpenGaussDataSource>();
await using var connection = await dataSource.OpenConnectionAsync();
```

`AddKeyedOpenGaussDataSource` gives each key its own data source and pool. `AddOpenGaussLogging()` routes
driver logs through the container's `ILoggerFactory`.

### Server version and compatibility mode

`CompatibilityMode` defaults to `Auto`, which uses the mode reported by `SHOW sql_compatibility`. Set
`CompatibilityMode=PG`, `A`, `B`, `C` or `D` to require that mode; a mismatch fails the physical
connection. Set `ServerVersion` to require a matching openGauss product version. In B (MySQL-compatible)
mode, a text command containing `?` placeholders binds parameters in collection order and passes the SQL
through unchanged; statements without `?` and PG/A/C/D keep named `@name`/`:name` rewriting to `$n`.

```csharp
var csb = new OpenGaussConnectionStringBuilder(connectionString)
{
    CompatibilityMode = OpenGaussCompatibilityMode.PG,
    ServerVersion = "7.0.0"
};
```

See the [core package README](src/OpenGaussConnector/README.md) for batch INSERT rewriting
(`ReWriteBatchedInserts`), connection string notes and additional examples.

### Extension packages

Register extension mappings on the type mapper at startup:

```csharp
OpenGaussConnection.GlobalTypeMapper
    .UseNodaTime()
    .UseGeoJson()
    .UseNetTopologySuite()
    .UseJsonNet();
```

`UseGeoJson()` and `UseNetTopologySuite()` require the PostGIS extension on the server.
`UseJsonNet()` supports POCO and built-in JSON types; `UseNodaTime()` maps date/time values to NodaTime
types. Each extension has a package README with its options and examples:
[GeoJSON](src/OpenGaussConnector.GeoJSON/README.md),
[Json.NET](src/OpenGaussConnector.Json.NET/README.md),
[NetTopologySuite](src/OpenGaussConnector.NetTopologySuite/README.md),
[NodaTime](src/OpenGaussConnector.NodaTime/README.md) and
[OpenTelemetry](src/OpenGaussConnector.OpenTelemetry/README.md).

OpenTelemetry tracing is enabled through the provider's `OpenGauss` activity source:

```csharp
using OpenTelemetry.Trace;

using var tracerProvider = Sdk.CreateTracerProviderBuilder()
    .AddOpenGauss()
    .Build();
```

Sensitive SQL, connection details and exception details are opt-in on `AddOpenGauss(options => ...)` and
are redacted by default.

## Build and test

```powershell
dotnet restore OpenGaussConnector.slnx
dotnet build OpenGaussConnector.slnx -c Release --no-restore
./eng/Test-Offline.ps1 -Configuration Release
./eng/Verify-Packages.ps1 -Configuration Release
./eng/Verify-UpstreamFidelity.ps1
```

`Test-Offline.ps1` runs the dependency injection, extension and offline core suites on `net8.0`, `net9.0`
and `net10.0` without a database. `Verify-Packages.ps1` packs the seven packages and consumes each asset
group; with `OPENGAUSS_TEST_DB` set it also runs the live package smoke tests.

The test projects use xUnit v3 with the Microsoft Testing Platform runner; `global.json` selects that
runner for `dotnet test`.

Plain `dotnet test OpenGaussConnector.slnx` follows the same rule when neither `OPENGAUSS_TEST_DB` nor
`NPGSQL_TEST_DB` is configured: it runs only the offline fixtures and selects no tests from the
server-only projects, so a checkout without a database passes without configuration. Set either variable
to a test server connection string to run the live suites.

Tests that need a server read the connection string from `OPENGAUSS_TEST_DB` (`NPGSQL_TEST_DB` is still
accepted as a fallback). Set `OPENGAUSS_TEST_CA` to the server CA certificate path to run trusted-root
`VerifyCA`/`VerifyFull` cases. The suites create and drop databases, roles and other objects, so use a
dedicated test instance:

```powershell
$env:OPENGAUSS_TEST_DB = 'Host=127.0.0.1;Port=15432;Username=gaussdb;Password=...;Database=postgres'
$env:OPENGAUSS_TEST_CA = './certs/ca.crt'
./eng/Test-Live.ps1
```

The live suites expect a `gaussdb` schema with `search_path=gaussdb, public`; see the
[live verification record](docs/opengauss-connector-progress.md) for the scratch-database setup used on
7.0.0. Notifications/Wait and the replication smoke tests require `enable_thread_pool=off` on port 5432;
the default thread-pool mode skips the two notification receive cases and the replication smoke tests.

## Continuous integration

[`.github/workflows/ci-cd.yml`](.github/workflows/ci-cd.yml) runs on Windows and Linux:

| Trigger | What runs |
| --- | --- |
| Pull request to `master` / manual dispatch | Restore, build, and the offline tests on both operating systems; no packaging |
| Push to `master` | The same, plus pack, inspect and consume the seven packages from `eng/Verify-Packages.ps1` on Windows |
| Push a version tag matching `<Version>` (`v*.*.*` or `*.*.*`) | The same as a `master` push, plus publish the packages to NuGet and create the GitHub release |

`<Version>` in `Directory.Build.props` is the only version source, and a tag that disagrees with it fails the
run before anything is packed. Release notes are generated from `eng/New-ReleaseNotes.ps1` and `eng/release.json`
into the package artifact. Publishing uses NuGet trusted publishing: the workflow exchanges a GitHub OIDC
token for a short-lived key, so no long-lived API key is stored. See [docs/ci-cd.md](docs/ci-cd.md) for the
full flow, shared scripts and release steps. CI uses the .NET 10 SDK line; `global.json` only selects the
Microsoft Testing Platform test runner and does not pin an SDK version.

Tests that need a live server are not part of the pipeline because the runners have no openGauss instance;
run them locally with `OPENGAUSS_TEST_DB` as shown above.

## Documentation

Start at [docs/README.md](docs/README.md). The [driver design](docs/opengauss-connector-design.md) explains
the porting strategy and the acceptance criteria; the [feature matrix](docs/opengauss-connector-feature-matrix.md)
tracks each capability against JDBC and server evidence; the [development progress](docs/opengauss-connector-progress.md)
document records what is done, what is pending and how verification results are logged. The
[remaining scope and release notes](docs/openGauss-expansion-plan.md) list the verified additions, the
temporarily deferred items and the release checklist.

## License

Mulan Permissive Software License v2 (Mulan PSL v2). See [LICENSE](LICENSE). The provider is derived from
the openGauss ADO.NET driver, which is distributed under the same license.
