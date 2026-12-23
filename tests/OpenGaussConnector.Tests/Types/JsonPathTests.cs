using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class JsonPathTests : MultiplexingTestBase
    {
        public JsonPathTests(MultiplexingMode multiplexingMode)
            : base(multiplexingMode) { }

        public static readonly object[][] ReadWriteCases = new[]
        {
            new object[] { "'$'", "$" },
            new object[] { "'$\"varname\"'", "$\"varname\"" },
        };

        [SkippableTheory]
        [MemberData(nameof(ReadWriteCases))]
        public async Task Read(string query, string expected)
        {
            using var conn = await OpenConnectionAsync();
            if (conn.OpenGaussVersion is null)
                MinimumPgVersion(conn, "12.0", "The jsonpath type was introduced in PostgreSQL 12");
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.A && query.Contains("\""))
                Skip.If(true, "openGauss A mode rejects PostgreSQL quoted-member jsonpath syntax (22P02).");

            using var cmd = new OpenGaussCommand($"SELECT {query}::jsonpath", conn);
            using var rdr = await cmd.ExecuteReaderAsync();

            rdr.Read();
            Assert.Equal(expected, rdr.GetFieldValue<string>(0));
            Assert.Equal(expected, rdr.GetTextReader(0).ReadToEnd());
        }

        [SkippableTheory]
        [MemberData(nameof(ReadWriteCases))]
        public async Task Write(string query, string expected)
        {
            using var conn = await OpenConnectionAsync();
            if (conn.OpenGaussVersion is null)
                MinimumPgVersion(conn, "12.0", "The jsonpath type was introduced in PostgreSQL 12");
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.A && query.Contains("\""))
                Skip.If(true, "openGauss A mode rejects PostgreSQL quoted-member jsonpath syntax (22P02).");

            using var cmd = new OpenGaussCommand($"SELECT 'Passed' WHERE @p::text = {query}::text", conn) { Parameters = { new OpenGaussParameter("p", OpenGaussDbType.JsonPath) { Value = expected } } };
            using var rdr = await cmd.ExecuteReaderAsync();

            Assert.True(rdr.Read());
        }
    }
    public class JsonPathTests_Case0 : JsonPathTests
    {
        public JsonPathTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class JsonPathTests_Case1 : JsonPathTests
    {
        public JsonPathTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
