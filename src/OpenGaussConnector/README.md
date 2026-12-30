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

## Parameter types and type names

`DbType.StringFixedLength` / `AnsiStringFixedLength` select the `character` handler. `DataTypeName` accepts
common aliases, modifiers and array suffixes such as `varchar(100)`, `numeric(10,2)`,
`timestamp(3) with time zone` or `varchar(10)[]`; aliases include `int4`, `bpchar`, `timestamptz` and `varbinary`.
Setting `DataTypeName`, `DbType` or `OpenGaussDbType` explicitly makes it the authoritative parameter type and
the getters reflect that choice. An unknown or invalid name throws `NotSupportedException` when the handler is
resolved.

`time` and `time without time zone` parameters report the canonical `time without time zone` data type name.

Standard unsigned mappings (`DbType.SByte`, `UInt16`, `UInt32`, `UInt64`, and CLR `sbyte`, `ushort`, `uint`,
`ulong`) use cross-mode `smallint`, `integer`, `bigint` and `numeric` targets. B-mode-only types
`uint1/2/4/8`, `year`, `varbinary`, `binary`, `tinyblob`, `mediumblob` and `longblob` are available through
explicit `OpenGaussDbType` values or `DataTypeName`.

> **Typmod boundary:** Parse/Bind carries parameter type OIDs but not typmods. A `DataTypeName` such as
> `varchar(100)` selects the base handler; the length constraint comes from the target column or an explicit
> SQL cast. The connector does not silently rewrite SQL to emulate typmod.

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

`Save`, `Rollback` and `Release` savepoint names are quoted for the active mode. openGauss 7.0.0 B mode cannot
represent an embedded backtick in an identifier, so a savepoint name containing a backtick throws
`NotSupportedException` in B mode instead of sending invalid SQL; PG/A modes accept it.

`OpenGaussCommandBuilder` uses backtick identifier quoting when its adapter's `SelectCommand` is connected in
B mode, including generated `DataAdapter.Update` INSERT/UPDATE/DELETE commands and `QuoteIdentifier` /
`UnquoteIdentifier`. A builder without an attached connection keeps double-quote quoting.

## Schema metadata

`OpenGaussConnection.GetSchema` and `GetSchemaAsync` support the 20 collections listed by
`MetaDataCollections`, including `Columns`, `Sequences`, `Schemata`, `Constraints`, `PrimaryKey`,
`UniqueKeys`, `ForeignKeys` and `ConstraintColumns`. Unrestricted `Columns` and `Sequences` queries tolerate
openGauss catalog and permission differences by skipping unreadable sequences; constraint collection names are
case-insensitive and return canonical table names. The `Restrictions` collection describes all supported
collections.

## Large objects

`OpenGaussLargeObjectManager` and `OpenGaussLargeObjectStream` implement the PostgreSQL-style large-object
API and must be used inside a transaction. On openGauss 7.0.0 `Has64BitSupport` is true even though the server
reports PostgreSQL compatibility 9.2.4, so streams support 64-bit offsets, seeks and lengths beyond 2 GB.

## Server SMP workaround

On openGauss single-node SMP plans that contain a Streaming top consumer, openGauss releases before the
upstream printtup fix (openGauss-server issue #8553) can send text `DataRow` values while `RowDescription`
still declares binary format, corrupting decoded `integer`/`bigint` and other non-text values. When
`SHOW query_dop` reports a value greater than 1, the connector sets `query_dop = 1` for its session at
physical connection open and after pooled `RESET ALL`. An explicit `query_dop` in `Options` (for example
`Options=-c query_dop=4` on a server that contains the fix) is left untouched. Remove this workaround once
fixed openGauss releases are the baseline.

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
