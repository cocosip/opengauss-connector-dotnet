using System.Data;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class AsyncTests : TestBase
    {
        [SkippableFact]
        public async Task NonQuery()
        {
            using var conn = OpenConnection();
            conn.ExecuteNonQuery("CREATE TEMP TABLE data (int INTEGER)");
            using (var cmd = new OpenGaussCommand("INSERT INTO data (int) VALUES (4)", conn))
                await cmd.ExecuteNonQueryAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(4, conn.ExecuteScalar("SELECT int FROM data"));
        }

        [SkippableFact]
        public async Task Scalar()
        {
            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Reader()
        {
            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, reader[0]);
        }

        [SkippableFact]
        public async Task Columnar()
        {
            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand("SELECT NULL, 2, 'Some Text'", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            await reader.ReadAsync();
            Assert.True(await reader.IsDBNullAsync(0));
            Assert.Equal("Some Text", await reader.GetFieldValueAsync<string>(2));
        }
    }
}
