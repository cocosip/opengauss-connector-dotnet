using System;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{

    public abstract class JsonTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Roundtrip_string()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            const string value = @"{""Key"": ""Value""}";
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType) { Value = value });
            cmd.Parameters.Add(new OpenGaussParameter<string>("p2", OpenGaussDbType) { TypedValue = value });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(value, reader.GetString(i));
                Assert.Equal(typeof(string), reader.GetFieldType(i));

                using var textReader = reader.GetTextReader(i);
                Assert.Equal(value, textReader.ReadToEnd());
            }
        }

        [SkippableFact]
        public async Task Roundtrip_string_long()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var sb = new StringBuilder();
            sb.Append(@"{""Key"": """);
            sb.Append('x', conn.Settings.WriteBufferSize);
            sb.Append(@"""}");
            var value = sb.ToString();
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType) { Value = value });
            cmd.Parameters.Add(new OpenGaussParameter<string>("p2", OpenGaussDbType) { TypedValue = value });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(value, reader.GetString(i));
                Assert.Equal(typeof(string), reader.GetFieldType(i));

                using var textReader = reader.GetTextReader(i);
                Assert.Equal(value, textReader.ReadToEnd());
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3085")]
        public async Task Roundtrip_string_types()
        {
            var expected = "{\"p\":1}";
            // If we serialize to JSONB, Postgres will not store the Json.NET formatting, and will add a space after ':'
            var expectedString = OpenGaussDbType.Equals(OpenGaussDbType.Jsonb) ? "{\"p\": 1}"
                                    : "{\"p\":1}";

            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand(@"SELECT @p1, @p2, @p3", conn);

            cmd.Parameters.Add(new OpenGaussParameter<string>("p1", OpenGaussDbType) { Value = expected });
            cmd.Parameters.Add(new OpenGaussParameter<char[]>("p2", OpenGaussDbType) { Value = expected.ToCharArray() });
            cmd.Parameters.Add(new OpenGaussParameter<byte[]>("p3", OpenGaussDbType) { Value = Encoding.ASCII.GetBytes(expected) });

            await using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(expectedString, reader.GetFieldValue<string>(0));
            Assert.Equal(expectedString.ToCharArray(), reader.GetFieldValue<char[]>(1));
            Assert.Equal(Encoding.ASCII.GetBytes(expectedString), reader.GetFieldValue<byte[]>(2));
        }

        [SkippableFact]
        public async Task Roundtrip_ArraySegment()
        {
            var expected = "{\"p\":1}";
            // If we serialize to JSONB, Postgres will not store the Json.NET formatting, and will add a space after ':'
            var expectedString = OpenGaussDbType.Equals(OpenGaussDbType.Jsonb) ? "{\"p\": 1}"
                                    : "{\"p\":1}";

            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand(@"SELECT @p1", conn);

            cmd.Parameters.Add(new OpenGaussParameter<ArraySegment<char>>("p1", OpenGaussDbType) { Value = new ArraySegment<char>(expected.ToCharArray()) });

            await using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(expectedString, reader.GetFieldValue<ArraySegment<char>>(0));
        }


        [SkippableFact]
        public async Task Read_JsonDocument()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var value = @"{""Date"":""2019-09-01T00:00:00"",""TemperatureC"":10,""Summary"":""Partly cloudy""}";
            cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType) { Value = value });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(PostgresType, reader.GetDataTypeName(0));
            var root = reader.GetFieldValue<JsonDocument>(0).RootElement;
            Assert.Equal(new DateTime(2019, 9, 1), root.GetProperty("Date").GetDateTime());
            Assert.Equal("Partly cloudy", root.GetProperty("Summary").GetString());
            Assert.Equal(10, root.GetProperty("TemperatureC").GetInt32());
        }

        [SkippableFact]
        public async Task Write_JsonDocument()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var value = JsonDocument.Parse(@"{""Date"": ""2019-09-01T00:00:00"", ""Summary"": ""Partly cloudy"", ""TemperatureC"": 10}");
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType) { Value = value });
            cmd.Parameters.Add(new OpenGaussParameter<JsonDocument>("p2", OpenGaussDbType) { TypedValue = value });
            if (IsJsonb)
            {
                cmd.CommandText += ", @p3";
                cmd.Parameters.AddWithValue("p3", value);
            }

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                // Warning: in theory jsonb order and whitespace may change across versions
                Assert.Equal(IsJsonb
                    ? @"{""Date"": ""2019-09-01T00:00:00"", ""Summary"": ""Partly cloudy"", ""TemperatureC"": 10}"
                    : @"{""Date"":""2019-09-01T00:00:00"",""Summary"":""Partly cloudy"",""TemperatureC"":10}", reader.GetString(0));
            }
        }

        [SkippableFact]
        public async Task Write_object()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var value = new WeatherForecast
            {
                Date = new DateTime(2019, 9, 1),
                Summary = "Partly cloudy",
                TemperatureC = 10
            };
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType) { Value = value });
            cmd.Parameters.Add(new OpenGaussParameter<WeatherForecast>("p2", OpenGaussDbType) { TypedValue = value });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            for (var i = 0; i < 2; i++)
            {
                // Warning: in theory jsonb order and whitespace may change across versions
                Assert.Equal(IsJsonb
                    ? @"{""Date"": ""2019-09-01T00:00:00"", ""Summary"": ""Partly cloudy"", ""TemperatureC"": 10}"
                    : @"{""Date"":""2019-09-01T00:00:00"",""TemperatureC"":10,""Summary"":""Partly cloudy""}", reader.GetString(0));
            }
        }

        [SkippableFact]
        public async Task Read_object()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var value = @"{""Date"":""2019-09-01T00:00:00"",""TemperatureC"":10,""Summary"":""Partly cloudy""}";
            cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType) { Value = value });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(PostgresType, reader.GetDataTypeName(0));
            var actual = reader.GetFieldValue<WeatherForecast>(0);
            Assert.Equal(new DateTime(2019, 9, 1), actual.Date);
            Assert.Equal("Partly cloudy", actual.Summary);
            Assert.Equal(10, actual.TemperatureC);
        }

        class WeatherForecast
        {
            public DateTime Date { get; set; }
            public int TemperatureC { get; set; }
            public string Summary { get; set; } = "";
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2811")]
        [IssueLink("https://github.com/opengauss/efcore.pg/issues/1177")]
        [IssueLink("https://github.com/opengauss/efcore.pg/issues/1082")]
        public async Task Can_read_two_json_documents()
        {
            using var conn = await OpenConnectionAsync();

            JsonDocument car;
            using (var cmd = new OpenGaussCommand(@"SELECT '{""key"" : ""foo""}'::jsonb", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                car = reader.GetFieldValue<JsonDocument>(0);
            }

            using (var cmd = new OpenGaussCommand(@"SELECT '{""key"" : ""bar""}'::jsonb", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                reader.GetFieldValue<JsonDocument>(0);
            }

            Assert.Equal("foo", car.RootElement.GetProperty("key").GetString());
        }

        public JsonTests(MultiplexingMode multiplexingMode, OpenGaussDbType opengaussDbType)
            : base(multiplexingMode)
        {
            OpenGaussDbType = opengaussDbType;
            // openGauss reports PostgreSQL's compatibility server_version (9.2.4) although jsonb is available;
            // check the actual type instead of gating on the PostgreSQL version number.
            using (var conn = OpenConnection())
            using (var cmd = new OpenGaussCommand("SELECT EXISTS (SELECT 1 FROM pg_type WHERE typname = 'jsonb')", conn))
            {
                if (!(bool)cmd.ExecuteScalarAsync().GetAwaiter().GetResult()!)
                    Skip.If(true, "JSONB data type not yet introduced");
            }
        }

        bool IsJsonb => OpenGaussDbType == OpenGaussDbType.Jsonb;
        string PostgresType => IsJsonb ? "jsonb" : "json";
        readonly OpenGaussDbType OpenGaussDbType;
    }
    public class JsonTests_Case0 : JsonTests
    {
        public JsonTests_Case0() : base(MultiplexingMode.NonMultiplexing, OpenGaussDbType.Json) { }
    }

    public class JsonTests_Case1 : JsonTests
    {
        public JsonTests_Case1() : base(MultiplexingMode.NonMultiplexing, OpenGaussDbType.Jsonb) { }
    }

    public class JsonTests_Case2 : JsonTests
    {
        public JsonTests_Case2() : base(MultiplexingMode.Multiplexing, OpenGaussDbType.Json) { }
    }

    public class JsonTests_Case3 : JsonTests
    {
        public JsonTests_Case3() : base(MultiplexingMode.Multiplexing, OpenGaussDbType.Jsonb) { }
    }

}
