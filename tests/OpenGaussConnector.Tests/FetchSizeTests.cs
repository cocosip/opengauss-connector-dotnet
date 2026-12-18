using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    [TestFixture]
    public class FetchSizeTests : TestBase
    {
        [Test]
        public async Task FetchSize_resumes_suspended_portals_until_the_result_set_ends()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(
                "SELECT g FROM generate_series(1, 25) AS g ORDER BY g", conn) { FetchSize = 7 };
            await using var reader = await cmd.ExecuteReaderAsync();
            var values = new List<int>();
            while (await reader.ReadAsync())
                values.Add(reader.GetInt32(0));

            Assert.That(values.Count, Is.EqualTo(25));
            Assert.That(values[0], Is.EqualTo(1));
            Assert.That(values[^1], Is.EqualTo(25));
            Assert.That(await reader.NextResultAsync(), Is.False);
            await reader.DisposeAsync();
            await cmd.DisposeAsync();

            await using var check = new OpenGaussCommand("SELECT 1", conn);
            Assert.That(await check.ExecuteScalarAsync(), Is.EqualTo(1));
        }

        [Test]
        public async Task Disposing_a_partially_read_fetch_size_reader_drains_the_portal()
        {
            await using var conn = await OpenConnectionAsync();
            var cmd = new OpenGaussCommand(
                "SELECT g FROM generate_series(1, 25) AS g ORDER BY g", conn) { FetchSize = 5 };
            var reader = await cmd.ExecuteReaderAsync();
            Assert.That(await reader.ReadAsync(), Is.True);
            Assert.That(await reader.ReadAsync(), Is.True);
            await reader.DisposeAsync();
            await cmd.DisposeAsync();

            await using var check = new OpenGaussCommand("SELECT 1", conn);
            Assert.That(await check.ExecuteScalarAsync(), Is.EqualTo(1));
        }

        [Test]
        public async Task FetchSize_works_with_sequential_access()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(
                "SELECT g FROM generate_series(1, 13) AS g ORDER BY g", conn) { FetchSize = 4 };
            await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            var values = new List<int>();
            while (await reader.ReadAsync())
                values.Add(reader.GetInt32(0));

            Assert.That(values, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 }));
        }

        [TestCase(false)]
        [TestCase(true)]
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
            Assert.That(first, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }));

            Assert.That(await reader.NextResultAsync(), Is.True);
            var second = new List<int>();
            while (await reader.ReadAsync())
                second.Add(reader.GetInt32(0));
            Assert.That(second, Is.EqualTo(new[] { 10, 11, 12, 13, 14, 15, 16, 17, 18 }));
            Assert.That(await reader.NextResultAsync(), Is.False);
        }

        [Test]
        public void FetchSize_rejects_negative_values()
        {
            using var cmd = new OpenGaussCommand();
            Assert.Throws<ArgumentOutOfRangeException>(() => cmd.FetchSize = -1);
            Assert.That(cmd.FetchSize, Is.Zero);
        }
    }
}
