using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector.Replication;
using OpenGaussConnector.Replication.PgOutput;
using OpenGaussConnector.Replication.PgOutput.Messages;
using TruncateOptions = OpenGaussConnector.Replication.PgOutput.Messages.TruncateMessage.TruncateOptions;
using ReplicaIdentitySetting = OpenGaussConnector.Replication.PgOutput.Messages.RelationMessage.ReplicaIdentitySetting;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Replication
{

    public abstract class PgOutputReplicationTests : SafeReplicationTestBase<LogicalReplicationConnection>
    , IAsyncLifetime
    {
        readonly ulong _protocolVersion;
        readonly bool? _binary;
        readonly bool? _streaming;

        bool IsBinary => _binary ?? false;
        bool IsStreaming => _streaming ?? false;

        public PgOutputReplicationTests(ProtocolVersion protocolVersion, ReplicationDataMode dataMode, TransactionMode transactionMode)
        {
            _protocolVersion = (ulong)protocolVersion;
            _binary = dataMode == ReplicationDataMode.BinaryReplicationDataMode
                ? true
                : dataMode == ReplicationDataMode.TextReplicationDataMode
                    ? false
                    : null;
            _streaming = transactionMode == TransactionMode.StreamingTransactionMode
                ? true
                : transactionMode == TransactionMode.NonStreamingTransactionMode
                    ? false
                    : null;
        }

        [SkippableFact]
        public Task CreatePgOutputReplicationSlot()
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            // There's nothing special here when streaming so only execute once
            if (IsStreaming)
                return;

            await using var c = await OpenConnectionAsync();
            await using var rc = await OpenReplicationConnectionAsync();
            var options = await rc.CreatePgOutputReplicationSlot(slotName);

            using var cmd =
                new OpenGaussCommand($"SELECT * FROM pg_replication_slots WHERE slot_name = '{options.Name}'",
                    c);
            await using var reader = await cmd.ExecuteReaderAsync();

            Assert.True(reader.Read());
            Assert.Equal("logical", reader.GetFieldValue<string>(reader.GetOrdinal("slot_type")));
            Assert.Equal("pgoutput", reader.GetFieldValue<string>(reader.GetOrdinal("plugin")));
            Assert.False(reader.Read());
        });

        [SkippableFact]
        public Task Insert()
    => SafePgOutputReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NULL);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"INSERT INTO {tableName} VALUES (1, 'val1'), (2, NULL), (3, 'ignored');
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(4, 15000) s(i);");
            await tran.CommitAsync();

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction
            var transactionXid = await AssertTransactionStart(messages);

            // Relation
            var relationMsg = await NextMessage<RelationMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, relationMsg.TransactionXid); else Assert.Null(relationMsg.TransactionXid);
            Assert.Equal(ReplicaIdentitySetting.Default, relationMsg.ReplicaIdentity);
            Assert.Equal("public", relationMsg.Namespace);
            Assert.Equal(tableName, relationMsg.RelationName);
            Assert.Equal(2, relationMsg.Columns.Count);
            Assert.Equal("id", relationMsg.Columns[0].ColumnName);
            Assert.Equal("name", relationMsg.Columns[1].ColumnName);

            // Insert first value
            var insertMsg = await NextMessage<InsertMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, insertMsg.TransactionXid); else Assert.Null(insertMsg.TransactionXid);
            Assert.Same(relationMsg, insertMsg.Relation);
            var columnEnumerator = insertMsg.NewRow.GetAsyncEnumerator();
            Assert.True(await columnEnumerator.MoveNextAsync());
            if (IsBinary)
                Assert.Equal(1, await columnEnumerator.Current.Get<int>());
            else
                Assert.Equal("1", await columnEnumerator.Current.Get<string>());

            Assert.True(await columnEnumerator.MoveNextAsync());
            Assert.False(columnEnumerator.Current.IsDBNull);
            Assert.Equal("val1", await columnEnumerator.Current.Get<string>());
            Assert.False(await columnEnumerator.MoveNextAsync());

            // Insert second value
            insertMsg = await NextMessage<InsertMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, insertMsg.TransactionXid); else Assert.Null(insertMsg.TransactionXid);
            Assert.Same(relationMsg, insertMsg.Relation);
            columnEnumerator = insertMsg.NewRow.GetAsyncEnumerator();
            Assert.True(await columnEnumerator.MoveNextAsync());
            if (IsBinary)
                Assert.Equal(2, await columnEnumerator.Current.Get<int>());
            else
                Assert.Equal("2", await columnEnumerator.Current.Get<string>());
            Assert.True(await columnEnumerator.MoveNextAsync());
            Assert.True(columnEnumerator.Current.IsDBNull);
            Assert.False(await columnEnumerator.MoveNextAsync());

            // Insert third value
            insertMsg = await NextMessage<InsertMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, insertMsg.TransactionXid); else Assert.Null(insertMsg.TransactionXid);
            Assert.Same(relationMsg, insertMsg.Relation);
            await foreach (var tuple in insertMsg.NewRow) // Don't consume the value to trigger eventual bugs
                Assert.Equal(IsBinary ? TupleDataKind.BinaryValue : TupleDataKind.TextValue, tuple.Kind);

            // Remaining inserts
            for (var insertCount = 0; insertCount < 14997; insertCount++)
            {
                await NextMessage<InsertMessage>(messages);
            }

            // Commit Transaction
            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact]
        public Task Update_for_default_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NOT NULL);
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(1, 15000) s(i);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"UPDATE {tableName} SET name='val1_updated' WHERE id = 1;
                                                    UPDATE {tableName} SET name = md5(name) WHERE id > 1");
            await tran.CommitAsync();

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction
            var transactionXid = await AssertTransactionStart(messages);

            // Relation
            var relationMsg = await NextMessage<RelationMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, relationMsg.TransactionXid); else Assert.Null(relationMsg.TransactionXid);
            Assert.Equal(ReplicaIdentitySetting.Default, relationMsg.ReplicaIdentity);
            Assert.Equal("public", relationMsg.Namespace);
            Assert.Equal(tableName, relationMsg.RelationName);
            Assert.Equal(2, relationMsg.Columns.Count);
            Assert.Equal("id", relationMsg.Columns[0].ColumnName);
            Assert.Equal("name", relationMsg.Columns[1].ColumnName);

            // Update
            var updateMsg = await NextMessage<DefaultUpdateMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, updateMsg.TransactionXid); else Assert.Null(updateMsg.TransactionXid);
            Assert.Same(relationMsg, updateMsg.Relation);
            var columnEnumerator = updateMsg.NewRow.GetAsyncEnumerator();
            Assert.True(await columnEnumerator.MoveNextAsync());
            if (IsBinary)
                Assert.Equal(1, await columnEnumerator.Current.Get<int>());
            else
                Assert.Equal("1", await columnEnumerator.Current.Get<string>());
            Assert.True(await columnEnumerator.MoveNextAsync());
            Assert.False(columnEnumerator.Current.IsDBNull);
            Assert.Equal("val1_updated", await columnEnumerator.Current.Get<string>());
            Assert.False(await columnEnumerator.MoveNextAsync());

            // Remaining updates
            for (var updateCount = 0; updateCount < 14999; updateCount++)
                await NextMessage<DefaultUpdateMessage>(messages);

            // Commit Transaction
            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact]
        public Task Update_for_index_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            var indexName = $"i_{tableName.Substring(2)}";
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NOT NULL);
                                                    CREATE UNIQUE INDEX {indexName} ON {tableName} (name);
                                                    ALTER TABLE {tableName} REPLICA IDENTITY USING INDEX {indexName};
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(1, 15000) s(i);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"UPDATE {tableName} SET name='val1_updated' WHERE id = 1;
                                                    UPDATE {tableName} SET name = md5(name) WHERE id > 1");
            await tran.CommitAsync();

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction
            var transactionXid = await AssertTransactionStart(messages);

            // Relation
            var relationMsg = await NextMessage<RelationMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, relationMsg.TransactionXid); else Assert.Null(relationMsg.TransactionXid);
            Assert.Equal(ReplicaIdentitySetting.IndexWithIndIsReplIdent, relationMsg.ReplicaIdentity);
            Assert.Equal("public", relationMsg.Namespace);
            Assert.Equal(tableName, relationMsg.RelationName);
            Assert.Equal(2, relationMsg.Columns.Count);
            Assert.Equal("id", relationMsg.Columns[0].ColumnName);
            Assert.Equal("name", relationMsg.Columns[1].ColumnName);

            // Update
            var updateMsg = await NextMessage<IndexUpdateMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, updateMsg.TransactionXid); else Assert.Null(updateMsg.TransactionXid);
            Assert.Same(relationMsg, updateMsg.Relation);

            var oldRowColumnEnumerator = updateMsg.Key.GetAsyncEnumerator();
            Assert.True(await oldRowColumnEnumerator.MoveNextAsync());
            Assert.True(oldRowColumnEnumerator.Current.IsDBNull);
            Assert.True(await oldRowColumnEnumerator.MoveNextAsync());
            Assert.Equal("val1", await oldRowColumnEnumerator.Current.Get<string>());
            Assert.False(await oldRowColumnEnumerator.MoveNextAsync());

            var newRowColumnEnumerator = updateMsg.NewRow.GetAsyncEnumerator();
            Assert.True(await newRowColumnEnumerator.MoveNextAsync());
            if (IsBinary)
                Assert.Equal(1, await newRowColumnEnumerator.Current.Get<int>());
            else
                Assert.Equal("1", await newRowColumnEnumerator.Current.Get<string>());
            Assert.True(await newRowColumnEnumerator.MoveNextAsync());
            Assert.Equal("val1_updated", await newRowColumnEnumerator.Current.Get<string>());
            Assert.False(await newRowColumnEnumerator.MoveNextAsync());

            // Remaining updates
            for (var updateCount = 0; updateCount < 14999; updateCount++)
                await NextMessage<IndexUpdateMessage>(messages);

            // Commit Transaction
            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact]
        public Task Update_for_full_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NOT NULL);
                                                    ALTER TABLE {tableName} REPLICA IDENTITY FULL;
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(1, 15000) s(i);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"UPDATE {tableName} SET name='val1_updated' WHERE id = 1;
                                                    UPDATE {tableName} SET name = md5(name) WHERE id > 1");
            await tran.CommitAsync();

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction
            var transactionXid = await AssertTransactionStart(messages);

            // Relation
            var relationMsg = await NextMessage<RelationMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, relationMsg.TransactionXid); else Assert.Null(relationMsg.TransactionXid);
            Assert.Equal(ReplicaIdentitySetting.AllColumns, relationMsg.ReplicaIdentity);
            Assert.Equal("public", relationMsg.Namespace);
            Assert.Equal(tableName, relationMsg.RelationName);
            Assert.Equal(2, relationMsg.Columns.Count);
            Assert.Equal("id", relationMsg.Columns[0].ColumnName);
            Assert.Equal("name", relationMsg.Columns[1].ColumnName);

            // Update
            var updateMsg = await NextMessage<FullUpdateMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, updateMsg.TransactionXid); else Assert.Null(updateMsg.TransactionXid);
            Assert.Same(relationMsg, updateMsg.Relation);

            var oldRowColumnEnumerator = updateMsg.OldRow.GetAsyncEnumerator();
            Assert.True(await oldRowColumnEnumerator.MoveNextAsync());
            if (IsBinary)
                Assert.Equal(1, await oldRowColumnEnumerator.Current.Get<int>());
            else
                Assert.Equal("1", await oldRowColumnEnumerator.Current.Get<string>());
            Assert.True(await oldRowColumnEnumerator.MoveNextAsync());
            Assert.Equal("val1", await oldRowColumnEnumerator.Current.Get<string>());
            Assert.False(await oldRowColumnEnumerator.MoveNextAsync());

            var newRowColumnEnumerator = updateMsg.NewRow.GetAsyncEnumerator();
            Assert.True(await newRowColumnEnumerator.MoveNextAsync());
            Assert.True(await newRowColumnEnumerator.MoveNextAsync());
            Assert.Equal("val1_updated", await newRowColumnEnumerator.Current.Get<string>());
            Assert.False(await newRowColumnEnumerator.MoveNextAsync());

            // Remaining updates
            for (var updateCount = 0; updateCount < 14999; updateCount++)
                await NextMessage<FullUpdateMessage>(messages);

            // Commit Transaction
            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            {
                var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await messages.MoveNextAsync()).GetAwaiter().GetResult();
                Assert.IsAssignableFrom<PostgresException>(__ex.InnerException);
                Assert.Equal(PostgresErrorCodes.QueryCanceled, ((PostgresException)__ex.InnerException!).SqlState);
            }

            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact]
        public Task Delete_for_default_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NOT NULL);
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(1, 15000) s(i);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"DELETE FROM {tableName} WHERE id = 1;
                                                    DELETE FROM {tableName} WHERE id > 1");
            await tran.CommitAsync();

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction
            var transactionXid = await AssertTransactionStart(messages);

            // Relation
            var relationMsg = await NextMessage<RelationMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, relationMsg.TransactionXid); else Assert.Null(relationMsg.TransactionXid);
            Assert.Equal(ReplicaIdentitySetting.Default, relationMsg.ReplicaIdentity);
            Assert.Equal("public", relationMsg.Namespace);
            Assert.Equal(tableName, relationMsg.RelationName);
            Assert.Equal(2, relationMsg.Columns.Count);
            Assert.Equal("id", relationMsg.Columns[0].ColumnName);
            Assert.Equal("name", relationMsg.Columns[1].ColumnName);

            // Delete
            var deleteMsg = await NextMessage<KeyDeleteMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, deleteMsg.TransactionXid); else Assert.Null(deleteMsg.TransactionXid);
            Assert.Same(relationMsg, deleteMsg.Relation);
            var columnEnumerator = deleteMsg.Key.GetAsyncEnumerator();
            Assert.True(await columnEnumerator.MoveNextAsync());
            if (IsBinary)
                Assert.Equal(1, await columnEnumerator.Current.Get<int>());
            else
                Assert.Equal("1", await columnEnumerator.Current.Get<string>());
            Assert.True(await columnEnumerator.MoveNextAsync());
            Assert.True(columnEnumerator.Current.IsDBNull);
            Assert.False(await columnEnumerator.MoveNextAsync());

            // Remaining deletes
            for (var deleteCount = 0; deleteCount < 14999; deleteCount++)
                await NextMessage<KeyDeleteMessage>(messages);

            // Commit Transaction
            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact]
        public Task Delete_for_index_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            var indexName = $"i_{tableName.Substring(2)}";
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NOT NULL);
                                                    CREATE UNIQUE INDEX {indexName} ON {tableName} (name);
                                                    ALTER TABLE {tableName} REPLICA IDENTITY USING INDEX {indexName};
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(1, 15000) s(i);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"DELETE FROM {tableName} WHERE id = 1;
                                                    DELETE FROM {tableName} WHERE id > 1");
            await tran.CommitAsync();

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction
            var transactionXid = await AssertTransactionStart(messages);

            // Relation
            var relationMsg = await NextMessage<RelationMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, relationMsg.TransactionXid); else Assert.Null(relationMsg.TransactionXid);
            Assert.Equal(ReplicaIdentitySetting.IndexWithIndIsReplIdent, relationMsg.ReplicaIdentity);
            Assert.Equal("public", relationMsg.Namespace);
            Assert.Equal(tableName, relationMsg.RelationName);
            Assert.Equal(2, relationMsg.Columns.Count);
            Assert.Equal("id", relationMsg.Columns[0].ColumnName);
            Assert.Equal("name", relationMsg.Columns[1].ColumnName);

            // Delete
            var deleteMsg = await NextMessage<KeyDeleteMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, deleteMsg.TransactionXid); else Assert.Null(deleteMsg.TransactionXid);
            Assert.Same(relationMsg, deleteMsg.Relation);
            var columnEnumerator = deleteMsg.Key.GetAsyncEnumerator();
            Assert.True(await columnEnumerator.MoveNextAsync());
            Assert.True(columnEnumerator.Current.IsDBNull);
            Assert.True(await columnEnumerator.MoveNextAsync());
            Assert.Equal("val1", await columnEnumerator.Current.Get<string>());
            Assert.False(await columnEnumerator.MoveNextAsync());

            // Remaining deletes
            for (var deleteCount = 0; deleteCount < 14999; deleteCount++)
                await NextMessage<KeyDeleteMessage>(messages);

            // Commit Transaction
            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact]
        public Task Delete_for_full_replica_identity()
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NOT NULL);
                                                    ALTER TABLE {tableName} REPLICA IDENTITY FULL;
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(1, 15000) s(i);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"DELETE FROM {tableName} WHERE id = 1;
                                                    DELETE FROM {tableName} WHERE id > 1");
            await tran.CommitAsync();

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction
            var transactionXid = await AssertTransactionStart(messages);

            // Relation
            var relationMsg = await NextMessage<RelationMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, relationMsg.TransactionXid); else Assert.Null(relationMsg.TransactionXid);
            Assert.Equal(ReplicaIdentitySetting.AllColumns, relationMsg.ReplicaIdentity);
            Assert.Equal("public", relationMsg.Namespace);
            Assert.Equal(tableName, relationMsg.RelationName);
            Assert.Equal(2, relationMsg.Columns.Count);
            Assert.Equal("id", relationMsg.Columns[0].ColumnName);
            Assert.Equal("name", relationMsg.Columns[1].ColumnName);

            // Delete
            var deleteMsg = await NextMessage<FullDeleteMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, deleteMsg.TransactionXid); else Assert.Null(deleteMsg.TransactionXid);
            Assert.Same(relationMsg, deleteMsg.Relation);
            var columnEnumerator = deleteMsg.OldRow.GetAsyncEnumerator();
            Assert.True(await columnEnumerator.MoveNextAsync());
            if (IsBinary)
                Assert.Equal(1, await columnEnumerator.Current.Get<int>());
            else
                Assert.Equal("1", await columnEnumerator.Current.Get<string>());
            Assert.True(await columnEnumerator.MoveNextAsync());
            Assert.False(columnEnumerator.Current.IsDBNull);
            Assert.Equal("val1", await columnEnumerator.Current.Get<string>());
            Assert.False(await columnEnumerator.MoveNextAsync());

            // Remaining deletes
            for (var deleteCount = 0; deleteCount < 14999; deleteCount++)
                await NextMessage<FullDeleteMessage>(messages);

            // Commit Transaction
            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableTheory]
        [InlineData(TruncateOptions.None)]
        [InlineData(TruncateOptions.Cascade)]
        [InlineData(TruncateOptions.RestartIdentity)]
        [InlineData(TruncateOptions.Cascade | TruncateOptions.RestartIdentity)]
        public Task Truncate(TruncateOptions truncateOptionFlags)
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "11.0", "Replication of TRUNCATE commands was introduced in PostgreSQL 11");
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY GENERATED ALWAYS AS IDENTITY, name TEXT NOT NULL);
                                                    INSERT INTO {tableName} (name) VALUES ('val1');
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);
            StringBuilder sb = new StringBuilder("TRUNCATE TABLE ").Append(tableName);
            if (truncateOptionFlags.HasFlag(TruncateOptions.RestartIdentity))
                sb.Append(" RESTART IDENTITY");
            if (truncateOptionFlags.HasFlag(TruncateOptions.Cascade))
                sb.Append(" CASCADE");
            sb.Append($"; INSERT INTO {tableName} (name) SELECT 'val' || i::text FROM generate_series(1, 15000) s(i);");

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(sb.ToString());
            await tran.CommitAsync();

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction
            var transactionXid = await AssertTransactionStart(messages);

            // Relation
            var relationMessage = await NextMessage<RelationMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, relationMessage.TransactionXid); else Assert.Null(relationMessage.TransactionXid);
            Assert.Equal(ReplicaIdentitySetting.Default, relationMessage.ReplicaIdentity);
            Assert.Equal("public", relationMessage.Namespace);
            Assert.Equal(tableName, relationMessage.RelationName);
            Assert.Equal(2, relationMessage.Columns.Count);
            Assert.Equal("id", relationMessage.Columns[0].ColumnName);
            Assert.Equal("name", relationMessage.Columns[1].ColumnName);

            // Truncate
            var truncateMsg = await NextMessage<TruncateMessage>(messages);
            if (IsStreaming) Assert.Equal(transactionXid, truncateMsg.TransactionXid); else Assert.Null(truncateMsg.TransactionXid);
            Assert.Equal(truncateOptionFlags, truncateMsg.Options);
            Assert.Same(relationMessage, truncateMsg.Relations.Single());

            // Remaining inserts
            // Since the inserts run in the same transaction as the truncate, we'll
            // get a RelationMessage after every StreamStartMessage
            for (var insertCount = 0; insertCount < 15000; insertCount++)
                await NextMessage<InsertMessage>(messages, expectRelationMessage: true);

            // Commit Transaction
            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        }, nameof(Truncate) + truncateOptionFlags.ToString("D"));

        [SkippableFact]
        public Task Dispose_while_replicating()
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"
CREATE TABLE {tableName} (id INT PRIMARY KEY GENERATED ALWAYS AS IDENTITY, name TEXT NOT NULL);
CREATE PUBLICATION {publicationName} FOR TABLE {tableName};
");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);
            await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} (name) VALUES ('value 1'), ('value 2');");

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            await NextMessage<BeginMessage>(messages);

            await rc.DisposeAsync();
        }, nameof(Dispose_while_replicating));

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public Task LogicalDecodingMessage(bool writeMessages)
    => SafeReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            const string prefix = "My test Prefix";
            const string transactionalMessage = "A transactional message";
            const string nonTransactionalMessage = "A non-transactional message";
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "14.0", "Replication of logical decoding messages was introduced in PostgreSQL 14");
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NOT NULL);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await using var tran = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"SELECT pg_logical_emit_message(true, '{prefix}', '{transactionalMessage}');
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(1, 15000) s(i);", tran);
            await tran.CommitAsync();

            await using var tran2 = await c.BeginTransactionAsync();
            await c.ExecuteNonQueryAsync(@$"SELECT pg_logical_emit_message(false, '{prefix}', '{nonTransactionalMessage}');
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(15001, 15010) s(i);
                                                    SELECT pg_logical_emit_message(true, '{prefix}', '{transactionalMessage}');
                                                    INSERT INTO {tableName} SELECT i, 'val' || i::text FROM generate_series(15011, 30000) s(i);
                                                    SELECT pg_logical_emit_message(false, '{prefix}', '{nonTransactionalMessage}');
                                                    ", tran2);
            await tran2.RollbackAsync();
            await c.ExecuteNonQueryAsync(@$"SELECT pg_switch_wal();");

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot,
                    GetOptions(publicationName, writeMessages), streamingCts.Token))
                .GetAsyncEnumerator();

            // Begin Transaction 1
            var transactionXid = await AssertTransactionStart(messages);

            // LogicalDecodingMessage
            if (writeMessages)
            {
                var msg = await NextMessage<LogicalDecodingMessage>(messages);
                if (IsStreaming) Assert.Equal(transactionXid, msg.TransactionXid); else Assert.Null(msg.TransactionXid);
                Assert.Equal(1, msg.Flags);
                Assert.Equal(prefix, msg.Prefix);
                Assert.Equal(transactionalMessage.Length, msg.Data.Length);
                var buffer = new MemoryStream();
                await msg.Data.CopyToAsync(buffer, CancellationToken.None);
                Assert.Equal(transactionalMessage, rc.Encoding.GetString(buffer.ToArray()));
            }

            // Relation
            await NextMessage<RelationMessage>(messages);

            // Inserts
            for (var insertCount = 0; insertCount < 15000; insertCount++)
                await NextMessage<InsertMessage>(messages);

            // Commit Transaction 1
            await AssertTransactionCommit(messages);

            // LogicalDecodingMessage 1 (non-transactional)
            if (writeMessages)
            {
                var msg = await NextMessage<LogicalDecodingMessage>(messages);
                Assert.Null(msg.TransactionXid);
                Assert.Equal(0, msg.Flags);
                Assert.Equal(prefix, msg.Prefix);
                Assert.Equal(nonTransactionalMessage.Length, msg.Data.Length);
                var buffer = new MemoryStream();
                await msg.Data.CopyToAsync(buffer, CancellationToken.None);
                Assert.Equal(nonTransactionalMessage, rc.Encoding.GetString(buffer.ToArray()));
            }

            if (IsStreaming)
            {
                // Begin Transaction 2
                transactionXid = await AssertTransactionStart(messages);

                // Relation
                await NextMessage<RelationMessage>(messages);

                // Inserts
                for (var insertCount = 0; insertCount < 10; insertCount++)
                    await NextMessage<InsertMessage>(messages);

                // LogicalDecodingMessage 2 (transactional)
                if (writeMessages)
                {
                    var msg = await NextMessage<LogicalDecodingMessage>(messages);
                    if (IsStreaming) Assert.Equal(transactionXid, msg.TransactionXid); else Assert.Null(msg.TransactionXid);
                    Assert.Equal(1, msg.Flags);
                    Assert.Equal(prefix, msg.Prefix);
                    Assert.Equal(transactionalMessage.Length, msg.Data.Length);
                    var buffer = new MemoryStream();
                    await msg.Data.CopyToAsync(buffer, CancellationToken.None);
                    Assert.Equal(transactionalMessage, rc.Encoding.GetString(buffer.ToArray()));
                }

                // Further inserts
                // We don't try to predict how many insert messages we get here
                // since the streaming transaction will most likely abort before
                // we reach the expected number
                while (await messages.MoveNextAsync() && messages.Current is InsertMessage
                           || messages.Current is StreamStopMessage
                           && await messages.MoveNextAsync()
                           && messages.Current is StreamStartMessage
                           && await messages.MoveNextAsync()
                           && messages.Current is InsertMessage)
                {
                    // Ignore
                }
            }
            else if (writeMessages)
                await messages.MoveNextAsync();

            // LogicalDecodingMessage 3 (non-transactional)
            if (writeMessages)
            {
                var msg = (LogicalDecodingMessage)messages.Current;
                Assert.Null(msg.TransactionXid);
                Assert.Equal(0, msg.Flags);
                Assert.Equal(prefix, msg.Prefix);
                Assert.Equal(nonTransactionalMessage.Length, msg.Data.Length);
                var buffer = new MemoryStream();
                await msg.Data.CopyToAsync(buffer, CancellationToken.None);
                Assert.Equal(nonTransactionalMessage, rc.Encoding.GetString(buffer.ToArray()));
                if (IsStreaming)
                    await messages.MoveNextAsync();
            }

            // Rollback Transaction 2
            if (IsStreaming)
                Assert.IsType<StreamAbortMessage>(messages.Current);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        }, $"{GetObjectName(nameof(LogicalDecodingMessage))}_m_{BoolToChar(writeMessages)}");

        [SkippableFact]
        public Task Stream()
        {
            if (!IsBinary)
                return Task.CompletedTask;

            return SafePgOutputReplicationTest(
                async (slotName, tableName, publicationName) =>
                {
                    await using var c = await OpenConnectionAsync();
                    await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (bytes bytea);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
                    var rc = await OpenReplicationConnectionAsync();
                    var slot = await rc.CreatePgOutputReplicationSlot(slotName);

                    var bytes = new byte[16384];
                    for (var i = 0; i < 10; i++)
                        bytes[i] = (byte)i;

                    using (var command = new OpenGaussCommand($"INSERT INTO {tableName} VALUES ($1)", c))
                    {
                        command.Parameters.Add(new() { Value = bytes });
                        await command.ExecuteNonQueryAsync();
                    }

                    using var streamingCts = new CancellationTokenSource();
                    var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                        .GetAsyncEnumerator();

                    await AssertTransactionStart(messages);
                    await NextMessage<RelationMessage>(messages);
                    var insertMsg = await NextMessage<InsertMessage>(messages);
                    var columnEnumerator = insertMsg.NewRow.GetAsyncEnumerator();
                    await columnEnumerator.MoveNextAsync();

                    var stream = columnEnumerator.Current.GetStream();
                    {
                        var __ex = Assert.Throws<InvalidOperationException>(() => columnEnumerator.Current.GetStream());
                    }

                    {
                        var __ex = Assert.Throws<InvalidOperationException>(() => columnEnumerator.Current.Get());
                    }

                    {
                        var __ex = Assert.Throws<InvalidOperationException>(() => columnEnumerator.Current.Get<byte[]>());
                    }


                    var someBytes = new byte[10];
                    Assert.Equal(10, await stream.ReadAsync(someBytes, 0, 10));
                    Assert.Equivalent(bytes[..10], someBytes);

                    await AssertTransactionCommit(messages);

                    streamingCts.Cancel();
                    await AssertReplicationCancellation(messages);
                    await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
                });
        }

        [SkippableFact]
        public Task TextReader()
    => SafePgOutputReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NULL);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} VALUES (1, 'val1')");

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            await AssertTransactionStart(messages);
            await NextMessage<RelationMessage>(messages);
            var insertMsg = await NextMessage<InsertMessage>(messages);
            var columnEnumerator = insertMsg.NewRow.GetAsyncEnumerator();
            await columnEnumerator.MoveNextAsync();

            Assert.Same(IsBinary ? typeof(int) : typeof(string), columnEnumerator.Current.GetFieldType());
            Assert.Equal("integer", columnEnumerator.Current.GetPostgresType().Name);
            Assert.Equal("integer", columnEnumerator.Current.GetDataTypeName());
            Assert.False(columnEnumerator.Current.IsUnchangedToastedValue);

            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact]
        public Task ValueMetadata()
    => SafePgOutputReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (id INT PRIMARY KEY, name TEXT NULL);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} VALUES (1, 'val1')");

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            await AssertTransactionStart(messages);
            await NextMessage<RelationMessage>(messages);
            var insertMsg = await NextMessage<InsertMessage>(messages);
            var columnEnumerator = insertMsg.NewRow.GetAsyncEnumerator();
            await columnEnumerator.MoveNextAsync();

            Assert.Same(IsBinary ? typeof(int) : typeof(string), columnEnumerator.Current.GetFieldType());
            Assert.Equal("integer", columnEnumerator.Current.GetPostgresType().Name);
            Assert.Equal("integer", columnEnumerator.Current.GetDataTypeName());
            Assert.False(columnEnumerator.Current.IsUnchangedToastedValue);

            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact]
        public Task Null()
    => SafePgOutputReplicationTest(
        async (slotName, tableName, publicationName) =>
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(@$"CREATE TABLE {tableName} (int1 INT, int2 INT);
                                                    CREATE PUBLICATION {publicationName} FOR TABLE {tableName};");
            var rc = await OpenReplicationConnectionAsync();
            var slot = await rc.CreatePgOutputReplicationSlot(slotName);

            await c.ExecuteNonQueryAsync($"INSERT INTO {tableName} VALUES (1, 1), (NULL, NULL)");

            using var streamingCts = new CancellationTokenSource();
            var messages = SkipEmptyTransactions(rc.StartReplication(slot, GetOptions(publicationName), streamingCts.Token))
                .GetAsyncEnumerator();

            await AssertTransactionStart(messages);
            await NextMessage<RelationMessage>(messages);

            // non-null
            var columnEnumerator = (await NextMessage<InsertMessage>(messages)).NewRow.GetAsyncEnumerator();
            await columnEnumerator.MoveNextAsync();
            Assert.False(columnEnumerator.Current.IsDBNull);
            Assert.False(columnEnumerator.Current.IsUnchangedToastedValue);
            if (IsBinary)
                Assert.Equal(1, await columnEnumerator.Current.Get<int>());
            else
                Assert.Equal("1", await columnEnumerator.Current.Get<string>());
            await columnEnumerator.MoveNextAsync();
            Assert.Equal(IsBinary ? 1 : "1", await columnEnumerator.Current.Get());

            // null
            columnEnumerator = (await NextMessage<InsertMessage>(messages)).NewRow.GetAsyncEnumerator();
            await columnEnumerator.MoveNextAsync();
            Assert.True(columnEnumerator.Current.IsDBNull);
            Assert.False(columnEnumerator.Current.IsUnchangedToastedValue);
            if (IsBinary)
            {
                var __ex = Assert.Throws<InvalidCastException>(() => columnEnumerator.Current.Get<int>());
            }

            else
            {
                var __ex = Assert.Throws<InvalidCastException>(() => columnEnumerator.Current.Get<string>());
            }

            await columnEnumerator.MoveNextAsync();
            Assert.Same(DBNull.Value, await columnEnumerator.Current.Get());

            await AssertTransactionCommit(messages);

            streamingCts.Cancel();
            await AssertReplicationCancellation(messages);
            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        async Task<uint?> AssertTransactionStart(IAsyncEnumerator<PgOutputReplicationMessage> messages)
        {
            Assert.True(await messages.MoveNextAsync());

            switch (messages.Current)
            {
                case StreamStartMessage streamStartMessage:
                    Assert.True(IsStreaming);
                    return streamStartMessage.TransactionXid;
                case BeginMessage beginMessage:
                    return beginMessage.TransactionXid;
                default:
                    Assert.Fail("Expected transaction start message but got: " + messages.Current);
                    throw new Exception();
            }
        }

        async Task AssertTransactionCommit(IAsyncEnumerator<PgOutputReplicationMessage> messages)
        {
            Assert.True(await messages.MoveNextAsync());

            switch (messages.Current)
            {
                case StreamStopMessage:
                    Assert.True(IsStreaming);
                    Assert.True(await messages.MoveNextAsync());
                    Assert.IsType<StreamCommitMessage>(messages.Current);
                    return;
                case CommitMessage:
                    return;
                default:
                    Assert.Fail("Expected transaction end message but got: " + messages.Current);
                    throw new Exception();
            }
        }

        async ValueTask<TExpected> NextMessage<TExpected>(IAsyncEnumerator<PgOutputReplicationMessage> enumerator, bool expectRelationMessage = false)
            where TExpected : PgOutputReplicationMessage
        {
            Assert.True(await enumerator.MoveNextAsync());
            if (IsStreaming && enumerator.Current is StreamStopMessage)
            {
                Assert.True(await enumerator.MoveNextAsync());
                Assert.IsType<StreamStartMessage>(enumerator.Current);
                Assert.True(await enumerator.MoveNextAsync());
                if (expectRelationMessage)
                {
                    Assert.IsType<RelationMessage>(enumerator.Current);
                    Assert.True(await enumerator.MoveNextAsync());
                }
            }

            Assert.IsType<TExpected>(enumerator.Current);
            return (TExpected)enumerator.Current!;
        }

        /// <summary>
        /// Unfortunately, empty transactions may get randomly created by PG because of auto-vacuuming; these cause test failures as we
        /// assert for specific expected message types. This filters them out.
        /// </summary>
        async IAsyncEnumerable<PgOutputReplicationMessage> SkipEmptyTransactions(IAsyncEnumerable<PgOutputReplicationMessage> messages)
        {
            var enumerator = messages.GetAsyncEnumerator();
            while (await enumerator.MoveNextAsync())
            {
                if (enumerator.Current is BeginMessage)
                {
                    var current = enumerator.Current;
                    if (!await enumerator.MoveNextAsync())
                    {
                        yield return current;
                        yield break;
                    }

                    var next = enumerator.Current;
                    if (next is CommitMessage)
                        continue;

                    yield return current;
                    yield return next;
                    continue;
                }

                yield return enumerator.Current;
            }
        }

        PgOutputReplicationOptions GetOptions(string publicationName, bool? messages = null)
            => new(publicationName, _protocolVersion, _binary, _streaming, messages);

        Task SafePgOutputReplicationTest(Func<string, string, string, Task> testAction, [CallerMemberName] string memberName = "")
            => SafeReplicationTest(testAction, GetObjectName(memberName));

        string GetObjectName(string memberName)
        {
            var sb = new StringBuilder(memberName)
                .Append("_v").Append(_protocolVersion);
            if (_binary.HasValue)
                sb.Append("_b_").Append(BoolToChar(_binary.Value));
            if (_streaming.HasValue)
                sb.Append("_s_").Append(BoolToChar(_streaming.Value));
            return sb.ToString();
        }

        static char BoolToChar(bool value)
            => value ? 't' : 'f';


        protected override string Postfix => "pgoutput_l";

        public async Task SetUp()
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The Logical Replication Protocol (via pgoutput plugin) was introduced in PostgreSQL 10");
            if (_protocolVersion > 1)
                TestUtil.MinimumPgVersion(c, "14.0", "Logical Streaming Replication Protocol version 2 was introduced in PostgreSQL 14");
            if (IsBinary)
                TestUtil.MinimumPgVersion(c, "14.0", "Sending replication values in binary representation was introduced in PostgreSQL 14");
            if (IsStreaming)
            {
                TestUtil.MinimumPgVersion(c, "14.0", "Streaming of in-progress transactions was introduced in PostgreSQL 14");
                var logicalDecodingWorkMem = (string)(await c.ExecuteScalarAsync("SHOW logical_decoding_work_mem"))!;
                if (logicalDecodingWorkMem != "64kB")
                {
                    TestUtil.IgnoreExceptOnBuildServer(
                        $"logical_decoding_work_mem is set to '{logicalDecodingWorkMem}', but must be set to '64kB' in order for the " +
                        "streaming replication tests to work correctly. Skipping replication tests");
                }
            }
        }

        public enum ProtocolVersion : ulong
        {
            V1 = 1UL,
            V2 = 2UL,
        }
        public enum ReplicationDataMode
        {
            DefaultReplicationDataMode,
            TextReplicationDataMode,
            BinaryReplicationDataMode,
        }
        public enum TransactionMode
        {
            DefaultTransactionMode,
            NonStreamingTransactionMode,
            StreamingTransactionMode,
        }

        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            await SetUp();
        }
    }
    public class PgOutputReplicationTests_Case0 : PgOutputReplicationTests
    {
        public PgOutputReplicationTests_Case0() : base(ProtocolVersion.V1, ReplicationDataMode.DefaultReplicationDataMode, TransactionMode.DefaultTransactionMode) { }
    }

    public class PgOutputReplicationTests_Case1 : PgOutputReplicationTests
    {
        public PgOutputReplicationTests_Case1() : base(ProtocolVersion.V1, ReplicationDataMode.BinaryReplicationDataMode, TransactionMode.DefaultTransactionMode) { }
    }

    public class PgOutputReplicationTests_Case2 : PgOutputReplicationTests
    {
        public PgOutputReplicationTests_Case2() : base(ProtocolVersion.V2, ReplicationDataMode.DefaultReplicationDataMode, TransactionMode.StreamingTransactionMode) { }
    }

}
