using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{

    public class AutoPrepareTests : TestBase
    {
        [SkippableFact]
        public void Basic()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            };

            using var conn = OpenConnection(csb);
            using var checkCmd = new OpenGaussCommand(CountPreparedStatements, conn);
            checkCmd.Prepare();

            conn.ExecuteNonQuery("SELECT 1");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, checkCmd.ExecuteScalar());

            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                Assert.False(cmd.IsPrepared);
                cmd.ExecuteScalar();
                Assert.True(cmd.IsPrepared);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
                cmd.ExecuteScalar();
                Assert.True(cmd.IsPrepared);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
            }

            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            {
                cmd.ExecuteScalar();
                Assert.True(cmd.IsPrepared);
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Recycle()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Recycle),
                AutoPrepareMinUsages = 2,
                MaxAutoPrepare = 2
            };

            using var conn = OpenConnection(csb);
            using var checkCmd = new OpenGaussCommand(CountPreparedStatements, conn);
            checkCmd.Prepare();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, checkCmd.ExecuteScalar());
            var cmd1 = new OpenGaussCommand("SELECT 1", conn);
            cmd1.ExecuteNonQuery(); cmd1.ExecuteNonQuery();
            Assert.True(cmd1.IsPrepared);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
            Thread.Sleep(10);

            var cmd2 = new OpenGaussCommand("SELECT 2", conn);
            cmd2.ExecuteNonQuery(); cmd2.ExecuteNonQuery();
            Assert.True(cmd2.IsPrepared);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2, checkCmd.ExecuteScalar());

            // Use cmd1 to make cmd2 the lru
            Thread.Sleep(1);
            cmd1.ExecuteNonQuery();

            // Cause another statement to be autoprepared. This should eject cmd2.
            conn.ExecuteNonQuery("SELECT 3"); conn.ExecuteNonQuery("SELECT 3");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2, checkCmd.ExecuteScalar());

            cmd2.ExecuteNonQuery();
            Assert.False(cmd2.IsPrepared);
            using (var getTextCmd = new OpenGaussCommand("SELECT statement FROM pg_prepared_statements WHERE statement NOT LIKE '%COUNT%' ORDER BY statement", conn))
            using (var reader = getTextCmd.ExecuteReader())
            {
                Assert.True(reader.Read());
                Assert.Equal("SELECT 1", reader.GetString(0));
                Assert.True(reader.Read());
                Assert.Equal("SELECT 3", reader.GetString(0));
            }
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Persist()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Persist),
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            }.ToString();
            try
            {
                using (var conn = OpenConnection(connString))
                using (var checkCmd = new OpenGaussCommand(CountPreparedStatements, conn))
                {
                    checkCmd.Prepare();
                    conn.ExecuteNonQuery("SELECT 1"); conn.ExecuteNonQuery("SELECT 1");
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
                }

                // We now have two prepared statements which should be persisted

                using (var conn = OpenConnection(connString))
                using (var checkCmd = new OpenGaussCommand(CountPreparedStatements, conn))
                {
                    checkCmd.Prepare();
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
                    using (var cmd = new OpenGaussCommand("SELECT 1", conn))
                    {
                        cmd.ExecuteScalar();
                        //Assert.That(cmd.IsPrepared);
                    }
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
                }
            }
            finally
            {
                using var conn = new OpenGaussConnection(connString);
                OpenGaussConnection.ClearPool(conn);
            }
        }

        [SkippableFact]
        public async Task Positional_parameter()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                AutoPrepareMinUsages = 2,
                MaxAutoPrepare = 2
            };

            using var pool = CreateTempPool(csb, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            await using var checkCmd = new OpenGaussCommand(CountPreparedStatements, conn);
            await checkCmd.PrepareAsync();

            await using var cmd = new OpenGaussCommand("SELECT $1", conn);
            cmd.Parameters.Add(new OpenGaussParameter { OpenGaussDbType = OpenGaussDbType.Integer, Value = 8 });

            Assert.False(cmd.IsPrepared);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await cmd.ExecuteScalarAsync());
            Assert.False(cmd.IsPrepared);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await cmd.ExecuteScalarAsync());
            Assert.True(cmd.IsPrepared);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await cmd.ExecuteScalarAsync());
            Assert.True(cmd.IsPrepared);
        }

        [SkippableFact]
        public void Promote_auto_to_explicit()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            };
            using var conn = OpenConnection(csb);
            using var checkCmd = new OpenGaussCommand(CountPreparedStatements, conn);
            using var cmd1 = new OpenGaussCommand("SELECT 1", conn);
            using var cmd2 = new OpenGaussCommand("SELECT 1", conn);
            checkCmd.Prepare();

            cmd1.ExecuteNonQuery(); cmd1.ExecuteNonQuery();
            // cmd1 is now autoprepared
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
            Assert.Equal(2, conn.Connector!.PreparedStatementManager.NumPrepared);

            // Promote (replace) the autoprepared statement with an explicit one.
            cmd2.Prepare();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
            Assert.Equal(2, conn.Connector.PreparedStatementManager.NumPrepared);

            // cmd1's statement is no longer valid (has been closed), make sure it still works (will run unprepared)
            cmd2.ExecuteScalar();
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Candidate_eject()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 3
            };
            using var conn = OpenConnection(csb);
            using var cmd = new OpenGaussCommand();
            cmd.Connection = conn;

            for (var i = 0; i < PreparedStatementManager.CandidateCount; i++)
            {
                cmd.CommandText = $"SELECT {i}";
                cmd.ExecuteNonQuery();
                Thread.Sleep(1);
            }

            // The candidate list is now full with single-use statements.

            cmd.CommandText = $"SELECT 'double_use'";
            cmd.ExecuteNonQuery(); cmd.ExecuteNonQuery();
            // We now have a single statement that has been used twice.

            for (var i = PreparedStatementManager.CandidateCount; i < PreparedStatementManager.CandidateCount * 2; i++)
            {
                cmd.CommandText = $"SELECT {i}";
                cmd.ExecuteNonQuery();
                Thread.Sleep(1);
            }

            // The new single-use statements should have ejected all previous single-use statements
            cmd.CommandText = "SELECT 1";
            cmd.ExecuteNonQuery(); cmd.ExecuteNonQuery();
            Assert.False(cmd.IsPrepared);

            // But the double-use statement should still be there
            cmd.CommandText = "SELECT 'double_use'";
            cmd.ExecuteNonQuery();
            Assert.True(cmd.IsPrepared);

            conn.UnprepareAll();
        }

        [SkippableFact]
        public void One_command_same_sql_twice()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            };
            using var conn = OpenConnection(csb);
            using var checkCmd = new OpenGaussCommand(CountPreparedStatements, conn);
            using var cmd = new OpenGaussCommand("SELECT 1; SELECT 1; SELECT 1; SELECT 1", conn);
            //cmd.Prepare();
            //Assert.That(cmd.IsPrepared, Is.True);
            cmd.ExecuteNonQuery();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Across_close_open_different_connector()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(AutoPrepareTests) + '.' + nameof(Across_close_open_different_connector),
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            }.ToString();
            using var conn1 = new OpenGaussConnection(connString);
            using var conn2 = new OpenGaussConnection(connString);
            using var cmd = new OpenGaussCommand("SELECT 1", conn1);
            conn1.Open();
            cmd.ExecuteNonQuery(); cmd.ExecuteNonQuery();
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
        public void Unprepare_all()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            };

            using var conn = OpenConnection(csb);
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            cmd.Prepare();  // Explicit
            conn.ExecuteNonQuery("SELECT 2"); conn.ExecuteNonQuery("SELECT 2");  // Auto
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2, conn.ExecuteScalar(CountPreparedStatements));
            conn.UnprepareAll();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, conn.ExecuteScalar(CountPreparedStatements));
        }

        [SkippableFact]
        public void Overloaded_sql()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            };
            using var conn = OpenConnection(csb);
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.AddWithValue("p", OpenGaussDbType.Integer, 8);
                cmd.ExecuteNonQuery();
                cmd.ExecuteNonQuery();
                Assert.True(cmd.IsPrepared);
            }
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.AddWithValue("p", OpenGaussDbType.Text, "foo");
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", cmd.ExecuteScalar());
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", cmd.ExecuteScalar());
                Assert.False(cmd.IsPrepared);
            }

            // SQL overloading is a pretty rare/exotic scenario. Handling it properly would involve keying
            // prepared statements not just by SQL but also by the parameter types, which would pointlessly
            // increase allocations. Instead, the second execution simply runs unprepared.
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar("SELECT COUNT(*) FROM pg_prepared_statements"));
            conn.UnprepareAll();
        }

        [SkippableFact]
        public void Derive_parameters_for_auto_prepared_statement()
        {
            const string query = "SELECT @p::integer";
            const int answer = 42;
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            };
            using var conn = OpenConnection(csb);
            using var checkCmd = new OpenGaussCommand(CountPreparedStatements, conn);
            using var cmd = new OpenGaussCommand(query, conn);
            checkCmd.Prepare();
            cmd.Parameters.AddWithValue("@p", OpenGaussDbType.Integer, answer);
            cmd.ExecuteNonQuery(); cmd.ExecuteNonQuery(); // cmd1 is now autoprepared
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, checkCmd.ExecuteScalar());
            Assert.Equal(2, conn.Connector!.PreparedStatementManager.NumPrepared);

            // Derive parameters for the already autoprepared statement
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Single(cmd.Parameters);
            Assert.Equal("p", cmd.Parameters[0].ParameterName);

            // DeriveParameters should have silently unprepared the autoprepared statements
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, checkCmd.ExecuteScalar());
            Assert.Equal(1, conn.Connector.PreparedStatementManager.NumPrepared);

            cmd.Parameters["@p"].Value = answer;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(answer, cmd.ExecuteScalar());

            conn.UnprepareAll();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2644")]
        public void Row_description_properly_cloned()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            };
            using var conn = OpenConnection(csb);
            using var cmd1 = new OpenGaussCommand("SELECT 1 AS foo", conn);
            using var cmd2 = new OpenGaussCommand("SELECT 1 AS bar", conn);

            cmd1.ExecuteNonQuery();
            cmd1.ExecuteNonQuery();  // Query is now auto-prepared
            cmd2.ExecuteNonQuery();
            using (var reader = cmd1.ExecuteReader())
                Assert.Equal("foo", reader.GetName(0));

            conn.UnprepareAll();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3106")]
        public async Task Dont_auto_prepare_more_than_max_statements_in_batch()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 50,
            };

            using var _ = CreateTempPool(builder.ToString(), out var connectionString);
            await using var connection = new OpenGaussConnection(connectionString);
            await connection.OpenAsync();
            for (var i = 0; i < 100; i++)
            {
                using var command = connection.CreateCommand();
                command.CommandText = string.Join("", Enumerable.Range(0, 100).Select(n => $"SELECT {n};"));
                await command.ExecuteNonQueryAsync();
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3106")]
        public async Task Dont_auto_prepare_more_than_max_statements_in_batch_random()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
            };

            await using var connection = new OpenGaussConnection(builder.ToString());
            await connection.OpenAsync();
            var random = new Random(1);
            for (var i = 0; i < 100; i++)
            {
                using var command = connection.CreateCommand();
                command.CommandText = string.Join("", Enumerable.Range(0, 100).Select(n => $"SELECT {random.Next(200)};"));
                await command.ExecuteNonQueryAsync();
            }
        }

        [SkippableFact]
        public async Task Replace_and_execute_within_same_batch()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 1,
                AutoPrepareMinUsages = 2
            };

            using var _ = CreateTempPool(builder.ToString(), out var connectionString);
            await using var connection = new OpenGaussConnection(connectionString);
            await connection.OpenAsync();
            for (var i = 0; i < 2; i++)
                await connection.ExecuteNonQueryAsync("SELECT 1");

            // SELECT 1 is now auto-prepared and occupying the only slot.
            // Within the same batch, cause another SQL to replace it, and then execute it.
            await connection.ExecuteNonQueryAsync("SELECT 2; SELECT 2; SELECT 1");
        }

        // Exclude some internal OpenGauss queries which include pg_type as well as the count statement itself
        const string CountPreparedStatements = @"
SELECT COUNT(*) FROM pg_prepared_statements
    WHERE statement NOT LIKE '%pg_prepared_statements%'
    AND statement NOT LIKE '%pg_type%'";

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2665")]
        public void Auto_prepared_command_failure()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 10,
                AutoPrepareMinUsages = 2
            };
            using var conn = OpenConnection(csb);

            conn.ExecuteNonQuery("CREATE TEMP TABLE test_table (id integer)");

            using (var command = new OpenGaussCommand("INSERT INTO test_table (id) VALUES (1)", conn))
            {
                command.ExecuteNonQuery();
                conn.ExecuteNonQuery("DROP TABLE test_table");
                Assert.Throws<PostgresException>(() => command.ExecuteNonQuery());
            }

            conn.ExecuteNonQuery("CREATE TEMP TABLE test_table (id integer)");

            using (var command = new OpenGaussCommand("INSERT INTO test_table (id) VALUES (1)", conn))
            {
                command.ExecuteNonQuery();
                command.ExecuteNonQuery();
            }

            conn.UnprepareAll();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3002")]
        public void Replace_with_bad_sql()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 2,
                AutoPrepareMinUsages = 1
            };

            using var conn = OpenConnection(csb);
            conn.UnprepareAll();

            conn.ExecuteNonQuery("SELECT 1");
            conn.ExecuteNonQuery("SELECT 2");

            // Attempt to replace SELECT 1, but fail because of bad SQL.
            // Because of the issue, PreparedStatementManager.NumPrepared is reduced from 2 to 1
            {
                var __ex = Assert.Throws<PostgresException>(() => conn.ExecuteNonQuery("SELECTBAD"));
                Assert.Equal("42601", __ex.SqlState);
            }

            // Prevent SELECT 2 from being the LRU
            conn.ExecuteNonQuery("SELECT 2");
            // And attempt to replace again, reducing PreparedStatementManager.NumPrepared to 0
            {
                var __ex = Assert.Throws<PostgresException>(() => conn.ExecuteNonQuery("SELECTBAD"));
                Assert.Equal("42601", __ex.SqlState);
            }


            // Since PreparedStatementManager.NumPrepared is 0, OpenGauss will now send DISCARD ALL, but our internal state thinks
            // SELECT 2 is still prepared.
            conn.Close();
            conn.Open();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2, conn.ExecuteScalar("SELECT 2"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/4082")]
        public void Batch_statement_execution_error_cleanup()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxAutoPrepare = 2,
                AutoPrepareMinUsages = 1
            };

            using var _ = CreateTempPool(csb, out var connectionString);
            using var conn = OpenConnection(connectionString);

            // Create a function we can use to raise an error with a single statement
            conn.ExecuteNonQuery(@"
                CREATE OR REPLACE FUNCTION pg_temp.emit_exception() RETURNS VOID AS
                    'BEGIN RAISE EXCEPTION ''testexception'' USING ERRCODE = ''12345'', DETAIL = ''testdetail''; END;'
                LANGUAGE 'plpgsql';
            ");

            conn.UnprepareAll();

            // Occupy _auto1 and _auto2
            conn.ExecuteNonQuery("SELECT 1");
            conn.ExecuteNonQuery("SELECT 2");

            // Execute two new SELECTs which will replace the above two. _auto1 will now contain SELECT pg_temp.emit_exception()
            // and _auto2 will contain SELECT 4. Note that they must be in this order because only the statements following
            // the error-triggering statement will be unprepared.
            //
            // We expect error 12345. Prior to the error being raised, the SELECT pg_temp.emit_exception will be successfully prepared
            // and the previous _auto1 (SELECT 1) will be successfully closed. However, the subsequent SELECT 4 will not be prepared,
            // and the previous _auto2 (SELECT 2) will not be properly closed. SELECT 4 will then be unprepared.
            {
                var __ex = Assert.Throws<PostgresException>(() => conn.ExecuteNonQuery("SELECT pg_temp.emit_exception(); SELECT 4"));
                Assert.Equal("12345", __ex.SqlState);
            }


            // The PreparedStatementManager prioritises replacement of unprepared statements, so we know this will replace SELECT 4 in
            // _auto2. The code previously assumed that cleanup was never required when replacing an unprepared statement (since it
            // was never prepared in PG) and this is true in most cases. However, in this case, SELECT 3 needs to logically replace
            // SELECT 2.
            //
            // Due to the bug, _auto2 never gets cleaned up and this throws a 42P05 (prepared statement "_auto2" already exists)
            // when we try to use that slot
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3, conn.ExecuteScalar("SELECT 3"));
        }

        void DumpPreparedStatements(OpenGaussConnection conn)
        {
            using var cmd = new OpenGaussCommand("SELECT name,statement FROM pg_prepared_statements", conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                Console.WriteLine($"{reader.GetString(0)}: {reader.GetString(1)}");
        }
    }
}
