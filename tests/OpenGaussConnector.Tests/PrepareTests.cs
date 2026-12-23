using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class PrepareTests : TestBase
    {
        [SkippableFact]
        public void Basic()
        {
            using var conn = OpenConnectionAndUnprepare();
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                AssertNumPreparedStatements(conn, 0);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
                Assert.False(cmd.IsPrepared);

                cmd.Prepare();
                AssertNumPreparedStatements(conn, 1);
                Assert.True(cmd.IsPrepared);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            }
            AssertNumPreparedStatements(conn, 1);
            conn.UnprepareAll();
        }

        [SkippableFact]
        public async Task Async()
        {
            using var conn = OpenConnectionAndUnprepare();
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                AssertNumPreparedStatements(conn, 0);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
                Assert.False(cmd.IsPrepared);

                await cmd.PrepareAsync();
                AssertNumPreparedStatements(conn, 1);
                Assert.True(cmd.IsPrepared);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            }
            AssertNumPreparedStatements(conn, 1);
            conn.UnprepareAll();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3443")]
        public void Bug3443()
        {
            using var conn = OpenConnectionAndUnprepare();
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            AssertNumPreparedStatements(conn, 0);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            Assert.False(cmd.IsPrepared);

            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.ThrowsAsync<OperationCanceledException>(() => cmd.PrepareAsync(cts.Token)).GetAwaiter().GetResult();
            AssertNumPreparedStatements(conn, 0);
            Assert.False(cmd.IsPrepared);

            using var cmd2 = new OpenGaussCommand("SELECT 1", conn);
            cmd2.Prepare();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd2.ExecuteScalar());
            AssertNumPreparedStatements(conn, 1);
            Assert.True(cmd2.IsPrepared);
        }

        [SkippableFact]
        public void Unprepare()
    => UnprepareCore(false).GetAwaiter().GetResult();

        [SkippableFact]
        public Task UnprepareAsync()
    => UnprepareCore(true);

        private async Task UnprepareCore(bool async)
        {
            using var conn = OpenConnectionAndUnprepare();
            AssertNumPreparedStatements(conn, 0);
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            if (async)
                await cmd.PrepareAsync();
            else
                cmd.Prepare();

            AssertNumPreparedStatements(conn, 1);

            if (async)
                await cmd.UnprepareAsync();
            else
                cmd.Unprepare();

            AssertNumPreparedStatements(conn, 0);
            Assert.False(cmd.IsPrepared);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
        }

        [SkippableFact]
        public void Named_parameters()
        {
            using var conn = OpenConnectionAndUnprepare();

            for (var i = 0; i < 2; i++)
            {
                using var command = new OpenGaussCommand("SELECT @a, @b", conn);
                command.Parameters.Add(new OpenGaussParameter("a", DbType.Int32));
                command.Parameters.Add(new OpenGaussParameter("b", 8));
                command.Prepare();
                command.Parameters[0].Value = 3;
                command.Parameters[1].Value = 5;

                using (var reader = command.ExecuteReader())
                {
                    Assert.True(reader.Read());
                    Assert.Equal(3, reader.GetInt32(0));
                    Assert.Equal(5, reader.GetInt64(1));
                }

                command.Unprepare();
            }
        }

        [SkippableFact]
        public void Positional_parameters()
        {
            using var conn = OpenConnectionAndUnprepare();

            for (var i = 0; i < 2; i++)
            {
                using var command = new OpenGaussCommand("SELECT $1, $2", conn);
                command.Parameters.Add(new OpenGaussParameter { DbType = DbType.Int32 });
                command.Parameters.Add(new OpenGaussParameter { Value = 8 });
                command.Prepare();
                command.Parameters[0].Value = 3;
                command.Parameters[1].Value = 5;

                using (var reader = command.ExecuteReader())
                {
                    Assert.True(reader.Read());
                    Assert.Equal(3, reader.GetInt32(0));
                    Assert.Equal(5, reader.GetInt64(1));
                }

                command.Unprepare();
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1207")]
        public void Double_prepare_same_sql()
        {
            using var conn = OpenConnectionAndUnprepare();
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            cmd.Prepare();
            cmd.Prepare();
            AssertNumPreparedStatements(conn, 1);
            cmd.Unprepare();
            AssertNumPreparedStatements(conn, 0);
        }

        [SkippableFact]
        public void Double_prepare_different_sql()
        {
            using var conn = OpenConnectionAndUnprepare();
            using var cmd = new OpenGaussCommand();
            cmd.Connection = conn;

            cmd.CommandText = "SELECT 1";
            cmd.Prepare();
            cmd.ExecuteNonQuery();

            cmd.CommandText = "SELECT 2";
            cmd.Prepare();
            AssertNumPreparedStatements(conn, 2);
            cmd.ExecuteNonQuery();

            conn.UnprepareAll();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/395")]
        public void Across_close_open_same_connector()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(PrepareTests) + '.' + nameof(Across_close_open_same_connector)
            };
            using var conn = OpenConnectionAndUnprepare(csb);
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            cmd.Prepare();
            Assert.True(cmd.IsPrepared);
            var processId = conn.ProcessID;
            conn.Close();
            conn.Open();
            Assert.Equal(conn.ProcessID, processId);
            Assert.True(cmd.IsPrepared);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            cmd.Prepare();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            OpenGaussConnection.ClearPool(conn);
        }

        [SkippableFact]
        public void Across_close_open_different_connector()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(PrepareTests) + '.' + nameof(Across_close_open_different_connector)
            }.ToString();
            using var conn1 = new OpenGaussConnection(connString);
            using var conn2 = new OpenGaussConnection(connString);
            using var cmd = new OpenGaussCommand("SELECT 1", conn1);
            conn1.Open();
            cmd.Prepare();
            Assert.True(cmd.IsPrepared);
            var processId = conn1.ProcessID;
            conn1.Close();
            conn2.Open();
            conn1.Open();
            Assert.NotEqual(processId, conn1.ProcessID);
            Assert.False(cmd.IsPrepared);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());  // Execute unprepared
            cmd.Prepare();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            OpenGaussConnection.ClearPool(conn1);
        }

        [SkippableFact]
        public void Reuse_prepared_statement()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(PrepareTests) + '.' + nameof(Reuse_prepared_statement)
            }.ToString();
            using var conn1 = OpenConnection(connString);
            var preparedStatement = "";
            using (var cmd1 = new OpenGaussCommand("SELECT @p", conn1))
            {
                cmd1.Parameters.AddWithValue("p", 8);
                cmd1.Prepare();
                Assert.True(cmd1.IsPrepared);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, cmd1.ExecuteScalar());
                preparedStatement = cmd1.InternalBatchCommands[0].PreparedStatement!.Name!;
            }

            using (var cmd2 = new OpenGaussCommand("SELECT @p", conn1))
            {
                cmd2.Parameters.AddWithValue("p", 8);
                cmd2.Prepare();
                Assert.True(cmd2.IsPrepared);
                Assert.Equal(preparedStatement, cmd2.InternalBatchCommands[0].PreparedStatement!.Name);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, cmd2.ExecuteScalar());
            }
            OpenGaussConnection.ClearPool(conn1);
        }

        [SkippableFact]
        public void Legacy_batching()
        {
            using var conn = OpenConnectionAndUnprepare();
            using (var cmd = new OpenGaussCommand("SELECT 1; SELECT 2", conn))
            {
                cmd.Prepare();
                using (var reader = cmd.ExecuteReader())
                {
                    reader.Read();
                    Assert.Equal(1, reader.GetInt32(0));
                    reader.NextResult();
                    reader.Read();
                    Assert.Equal(2, reader.GetInt32(0));
                }
            }

            AssertNumPreparedStatements(conn, 2);

            using (var cmd = new OpenGaussCommand("SELECT 1; SELECT 2", conn))
            {
                cmd.Prepare();
                using (var reader = cmd.ExecuteReader())
                {
                    reader.Read();
                    Assert.Equal(1, reader.GetInt32(0));
                    reader.NextResult();
                    reader.Read();
                    Assert.Equal(2, reader.GetInt32(0));
                }
            }

            AssertNumPreparedStatements(conn, 2);
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Batch()
        {
            using var conn = OpenConnectionAndUnprepare();
            using (var batch = new OpenGaussBatch(conn) { BatchCommands = { new("SELECT 1"), new("SELECT 2") } })
            {
                batch.Prepare();
                using (var reader = batch.ExecuteReader())
                {
                    reader.Read();
                    Assert.Equal(1, reader.GetInt32(0));
                    reader.NextResult();
                    reader.Read();
                    Assert.Equal(2, reader.GetInt32(0));
                }
            }

            using (var cmd = new OpenGaussCommand("SELECT 1; SELECT 2", conn))
            {
                cmd.Prepare();
                using (var reader = cmd.ExecuteReader())
                {
                    reader.Read();
                    Assert.Equal(1, reader.GetInt32(0));
                    reader.NextResult();
                    reader.Read();
                    Assert.Equal(2, reader.GetInt32(0));
                }
            }

            AssertNumPreparedStatements(conn, 2);

            using (var cmd = new OpenGaussCommand("SELECT 1; SELECT 2", conn))
            {
                cmd.Prepare();
                using (var reader = cmd.ExecuteReader())
                {
                    reader.Read();
                    Assert.Equal(1, reader.GetInt32(0));
                    reader.NextResult();
                    reader.Read();
                    Assert.Equal(2, reader.GetInt32(0));
                }
            }

            AssertNumPreparedStatements(conn, 2);
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void One_command_same_sql_twice()
        {
            using var conn = OpenConnectionAndUnprepare();
            using var cmd = new OpenGaussCommand("SELECT 1; SELECT 1", conn);
            cmd.Prepare();
            AssertNumPreparedStatements(conn, 1);
            cmd.ExecuteNonQuery();
            cmd.Unprepare();
        }

        [SkippableFact]
        public void One_command_same_sql_auto_prepare()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 5,
                AutoPrepareMinUsages = 2
            };
            using var conn = OpenConnectionAndUnprepare(csb);
            var sql = new StringBuilder();
            for (var i = 0; i < 2 + 1; i++)
                sql.Append("SELECT 1;");
            using (var cmd = new OpenGaussCommand(sql.ToString(), conn))
                cmd.ExecuteNonQuery();
            AssertNumPreparedStatements(conn, 1);
        }

        [SkippableFact]
        public void One_command_same_sql_twice_with_params()
        {
            using var conn = OpenConnectionAndUnprepare();
            using var cmd = new OpenGaussCommand("SELECT @p1; SELECT @p2", conn);
            cmd.Parameters.Add("p1", OpenGaussDbType.Integer);
            cmd.Parameters.Add("p2", OpenGaussDbType.Integer);
            cmd.Prepare();
            AssertNumPreparedStatements(conn, 1);

            cmd.Parameters[0].Value = 8;
            cmd.Parameters[1].Value = 9;
            using (var reader = cmd.ExecuteReader())
            {
                Assert.True(reader.Read());
                Assert.Equal(8, reader.GetInt32(0));
                Assert.True(reader.NextResult());
                Assert.True(reader.Read());
                Assert.Equal(9, reader.GetInt32(0));
                Assert.False(reader.NextResult());
            }

            cmd.Unprepare();
        }

        [SkippableFact]
        public void Unprepare_via_different_command()
        {
            using var conn = OpenConnectionAndUnprepare();
            using var cmd1 = new OpenGaussCommand("SELECT 1; SELECT 2", conn);
            using var cmd2 = new OpenGaussCommand("SELECT 2; SELECT 3", conn);
            cmd1.Prepare();
            cmd2.Prepare();
            // Both commands reference the same prepared statement
            AssertNumPreparedStatements(conn, 3);
            cmd2.Unprepare();
            AssertNumPreparedStatements(conn, 1);
            Assert.False(cmd1.IsPrepared);  // Only partially prepared, so no
            cmd1.ExecuteNonQuery();
            cmd1.Unprepare();
            AssertNumPreparedStatements(conn, 0);
            Assert.False(cmd1.IsPrepared);
            cmd1.ExecuteNonQuery();

            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Overloaded_sql()
        {
            using var conn = OpenConnectionAndUnprepare();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add("p", OpenGaussDbType.Integer);
                cmd.Prepare();
                Assert.True(cmd.IsPrepared);
            }
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.AddWithValue("p", OpenGaussDbType.Text, "foo");
                cmd.Prepare();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", cmd.ExecuteScalar());
                Assert.False(cmd.IsPrepared);
            }

            // SQL overloading is a pretty rare/exotic scenario. Handling it properly would involve keying
            // prepared statements not just by SQL but also by the parameter types, which would pointlessly
            // increase allocations. Instead, the second execution simply reuns unprepared
            AssertNumPreparedStatements(conn, 1);
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Many_statements_on_unprepare()
        {
            using var conn = OpenConnectionAndUnprepare();
            using var cmd = new OpenGaussCommand();
            cmd.Connection = conn;
            var sb = new StringBuilder();
            for (var i = 0; i < conn.Settings.WriteBufferSize; i++)
                sb.Append("SELECT 1;");
            cmd.CommandText = sb.ToString();
            cmd.Prepare();
            cmd.Unprepare();
        }

        [SkippableFact]
        public void IsPrepared_is_false_after_changing_CommandText()
        {
            using var conn = OpenConnectionAndUnprepare();
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            cmd.Prepare();
            AssertNumPreparedStatements(conn, 1);
            cmd.CommandText = "SELECT 2";
            Assert.False(cmd.IsPrepared);
            cmd.ExecuteNonQuery();
            Assert.False(cmd.IsPrepared);
            AssertNumPreparedStatements(conn, 1);
            cmd.Unprepare();
        }

        [SkippableFact]
        public void Persistent_across_commands()
        {
            using var conn = OpenConnectionAndUnprepare();
            AssertNumPreparedStatements(conn, 0);

            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                cmd.Prepare();
                AssertNumPreparedStatements(conn, 1);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            }
            AssertNumPreparedStatements(conn, 1);

            var stmtName = GetPreparedStatements(conn).Single();

            // Rerun the test using the persistent prepared statement
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                cmd.Prepare();
                Assert.True(cmd.IsPrepared);
                AssertNumPreparedStatements(conn, 1);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            }
            AssertNumPreparedStatements(conn, 1);
            Assert.Equal(stmtName, GetPreparedStatements(conn).Single());
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Persistent_across_connections()
        {
            var connSettings = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Persistent_across_connections)
            };

            using var conn = OpenConnectionAndUnprepare(connSettings);
            var processId = conn.ProcessID;

            AssertNumPreparedStatements(conn, 0);
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                cmd.Prepare();

            var stmtName = GetPreparedStatements(conn).Single();
            conn.Close();

            conn.Open();
            Assert.Equal(processId, conn.ProcessID);

            AssertNumPreparedStatements(conn, 1, "Prepared statement deallocated");
            Assert.Equal(stmtName, GetPreparedStatements(conn).Single());

            // Rerun the test using the persistent prepared statement
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                cmd.Prepare();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.ExecuteScalar());
            }
            AssertNumPreparedStatements(conn, 1, "Prepared statement deallocated");
            Assert.Equal(stmtName, GetPreparedStatements(conn).Single());

            OpenGaussConnection.ClearPool(conn);
        }

        [SkippableFact]
        public void Persistent_double_prepare_command_unchanged()
        {
            using var conn = OpenConnectionAndUnprepare();
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                cmd.Prepare();
                cmd.ExecuteNonQuery();
                var stmtName = GetPreparedStatements(conn).Single();
                cmd.Prepare();
                cmd.ExecuteNonQuery();
                AssertNumPreparedStatements(conn, 1, "Unexpected count of prepared statements");
                Assert.Equal(stmtName, GetPreparedStatements(conn).Single());
            }
            AssertNumPreparedStatements(conn, 1, "Persistent prepared statement deallocated");
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Persistent_double_prepare_command_changed()
        {
            using var conn = OpenConnectionAndUnprepare();
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                cmd.Prepare();
                cmd.ExecuteNonQuery();
                cmd.CommandText = "SELECT 2";
                AssertNumPreparedStatements(conn, 1);
                cmd.Prepare();
                AssertNumPreparedStatements(conn, 2);
                cmd.ExecuteNonQuery();
            }
            AssertNumPreparedStatements(conn, 2);
            conn.UnprepareAll();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2665")]
        public void Prepared_command_failure()
        {
            using var conn = OpenConnection();

            using (var command = new OpenGaussCommand("INSERT INTO test_table (id) VALUES (1)", conn))
                Assert.Throws<PostgresException>(() => command.Prepare());

            conn.ExecuteNonQuery("CREATE TEMP TABLE test_table (id integer)");

            using (var command = new OpenGaussCommand("INSERT INTO test_table (id) VALUES (1)", conn))
            {
                command.Prepare();
                command.ExecuteNonQuery();
            }
        }

        /*
        [Test]
        public void Unpersist()
        {
            using (var conn = OpenConnectionAndUnprepare())
            {
                using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                    cmd.Prepare(true);

                // Unpersist via a different command
                using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                {
                    cmd.Prepare(true);
                    cmd.Unpersist();
                    AssertNumPreparedStatements(conn, 0);
                }

                // Repersist
                using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                {
                    cmd.Prepare(true);
                    Assert.That(cmd.ExecuteScalar(), Is.EqualTo(1));
                    cmd.Unpersist();
                    AssertNumPreparedStatements(conn, 0);
                }

                // Unpersist via an unprepared command
                using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                    cmd.Prepare(true);
                using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                    cmd.Unpersist();
                AssertNumPreparedStatements(conn, 0);

                // Unpersist via a prepared but unpersisted command
                using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                    cmd.Prepare(true);
                using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                {
                    cmd.Prepare(false);
                    cmd.Unpersist();
                }
                AssertNumPreparedStatements(conn, 0);
            }
        }

        [Test]
        public void Same_sql_different_params()
        {
            using (var conn = OpenConnectionAndUnprepare())
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                throw new NotImplementedException("Problem: currentl setting OpenGaussParameter.Value clears/invalidates...");
                cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType.Integer));
                cmd.Prepare(true);

                cmd.Parameters[0].OpenGaussDbType = OpenGaussDbType.Text;
                Assert.That(cmd.IsPrepared, Is.False);
                cmd.Prepare(true);
                using (var crapCmd = new OpenGaussCommand("SELECT name,statement,parameter_types::TEXT[] FROM pg_prepared_statements", conn))
                using (var reader = crapCmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        Console.WriteLine($"Statement: {reader.GetString(0)}, {reader.GetString(1)}");
                        foreach (var p in reader.GetFieldValue<string[]>(2))
                        {
                            Console.WriteLine("  Param: " + p);
                        }
                    }
                }
                //AssertNumPreparedStatements(conn, 2);
                cmd.Parameters[0].Value = "hello";
                Console.WriteLine(cmd.ExecuteScalar());
            }
        }
        */

        [SkippableFact]
        public void Invalid_statement()
        {
            using var conn = OpenConnection();
            var cmd = new OpenGaussCommand("sele", conn);
            {
                var __ex = Assert.Throws<PostgresException>(() => cmd.Prepare());
            }

        }

        [SkippableFact]
        public void Prepare_multiple_commands_with_parameters()
        {
            using var conn = OpenConnection();
            using var cmd1 = new OpenGaussCommand("SELECT @p1;", conn);
            using var cmd2 = new OpenGaussCommand("SELECT @p1; SELECT @p2;", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Integer);
            var p21 = new OpenGaussParameter("p1", OpenGaussDbType.Text);
            var p22 = new OpenGaussParameter("p2", OpenGaussDbType.Text);
            cmd1.Parameters.Add(p1);
            cmd2.Parameters.Add(p21);
            cmd2.Parameters.Add(p22);
            cmd1.Prepare();
            cmd2.Prepare();
            p1.Value = 8;
            p21.Value = "foo";
            p22.Value = "bar";
            using (var reader1 = cmd1.ExecuteReader())
            {
                Assert.True(reader1.Read());
                Assert.Equal(8, reader1.GetInt32(0));
            }
            using (var reader2 = cmd2.ExecuteReader())
            {
                Assert.True(reader2.Read());
                Assert.Equal("foo", reader2.GetString(0));
                Assert.True(reader2.NextResult());
                Assert.True(reader2.Read());
                Assert.Equal("bar", reader2.GetString(0));
            }
        }

        [SkippableFact]
        public void Multiplexing_not_supported()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString) { Multiplexing = true };
            using var conn = OpenConnection(builder);
            using var cmd = new OpenGaussCommand("SELECT 1", conn);

            {
                var __ex = Assert.Throws<NotSupportedException>(() => cmd.Prepare());
            }

            {
                var __ex = Assert.Throws<NotSupportedException>(() => conn.UnprepareAll());
            }

        }

        OpenGaussConnection OpenConnectionAndUnprepare(string? connectionString = null)
        {
            var conn = OpenConnection(connectionString);
            conn.UnprepareAll();
            return conn;
        }

        OpenGaussConnection OpenConnectionAndUnprepare(OpenGaussConnectionStringBuilder csb)
            => OpenConnectionAndUnprepare(csb.ToString());

        void AssertNumPreparedStatements(OpenGaussConnection conn, int expected)
            => OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, conn.ExecuteScalar("SELECT COUNT(*) FROM pg_prepared_statements WHERE statement NOT LIKE '%FROM pg_prepared_statements%'"));

        void AssertNumPreparedStatements(OpenGaussConnection conn, int expected, string message)
            => OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, conn.ExecuteScalar("SELECT COUNT(*) FROM pg_prepared_statements WHERE statement NOT LIKE '%FROM pg_prepared_statements%'"));

        List<string> GetPreparedStatements(OpenGaussConnection conn)
        {
            var statements = new List<string>();
            using var cmd = new OpenGaussCommand("SELECT name FROM pg_prepared_statements WHERE statement NOT LIKE '%FROM pg_prepared_statement%'", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                statements.Add(reader.GetString(0));
            return statements;
        }
    }
}
