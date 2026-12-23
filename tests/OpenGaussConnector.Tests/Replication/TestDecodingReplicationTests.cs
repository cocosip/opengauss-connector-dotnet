using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using OpenGaussConnector.Replication;
using OpenGaussConnector.Replication.TestDecoding;

namespace OpenGaussConnector.Tests.Replication
{
    /// <summary>
    /// These tests are meant to run on PostgreSQL versions back to 9.4 where the
    /// implementation of logical replication was still somewhat incomplete.
    /// Please don't change them without confirming that they still work on those old versions.
    /// </summary>
    public class TestDecodingReplicationTests : SafeReplicationTestBase<LogicalReplicationConnection>
    , IAsyncLifetime
    {
        [SkippableFact]
        public Task CreateTestDecodingReplicationSlot()
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await using var rc = await OpenReplicationConnectionAsync();
            var options = await rc.CreateTestDecodingReplicationSlot(slotName);

            await using var c = await OpenConnectionAsync();
            using var cmd =
                new OpenGaussCommand($"SELECT * FROM pg_replication_slots WHERE slot_name = '{options.Name}'",
                    c);
            await using var reader = await cmd.ExecuteReaderAsync();

            Assert.True(reader.Read());
            Assert.Equal("logical", reader.GetFieldValue<string>(reader.GetOrdinal("slot_type")));
            Assert.Equal("test_decoding", reader.GetFieldValue<string>(reader.GetOrdinal("plugin")));
            Assert.False(reader.Read());
        });

        [SkippableFact]
        public Task Insert()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync($"CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL)");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateTestDecodingReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} (name) VALUES ('val1'), ('val2')");

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, streamingCts.Token, new TestDecodingOptions(skipEmptyXacts: true)).GetAsyncEnumerator();

            // Begin Transaction
            var message = await NextMessage(messages);
            Assert.StartsWith("BEGIN ", message.Data);

            // Insert first value
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: INSERT: id[integer]:1 name[text]:'val1'", message.Data);

            // Insert second value
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: INSERT: id[integer]:2 name[text]:'val2'", message.Data);

            // Commit Transaction
            message = await NextMessage(messages);
            Assert.StartsWith("COMMIT ", message.Data);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
        });

        [SkippableFact]
        public Task Update_for_default_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync($@"CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);
INSERT INTO {tableName} (name) VALUES ('val'), ('val2')");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateTestDecodingReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"UPDATE {tableName} SET name='val1' WHERE name='val'");

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, streamingCts.Token, new TestDecodingOptions(skipEmptyXacts: true)).GetAsyncEnumerator();

            // Begin Transaction
            var message = await NextMessage(messages);
            Assert.StartsWith("BEGIN ", message.Data);

            // Update
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: UPDATE: id[integer]:1 name[text]:'val1'", message.Data);

            // Commit Transaction
            message = await NextMessage(messages);
            Assert.StartsWith("COMMIT ", message.Data);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
        });

        [SkippableFact]
        public Task Update_for_index_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            var indexName = $"i_{tableName.Substring(2)}";
            await c.ExecuteNonQueryAsync(@$"
CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);
CREATE UNIQUE INDEX {indexName} ON {tableName} (name);
ALTER TABLE {tableName} REPLICA IDENTITY USING INDEX {indexName};
INSERT INTO {tableName} (name) VALUES ('val'), ('val2');
");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateTestDecodingReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"UPDATE {tableName} SET name='val1' WHERE name='val'");

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, streamingCts.Token, new TestDecodingOptions(skipEmptyXacts: true)).GetAsyncEnumerator();

            // Begin Transaction
            var message = await NextMessage(messages);
            Assert.StartsWith("BEGIN ", message.Data);

            // Update
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: UPDATE: old-key: name[text]:'val' new-tuple: id[integer]:1 name[text]:'val1'", message.Data);

            // Commit Transaction
            message = await NextMessage(messages);
            Assert.StartsWith("COMMIT ", message.Data);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
        });

        [SkippableFact]
        public Task Update_for_full_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"
CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);
ALTER TABLE {tableName} REPLICA IDENTITY FULL;
INSERT INTO {tableName} (name) VALUES ('val'), ('val2');
");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateTestDecodingReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"UPDATE {tableName} SET name='val1' WHERE name='val'");

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, streamingCts.Token, new TestDecodingOptions(skipEmptyXacts: true)).GetAsyncEnumerator();

            // Begin Transaction
            var message = await NextMessage(messages);
            Assert.StartsWith("BEGIN ", message.Data);

            // Update
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: UPDATE: old-key: id[integer]:1 name[text]:'val' new-tuple: id[integer]:1 name[text]:'val1'", message.Data);

            // Commit Transaction
            message = await NextMessage(messages);
            Assert.StartsWith("COMMIT ", message.Data);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
        });

        [SkippableFact]
        public Task Delete_for_default_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"
CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);
INSERT INTO {tableName} (name) VALUES ('val'), ('val2');
");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateTestDecodingReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"DELETE FROM {tableName} WHERE name='val2'");

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, streamingCts.Token, new TestDecodingOptions(skipEmptyXacts: true)).GetAsyncEnumerator();

            // Begin Transaction
            var message = await NextMessage(messages);
            Assert.StartsWith("BEGIN ", message.Data);

            // Delete
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: DELETE: id[integer]:2", message.Data);

            // Commit Transaction
            message = await NextMessage(messages);
            Assert.StartsWith("COMMIT ", message.Data);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
        });

        [SkippableFact]
        public Task Delete_for_index_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            var indexName = $"i_{tableName.Substring(2)}";
            await c.ExecuteNonQueryAsync(@$"
CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);
CREATE UNIQUE INDEX {indexName} ON {tableName} (name);
ALTER TABLE {tableName} REPLICA IDENTITY USING INDEX {indexName};
INSERT INTO {tableName} (name) VALUES ('val'), ('val2');
");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateTestDecodingReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"DELETE FROM {tableName} WHERE name='val2'");

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, streamingCts.Token, new TestDecodingOptions(skipEmptyXacts: true)).GetAsyncEnumerator();

            // Begin Transaction
            var message = await NextMessage(messages);
            Assert.StartsWith("BEGIN ", message.Data);

            // Delete
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: DELETE: name[text]:'val2'", message.Data);

            // Commit Transaction
            message = await NextMessage(messages);
            Assert.StartsWith("COMMIT ", message.Data);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
        });

        [SkippableFact]
        public Task Delete_for_full_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"
CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);
ALTER TABLE {tableName} REPLICA IDENTITY FULL;
INSERT INTO {tableName} (name) VALUES ('val'), ('val2');
");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateTestDecodingReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"DELETE FROM {tableName} WHERE name='val2'");

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, streamingCts.Token, new TestDecodingOptions(skipEmptyXacts: true)).GetAsyncEnumerator();

            // Begin Transaction
            var message = await NextMessage(messages);
            Assert.StartsWith("BEGIN ", message.Data);

            // Delete
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: DELETE: id[integer]:2 name[text]:'val2'", message.Data);

            // Commit Transaction
            message = await NextMessage(messages);
            Assert.StartsWith("COMMIT ", message.Data);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
        });

        [SkippableFact]
        public Task Truncate()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "11.0", "Replication of TRUNCATE commands was introduced in PostgreSQL 11");
            await c.ExecuteNonQueryAsync(@$"
CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);
INSERT INTO {tableName} (name) VALUES ('val'), ('val2');
");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreateTestDecodingReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"TRUNCATE TABLE {tableName} RESTART IDENTITY CASCADE");

            using var streamingCts = new CancellationTokenSource();
            var messages = rc.StartReplication(slot, streamingCts.Token, new TestDecodingOptions(skipEmptyXacts: true)).GetAsyncEnumerator();

            // Begin Transaction
            var message = await NextMessage(messages);
            Assert.StartsWith("BEGIN ", message.Data);

            // Truncate
            message = await NextMessage(messages);
            Assert.Equal($"table public.{tableName}: TRUNCATE: restart_seqs cascade", message.Data);

            // Commit Transaction
            message = await NextMessage(messages);
            Assert.StartsWith("COMMIT ", message.Data);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
        });

        static async ValueTask<TestDecodingData> NextMessage(IAsyncEnumerator<TestDecodingData> enumerator)
        {
            Assert.True(await enumerator.MoveNextAsync());
            return enumerator.Current!;
        }

        protected override string Postfix => "test_encoding_l";

        public async Task SetUp()
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "9.4", "Logical Replication was introduced in PostgreSQL 9.4");
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            await SetUp();
        }
    }
}
