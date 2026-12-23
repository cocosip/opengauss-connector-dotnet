using System;
using System.Data;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using OpenGaussConnector.Replication;
using OpenGaussConnector.Replication.Internal;
using OpenGaussConnector.Types;

namespace OpenGaussConnector.Tests.Replication
{
    /// <summary>
    /// Tests for common logical replication functionality.
    /// </summary>
    /// <remarks>
    /// While these tests might seem superfluous since we perform similar tests
    /// for the individual logical replication tests, they are in fact not, because
    /// the methods they test are extension points for plugin developers.
    /// </remarks>
    public class CommonLogicalReplicationTests : SafeReplicationTestBase<LogicalReplicationConnection>
    {
        // We use the test_decoding logical decoding plugin for the common
        // logical replication tests because it has existed since the
        // beginning of logical decoding and by that has the best backwards
        // compatibility.
        const string OutputPlugin = "test_decoding";

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public Task CreateLogicalReplicationSlot(bool temporary)
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await using var c = await OpenConnectionAsync();
            if (temporary)
                TestUtil.MinimumPgVersion(c, "10.0", "Temporary replication slots were introduced in PostgreSQL 10");

            await using var rc = await OpenReplicationConnectionAsync();
            var options = await rc.CreateLogicalReplicationSlot(slotName, OutputPlugin, temporary);

            using var cmd =
                new OpenGaussCommand($"SELECT * FROM pg_replication_slots WHERE slot_name = '{options.SlotName}'",
                    c);
            await using var reader = await cmd.ExecuteReaderAsync();

            Assert.True(reader.Read());
            Assert.Equal("logical", reader.GetFieldValue<string>(reader.GetOrdinal("slot_type")));
            if (c.PostgreSqlVersion >= Version.Parse("10.0"))
                Assert.Equal(temporary, reader.GetFieldValue<bool>(reader.GetOrdinal("temporary")));
            Assert.Equal(temporary, reader.GetFieldValue<bool>(reader.GetOrdinal("active")));
            if (c.PostgreSqlVersion >= Version.Parse("9.6"))
                Assert.Equal(options.ConsistentPoint, reader.GetFieldValue<OpenGaussLogSequenceNumber>(reader.GetOrdinal("confirmed_flush_lsn")));
            Assert.False(reader.Read());
        }, nameof(CreateLogicalReplicationSlot) + temporary);

        [SkippableFact]
        public Task CreateLogicalReplicationSlot_with_SnapshotInitMode_NoExport()
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The *_SNAPSHOT syntax was introduced in PostgreSQL 10");
            await using var rc = await OpenReplicationConnectionAsync();
            var options = await rc.CreateLogicalReplicationSlot(slotName, OutputPlugin, slotSnapshotInitMode: LogicalSlotSnapshotInitMode.NoExport);
            Assert.Null(options.SnapshotName);
        });

        [SkippableTheory]
        [InlineData(LogicalSlotSnapshotInitMode.Export)]
        [InlineData(LogicalSlotSnapshotInitMode.NoExport)]
        [InlineData(LogicalSlotSnapshotInitMode.Use)]
        public Task CreateLogicalReplicationSlot_with_SnapshotInitMode_on_old_postgres_throws(LogicalSlotSnapshotInitMode mode)
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MaximumPgVersionExclusive(c, "10.0", "The *_SNAPSHOT syntax was introduced in PostgreSQL 10");
            {
                var __ex = Assert.ThrowsAnyAsync<NotSupportedException>(async () =>
            {
                await using var rc = await OpenReplicationConnectionAsync();
                await rc.CreateLogicalReplicationSlot(slotName, OutputPlugin, slotSnapshotInitMode: mode);
            }).GetAwaiter().GetResult();
                Assert.StartsWith("The EXPORT_SNAPSHOT, USE_SNAPSHOT and NOEXPORT_SNAPSHOT syntax was introduced in PostgreSQL", __ex.Message);
                Assert.IsType<PostgresException>(__ex.InnerException);
                Assert.Equal(PostgresErrorCodes.SyntaxError, ((PostgresException)__ex.InnerException!).SqlState);
            }

        });

        [SkippableFact]
        public Task CreateLogicalReplicationSlot_with_SnapshotInitMode_Export()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The *_SNAPSHOT syntax was introduced in PostgreSQL 10");
            await using (var transaction = c.BeginTransaction())
            {
                await c.ExecuteNonQueryAsync($"CREATE TABLE {tableName} (value text)");
                await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} (value) VALUES('Before snapshot')");
                transaction.Commit();
            }
            await using var rc = await OpenReplicationConnectionAsync();
            var options = await rc.CreateLogicalReplicationSlot(slotName, OutputPlugin, slotSnapshotInitMode: LogicalSlotSnapshotInitMode.Export);
            await using (var transaction = c.BeginTransaction())
            {
                await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} (value) VALUES('After snapshot')");
                transaction.Commit();
            }
            await using (var transaction = c.BeginTransaction(IsolationLevel.RepeatableRead))
            {
                await c.ExecuteScalarAsync($"SET TRANSACTION SNAPSHOT '{options.SnapshotName}';", transaction);
                using var cmd = new OpenGaussCommand($"SELECT value FROM {tableName}", c, transaction);
                await using var reader = await cmd.ExecuteReaderAsync();
                Assert.True(reader.Read());
                Assert.Equal("Before snapshot", reader.GetFieldValue<string>(0));
                Assert.False(reader.Read());
            }
        });

        [SkippableFact]
        public Task CreateLogicalReplicationSlot_with_SnapshotInitMode_Use()
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The *_SNAPSHOT syntax was introduced in PostgreSQL 10");
            {
                var __ex = Assert.ThrowsAnyAsync<PostgresException>(async () =>
            {
                await using var rc = await OpenReplicationConnectionAsync();
                await rc.CreateLogicalReplicationSlot(slotName, OutputPlugin, slotSnapshotInitMode: LogicalSlotSnapshotInitMode.Use);
            }).GetAwaiter().GetResult();
                Assert.Equal("XX000", __ex.SqlState);
                Assert.Contains("USE_SNAPSHOT", __ex.Message);
            }

        });

        [SkippableFact]
        public void CreateLogicalReplicationSlot_with_null_slot_throws()
        {
            var __ex = Assert.ThrowsAsync<ArgumentNullException>(async () =>
        {
            await using var rc = await OpenReplicationConnectionAsync();
            await rc.CreateLogicalReplicationSlot(null!, OutputPlugin);
        }).GetAwaiter().GetResult();
            Assert.Equal("slotName", __ex.ParamName);
        }

        [SkippableFact]
        public Task CreateLogicalReplicationSlot_with_null_output_plugin_throws()
    => SafeReplicationTest(
        (slotName, _) =>
        {
            {
                var __ex = Assert.ThrowsAsync<ArgumentNullException>(async () =>
            {
                await using var rc = await OpenReplicationConnectionAsync();
                await rc.CreateLogicalReplicationSlot(slotName, null!);
            }).GetAwaiter().GetResult();
                Assert.Equal("outputPlugin", __ex.ParamName);
            }

            return Task.CompletedTask;
        });

        [SkippableFact]
        public Task CreateLogicalReplicationSlot_with_cancelled_token()
    => SafeReplicationTest(
        (slotName, _) =>
        {
            {
                var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await using var rc = await OpenReplicationConnectionAsync();
                using var cts = GetCancelledCancellationTokenSource();
                await rc.CreateLogicalReplicationSlot(slotName, OutputPlugin, cancellationToken: cts.Token);
            }).GetAwaiter().GetResult();
            }

            return Task.CompletedTask;
        });

        [SkippableFact]
        public Task CreateLogicalReplicationSlot_with_invalid_SnapshotInitMode_throws()
    => SafeReplicationTest(
        (slotName, _) =>
        {
            {
                var __ex = Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(async () =>
            {
                await using var rc = await OpenReplicationConnectionAsync();
                await rc.CreateLogicalReplicationSlot(slotName, OutputPlugin, slotSnapshotInitMode: (LogicalSlotSnapshotInitMode)42);
            }).GetAwaiter().GetResult();
                Assert.Equal("slotSnapshotInitMode", __ex.ParamName);
                Assert.Equal((LogicalSlotSnapshotInitMode)42, __ex.ActualValue);
            }

            return Task.CompletedTask;
        });

        [SkippableFact]
        public Task CreateLogicalReplicationSlot_with_disposed_connection_throws()
    => SafeReplicationTest(
        (slotName, _) =>
        {
            {
                var __ex = Assert.ThrowsAnyAsync<ObjectDisposedException>(async () =>
            {
                var rc = await OpenReplicationConnectionAsync();
                await rc.DisposeAsync();
                await rc.CreateLogicalReplicationSlot(slotName, OutputPlugin);
            }).GetAwaiter().GetResult();
                Assert.Equal(nameof(LogicalReplicationConnection), __ex.ObjectName);
            }

            return Task.CompletedTask;
        });

        protected override string Postfix => "commonl_l";
    }
}
