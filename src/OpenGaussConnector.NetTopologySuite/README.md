# OpenGaussConnector.NetTopologySuite

NetTopologySuite plugin for the OpenGaussConnector ADO.NET provider. It maps PostGIS `geometry` and
`geography` values to the types of the
[NetTopologySuite](https://github.com/NetTopologySuite/NetTopologySuite) library.

To use the plugin, add a dependency on this package and configure the type mapper at startup:

```csharp
OpenGaussConnection.GlobalTypeMapper.UseNetTopologySuite();
```

After that, NetTopologySuite geometry types can be read and written like any other value:

```csharp
using NetTopologySuite.Geometries;

var point = new Point(new Coordinate(1d, 1d));

using (var cmd = new OpenGaussCommand("INSERT INTO data (geom) VALUES (@p)", conn))
{
    cmd.Parameters.AddWithValue("p", point);
    cmd.ExecuteNonQuery();
}

using (var cmd = new OpenGaussCommand("SELECT geom FROM data", conn))
using (var reader = cmd.ExecuteReader())
{
    reader.Read();
    var value = reader.GetFieldValue<Point>(0);
}
```

`UseNetTopologySuite` accepts the following options:

| Argument | Meaning |
| --- | --- |
| `coordinateSequenceFactory` | Factory used to build a coordinate sequence from coordinates |
| `precisionModel` | Grid of allowable points |
| `handleOrdinates` | Ordinates to read and write; unspecified ordinates are ignored (`Ordinates.None` uses the factory's ordinates) |
| `geographyAsDefault` | Register `geography` instead of `geometry` as the default type |

The plugin keeps the coordinates it reads; it does not reproject them. Reading or writing these types
requires the PostGIS extension and matching `geometry`/`geography` types in the database. The current
release documents PostGIS live verification as temporarily not done because the supplied server has no
PostGIS extension; see the
[development progress](https://github.com/cocosip/opengauss-connector-dotnet/blob/master/docs/opengauss-connector-progress.md).

## License

Mulan Permissive Software License v2 (Mulan PSL v2).
