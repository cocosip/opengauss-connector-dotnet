using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Implementation;
using OpenGaussConnector.Tests;
using Xunit;

#if NetTopologySuiteTest
namespace OpenGaussConnector.PluginTests
{
    public class NetTopologySuiteTests : TestBase
    , IAsyncLifetime
    {
        public struct TestData
        {
            public Ordinates Ordinates;
            public Geometry Geometry;
            public string CommandText;
        }

        public static IEnumerable<object[]> TestCases
        {
            get
            {
                // Two dimensional data
                yield return new object[] { Ordinates.None, new Point(1d, 2500d), "st_makepoint(1,2500)" };

                yield return new object[] { Ordinates.None,
                    new LineString(new[] { new Coordinate(1d, 1d), new Coordinate(1d, 2500d) }),
                    "st_makeline(st_makepoint(1,1),st_makepoint(1,2500))" };

                yield return new object[] { Ordinates.None,
                    new Polygon(
                        new LinearRing(new[]
                        {
                            new Coordinate(1d, 1d),
                            new Coordinate(2d, 2d),
                            new Coordinate(3d, 3d),
                            new Coordinate(1d, 1d)
                        })
                    ),
                    "st_makepolygon(st_makeline(ARRAY[st_makepoint(1,1),st_makepoint(2,2),st_makepoint(3,3),st_makepoint(1,1)]))" };

                yield return new object[] { Ordinates.None,
                    new MultiPoint(new[] { new Point(new Coordinate(1d, 1d)) }),
                    "st_multi(st_makepoint(1, 1))" };

                yield return new object[] { Ordinates.None,
                    new MultiLineString(new[]
                    {
                        new LineString(new[]
                        {
                            new Coordinate(1d, 1d),
                            new Coordinate(1d, 2500d)
                        })
                    }),
                    "st_multi(st_makeline(st_makepoint(1,1),st_makepoint(1,2500)))" };

                yield return new object[] { Ordinates.None,
                    new MultiPolygon(new[]
                    {
                        new Polygon(
                            new LinearRing(new[]
                            {
                                new Coordinate(1d, 1d),
                                new Coordinate(2d, 2d),
                                new Coordinate(3d, 3d),
                                new Coordinate(1d, 1d)
                            })
                        )
                    }),
                    "st_multi(st_makepolygon(st_makeline(ARRAY[st_makepoint(1,1),st_makepoint(2,2),st_makepoint(3,3),st_makepoint(1,1)])))" };

                yield return new object[] { Ordinates.None,
                    GeometryCollection.Empty,
                    "st_geomfromtext('GEOMETRYCOLLECTION EMPTY')" };

                yield return new object[] { Ordinates.None,
                    new GeometryCollection(new Geometry[]
                    {
                        new Point(new Coordinate(1d, 1d)),
                        new MultiPolygon(new[]
                        {
                            new Polygon(
                                new LinearRing(new[]
                                {
                                    new Coordinate(1d, 1d),
                                    new Coordinate(2d, 2d),
                                    new Coordinate(3d, 3d),
                                    new Coordinate(1d, 1d)
                                })
                            )
                        })
                    }),
                    "st_collect(st_makepoint(1,1),st_multi(st_makepolygon(st_makeline(ARRAY[st_makepoint(1,1),st_makepoint(2,2),st_makepoint(3,3),st_makepoint(1,1)]))))" };

                yield return new object[] { Ordinates.None,
                    new GeometryCollection(new Geometry[]
                    {
                        new Point(new Coordinate(1d, 1d)),
                        new GeometryCollection(new Geometry[]
                        {
                            new Point(new Coordinate(1d, 1d)),
                            new MultiPolygon(new[]
                            {
                                new Polygon(
                                    new LinearRing(new[]
                                    {
                                        new Coordinate(1d, 1d),
                                        new Coordinate(2d, 2d),
                                        new Coordinate(3d, 3d),
                                        new Coordinate(1d, 1d)
                                    })
                                )
                            })
                        })
                    }),
                    "st_collect(st_makepoint(1,1),st_collect(st_makepoint(1,1),st_multi(st_makepolygon(st_makeline(ARRAY[st_makepoint(1,1),st_makepoint(2,2),st_makepoint(3,3),st_makepoint(1,1)])))))" };

                yield return new object[] { Ordinates.XYZ, new Point(1d, 2d, 3d), "st_makepoint(1,2,3)" };

                yield return new object[] { Ordinates.XYZM,
                    new Point(
                        new DotSpatialAffineCoordinateSequence(new[] { 1d, 2d }, new[] { 3d }, new[] { 4d }),
                        GeometryFactory.Default),
                    "st_makepoint(1,2,3,4)" };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(TestCases))]
        public void Read(Ordinates ordinates, Geometry geometry, string sqlRepresentation)
        {
            _ = ordinates;
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {sqlRepresentation}";
            Assert.True(Equals(cmd.ExecuteScalar(), geometry));
        }

        [SkippableTheory]
        [MemberData(nameof(TestCases))]
        public void Write(Ordinates ordinates, Geometry geometry, string sqlRepresentation)
        {
            using var conn = OpenConnection(handleOrdinates: ordinates);
            using var cmd = conn.CreateCommand();
            cmd.Parameters.AddWithValue("p1", geometry);
            cmd.CommandText = $"SELECT st_asewkb(@p1) = st_asewkb({sqlRepresentation})";
            Assert.True((bool)cmd.ExecuteScalar()!);
        }

        [SkippableFact]
        public void Read_array()
        {
            using var conn = OpenConnection(handleOrdinates: Ordinates.XY);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT ARRAY(SELECT st_makepoint(1,1))";
            var result = cmd.ExecuteScalar();
            Assert.IsAssignableFrom<Geometry[]>(result);
            Assert.Equivalent(new[] { new Point(new Coordinate(1d, 1d)) }, result);
        }

        [SkippableFact]
        public void Write_array()
        {
            using var conn = OpenConnection(handleOrdinates: Ordinates.XY);
            using var cmd = conn.CreateCommand();
            cmd.Parameters.AddWithValue("@p1", new[] { new Point(new Coordinate(1d, 1d)) });
            cmd.CommandText = "SELECT @p1 = array(select st_makepoint(1,1))";
            Assert.True((bool)cmd.ExecuteScalar()!);
        }

        [SkippableFact]
        public void Read_as_concrete_type()
        {
            using var conn = OpenConnection(handleOrdinates: Ordinates.XY);
            using var cmd = new OpenGaussCommand("SELECT st_makepoint(1,1)", conn);
            using var reader = cmd.ExecuteReader();
            reader.Read();
            Assert.Equal(new Point(new Coordinate(1d, 1d)), reader.GetFieldValue<Point>(0));
            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<Polygon>(0));
            }

        }

        [SkippableFact]
        public void Roundtrip_geometry_geography()
        {
            var point = new Point(new Coordinate(1d, 1d));
            using var conn = OpenConnection(handleOrdinates: Ordinates.XY);
            conn.ExecuteNonQuery("CREATE TEMP TABLE data (geom GEOMETRY, geog GEOGRAPHY)");
            using (var cmd = new OpenGaussCommand("INSERT INTO data (geom, geog) VALUES (@p, @p)", conn))
            {
                cmd.Parameters.AddWithValue("@p", point);
                cmd.ExecuteNonQuery();
            }

            using (var cmd = new OpenGaussCommand("SELECT geom, geog FROM data", conn))
            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(point, reader[0]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(point, reader[1]);
            }
        }

        protected override OpenGaussConnection OpenConnection(string? connectionString = null)
            => OpenConnection(connectionString);

        protected OpenGaussConnection OpenConnection(string? connectionString = null, Ordinates handleOrdinates = Ordinates.None)
        {
            if (handleOrdinates == Ordinates.None)
                handleOrdinates = Ordinates.XY;

            var conn = base.OpenConnection(connectionString);
            conn.TypeMapper.UseNetTopologySuite(
                new DotSpatialAffineCoordinateSequenceFactory(handleOrdinates),
                handleOrdinates: handleOrdinates);
            return conn;
        }

        public async Task SetUp()
        {
            using var conn = await base.OpenConnectionAsync();
            await TestUtil.EnsurePostgis(conn);
        }

        public async Task InitializeAsync()
        {
            await SetUp();
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }
    }
}
#endif
