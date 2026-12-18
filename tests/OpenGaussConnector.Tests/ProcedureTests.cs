using System;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Live coverage for explicit CALL and procedure parameter directions on PG/A.
    /// B mode has a different stored-procedure dialect and is covered separately.
    /// </summary>
    [TestFixture]
    public class ProcedureTests : TestBase
    {
        [Test]
        public async Task Explicit_CALL_returns_OUT_parameter()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.B)
                Assert.Ignore("B mode stored-procedure syntax is different");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_out_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(IN a int, OUT b int) LANGUAGE plpgsql AS $$ BEGIN b := a + 1; END; $$");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(@a, NULL)", conn);
                cmd.Parameters.AddWithValue("a", 5);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(reader.GetInt32(0), Is.EqualTo(6));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [Test]
        public async Task Explicit_CALL_returns_INOUT_parameter()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.B)
                Assert.Ignore("B mode stored-procedure syntax is different");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_inout_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(INOUT a int) LANGUAGE plpgsql AS $$ BEGIN a := a * 2; END; $$");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(@a)", conn);
                cmd.Parameters.AddWithValue("a", 21);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(reader.GetInt32(0), Is.EqualTo(42));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [Test]
        public async Task Explicit_CALL_returns_refcursor_that_can_be_fetched()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.B)
                Assert.Ignore("B mode stored-procedure syntax is different");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_cur_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(INOUT c refcursor) LANGUAGE plpgsql AS $$ BEGIN OPEN c FOR SELECT 42 AS v; END; $$");
                await using var tx = await conn.BeginTransactionAsync();
                string portal;
                await using (var call = new OpenGaussCommand($"CALL {procedure}(NULL)", conn, tx))
                await using (var reader = await call.ExecuteReaderAsync())
                {
                    Assert.That(await reader.ReadAsync(), Is.True);
                    portal = reader.GetString(0);
                }

                {
                    await using var fetch = new OpenGaussCommand($"FETCH ALL FROM \"{portal.Replace("\"", "\"\"")}\"", conn, tx);
                    await using var rows = await fetch.ExecuteReaderAsync();
                    Assert.That(await rows.ReadAsync(), Is.True);
                    Assert.That(rows.GetInt32(0), Is.EqualTo(42));
                }
                await tx.RollbackAsync();
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [Test]
        public async Task B_mode_single_query_procedure_returns_its_row()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Ignore("Requires a B-mode database in OPENGAUSS_TEST_DB");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_b_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(IN a int) SELECT a + 1 AS b");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(@a)", conn);
                cmd.Parameters.AddWithValue("a", 5);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(Convert.ToInt64(reader.GetValue(0)), Is.EqualTo(6L));
                Assert.That(await reader.ReadAsync(), Is.False);
                Assert.That(await reader.NextResultAsync(), Is.False);
                Assert.That(reader.RecordsAffected, Is.EqualTo(-1));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [Test]
        public async Task B_mode_single_query_procedure_with_OUT_uses_a_uservar()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Ignore("Requires a B-mode database in OPENGAUSS_TEST_DB");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_bout_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(IN a int, OUT b int) SELECT a + 1");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(5, @b)", conn);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(Convert.ToInt64(reader.GetValue(0)), Is.EqualTo(6L));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [Test]
        public async Task B_mode_single_query_procedure_with_INOUT_uses_a_uservar()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Ignore("Requires a B-mode database in OPENGAUSS_TEST_DB");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_binout_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(INOUT a int) SELECT a * 2 AS a");
                await conn.ExecuteNonQueryAsync("SET @a = 21");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(@a)", conn);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.That(await reader.ReadAsync(), Is.True);
                Assert.That(Convert.ToInt64(reader.GetValue(0)), Is.EqualTo(42L));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }
    }
}
