using System;
using System.Data;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using static OpenGaussConnector.Tests.TestUtil;
using StatementType = OpenGaussConnector.StatementType;

namespace OpenGaussConnector.Tests
{

    public abstract class BatchTests : MultiplexingTestBase
    {
        #region Parameters

        [SkippableFact]
        public async Task Named_parameters()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new("SELECT @p") { Parameters = { new("p", 8) } },
                    new("SELECT @p1, @p2") { Parameters = { new("p1", 9), new("p2", 10) } }
                }
            };

            await using var reader = await batch.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.FieldCount);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader[0]);
            Assert.False(await reader.ReadAsync());
            Assert.True(await reader.NextResultAsync());
            Assert.Equal(2, reader.FieldCount);
            Assert.True(await reader.ReadAsync());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(9, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(10, reader[1]);
            Assert.False(await reader.ReadAsync());
            Assert.False(await reader.NextResultAsync());
        }

        [SkippableFact]
        public async Task Positional_parameters()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new("SELECT $1") { Parameters = { new() { Value = 8 } } },
                    new("SELECT $1, $2") { Parameters = { new() { Value = 9 }, new() { Value = 10 } } }
                }
            };

            await using var reader = await batch.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.FieldCount);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader[0]);
            Assert.False(await reader.ReadAsync());
            Assert.True(await reader.NextResultAsync());
            Assert.True(await reader.ReadAsync());
            Assert.Equal(2, reader.FieldCount);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(9, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(10, reader[1]);
            Assert.False(await reader.ReadAsync());
            Assert.False(await reader.NextResultAsync());
        }

        [SkippableFact]
        public async Task Returning_generated_keys_are_exposed_per_command()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id SERIAL PRIMARY KEY, name TEXT", out var table);
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (name) VALUES (@n) RETURNING id")
                    {
                        Parameters = { new("n", "a") }
                    },
                    new($"INSERT INTO {table} (name) VALUES (@n) RETURNING id, name")
                    {
                        Parameters = { new("n", "b") }
                    }
                }
            };

            await using var reader = await batch.ExecuteReaderAsync(Behavior);
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.False(await reader.ReadAsync());

            Assert.True(await reader.NextResultAsync());
            Assert.True(await reader.ReadAsync());
            Assert.Equal(2, reader.GetInt32(0));
            Assert.Equal("b", reader.GetString(1));
            Assert.False(await reader.ReadAsync());
            Assert.False(await reader.NextResultAsync());
        }

        [SkippableFact]
        public async Task Out_parameters_are_not_allowed()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new("SELECT @p1")
                    {
                        Parameters = { new("p", 8) { Direction = ParameterDirection.InputOutput } }
                    }
                }
            };

            {
                var __ex = Assert.ThrowsAsync<NotSupportedException>(() => batch.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

        }

        #endregion Parameters

        #region OpenGaussBatchCommand

        [SkippableFact]
        public async Task RecordsAffected_and_Rows()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (name) VALUES ('a'), ('b')"),
                    new($"UPDATE {table} SET name='c' WHERE name='b'"),
                    new($"UPDATE {table} SET name='d' WHERE name='doesnt_exist'"),
                    new($"SELECT name FROM {table}"),
                    new($"DELETE FROM {table}")
                }
            };
            await using var reader = await batch.ExecuteReaderAsync(Behavior);

            // Consume SELECT result set to parse the CommandComplete
            await reader.CloseAsync();

            var command = batch.BatchCommands[0];
            Assert.Equal(2, command.RecordsAffected);
            Assert.Equal((ulong)2, command.Rows);

            command = batch.BatchCommands[1];
            Assert.Equal(1, command.RecordsAffected);
            Assert.Equal((ulong)1, command.Rows);

            command = batch.BatchCommands[2];
            Assert.Equal(0, command.RecordsAffected);
            Assert.Equal((ulong)0, command.Rows);

            command = batch.BatchCommands[3];
            Assert.Equal(-1, command.RecordsAffected);
            Assert.Equal((ulong)2, command.Rows);

            command = batch.BatchCommands[4];
            Assert.Equal(2, command.RecordsAffected);
            Assert.Equal((ulong)2, command.Rows);
        }

        [SkippableFact]
        public async Task OpenGaussBatchCommand_StatementType()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (name) VALUES ('a'), ('b')"),
                    new($"UPDATE {table} SET name='c' WHERE name='b'"),
                    new($"UPDATE {table} SET name='d' WHERE name='doesnt_exist'"),
                    new("BEGIN"),
                    new($"SELECT name FROM {table}"),
                    new($"DELETE FROM {table}"),
                    new("COMMIT")
                }
            };
            await using var reader = await batch.ExecuteReaderAsync(Behavior);

            // Consume SELECT result set to parse the CommandComplete
            await reader.CloseAsync();

            Assert.Equal(StatementType.Insert, batch.BatchCommands[0].StatementType);
            Assert.Equal(StatementType.Update, batch.BatchCommands[1].StatementType);
            Assert.Equal(StatementType.Update, batch.BatchCommands[2].StatementType);
            Assert.Equal(StatementType.Other, batch.BatchCommands[3].StatementType);
            Assert.Equal(StatementType.Select, batch.BatchCommands[4].StatementType);
            Assert.Equal(StatementType.Delete, batch.BatchCommands[5].StatementType);
            Assert.Equal(StatementType.Other, batch.BatchCommands[6].StatementType);
        }

        //[Test]
        public async Task StatementOID()
        {
            using var conn = await OpenConnectionAsync();

            MaximumPgVersionExclusive(conn, "12.0",
                "Support for 'CREATE TABLE ... WITH OIDS' has been removed in 12.0. See https://www.postgresql.org/docs/12/release-12.html#id-1.11.6.5.4");

            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($"CREATE TABLE {table} (name TEXT) WITH OIDS");
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (name) VALUES (@p1)") { Parameters = { new("p1", "foo") } },
                    new($"UPDATE {table} SET name='b' WHERE name=@p2") { Parameters = { new("p2", "bar") } }
                }
            };

            await batch.ExecuteNonQueryAsync();

            Assert.NotEqual(0u, batch.BatchCommands[0].OID);
            Assert.Equal(0u, batch.BatchCommands[1].OID);
        }

        #endregion OpenGaussBatchCommand

        #region Command behaviors

        [SkippableFact]
        public async Task SingleResult()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands = { new("SELECT 1"), new("SELECT 2") }
            };
            var reader = await batch.ExecuteReaderAsync(CommandBehavior.SingleResult | Behavior);
            Assert.True(reader.Read());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.False(reader.NextResult());
        }

        [SkippableFact]
        public async Task SingleRow()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands = { new("SELECT 1"), new("SELECT 2") }
            };

            await using var reader = await batch.ExecuteReaderAsync(CommandBehavior.SingleRow | Behavior);
            Assert.True(reader.Read());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.False(reader.Read());
            Assert.False(reader.NextResult());
        }

        [SkippableFact]
        public async Task SchemaOnly_GetFieldType()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands = { new("SELECT 1"), new("SELECT 'foo'") }
            };

            await using var reader = await batch.ExecuteReaderAsync(CommandBehavior.SchemaOnly | Behavior);
            Assert.Same(typeof(int), reader.GetFieldType(0));
            Assert.True(await reader.NextResultAsync());
            Assert.Same(typeof(string), reader.GetFieldType(0));
            Assert.False(await reader.NextResultAsync());
        }

        [SkippableFact]
        public async Task SchemaOnly_returns_no_data()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands = { new("SELECT 1"), new("SELECT 'foo'") }
            };

            await using var reader = await batch.ExecuteReaderAsync(CommandBehavior.SchemaOnly | Behavior);
            Assert.False(reader.Read());
            Assert.True(await reader.NextResultAsync());
            Assert.False(reader.Read());
            Assert.False(await reader.NextResultAsync());
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/693")]
        public async Task CloseConnection()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands = { new("SELECT 1"), new("SELECT 2") }
            };

            await using (var reader = await batch.ExecuteReaderAsync(CommandBehavior.CloseConnection | Behavior))
                while (reader.Read()) { }
            Assert.Equal(ConnectionState.Closed, conn.State);
        }

        #endregion Command behaviors

        #region Miscellaneous

        [SkippableFact]
        public async Task Single_batch_command()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands = { new("SELECT 8") }
            };

            await using var reader = await batch.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.FieldCount);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader[0]);
            Assert.False(await reader.ReadAsync());
            Assert.False(await reader.NextResultAsync());
        }

        [SkippableFact]
        public async Task Empty_batch()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn);
            await using var reader = await batch.ExecuteReaderAsync();

            Assert.False(await reader.ReadAsync());
            Assert.False(await reader.NextResultAsync());
        }

        [SkippableFact]
        public async Task Semicolon_is_not_allowed()
        {
            await using var conn = await OpenConnectionAsync();
            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands = { new("SELECT 1; SELECT 2") }
            };

            {
                var __ex = Assert.ThrowsAsync<NotSupportedException>(() => batch.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/967")]
        public async Task OpenGaussException_references_BatchCommand_with_single_command()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {function}() RETURNS VOID AS
   'BEGIN RAISE EXCEPTION ''testexception'' USING ERRCODE = ''12345''; END;'
LANGUAGE 'plpgsql'");

            // We use OpenGaussConnection.CreateBatch to test that the batch isn't recycled when referenced in an exception
            var batch = conn.CreateBatch();
            batch.BatchCommands.Add(new($"SELECT {function}()"));

            try
            {
                await batch.ExecuteReaderAsync(Behavior);
                Assert.Fail();
            }
            catch (PostgresException e)
            {
                Assert.Same(batch.BatchCommands[0], e.BatchCommand);
            }

            // Make sure the command isn't recycled by the connection when it's disposed - this is important since internal command
            // resources are referenced by the exception above, which is very likely to escape the using statement of the command.
            batch.Dispose();
            var cmd2 = conn.CreateBatch();
            Assert.NotSame(cmd2, batch);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/967")]
        public async Task OpenGaussException_references_BatchCommand_with_multiple_commands()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {function}() RETURNS VOID AS
   'BEGIN RAISE EXCEPTION ''testexception'' USING ERRCODE = ''12345''; END;'
LANGUAGE 'plpgsql'");

            // We use OpenGaussConnection.CreateBatch to test that the batch isn't recycled when referenced in an exception
            var batch = conn.CreateBatch();
            batch.BatchCommands.Add(new("SELECT 1"));
            batch.BatchCommands.Add(new($"SELECT {function}()"));

            await using (var reader = await batch.ExecuteReaderAsync(Behavior))
            {
                try
                {
                    await reader.NextResultAsync();
                    Assert.Fail();
                }
                catch (PostgresException e)
                {
                    Assert.Same(batch.BatchCommands[1], e.BatchCommand);
                }
            }

            // Make sure the command isn't recycled by the connection when it's disposed - this is important since internal command
            // resources are referenced by the exception above, which is very likely to escape the using statement of the command.
            batch.Dispose();
            var cmd2 = conn.CreateBatch();
            Assert.NotSame(cmd2, batch);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/4202")]
        public async Task ExecuteScalar_without_parameters()
        {
            await using var conn = await OpenConnectionAsync();
            var batch = new OpenGaussBatch(conn) { BatchCommands = { new("SELECT 1") } };
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await batch.ExecuteScalarAsync());
        }

        #endregion Miscellaneous

        #region Initialization / setup / teardown

        // ReSharper disable InconsistentNaming
        readonly bool IsSequential;
        readonly CommandBehavior Behavior;
        // ReSharper restore InconsistentNaming

        public BatchTests(MultiplexingMode multiplexingMode, CommandBehavior behavior) : base(multiplexingMode)
        {
            Behavior = behavior;
            IsSequential = (Behavior & CommandBehavior.SequentialAccess) != 0;
        }

        #endregion
    }
    public class BatchTests_Case0 : BatchTests
    {
        public BatchTests_Case0() : base(MultiplexingMode.NonMultiplexing, CommandBehavior.Default) { }
    }

    public class BatchTests_Case1 : BatchTests
    {
        public BatchTests_Case1() : base(MultiplexingMode.Multiplexing, CommandBehavior.Default) { }
    }

    public class BatchTests_Case2 : BatchTests
    {
        public BatchTests_Case2() : base(MultiplexingMode.NonMultiplexing, CommandBehavior.SequentialAccess) { }
    }

    public class BatchTests_Case3 : BatchTests
    {
        public BatchTests_Case3() : base(MultiplexingMode.Multiplexing, CommandBehavior.SequentialAccess) { }
    }

}
