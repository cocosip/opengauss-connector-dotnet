using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using OpenGaussConnector.Replication;

namespace OpenGaussConnector.Tests.Replication
{
    public class PhysicalReplicationTests : SafeReplicationTestBase<PhysicalReplicationConnection>
    {
        [SkippableFact(Skip = "Explicit: Flakiness")]
        public Task CreateReplicationSlot()
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await using var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateReplicationSlot(slotName);

            await using var c = await OpenConnectionAsync();
            using var cmd =
                new OpenGaussCommand($"SELECT * FROM pg_replication_slots WHERE slot_name = '{slot.Name}'",
                    c);
            await using var reader = await cmd.ExecuteReaderAsync();

            Assert.True(reader.Read());
            Assert.Equal("physical", reader.GetFieldValue<string>(reader.GetOrdinal("slot_type")));
            Assert.False(reader.Read());
            await rc.DropReplicationSlot(slotName);
        });

        [SkippableFact(Skip = "Explicit: Flakiness")]
        public Task Replication_with_slot()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            // var messages = new ConcurrentQueue<(OpenGaussLogSequenceNumber WalStart, OpenGaussLogSequenceNumber WalEnd, byte[] data)>();
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateReplicationSlot(slotName);
            var info = await rc.IdentifySystem();

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, info.XLogPos, streamingCts.Token).GetAsyncEnumerator();

            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync($"CREATE TABLE {tableName} (value text)");

            for (var i = 1; i <= 10; i++)
                await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} VALUES ('Value {i}')");

            // We can't assert a lot in physical replication.
            // Since we're replicating in the scope of the whole cluster,
            // other transactions possibly from system processes can
            // interfere here, inserting additional messages, but more
            // likely we'll get everything in one big chunk.
            Assert.True(await messages.MoveNextAsync());
            var message = messages.Current;
            Assert.Equal(info.XLogPos, message.WalStart);
            Assert.True(message.WalEnd > message.WalStart);
            Assert.True(message.Data.Length > 0);

            streamingCts.Cancel();
            var exception = Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await messages.MoveNextAsync()).GetAwaiter().GetResult();
            if (c.PostgreSqlVersion < Version.Parse("9.4"))
            {
                Assert.IsAssignableFrom<PostgresException>(exception.InnerException);
                Assert.Equal(PostgresErrorCodes.QueryCanceled, ((PostgresException)exception.InnerException!).SqlState);
            }
        });

        [SkippableFact(Skip = "Explicit: Flakiness")]
        public async Task Replication_without_slot()
        {
            var rc = await OpenReplicationConnectionAsync();
            var info = await rc.IdentifySystem();

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(info.XLogPos, streamingCts.Token).GetAsyncEnumerator();

            var tableName = "t_physicalreplicationwithoutslot_p";
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync($"CREATE TABLE IF NOT EXISTS {tableName} (value text)");
            try
            {
                for (var i = 1; i <= 10; i++)
                    await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} VALUES ('Value {i}')");

                // We can't assert a lot in physical replication.
                // Since we're replicating in the scope of the whole cluster,
                // other transactions possibly from system processes can
                // interfere here, inserting additional messages, but more
                // likely we'll get everything in one big chunk.
                Assert.True(await messages.MoveNextAsync());
                var message = messages.Current;
                Assert.Equal(info.XLogPos, message.WalStart);
                Assert.True(message.WalEnd > message.WalStart);
                Assert.True(message.Data.Length > 0);

                streamingCts.Cancel();
                var exception = Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await messages.MoveNextAsync()).GetAwaiter().GetResult();
                if (c.PostgreSqlVersion < Version.Parse("9.4"))
                {
                    Assert.IsAssignableFrom<PostgresException>(exception.InnerException);
                    Assert.Equal(PostgresErrorCodes.QueryCanceled, ((PostgresException)exception.InnerException!).SqlState);
                }
            }
            finally
            {
                await c.ExecuteNonQueryAsync($"DROP TABLE {tableName}");
            }
        }

        protected override string Postfix => "physical_p";
    }
}
