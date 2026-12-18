using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector;
using OpenGaussConnector.Replication;
using OpenGaussConnector.Replication.PgOutput;
using OpenGaussConnector.Replication.PgOutput.Messages;

namespace OpenGaussConnector.Tests.Replication
{
    [Platform(Exclude = "MacOsX", Reason = "Replication tests are flaky on Mac")]
    public class OpenGaussLogicalReplicationSmokeTests : TestBase
    {
        [Test]
        public async Task PgOutput_slot_streams_insert()
        {
            if (Environment.GetEnvironmentVariable("OPENGAUSS_TEST_REPLICATION") != "1")
            {
                Assert.Ignore("Set OPENGAUSS_TEST_REPLICATION=1 for a role with REPLICATION and max_wal_senders>=50.");
                return;
            }

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var slotName = $"s_e11_{suffix}";
            var tableName = $"t_e11_{suffix}";
            var publicationName = $"p_e11_{suffix}";

            await using var c = await OpenConnectionAsync();
            try
            {
                await c.ExecuteNonQueryAsync(
                    $"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT); " +
                    $"CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");

                var replicationConnectionString = ConnectionString;
                if (int.TryParse(Environment.GetEnvironmentVariable("OPENGAUSS_TEST_REPLICATION_PORT"), out var replicationPort))
                {
                    var replicationCsb = new OpenGaussConnectionStringBuilder(ConnectionString) { Port = replicationPort };
                    replicationConnectionString = replicationCsb.ToString();
                }
                await using var rc = new LogicalReplicationConnection { ConnectionString = replicationConnectionString };
                await rc.Open();
                var slot = await rc.CreatePgOutputReplicationSlot(slotName);
                Assert.That(
                    await c.ExecuteScalarAsync($"SELECT plugin FROM pg_replication_slots WHERE slot_name='{slotName}'"),
                    Is.EqualTo("pgoutput"));

                await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} VALUES (1, 'e11')");

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                InsertMessage? insert = null;
                await using (var messages = rc.StartReplication(
                    slot, new PgOutputReplicationOptions(publicationName, 1), cts.Token).GetAsyncEnumerator())
                {
                    while (await messages.MoveNextAsync())
                    {
                        if (messages.Current is InsertMessage found)
                        {
                            insert = found;
                            break;
                        }
                    }
                    cts.Cancel();
                }

                Assert.That(insert, Is.Not.Null, "No InsertMessage was received from pgoutput.");
                await using var columns = insert!.NewRow.GetAsyncEnumerator();
                Assert.That(await columns.MoveNextAsync(), Is.True);
                Assert.That(await columns.Current.Get<string>(), Is.EqualTo("1"));
                Assert.That(await columns.MoveNextAsync(), Is.True);
                var secondValue = await columns.Current.Get<string>();
                Assert.That(secondValue, Is.EqualTo("e11"),
                    $"len={secondValue.Length} bytes={BitConverter.ToString(System.Text.Encoding.UTF8.GetBytes(secondValue))}");
            }
            finally
            {
                await DropSlot();
                await c.ExecuteNonQueryAsync(
                    $"DROP PUBLICATION IF EXISTS {publicationName}; DROP TABLE IF EXISTS {tableName};");

                async Task DropSlot()
                {
                    try
                    {
                        await c.ExecuteNonQueryAsync($"SELECT pg_drop_replication_slot('{slotName}')");
                    }
                    catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedObject)
                    {
                        // The slot was not created or was already removed.
                    }
                    catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ObjectInUse)
                    {
                        await c.ExecuteNonQueryAsync(
                            $"SELECT pg_terminate_backend(active_pid) FROM pg_replication_slots WHERE slot_name='{slotName}'");
                        await Task.Delay(200);
                        await c.ExecuteNonQueryAsync($"SELECT pg_drop_replication_slot('{slotName}')");
                    }
                }
            }
        }
    }
}
