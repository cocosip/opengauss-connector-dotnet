using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class FetchSizeTests : TestBase
    {
        [SkippableFact]
        public async Task FetchSize_resumes_suspended_portals_until_the_result_set_ends()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(
                "SELECT g FROM generate_series(1, 25) AS g ORDER BY g", conn)
            { FetchSize = 7 };
            await using var reader = await cmd.ExecuteReaderAsync();
            var values = new List<int>();
            while (await reader.ReadAsync())
                values.Add(reader.GetInt32(0));

            Assert.Equal(25, values.Count);
            Assert.Equal(1, values[0]);
            Assert.Equal(25, values[^1]);
            Assert.False(await reader.NextResultAsync());
            await reader.DisposeAsync();
            await cmd.DisposeAsync();

            await using var check = new OpenGaussCommand("SELECT 1", conn);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await check.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Disposing_a_partially_read_fetch_size_reader_drains_the_portal()
        {
            await using var conn = await OpenConnectionAsync();
            var cmd = new OpenGaussCommand(
                "SELECT g FROM generate_series(1, 25) AS g ORDER BY g", conn)
            { FetchSize = 5 };
            var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.True(await reader.ReadAsync());
            await reader.DisposeAsync();
            await cmd.DisposeAsync();

            await using var check = new OpenGaussCommand("SELECT 1", conn);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await check.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task FetchSize_works_with_sequential_access()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(
                "SELECT g FROM generate_series(1, 13) AS g ORDER BY g", conn)
            { FetchSize = 4 };
            await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            var values = new List<int>();
            while (await reader.ReadAsync())
                values.Add(reader.GetInt32(0));

            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 }, values);
        }

        [SkippableTheory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Batch_FetchSize_streams_each_result_set(bool multiplexing)
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString) { Multiplexing = multiplexing };
            await using var conn = await OpenConnectionAsync(csb);
            await using var batch = new OpenGaussBatch(conn) { FetchSize = 3 };
            batch.BatchCommands.Add(new OpenGaussBatchCommand(
                "SELECT g FROM generate_series(1, 9) AS g ORDER BY g"));
            batch.BatchCommands.Add(new OpenGaussBatchCommand(
                "SELECT g FROM generate_series(10, 18) AS g ORDER BY g"));

            await using var reader = await batch.ExecuteReaderAsync();
            var first = new List<int>();
            while (await reader.ReadAsync())
                first.Add(reader.GetInt32(0));
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, first);

            Assert.True(await reader.NextResultAsync());
            var second = new List<int>();
            while (await reader.ReadAsync())
                second.Add(reader.GetInt32(0));
            Assert.Equal(new[] { 10, 11, 12, 13, 14, 15, 16, 17, 18 }, second);
            Assert.False(await reader.NextResultAsync());
        }

        [SkippableFact]
        public void FetchSize_rejects_negative_values()
        {
            using var cmd = new OpenGaussCommand();
            Assert.Throws<ArgumentOutOfRangeException>(() => cmd.FetchSize = -1);
            Assert.Equal(0, cmd.FetchSize);
        }
    }
}
