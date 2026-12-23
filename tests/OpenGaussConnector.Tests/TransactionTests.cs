using System;
using System.Data;
using System.Threading.Tasks;
using OpenGaussConnector.Internal;
using OpenGaussConnector.Tests.Support;
using OpenGaussConnector.Util;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

// ReSharper disable MethodHasAsyncOverload
// ReSharper disable UseAwaitUsing

namespace OpenGaussConnector.Tests
{
    public abstract class TransactionTests : MultiplexingTestBase
    {
        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task Commit(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            var tx = await conn.BeginTransactionAsync();
            await using (tx)
            {
                var cmd = new OpenGaussCommand($"INSERT INTO {table} (name) VALUES ('X')", conn, tx);
                if (prepare == PrepareOrNot.Prepared)
                    cmd.Prepare();
                cmd.ExecuteNonQuery();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}"));
                tx.Commit();
                Assert.True(tx.IsCompleted);
                Assert.Null(Record.Exception(() => tx.Connection));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
            }

            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => tx.Connection);
            }

        }

        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task CommitAsync(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            var tx = await conn.BeginTransactionAsync();
            await using (tx)
            {
                var cmd = new OpenGaussCommand($"INSERT INTO {table} (name) VALUES ('X')", conn, tx);
                if (prepare == PrepareOrNot.Prepared)
                    cmd.Prepare();
                await cmd.ExecuteNonQueryAsync();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}"));
                await tx.CommitAsync();
                Assert.True(tx.IsCompleted);
                Assert.Null(Record.Exception(() => tx.Connection));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
            }

            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => tx.Connection);
            }

        }

        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task Rollback(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            var tx = await conn.BeginTransactionAsync();
            await using (tx)
            {
                var cmd = new OpenGaussCommand($"INSERT INTO {table} (name) VALUES ('X')", conn, tx);
                if (prepare == PrepareOrNot.Prepared)
                    cmd.Prepare();
                cmd.ExecuteNonQuery();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}"));
                tx.Rollback();
                Assert.True(tx.IsCompleted);
                Assert.Null(Record.Exception(() => tx.Connection));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
            }

            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => tx.Connection);
            }

        }

        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task RollbackAsync(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            var tx = await conn.BeginTransactionAsync();
            await using (tx)
            {
                var cmd = new OpenGaussCommand($"INSERT INTO {table} (name) VALUES ('X')", conn, tx);
                if (prepare == PrepareOrNot.Prepared)
                    cmd.Prepare();
                await cmd.ExecuteNonQueryAsync();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}"));
                await tx.RollbackAsync();
                Assert.True(tx.IsCompleted);
                Assert.Null(Record.Exception(() => tx.Connection));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
            }

            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => tx.Connection);
            }

        }

        [SkippableFact]
        public async Task Rollback_on_Dispose()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            await using (var tx = await conn.BeginTransactionAsync())
            {
                await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')", tx: tx);
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Rollback_on_Close()
        {
            await using var conn1 = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn1, "name TEXT", out var table);

            using (var conn2 = await OpenConnectionAsync())
            {
                var tx = await conn2.BeginTransactionAsync();
                await conn2.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')", tx);
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn1.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Rollback_failed()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            await using var tx = await conn.BeginTransactionAsync();
            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')", tx: tx);
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await conn.ExecuteNonQueryAsync("BAD QUERY")).GetAwaiter().GetResult();
            }

            tx.Rollback();
            Assert.True(tx.IsCompleted);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Empty_commit()
        {
            await using var conn = await OpenConnectionAsync();
            await conn.BeginTransaction().CommitAsync();
        }

        [SkippableFact]
        public async Task Empty_rollback()
        {
            await using var conn = await OpenConnectionAsync();
            await conn.BeginTransaction().RollbackAsync();
        }

        [SkippableFact]
        public async Task Empty_Dispose()
        {
            using var _ = CreateTempPool(ConnectionString, out var connString);

            using (var conn = await OpenConnectionAsync(connString))
            using (conn.BeginTransaction())
            { }

            using (var conn = await OpenConnectionAsync(connString))
            {
                // Make sure the pending BEGIN TRANSACTION didn't leak from the previous open
                {
                    var __ex = Assert.ThrowsAsync<PostgresException>(async () => await conn.ExecuteNonQueryAsync("SAVEPOINT foo")).GetAwaiter().GetResult();
                    Assert.Equal("25P01", __ex.SqlState);
                }

            }
        }

        [SkippableTheory]
        [InlineData(IsolationLevel.ReadCommitted, "read committed")]
        [InlineData(IsolationLevel.ReadUncommitted, "read uncommitted")]
        [InlineData(IsolationLevel.RepeatableRead, "repeatable read")]
        [InlineData(IsolationLevel.Snapshot, "repeatable read")]
        [InlineData(IsolationLevel.Unspecified, "read committed")]
        public async Task Isolation_levels(IsolationLevel level, string expectedName)
        {
            await using var conn = await OpenConnectionAsync();
            var tx = conn.BeginTransaction(level);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedName, conn.ExecuteScalar("SHOW TRANSACTION ISOLATION LEVEL"));
            await tx.CommitAsync();
        }

        [SkippableFact]
        public async Task IsolationLevel_Chaos_is_unsupported()
        {
            await using var conn = await OpenConnectionAsync();
            {
                var __ex = Assert.Throws<NotSupportedException>(() => conn.BeginTransaction(IsolationLevel.Chaos));
            }

        }

        [SkippableFact]
        public async Task Rollback_twice()
        {
            await using var conn = await OpenConnectionAsync();
            var transaction = conn.BeginTransaction();
            transaction.Rollback();
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => transaction.Rollback());
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/559")]
        public async Task Default_IsolationLevel()
        {
            await using var conn = await OpenConnectionAsync();
            var tx = conn.BeginTransaction();
            Assert.Equal(IsolationLevel.ReadCommitted, tx.IsolationLevel);
            tx.Rollback();

            tx = conn.BeginTransaction(IsolationLevel.Unspecified);
            Assert.Equal(IsolationLevel.ReadCommitted, tx.IsolationLevel);
            tx.Rollback();
        }

        [SkippableFact]
        public async Task Via_sql()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: not implemented");

            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            if (IsMultiplexing)
            {
                {
                    var __ex = Assert.ThrowsAsync<NotSupportedException>(async () => await conn.ExecuteNonQueryAsync("BEGIN")).GetAwaiter().GetResult();
                }

                return;
            }

            await conn.ExecuteNonQueryAsync("BEGIN");
            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')");
            await conn.ExecuteNonQueryAsync("ROLLBACK");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Nested()
        {
            await using var conn = await OpenConnectionAsync();
            conn.BeginTransaction();
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => conn.BeginTransaction());
            }

        }

        [SkippableFact]
        public void Begin_transaction_on_closed_connection_throws()
        {
            using var conn = new OpenGaussConnection();
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => conn.BeginTransaction());
            }

        }

        [SkippableFact]
        public async Task Rollback_failed_transaction_with_timeout()
        {
            await using var conn = await OpenConnectionAsync();

            var tx = conn.BeginTransaction();
            using var cmd = new OpenGaussCommand("BAD QUERY", conn, tx);
            Assert.True(cmd.CommandTimeout != 1);
            cmd.CommandTimeout = 1;
            try
            {
                cmd.ExecuteScalar();
                Assert.Fail();
            }
            catch (PostgresException)
            {
                // Timeout at the backend is now 1
                await tx.RollbackAsync();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/363")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/184")]
        public async Task Failed_transaction_cannot_rollback_to_savepoint_with_custom_timeout()
        {
            await using var conn = await OpenConnectionAsync();

            var transaction = conn.BeginTransaction();
            transaction.Save("TestSavePoint");

            using var cmd = new OpenGaussCommand("SELECT unknown_thing", conn);
            cmd.CommandTimeout = 1;
            try
            {
                cmd.ExecuteScalar();
            }
            catch (PostgresException)
            {
                transaction.Rollback("TestSavePoint");
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar("SELECT 1"));
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/719")]
        public async Task Failed_transaction_on_close_with_custom_timeout()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = true
            }.ToString();

            await using var conn = await OpenConnectionAsync(connString);

            conn.BeginTransaction();
            var backendProcessId = conn.ProcessID;
            using (var badCmd = new OpenGaussCommand("SEL", conn))
            {
                badCmd.CommandTimeout = OpenGaussCommand.DefaultTimeout + 1;
                {
                    var __ex = Assert.Throws<PostgresException>(() => badCmd.ExecuteNonQuery());
                }

            }
            // Connection now in failed transaction state, and a custom timeout is in place
            conn.Close();
            conn.Open();
            conn.BeginTransaction();
            Assert.Equal(backendProcessId, conn.ProcessID);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar("SELECT 1"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/555")]
        public async Task Transaction_on_recycled_connection()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");

            // Use application name to make sure we have our very own private connection pool
            await using var conn = new OpenGaussConnection(ConnectionString + $";Application Name={GetUniqueIdentifier(nameof(Transaction_on_recycled_connection))}");
            conn.Open();
            var prevConnectorId = conn.Connector!.Id;
            conn.Close();
            conn.Open();
            Assert.Equal(prevConnectorId, conn.Connector.Id);
            var tx = conn.BeginTransaction();
            conn.ExecuteScalar("SELECT 1");
            await tx.CommitAsync();
            OpenGaussConnection.ClearPool(conn);
        }

        [SkippableFact]
        public async Task Savepoint()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            const string name = "theSavePoint";

            using (var tx = conn.BeginTransaction())
            {
                tx.Save(name);

                await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('savepointtest')", tx: tx);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}", tx: tx));
                tx.Rollback(name);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}", tx: tx));
                await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('savepointtest')", tx: tx);
                tx.Release(name);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}", tx: tx));

                await tx.CommitAsync();
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Savepoint_async()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            const string name = "theSavePoint";

            using (var tx = conn.BeginTransaction())
            {
                await tx.SaveAsync(name);

                await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('savepointtest')", tx: tx);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}", tx: tx));
                await tx.RollbackAsync(name);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}", tx: tx));
                await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('savepointtest')", tx: tx);
                await tx.ReleaseAsync(name);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}", tx: tx));

                await tx.CommitAsync();
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Savepoint_quoted()
        {
            await using var conn = await OpenConnectionAsync();
            await using var tx = conn.BeginTransaction();
            tx.Save("a;b");
            tx.Rollback("a;b");
        }

        [SkippableFact]
        public async Task Savepoint_quoted_special_names()
        {
            await using var conn = await OpenConnectionAsync();
            foreach (var name in new[] { "a;b", "MixedCase", "sp with space", "a\"b" })
            {
                await using var tx = conn.BeginTransaction();
                tx.Save(name);
                using var cmd = new OpenGaussCommand("SELECT 1", conn) { Transaction = tx };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await cmd.ExecuteScalarAsync());
                tx.Rollback(name);
                await tx.CommitAsync();
            }
        }

        [SkippableFact]
        public async Task Savepoint_backtick_name_contract()
        {
            await using var conn = await OpenConnectionAsync();
            await using var tx = conn.BeginTransaction();
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.B)
            {
                {
                    var __ex = Assert.ThrowsAny<NotSupportedException>(() => tx.Save("a`b"));
                    Assert.Contains("backticks", __ex.Message);
                }

                {
                    var __ex = Assert.ThrowsAny<NotSupportedException>(() => tx.Rollback("a`b"));
                    Assert.Contains("backticks", __ex.Message);
                }

                {
                    var __ex = Assert.ThrowsAny<NotSupportedException>(() => tx.Release("a`b"));
                    Assert.Contains("backticks", __ex.Message);
                }

                await tx.RollbackAsync();
            }
            else
            {
                tx.Save("a`b");
                using var cmd = new OpenGaussCommand("SELECT 1", conn) { Transaction = tx };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await cmd.ExecuteScalarAsync());
                tx.Rollback("a`b");
                tx.Release("a`b");
                await tx.CommitAsync();
            }
        }

        [SkippableFact]
        public async Task Savepoint_prepends()
        {
            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            var pgMock = await postmasterMock.WaitForServerConnection();

            using var tx = conn.BeginTransaction();
            var saveTask = tx.SaveAsync("foo");
            Assert.Equal(TaskStatus.RanToCompletion, saveTask.Status);

            // If we're here, SaveAsync above didn't wait for any response, which is the right behavior

            await pgMock
                .WriteCommandComplete()
                .WriteReadyForQuery() // BEGIN response
                .WriteCommandComplete()
                .WriteReadyForQuery() // SAVEPOINT response
                .WriteScalarResponseAndFlush(1);

            await conn.ExecuteScalarAsync("SELECT 1");

            await pgMock.ExpectSimpleQuery("BEGIN TRANSACTION ISOLATION LEVEL READ COMMITTED");
            await pgMock.ExpectSimpleQuery("SAVEPOINT foo");
            await pgMock.ExpectExtendedQuery();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/985")]
        public async Task IsCompleted_commit()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            var tx = conn.BeginTransaction();
            Assert.True(!tx.IsCompleted);
            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')", tx: tx);
            Assert.True(!tx.IsCompleted);
            await tx.CommitAsync();
            Assert.True(tx.IsCompleted);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/985")]
        public async Task IsCompleted_rollback()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            var tx = conn.BeginTransaction();
            Assert.True(!tx.IsCompleted);
            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')", tx: tx);
            Assert.True(!tx.IsCompleted);
            tx.Rollback();
            Assert.True(tx.IsCompleted);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/985")]
        public async Task IsCompleted_rollback_failed()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            var tx = conn.BeginTransaction();
            Assert.True(!tx.IsCompleted);
            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (name) VALUES ('X')", tx: tx);
            Assert.True(!tx.IsCompleted);
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await conn.ExecuteNonQueryAsync("BAD QUERY")).GetAwaiter().GetResult();
            }

            Assert.True(!tx.IsCompleted);
            tx.Rollback();
            Assert.True(tx.IsCompleted);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Transaction_not_supported()
        {
            if (IsMultiplexing)
                Skip.If(true, "Need to rethink/redo dummy transaction mode");

            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Transaction_not_supported) + IsMultiplexing
            }.ToString();

            OpenGaussDatabaseInfo.RegisterFactory(new NoTransactionDatabaseInfoFactory());
            try
            {
                using var conn = await OpenConnectionAsync(connString);
                using var tx = conn.BeginTransaction();

                // Detect that we're not really in a transaction
                var prevTxId = conn.ExecuteScalar("SELECT txid_current()");
                var nextTxId = conn.ExecuteScalar("SELECT txid_current()");
                // If we're in an actual transaction, the two IDs should be the same
                // https://stackoverflow.com/questions/1651219/how-to-check-for-pending-operations-in-a-postgresql-transaction
                Assert.NotEqual(prevTxId, nextTxId);
                conn.Close();
            }
            finally
            {
                OpenGaussDatabaseInfo.ResetFactories();
            }

            using (var conn = await OpenConnectionAsync(connString))
            {
                OpenGaussConnection.ClearPool(conn);
                conn.ReloadTypes();
            }

            // Check that everything is back to normal
            using (var conn = await OpenConnectionAsync(connString))
            using (var tx = conn.BeginTransaction())
            {
                var prevTxId = conn.ExecuteScalar("SELECT txid_current()");
                var nextTxId = conn.ExecuteScalar("SELECT txid_current()");
                Assert.Equal(prevTxId, nextTxId);
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3248")]
        // More at #3254
        public async Task Bug3248_Dispose_transaction_Rollback()
        {
            if (!IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            await using (var tx = conn.BeginTransaction())
            {
                Assert.NotNull(conn.Connector);
                {
                    var __ex = Assert.ThrowsAsync<PostgresException>(async () => await conn.ExecuteScalarAsync("SELECT * FROM \"unknown_table\"", tx: tx)).GetAwaiter().GetResult();
                }

                Assert.NotNull(conn.Connector);
            }

            Assert.Null(conn.Connector);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3248")]
        // More at #3254
        public async Task Bug3248_Dispose_connection_Rollback()
        {
            if (!IsMultiplexing)
                return;

            var conn = await OpenConnectionAsync();
            var tx = conn.BeginTransaction();
            Assert.NotNull(conn.Connector);
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await conn.ExecuteScalarAsync("SELECT * FROM \"unknown_table\"", tx: tx)).GetAwaiter().GetResult();
            }

            Assert.NotNull(conn.Connector);

            await conn.DisposeAsync();
            Assert.Null(conn.Connector);
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3306")]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Bug3306(bool inTransactionBlock)
        {
            var conn = await OpenConnectionAsync();
            var tx = await conn.BeginTransactionAsync();
            await conn.ExecuteNonQueryAsync("SELECT 1", tx);
            if (!inTransactionBlock)
                await tx.RollbackAsync();
            await conn.CloseAsync();

            conn = await OpenConnectionAsync();
            var tx2 = await conn.BeginTransactionAsync();

            await tx.DisposeAsync();

            Assert.True(tx.IsDisposed);
            Assert.False(tx2.IsDisposed);

            await conn.DisposeAsync();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/efcore.pg/issues/1593")]
        public async Task Access_connection_on_completed_transaction()
        {
            using var conn = await OpenConnectionAsync();
            using var tx = await conn.BeginTransactionAsync();
            tx.Commit();
            Assert.Same(conn, tx.Connection);
        }

        [SkippableFact]
        public async Task Unbound_transaction_reuse()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MinPoolSize = 1,
                MaxPoolSize = 1,
            };
            using var __ = CreateTempPool(csb.ToString(), out var connectionString);

            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            await using var conn1 = await OpenConnectionAsync(connectionString);
            var tx1 = conn1.BeginTransaction();
            await using (var ___ = tx1)
            {
                using var cmd1 = conn1.CreateCommand();
                cmd1.CommandText = $"INSERT INTO {table} (name) VALUES ('X'); SELECT 1";
                await using (var reader1 = await cmd1.ExecuteReaderAsync())
                {
                    Assert.True(reader1.ReadAsync().GetAwaiter().GetResult());
                    Assert.Equal(1, reader1.GetInt32(0));
                    Assert.Equal(1, reader1.RecordsAffected);
                }
                await tx1.CommitAsync();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn1.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
                await conn1.CloseAsync();
            }

            await using var conn2 = await OpenConnectionAsync(connectionString);
            var tx2 = conn2.BeginTransaction();
            await using (var ___ = tx2)
            {
                Assert.NotSame(tx1, tx2);
                using var cmd2 = conn2.CreateCommand();
                cmd2.CommandText = $"INSERT INTO {table} (name) VALUES ('Y'); SELECT 2";
                await using (var reader2 = await cmd2.ExecuteReaderAsync())
                {
                    Assert.True(reader2.ReadAsync().GetAwaiter().GetResult());
                    Assert.Equal(2, reader2.GetInt32(0));
                    Assert.Equal(1, reader2.RecordsAffected);
                }
                await tx2.CommitAsync();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2, await conn2.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
                await conn2.CloseAsync();
            }

            await using var conn3 = await OpenConnectionAsync(connectionString);
            var tx3 = conn3.BeginTransaction();
            await using (var ___ = tx3)
            {
                Assert.Same(tx1, tx3);
                using var cmd3 = conn3.CreateCommand();
                cmd3.CommandText = $"INSERT INTO {table} (name) VALUES ('Z'); SELECT 3";
                await using (var reader3 = await cmd3.ExecuteReaderAsync())
                {
                    Assert.True(reader3.ReadAsync().GetAwaiter().GetResult());
                    Assert.Equal(3, reader3.GetInt32(0));
                    Assert.Equal(1, reader3.RecordsAffected);
                }
                await tx3.CommitAsync();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3, await conn3.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
                await conn3.CloseAsync();
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3686")]
        public async Task Bug3686()
        {
            if (IsMultiplexing)
                return;

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false
            };

            await using var conn = await OpenConnectionAsync(csb);
            await using var tx = await conn.BeginTransactionAsync();
            await conn.ExecuteNonQueryAsync("SELECT 1", tx);
            await tx.CommitAsync();
            await conn.CloseAsync();
            Assert.Null(Record.Exception(() =>
            {
                _ = tx.Connection;
            }));
        }

        class NoTransactionDatabaseInfoFactory : IOpenGaussDatabaseInfoFactory
        {
            public async Task<OpenGaussDatabaseInfo?> Load(PhysicalConnector conn, OpenGaussTimeout timeout, bool async)
            {
                var db = new NoTransactionDatabaseInfo(conn);
                await db.LoadPostgresInfo(conn, timeout, async);
                return db;
            }
        }

        class NoTransactionDatabaseInfo : PostgresDatabaseInfo
        {
            public override bool SupportsTransactions => false;

            internal NoTransactionDatabaseInfo(PhysicalConnector conn) : base(conn) { }
        }

        // Older tests

        [SkippableFact]
        public void Bug184_Rollback_fails_on_aborted_transaction()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString);
            csb.CommandTimeout = 100000;

            using var connTimeoutChanged = new OpenGaussConnection(csb.ToString());
            connTimeoutChanged.Open();
            using var t = connTimeoutChanged.BeginTransaction();
            try
            {
                var command = new OpenGaussCommand("select count(*) from dta", connTimeoutChanged, t);
                _ = command.ExecuteScalar();
            }
            catch (Exception)
            {
                t.Rollback();
            }
        }

        public TransactionTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class TransactionTests_Case0 : TransactionTests
    {
        public TransactionTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class TransactionTests_Case1 : TransactionTests
    {
        public TransactionTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
