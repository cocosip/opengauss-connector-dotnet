using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using OpenGaussConnector.Replication;
using OpenGaussConnector.Replication.TestDecoding;
using OpenGaussConnector.Types;

namespace OpenGaussConnector.Tests.Replication
{

    public abstract class CommonReplicationTests<TConnection> : SafeReplicationTestBase<TConnection>
        where TConnection : ReplicationConnection, new()
    {
        #region Open

        [SkippableFact]
        public async Task Open()
        {
            await using var rc = await OpenReplicationConnectionAsync();
        }

        [SkippableFact]
        public void Open_with_cancelled_token()
        {
            var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            using var cts = GetCancelledCancellationTokenSource();
            await using var rc = await OpenReplicationConnectionAsync(cancellationToken: cts.Token);
        }).GetAwaiter().GetResult();
        }

        [SkippableFact]
        public void Open_on_disposed_connection()
        {
            var __ex = Assert.ThrowsAnyAsync<ObjectDisposedException>(async () =>
        {
            var rc = await OpenReplicationConnectionAsync();
            await rc.DisposeAsync();
            await rc.Open();
        }).GetAwaiter().GetResult();
            Assert.Equal(typeof(TConnection).Name, __ex.ObjectName);
        }

        #endregion Open

        #region IdentifySystem

        [SkippableFact]
        public async Task IdentifySystem()
        {
            await using var rc = await OpenReplicationConnectionAsync();
            var info = await rc.IdentifySystem();
            Assert.True(info.Timeline > 0);
        }

        [SkippableFact]
        public void IdentifySystem_with_cancelled_token()
        {
            var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await using var rc = await OpenReplicationConnectionAsync();
            using var cts = GetCancelledCancellationTokenSource();
            await rc.IdentifySystem(cts.Token);
        }).GetAwaiter().GetResult();
        }

        [SkippableFact]
        public void IdentifySystem_on_disposed_connection()
        {
            var __ex = Assert.ThrowsAnyAsync<ObjectDisposedException>(async () =>
        {
            var rc = await OpenReplicationConnectionAsync();
            await rc.DisposeAsync();
            await rc.IdentifySystem();
        }).GetAwaiter().GetResult();
            Assert.Equal(typeof(TConnection).Name, __ex.ObjectName);
        }

        #endregion IdentifySystem

        #region Show

        [SkippableFact]
        public async Task Show()
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The SHOW command was added to the Streaming Replication Protocol in PostgreSQL 10");

            await using var rc = await OpenReplicationConnectionAsync();
            Assert.Equal("on", await rc.Show("integer_datetimes"));
        }

        [SkippableFact]
        public async Task Show_with_null_argument_throws()
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The SHOW command was added to the Streaming Replication Protocol in PostgreSQL 10");

            {
                var __ex = Assert.ThrowsAsync<ArgumentNullException>(async () =>
            {
                await using var rc = await OpenReplicationConnectionAsync();
                await rc.Show(null!);
            }).GetAwaiter().GetResult();
                Assert.Equal("parameterName", __ex.ParamName);
            }

        }

        [SkippableFact]
        public async Task Show_with_cancelled_token()
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The SHOW command was added to the Streaming Replication Protocol in PostgreSQL 10");

            {
                var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await using var rc = await OpenReplicationConnectionAsync();
                using var cts = GetCancelledCancellationTokenSource();
                await rc.Show("integer_datetimes", cts.Token);
            }).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public async Task Show_on_disposed_connection()
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The SHOW command was added to the Streaming Replication Protocol in PostgreSQL 10");

            {
                var __ex = Assert.ThrowsAnyAsync<ObjectDisposedException>(async () =>
            {
                var rc = await OpenReplicationConnectionAsync();
                await rc.DisposeAsync();
                await rc.Show("integer_datetimes");
            }).GetAwaiter().GetResult();
                Assert.Equal(typeof(TConnection).Name, __ex.ObjectName);
            }

        }

        #endregion Show

        #region TimelineHistory

        [SkippableFact(Skip = "Explicit: After initdb a PostgreSQL cluster only has one timeline and no timeline history so this command fails. You need to explicitly create multiple timelines (e. g. via PITR or by promoting a standby) for this test to work.")]
        public async Task TimelineHistory()
        {
            await using var rc = await OpenReplicationConnectionAsync();
            var systemInfo = await rc.IdentifySystem();
            var info = await rc.TimelineHistory(systemInfo.Timeline);
            Assert.NotNull(info.FileName);
            Assert.True(info.Content.Length > 0);
        }

        [SkippableFact]
        public void TimelineHistory_with_cancelled_token()
        {
            var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await using var rc = await OpenReplicationConnectionAsync();
            var systemInfo = await rc.IdentifySystem();
            using var cts = GetCancelledCancellationTokenSource();
            await rc.TimelineHistory(systemInfo.Timeline, cts.Token);
        }).GetAwaiter().GetResult();
        }

        [SkippableFact]
        public async Task TimelineHistory_with_non_existing_timeline()
        {
            var __ex = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var rc = await OpenReplicationConnectionAsync();
                await rc.TimelineHistory(uint.MaxValue);
            });
            Assert.Contains(__ex.SqlState, new[] { PostgresErrorCodes.UndefinedFile, PostgresErrorCodes.CharacterNotInRepertoire });
        }

        [SkippableFact]
        public void TimelineHistory_on_disposed_connection()
        {
            var __ex = Assert.ThrowsAnyAsync<ObjectDisposedException>(async () =>
        {
            var rc = await OpenReplicationConnectionAsync();
            var systemInfo = await rc.IdentifySystem();
            await rc.DisposeAsync();
            await rc.TimelineHistory(systemInfo.Timeline);
        }).GetAwaiter().GetResult();
            Assert.Equal(typeof(TConnection).Name, __ex.ObjectName);
        }

        #endregion TimelineHistory

        #region DropReplicationSlot

        [SkippableFact]
        public void DropReplicationSlot_with_null_slot_throws()
        {
            var __ex = Assert.ThrowsAsync<ArgumentNullException>(async () =>
        {
            await using var rc = await OpenReplicationConnectionAsync();
            await rc.DropReplicationSlot(null!);
        }).GetAwaiter().GetResult();
            Assert.Equal("slotName", __ex.ParamName);
        }

        [SkippableFact]
        public Task DropReplicationSlot_with_cancelled_token()
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await CreateReplicationSlot(slotName);
            await using var rc = await OpenReplicationConnectionAsync();
            using var cts = GetCancelledCancellationTokenSource();
            {
                var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await rc.DropReplicationSlot(slotName, cancellationToken: cts.Token)).GetAwaiter().GetResult();
            }

        });

        [SkippableFact]
        public Task DropReplicationSlot_on_disposed_connection()
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await CreateReplicationSlot(slotName);
            await using var rc = await OpenReplicationConnectionAsync();
            await rc.DisposeAsync();
            {
                var __ex = Assert.ThrowsAnyAsync<ObjectDisposedException>(async () => await rc.DropReplicationSlot(slotName)).GetAwaiter().GetResult();
                Assert.Equal(typeof(TConnection).Name, __ex.ObjectName);
            }

        });

        #endregion

        [SkippableFact]
        public Task Replication_survives_pauses_longer_than_wal_sender_timeout()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(c, "10.0", "The SHOW command, which is required to run this test was added to the Streaming Replication Protocol in PostgreSQL 10");
            await c.ExecuteNonQueryAsync($"CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);");
            await using var rc = await OpenReplicationConnectionAsync(new OpenGaussConnectionStringBuilder(ConnectionString));
            var walSenderTimeout = ParseTimespan(await rc.Show("wal_sender_timeout"));
            var info = await rc.IdentifySystem();
            if (walSenderTimeout > TimeSpan.FromSeconds(3) && !TestUtil.IsOnBuildServer)
                Skip.If(true, $"wal_sender_timeout is set to {walSenderTimeout}, skipping");
            Console.WriteLine($"The server wal_sender_timeout is configured to {walSenderTimeout}");
            var walReceiverStatusInterval = TimeSpan.FromTicks(walSenderTimeout.Ticks / 2L);
            Console.WriteLine($"Setting {nameof(ReplicationConnection)}.{nameof(ReplicationConnection.WalReceiverStatusInterval)} to {walReceiverStatusInterval}");
            rc.WalReceiverStatusInterval = walReceiverStatusInterval;
            await CreateReplicationSlot(slotName);
            await c.ExecuteNonQueryAsync($"INSERT INTO \"{tableName}\" (name) VALUES ('val1')");
            using var streamingCts = new CancellationTokenSource();

            var replicationEnumerator = StartReplication(rc, slotName, info.XLogPos, streamingCts.Token).GetAsyncEnumerator(streamingCts.Token);
            Assert.True(await replicationEnumerator.MoveNextAsync());

            await Task.Delay(walSenderTimeout * 1.1, CancellationToken.None);

            await c.ExecuteNonQueryAsync($"INSERT INTO \"{tableName}\" (name) VALUES ('val2')");
            Assert.True(await replicationEnumerator.MoveNextAsync());

            var message = replicationEnumerator.Current;
            Assert.True(message.WalStart >= info.XLogPos);
            Assert.True(message.WalEnd >= message.WalStart);

            streamingCts.Cancel();

            {
                var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { while (await replicationEnumerator.MoveNextAsync()) { } }).GetAwaiter().GetResult();
                Assert.IsAssignableFrom<PostgresException>(__ex.InnerException);
                Assert.Equal(PostgresErrorCodes.QueryCanceled, ((PostgresException)__ex.InnerException!).SqlState);
            }


            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);
        });

        [SkippableFact(Skip = "Explicit: Test is flaky (on Windows)")]
        public Task Synchronous_replication()
    => SafeReplicationTest(
        async (slotName, tableName) =>
        {
            await using var c = await OpenConnectionAsync();
            //TestUtil.MinimumPgVersion(c, "9.4", "Logical Replication was introduced in PostgreSQL 9.4");
            //
            TestUtil.MinimumPgVersion(c, "12.0", "Setting wal_sender_timeout at runtime was introduced in in PostgreSQL 12");

            var synchronousCommit = (string)(await c.ExecuteScalarAsync("SHOW synchronous_commit"))!;
            if (synchronousCommit != "local")
                TestUtil.IgnoreExceptOnBuildServer("Ignoring because synchronous_commit isn't 'local'");
            var synchronousStandbyNames = (string)(await c.ExecuteScalarAsync("SHOW synchronous_standby_names"))!;
            if (synchronousStandbyNames != "opengauss_test_sync_standby")
                TestUtil.IgnoreExceptOnBuildServer("Ignoring because synchronous_standby_names isn't 'opengauss_test_sync_standby'");

            await c.ExecuteNonQueryAsync(@$"
    CREATE TABLE {tableName} (id serial PRIMARY KEY, name TEXT NOT NULL);
    ");

            await using var rc = await OpenReplicationConnectionAsync(new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                // This must be one of the configured synchronous_standby_names from postgresql.conf
                ApplicationName = "opengauss_test_sync_standby",
                // We need wal_sender_timeout to be at least twice checkpoint_timeout to avoid getting feedback requests
                // from the backend in physical replication which makes this test fail, so we disable it for this test.
                Options = "-c wal_sender_timeout=0"
            });
            var info = await rc.IdentifySystem();

            // Set WalReceiverStatusInterval to infinite so that the automated feedback doesn't interfere with
            // our manual feedback
            rc.WalReceiverStatusInterval = Timeout.InfiniteTimeSpan;

            await CreateReplicationSlot(slotName);
            using var streamingCts = new CancellationTokenSource();
            var messages = ParseMessages(
                    StartReplication(rc, slotName, info.XLogPos, streamingCts.Token))
                .GetAsyncEnumerator();

            var value1String = Guid.NewGuid().ToString("B");
            // We need to start a separate thread here as the insert command wil not complete until
            // the transaction successfully completes (which we block here from the standby side) and by that
            // will occupy the connection it is bound to.
            var insertTask = Task.Run(async () =>
            {
                await using var insertConn = await OpenConnectionAsync(new OpenGaussConnectionStringBuilder(ConnectionString)
                {
                    Options = "-c synchronous_commit=on"
                });
                await insertConn.ExecuteNonQueryAsync($"INSERT INTO {tableName} (name) VALUES ('{value1String}')");
            });

            var commitLsn = await GetCommitLsn(value1String);

            var result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Null(result); // Not committed yet because we didn't report fsync yet

            // Report last received LSN
            await rc.SendStatusUpdate(CancellationToken.None);

            result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Null(result); // Not committed yet because we still didn't report fsync yet

            // Report last applied LSN
            rc.LastAppliedLsn = commitLsn;
            await rc.SendStatusUpdate(CancellationToken.None);

            result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Null(result); // Not committed yet because we still didn't report fsync yet

            // Report last flushed LSN
            rc.LastFlushedLsn = commitLsn;
            await rc.SendStatusUpdate(CancellationToken.None);

            await insertTask;
            result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Equal(value1String, result); // Now it's committed because we reported fsync

            var value2String = Guid.NewGuid().ToString("B");
            insertTask = Task.Run(async () =>
            {
                await using var insertConn = OpenConnection(new OpenGaussConnectionStringBuilder(ConnectionString)
                {
                    Options = "-c synchronous_commit=remote_apply"
                });
                await insertConn.ExecuteNonQueryAsync($"INSERT INTO {tableName} (name) VALUES ('{value2String}')");
            });

            commitLsn = await GetCommitLsn(value2String);

            result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Equal(value1String, result); // Not committed yet because we didn't report apply yet

            // Report last received LSN
            await rc.SendStatusUpdate(CancellationToken.None);

            result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Equal(value1String, result); // Not committed yet because we still didn't report apply yet

            // Report last applied LSN
            rc.LastAppliedLsn = commitLsn;
            await rc.SendStatusUpdate(CancellationToken.None);

            await insertTask;
            result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Equal(value2String, result); // Now it's committed because we reported apply

            var value3String = Guid.NewGuid().ToString("B");
            insertTask = Task.Run(async () =>
            {
                await using var insertConn = OpenConnection(new OpenGaussConnectionStringBuilder(ConnectionString)
                {
                    Options = "-c synchronous_commit=remote_write"
                });
                await insertConn.ExecuteNonQueryAsync($"INSERT INTO {tableName} (name) VALUES ('{value3String}')");
            });

            await GetCommitLsn(value3String);

            result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Equal(value2String, result); // Not committed yet because we didn't report receive yet

            // Report last received LSN
            await rc.SendStatusUpdate(CancellationToken.None);

            await insertTask;
            result = await c.ExecuteScalarAsync($"SELECT name FROM {tableName} ORDER BY id DESC LIMIT 1;");
            Assert.Equal(value3String, result); // Now it's committed because we reported receive

            streamingCts.Cancel();
            {
                var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await messages.MoveNextAsync()).GetAwaiter().GetResult();
                Assert.IsAssignableFrom<PostgresException>(__ex.InnerException);
                Assert.Equal(PostgresErrorCodes.QueryCanceled, ((PostgresException)__ex.InnerException!).SqlState);
            }

            await rc.DropReplicationSlot(slotName, cancellationToken: CancellationToken.None);

            static async IAsyncEnumerable<(OpenGaussLogSequenceNumber Lsn, string? MessageData)> ParseMessages(
                IAsyncEnumerable<ReplicationMessage> messages)
            {
                await foreach (var msg in messages)
                {
                    if (typeof(TConnection) == typeof(PhysicalReplicationConnection))
                    {
                        var buffer = new MemoryStream();
                        ((XLogDataMessage)msg).Data.CopyTo(buffer);
                        // Hack: This is really gruesome but we really have no idea how many
                        // messages we get in physical replication
                        var messageString = Encoding.ASCII.GetString(buffer.ToArray());
                        yield return (msg.WalEnd, messageString);
                    }
                    else
                    {
                        yield return (msg.WalEnd, null);
                    }
                }
            }

            async Task<OpenGaussLogSequenceNumber> GetCommitLsn(string valueString)
            {
                if (typeof(TConnection) == typeof(PhysicalReplicationConnection))
                    while (await messages.MoveNextAsync())
                        if (messages.Current.MessageData!.Contains(valueString))
                            return messages.Current.Lsn;

                // OpenGaussLogicalReplicationConnection
                // Begin Transaction, Insert, Commit Transaction
                for (var i = 0; i < 3; i++)
                    Assert.True(await messages.MoveNextAsync());
                return messages.Current.Lsn;

            }
        });

        #region BaseBackup

        // ToDo: Implement BaseBackup and create tests for it

        #endregion

        #region BugTests

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3534")]
        public Task Bug3534()
    => SafeReplicationTest(
        async (slotName, _) =>
        {
            await using var rc = await OpenReplicationConnectionAsync();
            var info = await rc.IdentifySystem();
            await CreateReplicationSlot(slotName);
            using var streamingCts = new CancellationTokenSource();
            rc.WalReceiverStatusInterval = TimeSpan.FromSeconds(1D);
            rc.WalReceiverTimeout = TimeSpan.FromSeconds(3D);
            await using var replicationEnumerator = StartReplication(rc, slotName, info.XLogPos, streamingCts.Token).GetAsyncEnumerator(streamingCts.Token);

            var replicationMessageTask = replicationEnumerator.MoveNextAsync();
            streamingCts.CancelAfter(rc.WalReceiverTimeout * 2);

            Assert.Multiple(() =>
            {
                {
                    var __ex = Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                {
                    // We only expect one transaction here but we need to keep polling
                    // because in physical replication we can't prevent internal transactions
                    // from being sent to the replication connection
                    while (true)
                    {
                        await replicationMessageTask;
                        replicationMessageTask = replicationEnumerator.MoveNextAsync();
                    }
                }).GetAwaiter().GetResult();
                }

                Assert.True(streamingCts.IsCancellationRequested);
            });
        });

        #endregion

        async Task CreateReplicationSlot(string slotName)
        {
            await using var c = await OpenConnectionAsync();
            await c.ExecuteNonQueryAsync(typeof(TConnection) == typeof(PhysicalReplicationConnection)
                ? $"SELECT pg_create_physical_replication_slot('{slotName}')"
                : $"SELECT pg_create_logical_replication_slot ('{slotName}', 'test_decoding')");
        }

        async IAsyncEnumerable<ReplicationMessage> StartReplication(TConnection connection, string slotName,
            OpenGaussLogSequenceNumber xLogPos, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            if (typeof(TConnection) == typeof(PhysicalReplicationConnection))
            {
                var slot = new PhysicalReplicationSlot(slotName);
                var rc = (PhysicalReplicationConnection)(ReplicationConnection)connection;
                await foreach (var msg in rc.StartReplication(slot, xLogPos, cancellationToken))
                {
                    yield return msg;
                }
            }
            else if (typeof(TConnection) == typeof(LogicalReplicationConnection))
            {
                var slot = new TestDecodingReplicationSlot(slotName);
                var rc = (LogicalReplicationConnection)(ReplicationConnection)connection;
                await foreach (var msg in rc.StartReplication(slot, cancellationToken, options: new TestDecodingOptions(skipEmptyXacts: true), walLocation: xLogPos))
                {
                    yield return msg;
                }
            }
        }

        static TimeSpan ParseTimespan(string str)
        {
            var span = str.AsSpan();
            var pos = 0;
            var number = 0;
            while (pos < span.Length)
            {
                var c = span[pos];
                if (!char.IsDigit(c))
                    break;
                number = number * 10 + (c - 0x30);
                pos++;
            }

            if (number == 0)
                return Timeout.InfiniteTimeSpan;
            if ("ms".AsSpan().Equals(span.Slice(pos), StringComparison.Ordinal))
                return TimeSpan.FromMilliseconds(number);
            if ("s".AsSpan().Equals(span.Slice(pos), StringComparison.Ordinal))
                return TimeSpan.FromSeconds(number);
            if ("min".AsSpan().Equals(span.Slice(pos), StringComparison.Ordinal))
                return TimeSpan.FromMinutes(number);
            if ("h".AsSpan().Equals(span.Slice(pos), StringComparison.Ordinal))
                return TimeSpan.FromHours(number);
            if ("d".AsSpan().Equals(span.Slice(pos), StringComparison.Ordinal))
                return TimeSpan.FromDays(number);

            throw new ArgumentException($"Can not parse timestamp '{span.ToString()}'");
        }

        protected override string Postfix =>
            "common_" +
            new TConnection() switch
            {
                LogicalReplicationConnection _ => "_l",
                PhysicalReplicationConnection _ => "_p",
                _ => throw new ArgumentOutOfRangeException($"{typeof(TConnection)} is not expected.")
            };
    }
    public class CommonReplicationTests_LogicalReplicationConnection : CommonReplicationTests<LogicalReplicationConnection>
    {
    }

    public class CommonReplicationTests_PhysicalReplicationConnection : CommonReplicationTests<PhysicalReplicationConnection>
    {
    }

}
