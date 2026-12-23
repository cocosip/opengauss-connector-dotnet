using System.Linq;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.TypeMapping;
using Xunit;
using OpenGaussConnector.Internal;

namespace OpenGaussConnector.Tests
{
    public class PostgresTypeTests : TestBase
    {
        [SkippableFact]
        public async Task Base()
        {
            var databaseInfo = await GetDatabaseInfo();

            var text = databaseInfo.BaseTypes.Single(a => a.Name == "text");
            Assert.Equal("text", text.DisplayName);
            Assert.Equal("pg_catalog", text.Namespace);
            Assert.Equal("pg_catalog.text", text.FullName);
        }

        [SkippableFact]
        public async Task Array()
        {
            var databaseInfo = await GetDatabaseInfo();

            var textArray = databaseInfo.ArrayTypes.Single(a => a.Name == "text[]");
            Assert.Equal("text[]", textArray.DisplayName);
            Assert.Equal("pg_catalog", textArray.Namespace);
            Assert.Equal("pg_catalog.text[]", textArray.FullName);

            var text = databaseInfo.BaseTypes.Single(a => a.Name == "text");
            Assert.Same(text, textArray.Element);
            Assert.Same(textArray, text.Array);
        }

        [SkippableFact]
        public async Task Range()
        {
            var databaseInfo = await GetDatabaseInfo();

            var intRange = databaseInfo.RangeTypes.Single(a => a.Name == "int4range");
            Assert.Equal("int4range", intRange.DisplayName);
            Assert.Equal("pg_catalog", intRange.Namespace);
            Assert.Equal("pg_catalog.int4range", intRange.FullName);

            var integer = databaseInfo.BaseTypes.Single(a => a.Name == "integer");
            Assert.Same(integer, intRange.Subtype);
            Assert.Same(intRange, integer.Range);
        }

        [SkippableFact]
        public async Task Multirange()
        {
            await using (var conn = await OpenConnectionAsync())
                TestUtil.MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");

            var databaseInfo = await GetDatabaseInfo();

            var intMultirange = databaseInfo.MultirangeTypes.Single(a => a.Name == "int4multirange");
            Assert.Equal("int4multirange", intMultirange.DisplayName);
            Assert.Equal("pg_catalog", intMultirange.Namespace);
            Assert.Equal("pg_catalog.int4multirange", intMultirange.FullName);

            var intRange = databaseInfo.RangeTypes.Single(a => a.Name == "int4range");
            Assert.Same(intRange, intMultirange.Subrange);
            Assert.Same(intMultirange, intRange.Multirange);
        }

        async Task<OpenGaussDatabaseInfo> GetDatabaseInfo()
        {
            await using var conn = await OpenConnectionAsync();
            return ((ConnectorTypeMapper)conn.TypeMapper).DatabaseInfo;
        }
    }
}
