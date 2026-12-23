using System;
using System.Buffers.Binary;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.Internal;
using OpenGaussConnector.Tests.Support;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector.TypeMapping;
using OpenGaussConnector.BackendMessages;

namespace OpenGaussConnector.Tests
{
    public abstract class CommandTests : MultiplexingTestBase
    {
        #region Legacy batching

        [SkippableTheory]
        [InlineData(new[] { true })]
        [InlineData(new[] { false })]
        [InlineData(new[] { true, true })]
        [InlineData(new[] { false, false })]
        [InlineData(new[] { false, true })]
        [InlineData(new[] { true, false })]
        public async Task Multiple_statements(bool[] queries)
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            var sb = new StringBuilder();
            foreach (var query in queries)
                sb.Append(query ? "SELECT 1;" : $"UPDATE {table} SET name='yo' WHERE 1=0;");
            var sql = sb.ToString();
            foreach (var prepare in new[] { false, true })
            {
                using var cmd = new OpenGaussCommand(sql, conn);
                if (prepare && !IsMultiplexing)
                    cmd.Prepare();
                using var reader = await cmd.ExecuteReaderAsync();
                var numResultSets = queries.Count(q => q);
                for (var i = 0; i < numResultSets; i++)
                {
                    Assert.True(reader.Read());
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, reader[0]);
                    Assert.Equal(i != numResultSets - 1, reader.NextResult());
                }
            }
        }

        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task Multiple_statements_with_parameters(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1; SELECT @p2", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Integer);
            var p2 = new OpenGaussParameter("p2", OpenGaussDbType.Text);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();
            p1.Value = 8;
            p2.Value = "foo";
            using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(reader.Read());
            Assert.Equal(8, reader.GetInt32(0));
            Assert.True(reader.NextResult());
            Assert.True(reader.Read());
            Assert.Equal("foo", reader.GetString(0));
            Assert.False(reader.NextResult());
        }

        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task SingleRow_legacy_batching(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1; SELECT 2", conn);
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleRow);
            Assert.True(reader.Read());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.False(reader.Read());
            Assert.False(reader.NextResult());
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/641")]
        public async Task Multiple_statements_with_dependencies()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "a INT", out var table);

            await conn.ExecuteNonQueryAsync($"ALTER TABLE {table} ADD COLUMN b INT; INSERT INTO {table} (b) VALUES (8)");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await conn.ExecuteScalarAsync($"SELECT b FROM {table}"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/641")]
        public async Task Multiple_statements_large_first_command()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT repeat('X', {conn.Settings.WriteBufferSize}); SELECT @p", conn);
            var expected1 = new string('X', conn.Settings.WriteBufferSize);
            var expected2 = new string('Y', conn.Settings.WriteBufferSize);
            cmd.Parameters.AddWithValue("p", expected2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(expected1, reader.GetString(0));
            reader.NextResult();
            reader.Read();
            Assert.Equal(expected2, reader.GetString(0));
        }

        [SkippableFact]
        public async Task Legacy_batching_is_not_supported_when_EnableSqlParsing_is_disabled()
        {
            using var _ = DisableSqlRewriting();

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1; SELECT 2", conn);
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
                Assert.Equal("42601", __ex.SqlState);
            }

        }

        #endregion

        #region Timeout

        [SkippableFact(Timeout = 10000)]
        [IssueLink("https://github.com/opengauss/opengauss/issues/327")]
        public async Task Timeout()
        {
            if (IsMultiplexing)
                return; // Multiplexing, Timeout

            // Mono throws a socket exception with WouldBlock instead of TimedOut (see #1330)
            var isMono = Type.GetType("Mono.Runtime") != null;
            using var conn = await OpenConnectionAsync(ConnectionString + ";CommandTimeout=1");
            using var cmd = CreateSleepCommand(conn, 10);
            {
                var __ex = Assert.Throws<OpenGaussException>(() => cmd.ExecuteNonQuery());
                Assert.IsType<TimeoutException>(__ex.InnerException);
            }

            Assert.Equal(ConnectionState.Open, conn.FullState);
        }

        [SkippableFact(Timeout = 10000)]
        [IssueLink("https://github.com/opengauss/opengauss/issues/607")]
        public async Task Timeout_async_soft()
        {
            if (IsMultiplexing)
                return; // Multiplexing, Timeout

            using var conn = await OpenConnectionAsync(builder => builder.CommandTimeout = 1);
            using var cmd = CreateSleepCommand(conn, 10);
            {
                var __ex = Assert.ThrowsAsync<OpenGaussException>(async () => await cmd.ExecuteNonQueryAsync()).GetAwaiter().GetResult();
                Assert.IsType<TimeoutException>(__ex.InnerException);
            }

            Assert.Equal(ConnectionState.Open, conn.FullState);
        }

        [SkippableFact(Timeout = 10000)]
        [IssueLink("https://github.com/opengauss/opengauss/issues/607")]
        public async Task Timeout_async_hard()
        {
            if (IsMultiplexing)
                return; // Multiplexing, Timeout

            var builder = new OpenGaussConnectionStringBuilder(ConnectionString) { CommandTimeout = 1 };
            await using var postmasterMock = PgPostmasterMock.Start(builder.ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            await postmasterMock.WaitForServerConnection();

            var processId = conn.ProcessID;

            {
                var __ex = Assert.ThrowsAsync<OpenGaussException>(async () => await conn.ExecuteScalarAsync("SELECT 1")).GetAwaiter().GetResult();
                Assert.IsType<TimeoutException>(__ex.InnerException);
            }


            Assert.Equal(ConnectionState.Broken, conn.FullState);
            Assert.Equal(processId, (await postmasterMock.WaitForCancellationRequest()).ProcessId);
        }

        [SkippableFact]
        public async Task Timeout_from_connection_string()
        {
            Assert.NotEqual(OpenGaussCommand.DefaultTimeout, PhysicalConnector.MinimumInternalCommandTimeout);
            var timeout = PhysicalConnector.MinimumInternalCommandTimeout;
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                CommandTimeout = timeout
            }.ToString();
            using var conn = new OpenGaussConnection(connString);
            var command = new OpenGaussCommand("SELECT 1", conn);
            conn.Open();
            Assert.Equal(timeout, command.CommandTimeout);
            command.CommandTimeout = 10;
            await command.ExecuteScalarAsync();
            Assert.Equal(10, command.CommandTimeout);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/395")]
        public async Task Timeout_switch_connection()
        {
            using (var conn = new OpenGaussConnection(ConnectionString))
            {
                if (conn.CommandTimeout >= 100 && conn.CommandTimeout < 105)
                    TestUtil.IgnoreExceptOnBuildServer("Bad default command timeout");
            }

            using (var c1 = await OpenConnectionAsync(ConnectionString + ";CommandTimeout=100"))
            {
                using (var cmd = c1.CreateCommand())
                {
                    Assert.Equal(100, cmd.CommandTimeout);
                    using (var c2 = new OpenGaussConnection(ConnectionString + ";CommandTimeout=101"))
                    {
                        cmd.Connection = c2;
                        Assert.Equal(101, cmd.CommandTimeout);
                    }
                    cmd.CommandTimeout = 102;
                    using (var c2 = new OpenGaussConnection(ConnectionString + ";CommandTimeout=101"))
                    {
                        cmd.Connection = c2;
                        Assert.Equal(102, cmd.CommandTimeout);
                    }
                }
            }
        }

        [SkippableTheory(Timeout = 10000)]
        [InlineData(SyncOrAsync.Sync)]
        [InlineData(SyncOrAsync.Async)]
        public async Task Prepare_timeout_hard(SyncOrAsync async)
        {
            if (IsMultiplexing)
                return; // Multiplexing, Timeout

            var builder = new OpenGaussConnectionStringBuilder(ConnectionString) { CommandTimeout = 1 };
            await using var postmasterMock = PgPostmasterMock.Start(builder.ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            await postmasterMock.WaitForServerConnection();

            var processId = conn.ProcessID;

            var cmd = new OpenGaussCommand("SELECT 1", conn);
            {
                var __ex = Assert.ThrowsAsync<OpenGaussException>(async () =>
                {
                    if (async == SyncOrAsync.Sync)
                        cmd.Prepare();
                    else
                        await cmd.PrepareAsync();
                }).GetAwaiter().GetResult();
                Assert.IsType<TimeoutException>(__ex.InnerException);
            }


            Assert.Equal(ConnectionState.Broken, conn.FullState);
            Assert.Equal(processId, (await postmasterMock.WaitForCancellationRequest()).ProcessId);
        }

        #endregion

        #region Cancel

        [SkippableFact(Timeout = 6000)]
        public async Task Cancel()
        {
            if (IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            using var cmd = CreateSleepCommand(conn, 5);

            var queryTask = Task.Run(() => cmd.ExecuteNonQuery());
            // We have to be sure the command's state is InProgress, otherwise the cancellation request will never be sent
            cmd.WaitUntilCommandIsInProgress();
            cmd.Cancel();
            {
                var __ex = Assert.ThrowsAsync<OperationCanceledException>(async () => await queryTask).GetAwaiter().GetResult();
                Assert.IsType<PostgresException>(__ex.InnerException);
                Assert.Equal(PostgresErrorCodes.QueryCanceled, ((PostgresException)__ex.InnerException!).SqlState);
            }

        }

        [SkippableFact]
        public async Task Cancel_async_immediately()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await using var conn = await OpenConnectionAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1";

            var t = cmd.ExecuteScalarAsync(cts.Token);
            Assert.True(t.IsCompleted); // checks, if a query has completed synchronously
            Assert.Equal(TaskStatus.Canceled, t.Status);
            Assert.ThrowsAsync<OperationCanceledException>(async () => await t).GetAwaiter().GetResult();

            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Cancel_async_soft()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            await using var conn = await OpenConnectionAsync();
            using var cmd = CreateSleepCommand(conn);
            using var cancellationSource = new CancellationTokenSource();
            var t = cmd.ExecuteNonQueryAsync(cancellationSource.Token);
            cancellationSource.Cancel();

            var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await t).GetAwaiter().GetResult()!;
            {
                var __ex = Assert.IsType<PostgresException>(exception.InnerException);
                Assert.Equal(PostgresErrorCodes.QueryCanceled, __ex.SqlState);
            }

            Assert.Equal(cancellationSource.Token, exception.CancellationToken);

            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Cancel_async_hard()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            await postmasterMock.WaitForServerConnection();

            var processId = conn.ProcessID;

            using var cancellationSource = new CancellationTokenSource();
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            var t = cmd.ExecuteScalarAsync(cancellationSource.Token);
            cancellationSource.Cancel();

            var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await t).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(exception.InnerException);
            Assert.Equal(cancellationSource.Token, exception.CancellationToken);

            Assert.Equal(ConnectionState.Broken, conn.FullState);
            Assert.Equal(processId, (await postmasterMock.WaitForCancellationRequest()).ProcessId);
        }

        [SkippableTheory(Timeout = 6000)]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3466")]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Bug3466(bool isBroken)
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false,
            };
            await using var postmasterMock = PgPostmasterMock.Start(csb.ToString(), completeCancellationImmediately: false);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            var serverMock = await postmasterMock.WaitForServerConnection();

            var processId = conn.ProcessID;

            using var cancellationSource = new CancellationTokenSource();
            using var cmd = new OpenGaussCommand("SELECT 1", conn)
            {
                CommandTimeout = 3
            };
            var t = Task.Run(() => cmd.ExecuteScalar());
            // We have to be sure the command's state is InProgress, otherwise the cancellation request will never be sent
            cmd.WaitUntilCommandIsInProgress();
            // Perform cancellation, which will block on the server side
            var cancelTask = Task.Run(() => cmd.Cancel());
            // Note what we have to wait for the cancellation request, otherwise the connection might be closed concurrently
            // and the cancellation request is never send
            var cancellationRequest = await postmasterMock.WaitForCancellationRequest();

            if (isBroken)
            {
                Assert.ThrowsAsync<OperationCanceledException>(async () => await t).GetAwaiter().GetResult();
                Assert.Equal(ConnectionState.Broken, conn.FullState);
            }
            else
            {
                await serverMock
                    .WriteParseComplete()
                    .WriteBindComplete()
                    .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4))
                    .WriteDataRow(BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(1)))
                    .WriteCommandComplete()
                    .WriteReadyForQuery()
                    .FlushAsync();
                Assert.Null(Record.ExceptionAsync(async () => await t).GetAwaiter().GetResult());
                Assert.Equal(ConnectionState.Open, conn.FullState);
                await conn.CloseAsync();
            }

            // Release the cancellation at the server side, and make sure it completes without an exception
            cancellationRequest.Complete();
            Assert.Null(Record.ExceptionAsync(async () => await cancelTask).GetAwaiter().GetResult());
        }

        [SkippableFact(Timeout = 3000, Skip = "Explicit: Timing-sensitive")]
        public async Task Cancel_cross_command()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd1 = CreateSleepCommand(conn, 2);
            using var cmd2 = new OpenGaussCommand("SELECT 1", conn);
            var cancelTask = Task.Factory.StartNew(() =>
            {
                Thread.Sleep(300);
                cmd2.Cancel();
            });
            Assert.Null(Record.ExceptionAsync(() => cmd1.ExecuteNonQueryAsync()).GetAwaiter().GetResult());
            cancelTask.Wait();
        }

        #endregion

        #region Cursors

        [SkippableFact]
        public async Task Cursor_statement()
        {
            using var conn = await OpenConnectionAsync();
            using var t = conn.BeginTransaction();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            for (var x = 0; x < 5; x++)
                await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')");

            var i = 0;
            var command = new OpenGaussCommand($"DECLARE TE CURSOR FOR SELECT * FROM {table}", conn);
            command.ExecuteNonQuery();
            command.CommandText = "FETCH FORWARD 3 IN TE";
            var dr = command.ExecuteReader();

            while (dr.Read())
                i++;
            Assert.Equal(3, i);
            dr.Close();

            i = 0;
            command.CommandText = "FETCH BACKWARD 1 IN TE";
            var dr2 = command.ExecuteReader();
            while (dr2.Read())
                i++;
            Assert.Equal(1, i);
            dr2.Close();

            command.CommandText = "close te;";
            command.ExecuteNonQuery();
        }

        [SkippableFact]
        public async Task Cursor_move_RecordsAffected()
        {
            using var connection = await OpenConnectionAsync();
            using var transaction = connection.BeginTransaction();
            var command = new OpenGaussCommand("DECLARE curs CURSOR FOR SELECT * FROM (VALUES (1), (2), (3)) as t", connection);
            command.ExecuteNonQuery();
            command.CommandText = "MOVE FORWARD ALL IN curs";
            var count = command.ExecuteNonQuery();
            Assert.Equal(3, count);
        }

        #endregion

        #region CommandBehavior.CloseConnection

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/693")]
        public async Task CloseConnection()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            using (var reader = await cmd.ExecuteReaderAsync(CommandBehavior.CloseConnection))
                while (reader.Read()) { }
            Assert.Equal(ConnectionState.Closed, conn.State);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1194")]
        public async Task CloseConnection_with_open_reader_with_CloseConnection()
        {
            using var conn = await OpenConnectionAsync();
            var cmd = new OpenGaussCommand("SELECT 1", conn);
            var reader = await cmd.ExecuteReaderAsync(CommandBehavior.CloseConnection);
            var wasClosed = false;
            reader.ReaderClosed += (sender, args) => { wasClosed = true; };
            conn.Close();
            Assert.True(wasClosed);
        }

        [SkippableFact]
        public async Task CloseConnection_with_exception()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand("SE", conn))
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteReaderAsync(CommandBehavior.CloseConnection)).GetAwaiter().GetResult();
            }

            Assert.Equal(ConnectionState.Closed, conn.State);
        }

        #endregion

        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task SingleRow(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1, 2 UNION SELECT 3, 4", conn);
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();

            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleRow);
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetInt32(0));
            }

            Assert.True(reader.Read());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.False(reader.Read());
        }

        #region Parameters

        [SkippableFact]
        public async Task Positional_parameter()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1", conn);
            cmd.Parameters.Add(new OpenGaussParameter { OpenGaussDbType = OpenGaussDbType.Integer, Value = 8 });
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Positional_parameters_are_not_supported_with_legacy_batching()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1; SELECT $1", conn);
            cmd.Parameters.Add(new OpenGaussParameter { OpenGaussDbType = OpenGaussDbType.Integer, Value = 8 });
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
                Assert.Equal(PostgresErrorCodes.SyntaxError, __ex.SqlState);
            }

        }

        [SkippableFact]
        public async Task Positional_parameters_are_supported_when_EnableSqlParsing_is_disabled()
        {
            using var _ = DisableSqlRewriting();

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT $1", conn);
            cmd.Parameters.Add(new OpenGaussParameter { OpenGaussDbType = OpenGaussDbType.Integer, Value = 8 });
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Named_parameters_are_not_supported_when_EnableSqlParsing_is_disabled()
        {
            using var _ = DisableSqlRewriting();

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p", 8));
            {
                var __ex = Assert.ThrowsAsync<NotSupportedException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public async Task Parameter_without_Value()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter("@p", OpenGaussDbType.Integer));
            {
                var __ex = Assert.ThrowsAsync<InvalidCastException>(() => cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public async Task Unreferenced_named_parameter_works()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT 1", conn);
            cmd.Parameters.AddWithValue("not_used", 8);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Unreferenced_positional_parameter_works()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT 1", conn);
            cmd.Parameters.Add(new OpenGaussParameter { Value = 8 });
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Mixing_positional_and_named_parameters_is_not_supported()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1, @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter { Value = 8 });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", Value = 9 });
            {
                var __ex = Assert.ThrowsAsync<NotSupportedException>(() => cmd.ExecuteNonQueryAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/4171")]
        public async Task Cached_command_clears_parameters_placeholder_type()
        {
            await using var conn = await OpenConnectionAsync();

            await using (var cmd1 = conn.CreateCommand())
            {
                cmd1.CommandText = "SELECT @p1";
                cmd1.Parameters.AddWithValue("@p1", 8);
                await using var reader1 = await cmd1.ExecuteReaderAsync();
                reader1.Read();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader1[0]);
            }

            await using (var cmd2 = conn.CreateCommand())
            {
                cmd2.CommandText = "SELECT $1";
                cmd2.Parameters.AddWithValue(8);
                await using var reader2 = await cmd2.ExecuteReaderAsync();
                reader2.Read();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader2[0]);
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/4171")]
        public async Task Reuse_command_with_different_parameter_placeholder_types()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = conn.CreateCommand();

            cmd.CommandText = "SELECT @p1";
            cmd.Parameters.AddWithValue("@p1", 8);
            _ = await cmd.ExecuteScalarAsync();

            cmd.CommandText = "SELECT $1";
            cmd.Parameters[0].ParameterName = null;
            _ = await cmd.ExecuteScalarAsync();
        }

        [SkippableFact]
        public async Task Positional_output_parameters_are_not_supported()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1", conn);
            cmd.Parameters.Add(new OpenGaussParameter { Value = 8, Direction = ParameterDirection.InputOutput });
            {
                var __ex = Assert.ThrowsAsync<NotSupportedException>(() => cmd.ExecuteNonQueryAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public void Parameters_get_name()
        {
            var command = new OpenGaussCommand();

            // Add parameters.
            command.Parameters.Add(new OpenGaussParameter(":Parameter1", DbType.Boolean));
            command.Parameters.Add(new OpenGaussParameter(":Parameter2", DbType.Int32));
            command.Parameters.Add(new OpenGaussParameter(":Parameter3", DbType.DateTime));
            command.Parameters.Add(new OpenGaussParameter("Parameter4", DbType.DateTime));

            var idbPrmtr = command.Parameters["Parameter1"];
            Assert.NotNull(idbPrmtr);
            command.Parameters[0].Value = 1;

            // Get by indexers.

            Assert.Equal(":Parameter1", command.Parameters["Parameter1"].ParameterName);
            Assert.Equal(":Parameter2", command.Parameters["Parameter2"].ParameterName);
            Assert.Equal(":Parameter3", command.Parameters["Parameter3"].ParameterName);
            Assert.Equal("Parameter4", command.Parameters["Parameter4"].ParameterName); //Should this work?

            Assert.Equal(":Parameter1", command.Parameters[0].ParameterName);
            Assert.Equal(":Parameter2", command.Parameters[1].ParameterName);
            Assert.Equal(":Parameter3", command.Parameters[2].ParameterName);
            Assert.Equal("Parameter4", command.Parameters[3].ParameterName);
        }

        [SkippableFact]
        public async Task Same_param_multiple_times()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p1", conn);
            cmd.Parameters.AddWithValue("@p1", 8);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader[1]);
        }

        [SkippableFact]
        public async Task Generic_parameter()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4", conn);
            cmd.Parameters.Add(new OpenGaussParameter<int>("p1", 8));
            cmd.Parameters.Add(new OpenGaussParameter<short>("p2", 8) { OpenGaussDbType = OpenGaussDbType.Integer });
            cmd.Parameters.Add(new OpenGaussParameter<string>("p3", "hello"));
            cmd.Parameters.Add(new OpenGaussParameter<char[]>("p4", new[] { 'f', 'o', 'o' }));
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(8, reader.GetInt32(0));
            Assert.Equal(8, reader.GetInt32(1));
            Assert.Equal("hello", reader.GetString(2));
            Assert.Equal("foo", reader.GetString(3));
        }

        #endregion Parameters

        [SkippableFact]
        public async Task CommandText_not_set()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand())
            {
                cmd.Connection = conn;
                {
                    var __ex = Assert.ThrowsAsync<InvalidOperationException>(cmd.ExecuteNonQueryAsync).GetAwaiter().GetResult();
                }

                cmd.CommandText = null;
                {
                    var __ex = Assert.ThrowsAsync<InvalidOperationException>(cmd.ExecuteNonQueryAsync).GetAwaiter().GetResult();
                }

                cmd.CommandText = "";
            }

            using (var cmd = conn.CreateCommand())
            {
                var __ex = Assert.ThrowsAsync<InvalidOperationException>(cmd.ExecuteNonQueryAsync).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public async Task ExecuteScalar()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            using var command = new OpenGaussCommand($"SELECT name FROM {table}", conn);
            Assert.Null(command.ExecuteScalarAsync().GetAwaiter().GetResult());

            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES (NULL)");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, command.ExecuteScalarAsync().GetAwaiter().GetResult());

            await conn.ExecuteNonQueryAsync($"TRUNCATE {table}");
            for (var i = 0; i < 2; i++)
                await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("X", command.ExecuteScalarAsync().GetAwaiter().GetResult());
        }

        [SkippableFact]
        public async Task ExecuteNonQuery()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand { Connection = conn };
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            cmd.CommandText = $"INSERT INTO {table} (name) VALUES ('John')";
            Assert.Equal(1, cmd.ExecuteNonQueryAsync().GetAwaiter().GetResult());

            cmd.CommandText = $"INSERT INTO {table} (name) VALUES ('John'); INSERT INTO {table} (name) VALUES ('John')";
            Assert.Equal(2, cmd.ExecuteNonQueryAsync().GetAwaiter().GetResult());

            cmd.CommandText = $"INSERT INTO {table} (name) VALUES ('{new string('x', conn.Settings.WriteBufferSize)}')";
            Assert.Equal(1, cmd.ExecuteNonQueryAsync().GetAwaiter().GetResult());
        }

        [SkippableFact]
        public async Task Dispose()
        {
            using var conn = await OpenConnectionAsync();
            var cmd = new OpenGaussCommand("SELECT 1", conn);
            cmd.Dispose();
            {
                var __ex = Assert.ThrowsAsync<ObjectDisposedException>(() => cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
            }

            {
                var __ex = Assert.ThrowsAsync<ObjectDisposedException>(() => cmd.ExecuteNonQueryAsync()).GetAwaiter().GetResult();
            }

            {
                var __ex = Assert.ThrowsAsync<ObjectDisposedException>(() => cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

            {
                var __ex = Assert.ThrowsAsync<ObjectDisposedException>(() => cmd.PrepareAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public async Task Command_Dispose_does_not_close_reader()
        {
            using var conn = await OpenConnectionAsync();
            var cmd = new OpenGaussCommand("SELECT 1, 2", conn);
            await cmd.ExecuteReaderAsync();
            cmd.Dispose();
            cmd = new OpenGaussCommand("SELECT 3", conn);
            {
                var __ex = Assert.ThrowsAsync<OpenGaussOperationInProgressException>(() => cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public async Task Non_standards_conforming_strings()
        {
            using var conn = await OpenConnectionAsync();

            if (IsMultiplexing)
            {
                {
                    var __ex = Assert.ThrowsAsync<NotSupportedException>(() => conn.ExecuteNonQueryAsync("set standard_conforming_strings=off")).GetAwaiter().GetResult();
                }

            }
            else
            {
                await conn.ExecuteNonQueryAsync("set standard_conforming_strings=off");
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
                await conn.ExecuteNonQueryAsync("set standard_conforming_strings=on");
            }
        }

        [SkippableFact]
        public async Task Parameter_and_operator_unclear()
        {
            using var conn = await OpenConnectionAsync();
            //Without parenthesis the meaning of [, . and potentially other characters is
            //a syntax error. See comment in OpenGaussCommand.GetClearCommandText() on "usually-redundant parenthesis".
            using var command = new OpenGaussCommand("select :arr[2]", conn);
            command.Parameters.AddWithValue(":arr", new int[] { 5, 4, 3, 2, 1 });
            using var rdr = await command.ExecuteReaderAsync();
            rdr.Read();
            Assert.Equal(4, rdr.GetInt32(0));
        }

        [SkippableTheory]
        [InlineData(CommandBehavior.Default)]
        [InlineData(CommandBehavior.SequentialAccess)]
        public async Task Statement_mapped_output_parameters(CommandBehavior behavior)
        {
            using var conn = await OpenConnectionAsync();
            var command = new OpenGaussCommand("select 3, 4 as param1, 5 as param2, 6;", conn);

            var p = new OpenGaussParameter("param2", OpenGaussDbType.Integer);
            p.Direction = ParameterDirection.Output;
            p.Value = -1;
            command.Parameters.Add(p);

            p = new OpenGaussParameter("param1", OpenGaussDbType.Integer);
            p.Direction = ParameterDirection.Output;
            p.Value = -1;
            command.Parameters.Add(p);

            p = new OpenGaussParameter("p", OpenGaussDbType.Integer);
            p.Direction = ParameterDirection.Output;
            p.Value = -1;
            command.Parameters.Add(p);

            using var reader = await command.ExecuteReaderAsync(behavior);

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(4, command.Parameters["param1"].Value);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5, command.Parameters["param2"].Value);

            reader.Read();

            Assert.Equal(3, reader.GetInt32(0));
            Assert.Equal(4, reader.GetInt32(1));
            Assert.Equal(5, reader.GetInt32(2));
            Assert.Equal(6, reader.GetInt32(3));
        }

        [SkippableFact]
        public async Task Bug1006158_output_parameters()
        {
            using var conn = await OpenConnectionAsync();
            await using (GetTempFunctionName(conn, out var function))
            {
                var createFunction = $@"
CREATE OR REPLACE FUNCTION {function}(OUT a integer, OUT b boolean) AS
$BODY$DECLARE
BEGIN
    a := 3;
    b := true;
END;$BODY$
LANGUAGE 'plpgsql' VOLATILE;";

                var command = new OpenGaussCommand(createFunction, conn);
                await command.ExecuteNonQueryAsync();

                command = new OpenGaussCommand(function, conn);
                command.CommandType = CommandType.StoredProcedure;

                command.Parameters.Add(new OpenGaussParameter("a", DbType.Int32));
                command.Parameters[0].Direction = ParameterDirection.Output;
                command.Parameters.Add(new OpenGaussParameter("b", DbType.Boolean));
                command.Parameters[1].Direction = ParameterDirection.Output;

                var result = await command.ExecuteScalarAsync();

                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3, command.Parameters[0].Value);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(true, command.Parameters[1].Value);
            }
        }

        [SkippableFact]
        public async Task Bug1010788_UpdateRowSource()
        {
            if (IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id SERIAL PRIMARY KEY, name TEXT", out var table);

            var command = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            Assert.Equal(UpdateRowSource.Both, command.UpdatedRowSource);

            var cmdBuilder = new OpenGaussCommandBuilder();
            var da = new OpenGaussDataAdapter(command);
            cmdBuilder.DataAdapter = da;
            Assert.NotNull(da.SelectCommand);
            Assert.NotNull(cmdBuilder.DataAdapter);

            var updateCommand = cmdBuilder.GetUpdateCommand();
            Assert.Equal(UpdateRowSource.None, updateCommand.UpdatedRowSource);
        }

        [SkippableFact]
        public async Task TableDirect()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('foo')");
            using var cmd = new OpenGaussCommand(table, conn) { CommandType = CommandType.TableDirect };
            using var rdr = await cmd.ExecuteReaderAsync();
            Assert.True(rdr.Read());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", rdr["name"]);
        }

        [SkippableTheory]
        [InlineData(CommandBehavior.Default)]
        [InlineData(CommandBehavior.SequentialAccess)]
        public async Task Input_and_output_parameters(CommandBehavior behavior)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @c-1 AS c, @a+2 AS b", conn);
            cmd.Parameters.Add(new OpenGaussParameter("a", 3));
            var b = new OpenGaussParameter { ParameterName = "b", Direction = ParameterDirection.Output };
            cmd.Parameters.Add(b);
            var c = new OpenGaussParameter { ParameterName = "c", Direction = ParameterDirection.InputOutput, Value = 4 };
            cmd.Parameters.Add(c);
            using (await cmd.ExecuteReaderAsync(behavior))
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5, b.Value);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3, c.Value);
            }
        }

        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task Send_OpenGaussDbType_Unknown(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p::TIMESTAMP", conn);
            cmd.CommandText = "SELECT @p::TIMESTAMP";
            cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType.Unknown) { Value = "2008-1-1" });
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new DateTime(2008, 1, 1), reader.GetValue(0));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/503")]
        public async Task Invalid_UTF8()
        {
            const string badString = "SELECT 'abc\uD801\uD802d'";
            using var conn = await OpenConnectionAsync();
            {
                var __ex = Assert.ThrowsAsync<EncoderFallbackException>(() => conn.ExecuteScalarAsync(badString)).GetAwaiter().GetResult();
            }

        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/395")]
        [InlineData(PrepareOrNot.Prepared)]
        [InlineData(PrepareOrNot.NotPrepared)]
        public async Task Use_across_connection_change(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn1 = await OpenConnectionAsync();
            using var conn2 = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1", conn1);
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();
            cmd.Connection = conn2;
            Assert.False(cmd.IsPrepared);
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/565")]
        public async Task Create_command_before_connection_open()
        {
            using var conn = new OpenGaussConnection(ConnectionString);
            var cmd = new OpenGaussCommand("SELECT 1", conn);
            conn.Open();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public void Connection_not_set_throws()
        {
            var cmd = new OpenGaussCommand("SELECT 1");
            {
                var __ex = Assert.ThrowsAsync<InvalidOperationException>(() => cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public void Connection_not_open_throws()
        {
            using var conn = CreateConnection();
            var cmd = new OpenGaussCommand("SELECT 1", conn);
            {
                var __ex = Assert.ThrowsAsync<InvalidOperationException>(() => cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public void Command_is_recycled()
        {
            using var conn = OpenConnection();
            var cmd1 = conn.CreateCommand();
            cmd1.CommandText = "SELECT @p1";
            var tx = conn.BeginTransaction();
            cmd1.Transaction = tx;
            cmd1.Parameters.AddWithValue("p1", 8);
            _ = cmd1.ExecuteScalar();
            cmd1.Dispose();

            var cmd2 = conn.CreateCommand();
            Assert.Same(cmd1, cmd2);
            Assert.Empty(cmd2.CommandText);
            Assert.Equal(CommandType.Text, cmd2.CommandType);
            Assert.Null(cmd2.Transaction);
            Assert.Empty(cmd2.Parameters);
            // TODO: Leaving this for now, since it'll be replaced by the new batching API
            // Assert.That(cmd2.Statements, Is.Empty);
        }

        [SkippableFact]
        public void Command_recycled_resets_CommandType()
        {
            using var conn = CreateConnection();
            var cmd1 = conn.CreateCommand();
            cmd1.CommandType = CommandType.StoredProcedure;
            cmd1.Dispose();

            var cmd2 = conn.CreateCommand();
            Assert.Equal(CommandType.Text, cmd2.CommandType);
        }

        [SkippableTheory(Timeout = 10000)]
        [IssueLink("https://github.com/opengauss/opengauss/issues/831")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2795")]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task Many_parameters(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "some_column INT", out var table);
            using var cmd = new OpenGaussCommand { Connection = conn };
            var sb = new StringBuilder($"INSERT INTO {table} (some_column) VALUES ");
            for (var i = 0; i < ushort.MaxValue; i++)
            {
                var paramName = "p" + i;
                cmd.Parameters.Add(new OpenGaussParameter(paramName, 8));
                if (i > 0)
                    sb.Append(", ");
                sb.Append($"(@{paramName})");
            }

            cmd.CommandText = sb.ToString();

            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();

            await cmd.ExecuteNonQueryAsync();
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/831")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/858")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2703")]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task Too_many_parameters_throws(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand { Connection = conn };
            var sb = new StringBuilder("SOME RANDOM SQL ");
            for (var i = 0; i < ushort.MaxValue + 1; i++)
            {
                var paramName = "p" + i;
                cmd.Parameters.Add(new OpenGaussParameter(paramName, 8));
                if (i > 0)
                    sb.Append(", ");
                sb.Append('@');
                sb.Append(paramName);
            }
            cmd.CommandText = sb.ToString();

            if (prepare == PrepareOrNot.Prepared)
            {
                {
                    var __ex = Assert.ThrowsAny<OpenGaussException>(() => cmd.Prepare());
                    Assert.Equal("A statement cannot have more than 65535 parameters", __ex.Message);
                }

            }
            else
            {
                {
                    var __ex = Assert.ThrowsAnyAsync<OpenGaussException>(() => cmd.ExecuteNonQueryAsync()).GetAwaiter().GetResult();
                    Assert.Equal("A statement cannot have more than 65535 parameters", __ex.Message);
                }

            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1199")]
        public async Task Many_parameters_across_statements()
        {
            // Create a command with 1000 statements which have 70 params each
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand { Connection = conn };
            var paramIndex = 0;
            var sb = new StringBuilder();
            for (var statementIndex = 0; statementIndex < 1000; statementIndex++)
            {
                if (statementIndex > 0)
                    sb.Append("; ");
                sb.Append("SELECT ");
                var startIndex = paramIndex;
                var endIndex = paramIndex + 70;
                for (; paramIndex < endIndex; paramIndex++)
                {
                    var paramName = "p" + paramIndex;
                    cmd.Parameters.Add(new OpenGaussParameter(paramName, 8));
                    if (paramIndex > startIndex)
                        sb.Append(", ");
                    sb.Append('@');
                    sb.Append(paramName);
                }
            }

            cmd.CommandText = sb.ToString();
            await cmd.ExecuteNonQueryAsync();
        }

        [SkippableFact]
        public async Task Batched_big_statements_do_not_deadlock()
        {
            // We're going to send a large multistatement query that would exhaust both the client's and server's
            // send and receive buffers (assume 64k per buffer).
            var data = new string('x', 1024);
            using var conn = await OpenConnectionAsync();
            var sb = new StringBuilder();
            for (var i = 0; i < 500; i++)
                sb.Append("SELECT @p;");
            using var cmd = new OpenGaussCommand(sb.ToString(), conn);
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.Text, data);
            using var reader = await cmd.ExecuteReaderAsync();
            for (var i = 0; i < 500; i++)
            {
                reader.Read();
                Assert.Equal(data, reader.GetString(0));
                reader.NextResult();
            }
        }

        [SkippableFact]
        public void Batched_small_then_big_statements_do_not_deadlock_in_sync_io()
        {
            if (IsMultiplexing)
                return; // Multiplexing, sync I/O

            // This makes sure we switch to async writing for batches, starting from the 2nd statement at the latest.
            // Otherwise, a small first first statement followed by a huge big one could cause us to deadlock, as we're stuck
            // synchronously sending the 2nd statement while PG is stuck sending the results of the 1st.
            using var conn = OpenConnection();
            var data = new string('x', 5_000_000);
            using var cmd = new OpenGaussCommand("SELECT generate_series(1, 500000); SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.Text, data);
            cmd.ExecuteNonQuery();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1429")]
        public async Task Same_command_different_param_values()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", 8);
            await cmd.ExecuteNonQueryAsync();

            cmd.Parameters[0].Value = 9;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(9, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1429")]
        public async Task Same_command_different_param_instances()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", 8);
            await cmd.ExecuteNonQueryAsync();

            cmd.Parameters.RemoveAt(0);
            cmd.Parameters.AddWithValue("p", 9);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(9, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact(Timeout = 5000)]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3509")]
        public async Task Bug3509()
        {
            if (IsMultiplexing)
                return;

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                KeepAlive = 1,
            };
            await using var postmasterMock = PgPostmasterMock.Start(csb.ToString());
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            var serverMock = await postmasterMock.WaitForServerConnection();
            // Wait for a keepalive to arrive at the server, reply with an error
            await serverMock.WaitForData();
            var queryTask = Task.Run(async () => await conn.ExecuteNonQueryAsync("SELECT 1"));
            // TODO: kind of flaky - think of the way to rewrite
            // giving a queryTask some time to get stuck on a lock
            await Task.Delay(100);
            await serverMock
                .WriteErrorResponse("42")
                .WriteReadyForQuery()
                .FlushAsync();

            await serverMock
                .WriteScalarResponseAndFlush(1);

            var ex = Assert.ThrowsAsync<OpenGaussException>(async () => await queryTask).GetAwaiter().GetResult()!;
            {
                var __ex = Assert.IsType<OpenGaussException>(ex.InnerException);
                Assert.IsType<PostgresException>(__ex.InnerException);
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/4134")]
        public async Task Cached_command_double_dispose()
        {
            await using var conn = await OpenConnectionAsync();

            var cmd1 = conn.CreateCommand();
            cmd1.Dispose();
            cmd1.Dispose();

            var cmd2 = conn.CreateCommand();
            Assert.Same(cmd1, cmd2);

            cmd2.CommandText = "SELECT 1";
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await cmd2.ExecuteScalarAsync());
        }

        public CommandTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class CommandTests_Case0 : CommandTests
    {
        public CommandTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class CommandTests_Case1 : CommandTests
    {
        public CommandTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
