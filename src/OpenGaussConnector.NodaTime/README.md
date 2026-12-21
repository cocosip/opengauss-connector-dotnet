# OpenGaussConnector.NodaTime

NodaTime plugin for the OpenGaussConnector ADO.NET provider. It maps openGauss date and time types to the
[NodaTime](https://nodatime.org) library, which provides a safer API for dealing with date and time data.

To use the plugin, add a dependency on this package and configure the type mapper at startup:

```csharp
OpenGaussConnection.GlobalTypeMapper.UseNodaTime();
```

After that, NodaTime types can be read and written like any other value:

```csharp
using NodaTime;

// Write a NodaTime Instant to openGauss timestamp with time zone (UTC).
using (var cmd = new OpenGaussCommand(
    "INSERT INTO mytable (my_timestamptz) VALUES (@p)", conn))
{
    cmd.Parameters.Add(new OpenGaussParameter("p", Instant.FromUtc(2011, 1, 1, 10, 30)));
    cmd.ExecuteNonQuery();
}

// Read the timestamp back from the database as an Instant.
using (var cmd = new OpenGaussCommand("SELECT my_timestamptz FROM mytable", conn))
using (var reader = cmd.ExecuteReader())
{
    reader.Read();
    var instant = reader.GetFieldValue<Instant>(0);
}
```

The plugin covers `date`, `time`, `timetz`, `timestamp`, `timestamptz`, `interval`, and date/timestamp
ranges and multiranges where the server provides the corresponding type. Legacy timestamp behavior and
the `DisableDateTimeInfinityConversions` opt-in are preserved; see the
[development progress](https://github.com/cocosip/opengauss-connector-dotnet/blob/master/docs/opengauss-connector-progress.md)
for the verified live paths and the multirange server limitation.

## License

Mulan Permissive Software License v2 (Mulan PSL v2).
