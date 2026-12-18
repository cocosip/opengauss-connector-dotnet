using System;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector;
using OpenGaussConnector.Replication;

namespace OpenGaussConnector.Tests.Replication
{
    [Platform(Exclude = "MacOsX", Reason = "Replication tests are flaky on Mac")]
    public class OpenGaussLogicalReplicationSmokeTests : TestBase
    {
        [Test]
        public async Task PgOutput_slot_can_be_created()
        {
            if (Environment.GetEnvironmentVariable("OPENGAUSS_TEST_REPLICATION") != "1")
            {
                Assert.Ignore("Set OPENGAUSS_TEST_REPLICATION=1 for a role with REPLICATION and max_wal_senders>=50.");
                return;
            }

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var slotName = $"s_e11_{suffix}";

            await using var c = await OpenConnectionAsync();
            try
            {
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

                Assert.That(slot.Name, Is.EqualTo(slotName));
            }
            finally
            {
                try
                {
                    await c.ExecuteNonQueryAsync($"SELECT pg_drop_replication_slot('{slotName}')");
                }
                catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UndefinedObject)
                {
                    // The slot was not created or was already removed.
                }

            }
        }
    }
}
