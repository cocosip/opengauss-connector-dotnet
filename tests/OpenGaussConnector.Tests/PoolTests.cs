using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{

    public class PoolTests : TestBase
    , IAsyncLifetime
    {
        [SkippableFact]
        public void MinPoolSize_equals_MaxPoolSize()
        {
            using var conn = CreateConnection(new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(MinPoolSize_equals_MaxPoolSize),
                MinPoolSize = 30,
                MaxPoolSize = 30
            }.ToString());
            conn.Open();
        }

        [SkippableFact]
        public void MinPoolSize_bigger_than_MaxPoolSize_throws()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(MinPoolSize_bigger_than_MaxPoolSize_throws),
                MinPoolSize = 2,
                MaxPoolSize = 1
            }.ToString();

            {
                var __ex = Assert.Throws<ArgumentException>(() => CreateConnection(connString));
            }

        }

        [SkippableFact]
        public void Reuse_connector_before_creating_new()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Reuse_connector_before_creating_new),
            }.ToString();

            using var conn = CreateConnection(connString);
            conn.Open();
            var backendId = conn.Connector!.BackendProcessId;
            conn.Close();
            conn.Open();
            Assert.Equal(backendId, conn.Connector.BackendProcessId);
        }

        [SkippableFact]
        public void Get_connector_from_exhausted_pool()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Get_connector_from_exhausted_pool),
                MaxPoolSize = 1,
                Timeout = 0
            }.ToString();

            using var conn1 = CreateConnection(connString);
            conn1.Open();

            // Pool is exhausted
            using var conn2 = CreateConnection(connString);
            new Timer(o => conn1.Close(), null, 1000, Timeout.Infinite);
            conn2.Open();
        }

        //[Test, Explicit, Timeout(10000)]
        public async Task Get_connector_from_exhausted_pool_async()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Get_connector_from_exhausted_pool_async),
                MaxPoolSize = 1,
                Timeout = 0
            }.ToString();

            using var conn1 = CreateConnection(connString);
            await conn1.OpenAsync();

            // Pool is exhausted
            using var conn2 = CreateConnection(connString);
            using (new Timer(o => conn1.Close(), null, 1000, Timeout.Infinite))
                await conn2.OpenAsync();
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Timeout_getting_connector_from_exhausted_pool(bool async)
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxPoolSize = 1,
                Timeout = 2
            };

            using var _ = CreateTempPool(csb, out var connString);
            using (var conn1 = CreateConnection(connString))
            {
                await conn1.OpenAsync();
                // Pool is now exhausted

                await using var conn2 = CreateConnection(connString);
                var e = async
                    ? Assert.ThrowsAsync<OpenGaussException>(async () => await conn2.OpenAsync()).GetAwaiter().GetResult()!
                    : Assert.Throws<OpenGaussException>(() => conn2.Open())!;

                Assert.IsType<TimeoutException>(e.InnerException);
            }

            // conn1 should now be back in the pool as idle
            using (var conn3 = CreateConnection(connString))
                conn3.Open();
        }

        [SkippableFact]
        public async Task Timeout_getting_connector_from_exhausted_pool_async()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Timeout_getting_connector_from_exhausted_pool_async),
                MaxPoolSize = 1,
                Timeout = 2
            }.ToString();

            using (var conn1 = CreateConnection(connString))
            {
                await conn1.OpenAsync();

                // Pool is exhausted
                using (var conn2 = CreateConnection(connString))
                {
                    var __ex = Assert.ThrowsAsync<OpenGaussException>(async () => await conn2.OpenAsync()).GetAwaiter().GetResult();
                }

            }
            // conn1 should now be back in the pool as idle
            using (var conn3 = CreateConnection(connString))
                conn3.Open();
        }

        [SkippableFact(Timeout = 10000, Skip = "Explicit: Timing-based")]
        public async Task OpenAsync_cancel()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(OpenAsync_cancel),
                MaxPoolSize = 1,
            }.ToString();

            using var conn1 = CreateConnection(connString);
            await conn1.OpenAsync();

            Assert.True(PoolManager.TryGetValue(connString, out var pool));
            AssertPoolState(pool, open: 1, idle: 0);

            // Pool is exhausted
            using (var conn2 = CreateConnection(connString))
            {
                var cts = new CancellationTokenSource(1000);
                var openTask = conn2.OpenAsync(cts.Token);
                AssertPoolState(pool, open: 1, idle: 0);
                {
                    var __ex = Assert.ThrowsAsync<OperationCanceledException>(async () => await openTask).GetAwaiter().GetResult();
                }

            }

            AssertPoolState(pool, open: 1, idle: 0);
            using (var conn2 = CreateConnection(connString))
            using (new Timer(o => conn1.Close(), null, 1000, Timeout.Infinite))
            {
                await conn2.OpenAsync();
                AssertPoolState(pool, open: 1, idle: 0);
            }
            AssertPoolState(pool, open: 1, idle: 1);
        }

        [SkippableFact]
        public void ResetOnClose()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(ResetOnClose),
                SearchPath = "public"
            }.ToString();
            using var conn = CreateConnection(connString);
            conn.Open();
            Assert.DoesNotContain("pg_temp", (string)conn.ExecuteScalar("SHOW search_path")!);
            var backendId = conn.Connector!.BackendProcessId;
            conn.ExecuteNonQuery("SET search_path=pg_temp");
            conn.Close();

            conn.Open();
            Assert.Equal(backendId, conn.Connector.BackendProcessId);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("public", conn.ExecuteScalar("SHOW search_path"));
        }

        [SkippableFact]
        public void ConnectionPruningInterval_zero_throws()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(ConnectionPruningInterval_zero_throws),
                ConnectionPruningInterval = 0
            }.ToString();

            Assert.Throws<ArgumentException>(() => OpenConnection(connString));
        }

        [SkippableFact]
        public void ConnectionPruningInterval_bigger_than_ConnectionIdleLifetime_throws()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(ConnectionPruningInterval_bigger_than_ConnectionIdleLifetime_throws),
                ConnectionIdleLifetime = 1,
                ConnectionPruningInterval = 2
            }.ToString();

            Assert.Throws<ArgumentException>(() => OpenConnection(connString));
        }

        [SkippableTheory(Skip = "Explicit: Slow, and flaky under pressure, based on timing")]
        [InlineData(0, 2, 1, 2)]
        [InlineData(1, 2, 1, 2)]
        [InlineData(2, 2, 1, 2)]
        [InlineData(2, 3, 2, 2)]
        [InlineData(2, 1, 1, 1)]
        [InlineData(2, 20, 3, 7)] // test high samples.
        public void Prune_idle_connectors(int minPoolSize, int connectionIdleLifeTime, int connectionPruningInterval, int samples)
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Prune_idle_connectors),
                MinPoolSize = minPoolSize,
                ConnectionIdleLifetime = connectionIdleLifeTime,
                ConnectionPruningInterval = connectionPruningInterval
            }.ToString();

            var connectionPruningIntervalMs = connectionPruningInterval * 1000;

            using var conn1 = OpenConnection(connString);
            using var conn2 = OpenConnection(connString);
            using var conn3 = OpenConnection(connString);
            Assert.True(PoolManager.TryGetValue(connString, out var pool));

            conn1.Close();
            conn2.Close();
            AssertPoolState(pool!, open: 3, idle: 2);

            var paddingMs = 100; // 100ms
            var sleepInterval = connectionPruningIntervalMs + paddingMs;
            var total = 0;

            for (var i = 0; i < samples - 1; i++)
            {
                total += sleepInterval;
                Thread.Sleep(sleepInterval);
                // ConnectionIdleLifetime not yet reached.
                AssertPoolState(pool, open: 3, idle: 2);
            }

            // final cycle to do pruning.
            Thread.Sleep(Math.Max(sleepInterval, (connectionIdleLifeTime * 1000) - total));

            // ConnectionIdleLifetime reached, we still have one connection open minimum,
            // and as a result we have minPoolSize - 1 idle connections.
            AssertPoolState(pool, open: Math.Max(1, minPoolSize), idle: Math.Max(0, minPoolSize - 1));
        }

        [SkippableFact]
        public void Close_releases_waiter_on_another_thread()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Close_releases_waiter_on_another_thread),
                MaxPoolSize = 1
            }.ToString();
            var conn1 = CreateConnection(connString);
            try
            {
                conn1.Open();   // Pool is now exhausted

                Assert.True(PoolManager.TryGetValue(connString, out var pool));
                AssertPoolState(pool, open: 1, idle: 0);

                Func<Task<int>> asyncOpener = async () =>
                {
                    using (var conn2 = CreateConnection(connString))
                    {
                        await conn2.OpenAsync();
                        AssertPoolState(pool, open: 1, idle: 0);
                    }
                    AssertPoolState(pool, open: 1, idle: 1);
                    return Thread.CurrentThread.ManagedThreadId;
                };

                // Start an async open which will not complete as the pool is exhausted.
                var asyncOpenerTask = asyncOpener();
                conn1.Close();  // Complete the async open by closing conn1
                var asyncOpenerThreadId = asyncOpenerTask.GetAwaiter().GetResult();
                AssertPoolState(pool, open: 1, idle: 1);

                Assert.NotEqual(Thread.CurrentThread.ManagedThreadId, asyncOpenerThreadId);
            }
            finally
            {
                conn1.Close();
                OpenGaussConnection.ClearPool(conn1);
            }
        }

        [SkippableFact]
        public void Release_waiter_on_connection_failure()
        {
            var connectionString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Release_waiter_on_connection_failure),
                Port = 9999,
                MaxPoolSize = 1
            }.ToString();

            try
            {
                var tasks = Enumerable.Range(0, 2).Select(i => Task.Run(async () =>
                {
                    using var conn = CreateConnection(connectionString);
                    await conn.OpenAsync();
                })).ToArray();

                try
                {
                    Task.WaitAll(tasks);
                }
                catch (AggregateException e)
                {
                    foreach (var inner in e.InnerExceptions)
                        Assert.IsType<OpenGaussException>(inner);
                    return;
                }
                Assert.Fail();
            }
            finally
            {
                OpenGaussConnection.ClearPool(CreateConnection(connectionString));
            }
        }

        [SkippableTheory]
        [InlineData(1)]
        [InlineData(2)]
        public void ClearPool(int iterations)
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(ClearPool)
            }.ToString();

            OpenGaussConnection conn;
            for (var i = 0; i < iterations; i++)
            {
                using (conn = OpenConnection(connString)) { }
                // Now have one connection in the pool
                Assert.True(PoolManager.TryGetValue(connString, out var pool));
                AssertPoolState(pool, open: 1, idle: 1);

                OpenGaussConnection.ClearPool(conn);
                AssertPoolState(pool, open: 0, idle: 0);
            }
        }

        [SkippableFact]
        public void ClearPool_with_busy()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(ClearPool_with_busy)
            }.ToString();

            ConnectorSource? pool;
            using (var conn = OpenConnection(connString))
            {
                OpenGaussConnection.ClearPool(conn);
                // conn is still busy but should get closed when returned to the pool

                Assert.True(PoolManager.TryGetValue(connString, out pool));
                AssertPoolState(pool, open: 1, idle: 0);
            }
            AssertPoolState(pool, open: 0, idle: 0);
        }

        [SkippableFact]
        public void ClearPool_with_no_pool()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(ClearPool_with_no_pool)
            }.ToString();
            using var conn = CreateConnection(connString);
            OpenGaussConnection.ClearPool(conn);
        }

        [SkippableFact]
        public void Open_physical_failure()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Open_physical_failure),
                Host = "127.0.0.1",
                Port = 1,
                MaxPoolSize = 1
            }.ToString();
            using var conn = CreateConnection(connString);
            for (var i = 0; i < 1; i++)
            {
                var __ex = Assert.Throws<OpenGaussException>(() => conn.Open());
                Assert.IsType<SocketException>(__ex.InnerException);
            }

            Assert.True(PoolManager.TryGetValue(connString, out var pool));
            AssertPoolState(pool, open: 0, idle: 0);
        }

        //[Test, Explicit]
        //[TestCase(10, 10, 30, true)]
        //[TestCase(10, 10, 30, false)]
        //[TestCase(10, 20, 30, true)]
        //[TestCase(10, 20, 30, false)]
        public void Exercise_pool(int maxPoolSize, int numTasks, int seconds, bool async)
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Exercise_pool),
                MaxPoolSize = maxPoolSize
            }.ToString();

            Console.WriteLine($"Spinning up {numTasks} parallel tasks for {seconds} seconds (MaxPoolSize={maxPoolSize})...");
            StopFlag = 0;
            var tasks = Enumerable.Range(0, numTasks).Select(i => Task.Run(async () =>
            {
                while (StopFlag == 0)
                {
                    using var conn = CreateConnection(connString);
                    if (async)
                        await conn.OpenAsync();
                    else
                        conn.Open();
                }
            })).ToArray();

            Thread.Sleep(seconds * 1000);
            Interlocked.Exchange(ref StopFlag, 1);
            Console.WriteLine("Stopped. Waiting for all tasks to stop...");
            Task.WaitAll(tasks);
            Console.WriteLine("Done");
        }

        [SkippableFact]
        public async Task ConnectionLifetime()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ConnectionLifetime = 1
            };

            using var _ = CreateTempPool(builder, out var connectionString);
            await using var conn = new OpenGaussConnection(connectionString);
            await conn.OpenAsync();
            var processId = await conn.ExecuteScalarAsync("SELECT pg_backend_pid()");
            await conn.CloseAsync();

            await Task.Delay(2000);

            await conn.OpenAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueNotEqual(processId, await conn.ExecuteScalarAsync("SELECT pg_backend_pid()"));
        }

        #region Support

        volatile int StopFlag;

        void AssertPoolState(ConnectorSource? pool, int open, int idle)
        {
            if (pool == null)
                throw new ArgumentNullException(nameof(pool));

            var (openState, idleState, _) = pool.Statistics;
            Assert.Equal(open, openState);
            Assert.Equal(idle, idleState);
        }

        // With MaxPoolSize=1, opens many connections in parallel and executes a simple SELECT. Since there's only one
        // physical connection, all operations will be completely serialized
        [SkippableFact]
        public Task OnePhysicalConnectionManyCommands()
        {
            const int numParallelCommands = 10000;

            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxPoolSize = 1,
                MaxAutoPrepare = 5,
                AutoPrepareMinUsages = 5,
                Timeout = 0
            }.ToString();

            return Task.WhenAll(Enumerable.Range(0, numParallelCommands)
                .Select(async i =>
                {
                    using var conn = new OpenGaussConnection(connString);
                    await conn.OpenAsync();
                    using var cmd = new OpenGaussCommand("SELECT " + i, conn);
                    var result = await cmd.ExecuteScalarAsync();
                    Assert.Equal(i, result);
                }));
        }

        // When multiplexing, and the pool is totally saturated (at Max Pool Size and 0 idle connectors), we select
        // the connector with the least commands in flight and execute on it. We must never select a connector with
        // a pending transaction on it.
        // TODO: Test not tested
        [SkippableFact(Skip = "Multiplexing: fails")]
        public void MultiplexedCommandDoesntGetExecutedOnTransactionedConnector()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxPoolSize = 1,
                Timeout = 1
            }.ToString();

            using var connWithTx = OpenConnection(connString);
            using var tx = connWithTx.BeginTransaction();
            // connWithTx should now be bound with the only physical connector available.
            // Any commands execute should timeout

            using var conn2 = OpenConnection(connString);
            using var cmd = new OpenGaussCommand("SELECT 1", conn2);
            Assert.ThrowsAsync<OpenGaussException>(() => cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
        }

        protected override OpenGaussConnection CreateConnection(string? connectionString = null)
        {
            var conn = base.CreateConnection(connectionString);
            _cleanup.Add(conn);
            return conn;
        }

        readonly List<OpenGaussConnection> _cleanup = new();

        public void Cleanup()
        {
            foreach (var c in _cleanup)
            {
                OpenGaussConnection.ClearPool(c);
            }
            _cleanup.Clear();
        }

        #endregion

        public Task InitializeAsync()
        {
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            Cleanup();
            return Task.CompletedTask;
        }
    }
}
