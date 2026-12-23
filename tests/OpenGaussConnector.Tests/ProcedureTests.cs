using System;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Live coverage for explicit CALL and procedure parameter directions on PG/A.
    /// B mode has a different stored-procedure dialect and is covered separately.
    /// </summary>
    public class ProcedureTests : TestBase
    {
        [SkippableFact]
        public async Task Explicit_CALL_returns_OUT_parameter()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.B)
                Skip.If(true, "B mode stored-procedure syntax is different");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_out_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(IN a int, OUT b int) LANGUAGE plpgsql AS $$ BEGIN b := a + 1; END; $$");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(@a, NULL)", conn);
                cmd.Parameters.AddWithValue("a", 5);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal(6, reader.GetInt32(0));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [SkippableFact]
        public async Task Explicit_CALL_returns_INOUT_parameter()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.B)
                Skip.If(true, "B mode stored-procedure syntax is different");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_inout_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(INOUT a int) LANGUAGE plpgsql AS $$ BEGIN a := a * 2; END; $$");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(@a)", conn);
                cmd.Parameters.AddWithValue("a", 21);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                Assert.Equal(42, reader.GetInt32(0));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [SkippableFact]
        public async Task Explicit_CALL_returns_refcursor_that_can_be_fetched()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode == OpenGaussCompatibilityMode.B)
                Skip.If(true, "B mode stored-procedure syntax is different");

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
                    Assert.True(await reader.ReadAsync());
                    portal = reader.GetString(0);
                }

                {
                    await using var fetch = new OpenGaussCommand($"FETCH ALL FROM \"{portal.Replace("\"", "\"\"")}\"", conn, tx);
                    await using var rows = await fetch.ExecuteReaderAsync();
                    Assert.True(await rows.ReadAsync());
                    Assert.Equal(42, rows.GetInt32(0));
                }
                await tx.RollbackAsync();
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [SkippableFact]
        public async Task B_mode_single_query_procedure_returns_its_row()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Skip.If(true, "Requires a B-mode database in OPENGAUSS_TEST_DB");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_b_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(IN a int) SELECT a + 1 AS b");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(@a)", conn);
                cmd.Parameters.AddWithValue("a", 5);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(6L, Convert.ToInt64(reader.GetValue(0)));
                Assert.False(await reader.ReadAsync());
                Assert.False(await reader.NextResultAsync());
                Assert.Equal(-1, reader.RecordsAffected);
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [SkippableFact]
        public async Task B_mode_single_query_procedure_with_OUT_uses_a_uservar()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Skip.If(true, "Requires a B-mode database in OPENGAUSS_TEST_DB");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_bout_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(IN a int, OUT b int) SELECT a + 1");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(5, @b)", conn);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(6L, Convert.ToInt64(reader.GetValue(0)));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }

        [SkippableFact]
        public async Task B_mode_single_query_procedure_with_INOUT_uses_a_uservar()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Skip.If(true, "Requires a B-mode database in OPENGAUSS_TEST_DB");

            var procedure = TestUtil.GetUniqueIdentifier("proc_e08_binout_");
            try
            {
                await conn.ExecuteNonQueryAsync(
                    $"CREATE OR REPLACE PROCEDURE {procedure}(INOUT a int) SELECT a * 2 AS a");
                await conn.ExecuteNonQueryAsync("SET @a = 21");
                await using var cmd = new OpenGaussCommand($"CALL {procedure}(@a)", conn);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(await reader.ReadAsync());
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42L, Convert.ToInt64(reader.GetValue(0)));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP PROCEDURE IF EXISTS {procedure}");
            }
        }
    }
}
