# OpenGaussConnector

`OpenGaussConnector` is the managed ADO.NET data provider for [openGauss](https://www.opengauss.org).
It provides connections, commands, data readers, transactions, batches, data sources and a connection
string builder, and is the core package that the other OpenGaussConnector packages build on.

## Target frameworks

The package ships assets for `netstandard2.0`, `netstandard2.1`, `net8.0`, `net9.0` and `net10.0`, so the
same package can be consumed by .NET Framework 4.8, .NET Standard libraries and modern .NET applications.

## Quickstart

```csharp
using OpenGaussConnector;

var connectionString = "Host=myserver;Port=5432;Database=mydb;Username=myuser;Password=mypass";

await using var connection = new OpenGaussConnection(connectionString);
await connection.OpenAsync();

await using var command = new OpenGaussCommand("SELECT name FROM cities WHERE population > @min", connection);
command.Parameters.Add(new OpenGaussParameter("min", 100000));

await using var reader = await command.ExecuteReaderAsync();
while (await reader.ReadAsync())
{
    Console.WriteLine(reader.GetString(0));
}
```

On .NET 8 and later an `OpenGaussDataSource` can own its own connection pool:

```csharp
await using var dataSource = new OpenGaussDataSourceBuilder(connectionString).Build();
await using var connection = await dataSource.OpenConnectionAsync();
```

## Server version

The driver identifies the openGauss product version from `SELECT version()` on each physical connection.
Set `Server Version=6.0.6` (or another verified version) in the connection string to require a matching
server; a contradicting server fails the physical connection instead of silently using another capability
path. `OpenGaussConnection.OpenGaussVersion` and `LongServerVersion` expose the identified values.

## Compatibility mode

`CompatibilityMode` selects the database compatibility mode handling and defaults to `Auto`, which uses the
mode reported by `SHOW sql_compatibility`. Set `CompatibilityMode=PG`, `A`, `B`, `C` or `D` to require that
mode; a mismatch fails the physical connection. `OpenGaussConnection.CompatibilityMode` reports the resolved
`OpenGaussCompatibilityMode` (`PG`, `A`, `B`, `C` or `D`; null when the mode is unknown under `Auto`).

In `B` (MySQL-compatible) mode, a text command containing `?` placeholders passes the SQL through unchanged
and binds parameters in collection order; parameter names are ignored and `@name` is left untouched as a
server user variable. A B-mode statement without `?` keeps named `@name`/`:name` rewriting to `$n`.
In `PG`, `A`, `C` and `D` modes, named `@name`/`:name` placeholders are rewritten to `$n`, and positional
`$n` placeholders keep working.

## Batch INSERT rewriting

Set `ReWriteBatchedInserts=true` to collapse compatible single-row `INSERT ... VALUES (...)` commands in an
`OpenGaussBatch` into one multi-row INSERT before it is sent. Parameter order and `RETURNING` are preserved;
other statement shapes are left unchanged.

## Extension packages

- `OpenGaussConnector.DependencyInjection` — `IServiceCollection` integration
- `OpenGaussConnector.GeoJSON` — PostGIS geometry/geography mapped to GeoJSON.NET types
- `OpenGaussConnector.Json.NET` — `json`/`jsonb` serialized with Newtonsoft.Json
- `OpenGaussConnector.NetTopologySuite` — PostGIS geometry/geography mapped to NetTopologySuite types
- `OpenGaussConnector.NodaTime` — date and time types mapped to NodaTime types
- `OpenGaussConnector.OpenTelemetry` — command tracing through the driver's `OpenGauss` activity source

## License

Mulan Permissive Software License v2 (Mulan PSL v2). The provider is derived from the openGauss ADO.NET
driver, which is distributed under the same license.
