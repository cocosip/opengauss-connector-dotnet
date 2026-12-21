using System;
using System.Collections.Generic;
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
                await DropSlotAsync(c, slotName);
                await c.ExecuteNonQueryAsync(
                    $"DROP PUBLICATION IF EXISTS {publicationName}; DROP TABLE IF EXISTS {tableName};");
            }
        }

        [Test]
        public async Task PgOutput_slot_streams_update_and_delete()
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

                await c.ExecuteNonQueryAsync(
                    $"INSERT INTO {tableName} VALUES (1, 'e11'); " +
                    $"UPDATE {tableName} SET name = 'e11-updated' WHERE id = 1; " +
                    $"DELETE FROM {tableName} WHERE id = 1;");

                var updateSeen = false;
                var deleteSeen = false;
                var otherMessages = new List<string>();
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await using (var messages = rc.StartReplication(
                    slot, new PgOutputReplicationOptions(publicationName, 1), cts.Token).GetAsyncEnumerator())
                {
                    while (await messages.MoveNextAsync())
                    {
                        switch (messages.Current)
                        {
                            case UpdateMessage found:
                                if (found is FullUpdateMessage fullUpdate)
                                {
                                    await using var oldColumns = fullUpdate.OldRow.GetAsyncEnumerator();
                                    Assert.That(await oldColumns.MoveNextAsync(), Is.True);
                                    Assert.That(await oldColumns.Current.Get<string>(), Is.EqualTo("1"));
                                    Assert.That(await oldColumns.MoveNextAsync(), Is.True);
                                    Assert.That(await oldColumns.Current.Get<string>(), Is.EqualTo("e11"));
                                    Assert.That(await oldColumns.MoveNextAsync(), Is.False);
                                }
                                await using (var columns = found.NewRow.GetAsyncEnumerator())
                                {
                                    Assert.That(await columns.MoveNextAsync(), Is.True);
                                    Assert.That(await columns.Current.Get<string>(), Is.EqualTo("1"));
                                    Assert.That(await columns.MoveNextAsync(), Is.True);
                                    Assert.That(await columns.Current.Get<string>(), Is.EqualTo("e11-updated"));
                                    Assert.That(await columns.MoveNextAsync(), Is.False);
                                }
                                updateSeen = true;
                                break;
                            case KeyDeleteMessage foundDelete:
                                await using (var columns = foundDelete.Key.GetAsyncEnumerator())
                                {
                                    Assert.That(await columns.MoveNextAsync(), Is.True);
                                    Assert.That(await columns.Current.Get<string>(), Is.EqualTo("1"));
                                    Assert.That(await columns.MoveNextAsync(), Is.True);
                                    Assert.That(columns.Current.IsDBNull, Is.True);
                                    Assert.That(await columns.MoveNextAsync(), Is.False);
                                }
                                deleteSeen = true;
                                break;
                            case FullDeleteMessage foundDelete:
                                await using (var columns = foundDelete.OldRow.GetAsyncEnumerator())
                                {
                                    Assert.That(await columns.MoveNextAsync(), Is.True);
                                    Assert.That(await columns.Current.Get<string>(), Is.EqualTo("1"));
                                    Assert.That(await columns.MoveNextAsync(), Is.True);
                                    Assert.That(await columns.Current.Get<string>(), Is.EqualTo("e11"));
                                    Assert.That(await columns.MoveNextAsync(), Is.False);
                                }
                                deleteSeen = true;
                                break;
                            default:
                                otherMessages.Add(messages.Current.GetType().Name);
                                continue;
                        }

                        if (updateSeen && deleteSeen)
                            break;
                    }
                    cts.Cancel();
                }

                Assert.That(updateSeen, Is.True,
                    "No UpdateMessage was received from pgoutput. Other messages: " + string.Join(", ", otherMessages));
                Assert.That(deleteSeen, Is.True, "No DeleteMessage was received from pgoutput.");
            }
            finally
            {
                await DropSlotAsync(c, slotName);
                await c.ExecuteNonQueryAsync(
                    $"DROP PUBLICATION IF EXISTS {publicationName}; DROP TABLE IF EXISTS {tableName};");
            }
        }

        static async Task DropSlotAsync(OpenGaussConnection c, string slotName)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await c.ExecuteNonQueryAsync($"SELECT pg_drop_replication_slot('{slotName}')");
                    return;
                }
                catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedObject)
                {
                    return;
                }
                catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.ObjectInUse && attempt < 25)
                {
                    // openGauss can briefly keep the walsender active after the replication connection is disposed.
                    await Task.Delay(200);
                }
            }
        }
    }
}
