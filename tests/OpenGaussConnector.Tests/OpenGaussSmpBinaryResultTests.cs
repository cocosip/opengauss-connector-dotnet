using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Regression coverage for openGauss single-node SMP Streaming plans that ignored the binary result format
    /// (openGauss-server issue #8553). Needs a live openGauss server whose configured query_dop is greater than 1
    /// for the cross-join query to hit the original corruption; the session workaround is asserted for every
    /// openGauss connection.
    /// </summary>
    public class OpenGaussSmpBinaryResultTests : TestBase
    {
        [Test]
        public async Task OpenGauss_smp_stream_binary_integer_and_long_results_decode_correctly()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.OpenGaussVersion is null)
                Assert.Ignore("openGauss-specific SMP binary result format workaround");

            var queryDop = (await conn.ExecuteScalarAsync("SHOW query_dop")) as string;
            Assert.That(queryDop, Is.EqualTo("1"),
                "The connector session must keep query_dop at 1 so SMP Streaming plans cannot emit text under binary RowDescription.");

            var suffix = Guid.NewGuid().ToString("N");
            var t1 = "smp_bin_t1_" + suffix;
            var t2 = "smp_bin_t2_" + suffix;
            try
            {
                await conn.ExecuteNonQueryAsync($"CREATE TABLE {t1} (id integer NOT NULL, value text)");
                await conn.ExecuteNonQueryAsync($"CREATE TABLE {t2} (id integer NOT NULL, value integer)");
                await conn.ExecuteNonQueryAsync($"INSERT INTO {t1} VALUES (1, 'A'), (2, 'B'), (3, 'AB')");
                await conn.ExecuteNonQueryAsync($"INSERT INTO {t2} VALUES (1, 1), (2, 2), (3, 8)");

                var expected = new List<string>();
                foreach (var outer in new[] { 1, 2, 3 })
                    foreach (var inner in new[] { 1, 2, 3 })
                        expected.Add($"{outer}/{inner}");

                var intRows = new List<string>();
                await using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"SELECT o.id AS id1, o0.id AS id2 FROM {t1} o CROSS JOIN {t2} o0 ORDER BY o.id, o0.id";
                    await using var reader = await cmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                        intRows.Add($"{reader.GetInt32(0)}/{reader.GetInt32(1)}");
                }
                Assert.That(intRows, Is.EqualTo(expected));

                var longRows = new List<string>();
                await using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = $"SELECT o.id::bigint AS id1, o0.id::bigint AS id2 FROM {t1} o CROSS JOIN {t2} o0 ORDER BY o.id, o0.id";
                    await using var reader = await cmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                        longRows.Add($"{reader.GetInt64(0)}/{reader.GetInt64(1)}");
                }
                Assert.That(longRows, Is.EqualTo(expected));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {t1}");
                await conn.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS {t2}");
            }
        }

        [Test]
        public async Task Pooled_connection_reset_keeps_the_smp_workaround()
        {
            var pooled = new OpenGaussConnectionStringBuilder(ConnectionString) { Pooling = true };
            using var _ = CreateTempPool(pooled, out var connectionString);
            await using var pooledConn = new OpenGaussConnection(connectionString);
            await pooledConn.OpenAsync();
            if (pooledConn.OpenGaussVersion is null)
                Assert.Ignore("openGauss-specific SMP binary result format workaround");

            Assert.That(await pooledConn.ExecuteScalarAsync("SHOW query_dop"), Is.EqualTo("1"));
            await pooledConn.CloseAsync();

            await pooledConn.OpenAsync();
            Assert.That(await pooledConn.ExecuteScalarAsync("SHOW query_dop"), Is.EqualTo("1"),
                "RESET ALL on pool return must not restore SMP and re-enable the corrupted binary result path.");
        }
    }
}
