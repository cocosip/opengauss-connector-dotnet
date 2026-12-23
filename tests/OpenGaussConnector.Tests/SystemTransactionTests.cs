using System.Threading.Tasks;
using System;
using System.Data;
using System.Transactions;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    // This test suite contains ambient transaction tests, except those involving distributed transactions which are only
    // supported on .NET Framework / Windows. Distributed transaction tests are in DistributedTransactionTests.

    public class SystemTransactionTests : TestBase
    , IAsyncLifetime
    {
        [SkippableFact]
        public void Explicit_enlist()
        {
            using var conn = new OpenGaussConnection(ConnectionStringEnlistOff);
            conn.Open();
            using (var scope = new TransactionScope())
            {
                conn.EnlistTransaction(Transaction.Current);
                Assert.Equal(1, conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test')"));
                AssertNoDistributedIdentifier();
                AssertNoPreparedTransactions();
                scope.Complete();
            }
            AssertNoDistributedIdentifier();
            AssertNoPreparedTransactions();
            using (var tx = conn.BeginTransaction())
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar(@"SELECT COUNT(*) FROM data"));
                tx.Rollback();
            }
        }

        [SkippableFact]
        public void Implicit_enlist()
        {
            var conn = new OpenGaussConnection(ConnectionStringEnlistOn);
            using (var scope = new TransactionScope())
            {
                conn.Open();
                Assert.Equal(1, conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test')"));
                AssertNoDistributedIdentifier();
                AssertNoPreparedTransactions();
                scope.Complete();
            }
            using (var tx = conn.BeginTransaction())
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar(@"SELECT COUNT(*) FROM data"));
                tx.Rollback();
            }
        }

        [SkippableFact]
        public void Enlist_Off()
        {
            using (new TransactionScope())
            using (var conn1 = OpenConnection(ConnectionStringEnlistOff))
            using (var conn2 = OpenConnection(ConnectionStringEnlistOff))
            {
                Assert.Null(conn1.EnlistedTransaction);
                Assert.Equal(1, conn1.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test')"));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn2.ExecuteScalar("SELECT COUNT(*) FROM data"));
            }

            // Scope disposed and not completed => rollback, but no enlistment, so changes should still be there.
            using (var conn3 = OpenConnection(ConnectionStringEnlistOff))
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn3.ExecuteScalar("SELECT COUNT(*) FROM data"));
            }
        }

        [SkippableFact]
        public void Rollback_explicit_enlist()
        {
            using var conn = OpenConnection();
            using (new TransactionScope())
            {
                conn.EnlistTransaction(Transaction.Current);
                Assert.Equal(1, conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test')"));
                // No commit
            }
            AssertNoDistributedIdentifier();
            AssertNoPreparedTransactions();
            using (var tx = conn.BeginTransaction())
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, conn.ExecuteScalar(@"SELECT COUNT(*) FROM data"));
                tx.Rollback();
            }
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2408")]
        [InlineData(true)]
        [InlineData(false)]
        public void Rollback_implicit_enlist(bool pooling)
        {
            var connectionString = new OpenGaussConnectionStringBuilder(ConnectionStringEnlistOn)
            {
                Pooling = pooling
            }.ToString();

            using (new TransactionScope())
            using (var conn = OpenConnection(connectionString))
            {
                Assert.Equal(1, conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test')"));
                AssertNoDistributedIdentifier();
                AssertNoPreparedTransactions();
                // No commit
            }

            AssertNumberOfRows(0);
        }

        [SkippableFact]
        public void Two_consecutive_connections()
        {
            using (var scope = new TransactionScope())
            {
                using (var conn1 = OpenConnection(ConnectionStringEnlistOn))
                {
                    Assert.Equal(1, conn1.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test1')"));
                }

                using (var conn2 = OpenConnection(ConnectionStringEnlistOn))
                {
                    Assert.Equal(1, conn2.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test2')"));
                }

                // Consecutive connections used in same scope should not promote the
                // transaction to distributed.
                AssertNoDistributedIdentifier();
                AssertNoPreparedTransactions();
                scope.Complete();
            }
            AssertNumberOfRows(2);
        }

        [SkippableFact]
        public void Close_connection()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionStringEnlistOn)
            {
                ApplicationName = nameof(Close_connection),
            }.ToString();
            using (var scope = new TransactionScope())
            using (var conn = OpenConnection(connString))
            {
                Assert.Equal(1, conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test')"));
                conn.Close();
                AssertNoDistributedIdentifier();
                AssertNoPreparedTransactions();
                scope.Complete();
            }
            AssertNumberOfRows(1);
            Assert.True(PoolManager.TryGetValue(connString, out var pool));
            Assert.Equal(1, pool!.Statistics.Idle);

            using (var conn = new OpenGaussConnection(connString))
                OpenGaussConnection.ClearPool(conn);
        }

        [SkippableFact]
        public void Enlist_to_two_transactions()
        {
            using var conn = OpenConnection(ConnectionStringEnlistOff);
            var ctx = new CommittableTransaction();
            conn.EnlistTransaction(ctx);
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => conn.EnlistTransaction(new CommittableTransaction()));
            }

            ctx.Rollback();

            using var tx = conn.BeginTransaction();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, conn.ExecuteScalar(@"SELECT COUNT(*) FROM data"));
            tx.Rollback();
        }

        [SkippableFact]
        public void Enlist_twice_to_same_transaction()
        {
            using var conn = OpenConnection(ConnectionStringEnlistOff);
            var ctx = new CommittableTransaction();
            conn.EnlistTransaction(ctx);
            conn.EnlistTransaction(ctx);
            ctx.Rollback();

            using var tx = conn.BeginTransaction();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, conn.ExecuteScalar(@"SELECT COUNT(*) FROM data"));
            tx.Rollback();
        }

        [SkippableFact]
        public void Scope_after_scope()
        {
            using var conn = OpenConnection(ConnectionStringEnlistOff);
            using (new TransactionScope())
                conn.EnlistTransaction(Transaction.Current);
            using (new TransactionScope())
                conn.EnlistTransaction(Transaction.Current);

            using (var tx = conn.BeginTransaction())
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, conn.ExecuteScalar(@"SELECT COUNT(*) FROM data"));
                tx.Rollback();
            }
        }

        [SkippableFact]
        public void Reuse_connection()
        {
            using (var scope = new TransactionScope())
            using (var conn = new OpenGaussConnection(ConnectionStringEnlistOn))
            {
                conn.Open();
                var processId = conn.ProcessID;
                conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test1')");
                conn.Close();

                conn.Open();
                Assert.Equal(processId, conn.ProcessID);
                conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test2')");
                conn.Close();

                scope.Complete();
            }
            AssertNumberOfRows(2);
        }

        [SkippableFact]
        public void Reuse_connection_rollback()
        {
            using (new TransactionScope())
            using (var conn = new OpenGaussConnection(ConnectionStringEnlistOn))
            {
                conn.Open();
                var processId = conn.ProcessID;
                conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test1')");
                conn.Close();

                conn.Open();
                Assert.Equal(processId, conn.ProcessID);
                conn.ExecuteNonQuery(@"INSERT INTO data (name) VALUES ('test2')");
                conn.Close();

                // No commit
            }
            AssertNumberOfRows(0);
        }

        [SkippableFact(Skip = "Timeout doesn't seem to fire on .NET Core / Linux")]
        public void Timeout_triggers_rollback_while_busy()
        {
            using (var conn = OpenConnection(ConnectionStringEnlistOff))
            {
                using (new TransactionScope(TransactionScopeOption.Required, TimeSpan.FromSeconds(1)))
                {
                    conn.EnlistTransaction(Transaction.Current);
                    {
                        var __ex = Assert.Throws<PostgresException>(() => CreateSleepCommand(conn, 5).ExecuteNonQuery());
                        Assert.Equal(PostgresErrorCodes.QueryCanceled, __ex.SqlState);
                    }


                }
            }
            AssertNumberOfRows(0);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1579")]
        public void Schema_connection_should_not_enlist()
        {
            using var tran = new TransactionScope();
            using var conn = OpenConnection(ConnectionStringEnlistOn);
            using var cmd = new OpenGaussCommand("SELECT * FROM data", conn);
            using var reader = cmd.ExecuteReader(CommandBehavior.KeyInfo);
            reader.GetColumnSchema();
            AssertNoDistributedIdentifier();
            AssertNoPreparedTransactions();
            tran.Complete();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1737")]
        public void Single_unpooled_connection()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false,
                Enlist = true
            };


            using var scope = new TransactionScope();

            using (var conn = OpenConnection(csb))
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                cmd.ExecuteNonQuery();

            scope.Complete();
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3863")]
        [InlineData(true)]
        [InlineData(false)]
        public void Break_connector_while_in_transaction_scope_with_rollback(bool pooling)
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionStringEnlistOn)
            {
                Pooling = pooling,
            };

            using var scope = new TransactionScope();
            var conn = OpenConnection(csb);

            conn.ExecuteNonQuery("SELECT 1");
            conn.Connector!.Break(new Exception(nameof(Break_connector_while_in_transaction_scope_with_rollback)));
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3863")]
        [InlineData(true)]
        [InlineData(false)]
        public void Break_connector_while_in_transaction_scope_with_commit(bool pooling)
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionStringEnlistOn)
            {
                Pooling = pooling,
            };

            var ex = Assert.Throws<TransactionInDoubtException>(() =>
            {
                using var scope = new TransactionScope();
                var conn = OpenConnection(csb);

                conn.ExecuteNonQuery("SELECT 1");
                conn.Connector!.Break(new Exception(nameof(Break_connector_while_in_transaction_scope_with_commit)));

                scope.Complete();
            })!;
            Assert.IsType<ObjectDisposedException>(ex.InnerException);
            Assert.IsType<Exception>(ex.InnerException!.InnerException);
            Assert.Equal(nameof(Break_connector_while_in_transaction_scope_with_commit), ex.InnerException!.InnerException!.Message);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/4085")]
        public void Open_connection_with_enlist_and_aborted_TransactionScope()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Enlist = true
            };

            for (var i = 0; i < 2; i++)
            {
                using var outerScope = new TransactionScope();

                try
                {
                    using var innerScope = new TransactionScope();
                    throw new Exception("Random exception to abort the transaction scope");
                }
                catch (Exception)
                {
                }

                var ex = Assert.Throws<TransactionException>(() => OpenConnection(csb))!;
                Assert.Equal("The operation is not valid for the state of the transaction.", ex.Message);
            }
        }

        #region Utilities

        void AssertNoPreparedTransactions()
            => Assert.Equal(0, GetNumberOfPreparedTransactions());

        int GetNumberOfPreparedTransactions()
        {
            using var conn = OpenConnection(ConnectionStringEnlistOff);
            using var cmd = new OpenGaussCommand("SELECT COUNT(*) FROM pg_prepared_xacts WHERE database = @database", conn);
            cmd.Parameters.Add(new OpenGaussParameter("database", conn.Database));
            return (int)(long)cmd.ExecuteScalar()!;
        }

        void AssertNumberOfRows(int expected)
          => OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, _controlConn.ExecuteScalar(@"SELECT COUNT(*) FROM data"));

        static void AssertNoDistributedIdentifier()
            => Assert.Equal(Guid.Empty, Transaction.Current?.TransactionInformation.DistributedIdentifier ?? Guid.Empty);

        public readonly string ConnectionStringEnlistOn;
        public readonly string ConnectionStringEnlistOff;

        #endregion Utilities

        #region Setup

        public SystemTransactionTests()
        {
            ConnectionStringEnlistOn = new OpenGaussConnectionStringBuilder(ConnectionString) { Enlist = true }.ToString();
            ConnectionStringEnlistOff = new OpenGaussConnectionStringBuilder(ConnectionString) { Enlist = false }.ToString();
        }

        OpenGaussConnection _controlConn = default!;

        public void OneTimeSetUp()
        {
            _controlConn = OpenConnection();

            // All tests in this fixture should have exclusive access to the database they're running on.
            // If we run these tests in parallel (i.e. two builds in parallel) they will interfere.
            // Solve this by taking a PostgreSQL advisory lock for the lifetime of the fixture.
            _controlConn.ExecuteNonQuery("SELECT pg_advisory_lock(666)");

            _controlConn.ExecuteNonQuery("DROP TABLE IF EXISTS data");
            _controlConn.ExecuteNonQuery("CREATE TABLE data (name TEXT)");
        }

        public void SetUp()
        {
            _controlConn.ExecuteNonQuery("TRUNCATE data");
        }

#pragma warning disable CS8625
        public void OneTimeTearDown()
        {
            try
            {
                if (_controlConn?.State == ConnectionState.Open)
                    _controlConn.ExecuteNonQuery("SELECT pg_advisory_unlock(666)");
            }
            finally
            {
                _controlConn?.Close();
                _controlConn = null!;
            }
        }
#pragma warning restore CS8625

        #endregion

        public Task InitializeAsync()
        {
            OneTimeSetUp();
            SetUp();
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            OneTimeTearDown();
            return Task.CompletedTask;
        }
    }
}
