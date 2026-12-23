using System;
using System.Transactions;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{

    public class MultiplexingKeepAliveTests : TestBase
    {
        [SkippableFact]
        public async System.Threading.Tasks.Task Idle_multiplexed_connector_survives_keepalive()
        {
            using var pool = CreatePool(out var connectionString);
            using var conn = new OpenGaussConnection(connectionString);
            await conn.OpenAsync();

            await conn.ExecuteNonQueryAsync(
                "CREATE TEMP TABLE keepalive_probe (value INT); INSERT INTO keepalive_probe VALUES (1)");
            await System.Threading.Tasks.Task.Delay(2200);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1L, Convert.ToInt64(await conn.ExecuteScalarAsync("SELECT COUNT(*) FROM keepalive_probe")));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async System.Threading.Tasks.Task Keepalive_works_while_multiplexed_connection_is_enlisted()
        {
            using var pool = CreatePool(out var connectionString);
            using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
            using var conn = new OpenGaussConnection(connectionString);
            await conn.OpenAsync();

            var table = "keepalive_probe_" + Guid.NewGuid().ToString("N");
            await conn.ExecuteNonQueryAsync($"CREATE TEMP TABLE {table} (value INT); INSERT INTO {table} VALUES (1)");
            await System.Threading.Tasks.Task.Delay(2200);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1L, Convert.ToInt64(await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}")));
            scope.Complete();
        }

        IDisposable CreatePool(out string connectionString)
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = true,
                Multiplexing = true,
                MaxPoolSize = 1,
                KeepAlive = 1
            };
            return TestUtil.CreateTempPool(builder, out connectionString);
        }
    }
}
