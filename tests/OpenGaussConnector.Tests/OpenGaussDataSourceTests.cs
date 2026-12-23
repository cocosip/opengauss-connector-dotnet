using System;
using System.Data;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class OpenGaussDataSourceTests : TestBase
    {
        [SkippableFact]
        public async Task DataSource_opens_connection_and_executes_query()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();

            await using var connection = dataSource.CreateConnection();
            Assert.IsType<OpenGaussConnection>(connection);
            Assert.Equal(ConnectionState.Closed, connection.State);

            await connection.OpenAsync();
            Assert.Equal(ConnectionState.Open, connection.State);

            using var command = new OpenGaussCommand("SELECT 42", (OpenGaussConnection)connection);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, await command.ExecuteScalarAsync());

            await connection.CloseAsync();
            Assert.Equal(ConnectionState.Closed, connection.State);
        }

        [SkippableFact]
        public async Task DataSource_command_opens_and_closes_its_connection()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT @p");
            command.Parameters.AddWithValue("p", 42);

            Assert.Null(command.Connection);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, command.ExecuteScalar());
            Assert.Null(command.Connection);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, await command.ExecuteScalarAsync());
            Assert.Null(command.Connection);
        }

        [SkippableFact]
        public async Task DataSource_command_reader_holds_connection_until_disposed()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT 1 UNION ALL SELECT 2");

            await using (var reader = await command.ExecuteReaderAsync())
            {
                Assert.NotNull(command.Connection);
                Assert.Equal(ConnectionState.Open, command.Connection!.State);
                Assert.True(await reader.ReadAsync());
                Assert.Equal(1, reader.GetInt32(0));
                Assert.True(await reader.ReadAsync());
                Assert.Equal(2, reader.GetInt32(0));
            }

            Assert.Null(command.Connection);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await command.ExecuteScalarAsync());
            Assert.Null(command.Connection);
        }

        [SkippableFact]
        public async Task DataSource_command_recovers_after_failure()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT * FROM missing_data_source_command_table");

            {
                var __ex = Assert.ThrowsAnyAsync<OpenGaussException>(async () => await command.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

            Assert.Null(command.Connection);

            command.CommandText = "SELECT 7";
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(7, await command.ExecuteScalarAsync());
            Assert.Null(command.Connection);
        }

        [SkippableFact]
        public async Task DataSource_batch_opens_and_closes_its_connection()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var batch = (OpenGaussBatch)dataSource.CreateBatch();
            batch.BatchCommands.Add(new OpenGaussBatchCommand("SELECT 1"));
            batch.BatchCommands.Add(new OpenGaussBatchCommand("SELECT 2"));

            Assert.Null(batch.Connection);
            await using (var reader = await batch.ExecuteReaderAsync())
            {
                Assert.NotNull(batch.Connection);
                Assert.True(await reader.ReadAsync());
                Assert.Equal(1, reader.GetInt32(0));
                Assert.True(await reader.NextResultAsync());
                Assert.True(await reader.ReadAsync());
                Assert.Equal(2, reader.GetInt32(0));
            }

            Assert.Null(batch.Connection);
        }

        [SkippableFact]
        public async Task DataSource_command_can_be_rebound_to_an_explicit_connection()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var connection = (OpenGaussConnection)dataSource.CreateConnection();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT 5");

            command.Connection = connection;
            await connection.OpenAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5, await command.ExecuteScalarAsync());
            Assert.Same(connection, command.Connection);
        }

        [SkippableFact]
        public async Task Disposed_DataSource_rejects_command_execution()
        {
            var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT 1");
            dataSource.Dispose();

            {
                var __ex = Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await command.ExecuteScalarAsync()).GetAwaiter().GetResult();
            }

        }
    }
}
