using System;
using System.Transactions;
using NUnit.Framework;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Verifies that an ambient TransactionScope binds a multiplexed connection to a physical connector
    /// for the lifetime of the transaction and restores normal pooling afterwards.
    /// </summary>
    [NonParallelizable]
    public class MultiplexingTransactionTests : TestBase
    {
        [Test]
        public void Ambient_transaction_commit()
        {
            RunWithTable(table =>
            {
                using var scope = new TransactionScope();
                using var conn = new OpenGaussConnection(ConnectionStringForMultiplexing());
                conn.Open();
                Assert.That(conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('committed')"), Is.EqualTo(1));
                scope.Complete();
            }, table => AssertRowCount(table, 1));
        }

        [Test]
        public void Ambient_transaction_rollback()
        {
            RunWithTable(table =>
            {
                using (new TransactionScope())
                {
                    using var conn = new OpenGaussConnection(ConnectionStringForMultiplexing());
                    conn.Open();
                    Assert.That(conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('rolled back')"), Is.EqualTo(1));
                }
            }, table => AssertRowCount(table, 0));
        }

        [Test]
        public void Explicit_enlist_after_multiplexed_open()
        {
            RunWithTable(table =>
            {
                using var conn = new OpenGaussConnection(ConnectionStringForMultiplexing());
                conn.Open();
                using (var scope = new TransactionScope())
                {
                    conn.EnlistTransaction(Transaction.Current);
                    Assert.That(conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('explicit')"), Is.EqualTo(1));
                    scope.Complete();
                }
            }, table => AssertRowCount(table, 1));
        }

        [Test]
        public void Close_and_reopen_inside_ambient_transaction_reuses_enlisted_connector()
        {
            RunWithTable(table =>
            {
                using var scope = new TransactionScope();
                var conn = new OpenGaussConnection(ConnectionStringForMultiplexing());
                conn.Open();
                Assert.That(conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('first')"), Is.EqualTo(1));
                conn.Close();

                conn.Open();
                Assert.That(conn.ExecuteNonQuery($"INSERT INTO {table} (name) VALUES ('second')"), Is.EqualTo(1));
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
            Assert.That(Convert.ToInt64(conn.ExecuteScalar($"SELECT COUNT(*) FROM {table}")), Is.EqualTo(expected));
        }
    }
}
