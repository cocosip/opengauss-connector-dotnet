using System;
using System.Transactions;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Verifies that an ambient TransactionScope binds a multiplexed connection to a physical connector
    /// for the lifetime of the transaction and restores normal pooling afterwards.
    /// </summary>

    public class MultiplexingTransactionTests : TestBase
    {
        [SkippableFact]
        public void Ambient_transaction_commit()
        {
            RunWithTable(table =>
            {
                using var scope = new TransactionScope();
                using var conn = new OpenGaussConnection(ConnectionStringForMultiplexing());
                conn.Open();
                Assert.Equal(1, conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('committed')"));
                scope.Complete();
            }, table => AssertRowCount(table, 1));
        }

        [SkippableFact]
        public void Ambient_transaction_rollback()
        {
            RunWithTable(table =>
            {
                using (new TransactionScope())
                {
                    using var conn = new OpenGaussConnection(ConnectionStringForMultiplexing());
                    conn.Open();
                    Assert.Equal(1, conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('rolled back')"));
                }
            }, table => AssertRowCount(table, 0));
        }

        [SkippableFact]
        public void Explicit_enlist_after_multiplexed_open()
        {
            RunWithTable(table =>
            {
                using var conn = new OpenGaussConnection(ConnectionStringForMultiplexing());
                conn.Open();
                using (var scope = new TransactionScope())
                {
                    conn.EnlistTransaction(Transaction.Current);
                    Assert.Equal(1, conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('explicit')"));
                    scope.Complete();
                }
            }, table => AssertRowCount(table, 1));
        }

        [SkippableFact]
        public void Close_and_reopen_inside_ambient_transaction_reuses_enlisted_connector()
        {
            RunWithTable(table =>
            {
                using var scope = new TransactionScope();
                var conn = new OpenGaussConnection(ConnectionStringForMultiplexing());
                conn.Open();
                Assert.Equal(1, conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('first')"));
                conn.Close();

                conn.Open();
                Assert.Equal(1, conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('second')"));
                conn.Close();
                scope.Complete();
            }, table => AssertRowCount(table, 2));
        }

        string ConnectionStringForMultiplexing()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = true,
                Multiplexing = true,
                Enlist = true
            };
            return builder.ConnectionString;
        }

        void RunWithTable(Action<string> test, Action<string> verify)
        {
            using var control = OpenConnection();
            var table = "mp_tx_" + Guid.NewGuid().ToString("N");
            try
            {
                control.ExecuteNonQuery($"CREATE TABLE {table} (name TEXT)");
                test(table);
                verify(table);
            }
            finally
            {
                control.ExecuteNonQuery($"DROP TABLE IF EXISTS {table}");
            }
        }

        void AssertRowCount(string table, long expected)
        {
            using var conn = OpenConnection();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, Convert.ToInt64(conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}")));
        }
    }
}
