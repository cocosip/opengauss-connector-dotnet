using System;
using Newtonsoft.Json;
using NodaTime;
using OpenGaussConnector.GeoJSON.Internal;
using OpenGaussConnector.Json.NET.Internal;
using OpenGaussConnector.NetTopologySuite.Internal;
using OpenGaussConnector.NodaTime.Internal;
using OpenGaussConnector.Types;
using Xunit;
using GeoJsonPoint = GeoJSON.Net.Geometry.Point;
using GeoJsonLineString = GeoJSON.Net.Geometry.LineString;
using NtsPoint = NetTopologySuite.Geometries.Point;
using NtsPolygon = NetTopologySuite.Geometries.Polygon;
using NtsLineString = NetTopologySuite.Geometries.LineString;
using Ordinates = NetTopologySuite.Geometries.Ordinates;

namespace OpenGaussConnector.Extensions.Tests
{
    /// <summary>
    /// Offline checks for the mapping tables each extension registers. They verify the CLR-to-database type
    /// selection and the default geometry/geography switch without a live PostGIS server.
    /// </summary>
    public class PluginMappingTests
    {
        sealed class MyPoco {}

        [Fact]
        public void GeoJSON_maps_geometry_types_and_honours_geography_as_default()
        {
            var geometry = new GeoJSONTypeHandlerResolverFactory(GeoJSONOptions.None, geographyAsDefault: false);
            var geography = new GeoJSONTypeHandlerResolverFactory(GeoJSONOptions.None, geographyAsDefault: true);

            Assert.Equal("geometry", geometry.GetDataTypeNameByClrType(typeof(GeoJsonPoint)));
            Assert.Equal("geometry", geometry.GetDataTypeNameByClrType(typeof(GeoJsonLineString)));
            Assert.Equal("geography", geography.GetDataTypeNameByClrType(typeof(GeoJsonPoint)));
            Assert.Null(geometry.GetDataTypeNameByClrType(typeof(string)));

            var mapping = geometry.GetMappingByDataTypeName("geometry");
            Assert.NotNull(mapping);
            Assert.Equal(OpenGaussDbType.Geometry, mapping!.OpenGaussDbType);
            Assert.Equal("geometry", mapping.DataTypeName);
            Assert.Equal(OpenGaussDbType.Geography, geography.GetMappingByDataTypeName("geography")!.OpenGaussDbType);
            Assert.Null(geometry.GetMappingByDataTypeName("jsonb"));
        }

        [Fact]
        public void NetTopologySuite_maps_geometry_types_and_honours_geography_as_default()
        {
            var geometry = new NetTopologySuiteTypeHandlerResolverFactory(null, null, Ordinates.None, geographyAsDefault: false);
            var geography = new NetTopologySuiteTypeHandlerResolverFactory(null, null, Ordinates.None, geographyAsDefault: true);

            Assert.Equal("geometry", geometry.GetDataTypeNameByClrType(typeof(NtsPoint)));
            Assert.Equal("geometry", geometry.GetDataTypeNameByClrType(typeof(NtsPolygon)));
            Assert.Equal("geography", geography.GetDataTypeNameByClrType(typeof(NtsLineString)));
            Assert.Null(geometry.GetDataTypeNameByClrType(typeof(string)));

            Assert.Equal(OpenGaussDbType.Geometry, geometry.GetMappingByDataTypeName("geometry")!.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Geography, geometry.GetMappingByDataTypeName("geography")!.OpenGaussDbType);
            Assert.Null(geometry.GetMappingByDataTypeName("jsonb"));
        }

        [Fact]
        public void JsonNet_maps_registered_types_and_json_data_type_names()
        {
            var factory = new JsonNetTypeHandlerResolverFactory(
                new[] { typeof(MyPoco) }, new[] { typeof(string) }, new JsonSerializerSettings());

            Assert.Equal("jsonb", factory.GetDataTypeNameByClrType(typeof(MyPoco)));
            Assert.Equal("json", factory.GetDataTypeNameByClrType(typeof(string)));
            Assert.Null(factory.GetDataTypeNameByClrType(typeof(int)));

            Assert.Equal(OpenGaussDbType.Jsonb, factory.GetMappingByDataTypeName("jsonb")!.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Json, factory.GetMappingByDataTypeName("json")!.OpenGaussDbType);
            Assert.Null(factory.GetMappingByDataTypeName("geometry"));
        }

        [Fact]
        public void NodaTime_maps_its_value_types_to_database_type_names()
        {
            var factory = new NodaTimeTypeHandlerResolverFactory();

            Assert.Equal("timestamp with time zone", factory.GetDataTypeNameByClrType(typeof(Instant)));
            Assert.Equal("timestamp without time zone", factory.GetDataTypeNameByClrType(typeof(LocalDateTime)));
            Assert.Equal("date", factory.GetDataTypeNameByClrType(typeof(LocalDate)));
            Assert.Equal("time without time zone", factory.GetDataTypeNameByClrType(typeof(LocalTime)));
            Assert.Equal("time with time zone", factory.GetDataTypeNameByClrType(typeof(OffsetTime)));
            Assert.Equal("interval", factory.GetDataTypeNameByClrType(typeof(Period)));
            Assert.Equal("interval", factory.GetDataTypeNameByClrType(typeof(Duration)));
            Assert.Equal("tstzrange", factory.GetDataTypeNameByClrType(typeof(OpenGaussRange<Instant>)));
            Assert.Null(factory.GetDataTypeNameByClrType(typeof(string)));

            Assert.Equal(OpenGaussDbType.TimestampTz, factory.GetMappingByDataTypeName("timestamptz")!.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Timestamp, factory.GetMappingByDataTypeName("timestamp")!.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Interval, factory.GetMappingByDataTypeName("interval")!.OpenGaussDbType);
            Assert.Null(factory.GetMappingByDataTypeName("geometry"));
        }
    }
}
