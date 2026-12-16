using System;
using System.Data;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class OpenGaussDataSourceTests : TestBase
    {
        [Test]
        public async Task DataSource_opens_connection_and_executes_query()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();

            await using var connection = dataSource.CreateConnection();
            Assert.That(connection, Is.TypeOf<OpenGaussConnection>());
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));

            await connection.OpenAsync();
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));

            using var command = new OpenGaussCommand("SELECT 42", (OpenGaussConnection)connection);
            Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(42));

            await connection.CloseAsync();
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
        }

        [Test]
        public async Task DataSource_command_opens_and_closes_its_connection()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT @p");
            command.Parameters.AddWithValue("p", 42);

            Assert.That(command.Connection, Is.Null);
            Assert.That(command.ExecuteScalar(), Is.EqualTo(42));
            Assert.That(command.Connection, Is.Null);
            Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(42));
            Assert.That(command.Connection, Is.Null);
        }

        [Test]
        public async Task DataSource_command_reader_holds_connection_until_disposed()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT 1 UNION ALL SELECT 2");

            await using (var reader = await command.ExecuteReaderAsync())
            {
                Assert.That(command.Connection, Is.Not.Null);
                Assert.That(command.Connection!.State, Is.EqualTo(ConnectionState.Open));
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(reader.GetInt32(0), Is.EqualTo(1));
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(reader.GetInt32(0), Is.EqualTo(2));
            }

            Assert.That(command.Connection, Is.Null);
            Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(1));
            Assert.That(command.Connection, Is.Null);
        }

        [Test]
        public async Task DataSource_command_recovers_after_failure()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT * FROM missing_data_source_command_table");

            Assert.That(async () => await command.ExecuteReaderAsync(), Throws.InstanceOf<OpenGaussException>());
            Assert.That(command.Connection, Is.Null);

            command.CommandText = "SELECT 7";
            Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(7));
            Assert.That(command.Connection, Is.Null);
        }

        [Test]
        public async Task DataSource_batch_opens_and_closes_its_connection()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var batch = (OpenGaussBatch)dataSource.CreateBatch();
            batch.BatchCommands.Add(new OpenGaussBatchCommand("SELECT 1"));
            batch.BatchCommands.Add(new OpenGaussBatchCommand("SELECT 2"));

            Assert.That(batch.Connection, Is.Null);
            await using (var reader = await batch.ExecuteReaderAsync())
            {
                Assert.That(batch.Connection, Is.Not.Null);
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(reader.GetInt32(0), Is.EqualTo(1));
                Assert.That(await reader.NextResultAsync(), Is.True);
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(reader.GetInt32(0), Is.EqualTo(2));
            }

            Assert.That(batch.Connection, Is.Null);
        }

        [Test]
        public async Task DataSource_command_can_be_rebound_to_an_explicit_connection()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var connection = (OpenGaussConnection)dataSource.CreateConnection();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT 5");

            command.Connection = connection;
            await connection.OpenAsync();
            Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(5));
            Assert.That(command.Connection, Is.SameAs(connection));
        }

        [Test]
        public async Task Disposed_DataSource_rejects_command_execution()
        {
            var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();
            using var command = (OpenGaussCommand)dataSource.CreateCommand("SELECT 1");
            dataSource.Dispose();

            Assert.That(async () => await command.ExecuteScalarAsync(), Throws.InstanceOf<ObjectDisposedException>());
        }
    }
}
