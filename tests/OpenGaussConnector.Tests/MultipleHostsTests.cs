
using OpenGaussConnector;
using OpenGaussConnector.Internal;
using OpenGaussConnector.Tests.Support;
using Xunit;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;

using static OpenGaussConnector.Tests.Support.MockState;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{
    public class MultipleHostsTests : TestBase
    {
        public static readonly object[][] MyCases =
        {
            new object[] { "standby",        new[] { Primary,         Standby         }, 1 },
            new object[] { "standby",        new[] { PrimaryReadOnly, Standby         }, 1 },
            new object[] { "prefer-standby", new[] { Primary,         Standby         }, 1 },
            new object[] { "prefer-standby", new[] { PrimaryReadOnly, Standby         }, 1 },
            new object[] { "prefer-standby", new[] { Primary,         Primary         }, 0 },
            new object[] { "primary",        new[] { Standby,         Primary         }, 1 },
            new object[] { "primary",        new[] { Standby,         PrimaryReadOnly }, 1 },
            new object[] { "prefer-primary", new[] { Standby,         Primary         }, 1 },
            new object[] { "prefer-primary", new[] { Standby,         PrimaryReadOnly }, 1 },
            new object[] { "prefer-primary", new[] { Standby,         Standby         }, 0 },
            new object[] { "any",            new[] { Standby,         Primary         }, 0 },
            new object[] { "any",            new[] { Primary,         Standby         }, 0 },
            new object[] { "any",            new[] { PrimaryReadOnly, Standby         }, 0 },
            new object[] { "read-write",     new[] { Standby,         Primary         }, 1 },
            new object[] { "read-write",     new[] { PrimaryReadOnly, Primary         }, 1 },
            new object[] { "read-only",      new[] { Primary,         Standby         }, 1 },
            new object[] { "read-only",      new[] { PrimaryReadOnly, Standby         }, 0 }
        };

        [SkippableTheory(Timeout = 60000)]
        [MemberData(nameof(MyCases))]
        public async Task Connect_to_correct_host_pooled(string targetSessionAttributes, MockState[] servers, int expectedServer)
        {
            var postmasters = servers.Select(s => PgPostmasterMock.Start(state: s)).ToArray();
            await using var __ = new DisposableWrapper(postmasters);

            var connectionStringBuilder = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(postmasters),
                TargetSessionAttributes = targetSessionAttributes,
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                Pooling = true
            };

            using var pool = CreateTempPool(connectionStringBuilder, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            Assert.Equal(postmasters[expectedServer].Port, conn.Port);

            for (var i = 0; i <= expectedServer; i++)
                _ = await postmasters[i].WaitForServerConnection();
        }

        [SkippableTheory(Timeout = 60000)]
        [MemberData(nameof(MyCases))]
        public async Task Connect_to_correct_host_unpooled(string targetSessionAttributes, MockState[] servers, int expectedServer)
        {
            var postmasters = servers.Select(s => PgPostmasterMock.Start(state: s)).ToArray();
            await using var __ = new DisposableWrapper(postmasters);

            var connectionStringBuilder = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(postmasters),
                TargetSessionAttributes = targetSessionAttributes,
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                Pooling = false
            };

            using var pool = CreateTempPool(connectionStringBuilder, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            Assert.Equal(postmasters[expectedServer].Port, conn.Port);

            for (var i = 0; i <= expectedServer; i++)
                _ = await postmasters[i].WaitForServerConnection();
        }

        [SkippableTheory(Timeout = 60000)]
        [MemberData(nameof(MyCases))]
        public async Task Connect_to_correct_host_with_available_idle(
    string targetSessionAttributes, MockState[] servers, int expectedServer)
        {
            var postmasters = servers.Select(s => PgPostmasterMock.Start(state: s)).ToArray();
            await using var __ = new DisposableWrapper(postmasters);

            // First, open and close a connection with the TargetSessionAttributes matching the first server.
            // This ensures wew have an idle connection in the pool.
            var connectionStringBuilder = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(postmasters),
                TargetSessionAttributes = servers[0] switch
                {
                    Primary => "read-write",
                    PrimaryReadOnly => "read-only",
                    Standby => "standby",
                    _ => throw new ArgumentOutOfRangeException()
                },
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
            };

            using var pool = CreateTempPool(connectionStringBuilder, out var connectionString);
            await using (_ = await OpenConnectionAsync(connectionString))
            {
                // Do nothing, close to have an idle connection in the pool.
            }

            // Now connect with the test TargetSessionAttributes
            connectionString = new OpenGaussConnectionStringBuilder(connectionString)
            {
                TargetSessionAttributes = targetSessionAttributes.ToString()
            }.ConnectionString;

            await using var conn = await OpenConnectionAsync(connectionString);

            Assert.Equal(postmasters[expectedServer].Port, conn.Port);

            for (var i = 0; i <= expectedServer; i++)
                _ = await postmasters[i].WaitForServerConnection();
        }

        [SkippableTheory(Timeout = 60000)]
        [InlineData("standby", new[] { Primary, Primary })]
        [InlineData("primary", new[] { Standby, Standby })]
        [InlineData("read-write", new[] { PrimaryReadOnly, Standby })]
        [InlineData("read-only", new[] { Primary, Primary })]
        public async Task Valid_host_not_found(string targetSessionAttributes, MockState[] servers)
        {
            var postmasters = servers.Select(s => PgPostmasterMock.Start(state: s)).ToArray();
            await using var __ = new DisposableWrapper(postmasters);

            var connectionStringBuilder = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(postmasters),
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                TargetSessionAttributes = targetSessionAttributes
            };

            using var pool = CreateTempPool(connectionStringBuilder.ConnectionString, out var connectionString);

            var exception = Assert.ThrowsAsync<OpenGaussException>(async () => await OpenConnectionAsync(connectionString)).GetAwaiter().GetResult()!;
            Assert.Equal("No suitable host was found.", exception.Message);
            Assert.Null(exception.InnerException);

            for (var i = 0; i < servers.Length; i++)
                _ = await postmasters[i].WaitForServerConnection();
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Enlist_depends_on_session_attributes()
        {
            await using var primaryPostmaster = PgPostmasterMock.Start(state: Primary);
            await using var standbyPostmaster = PgPostmasterMock.Start(state: Standby);

            var defaultCsb = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(primaryPostmaster, standbyPostmaster),
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                Enlist = true,
            };

            using var _ = CreateTempPool(defaultCsb.ConnectionString, out var defaultConnectionString);

            var primaryCsb = new OpenGaussConnectionStringBuilder(defaultConnectionString)
            {
                TargetSessionAttributes = "primary",
            };

            var standbyCsb = new OpenGaussConnectionStringBuilder(defaultConnectionString)
            {
                TargetSessionAttributes = "standby",
            };

            var preferPrimaryCsb = new OpenGaussConnectionStringBuilder(defaultConnectionString)
            {
                TargetSessionAttributes = "prefer-primary",
            };

            var preferStandbyCsb = new OpenGaussConnectionStringBuilder(defaultConnectionString)
            {
                TargetSessionAttributes = "prefer-standby",
            };

            // Note that the transaction scope is not disposed due to a rollback (which isn't something a mock expects)
            var ts = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);

            PhysicalConnector primaryConnector;
            PhysicalConnector standbyConnector;

            using (var primaryConnection = await OpenConnectionAsync(primaryCsb.ConnectionString))
            {
                primaryConnector = primaryConnection.Connector!;
            }

            using (var preferPrimaryConnection = await OpenConnectionAsync(preferPrimaryCsb.ConnectionString))
            {
                Assert.Same(primaryConnector, preferPrimaryConnection.Connector);
            }

            using (var preferStandbyConnection = await OpenConnectionAsync(preferStandbyCsb.ConnectionString))
            {
                Assert.Same(primaryConnector, preferStandbyConnection.Connector);
            }

            using (var standbyConnection = await OpenConnectionAsync(standbyCsb.ConnectionString))
            {
                standbyConnector = standbyConnection.Connector!;
            }

            using (var preferPrimaryConnection = await OpenConnectionAsync(preferPrimaryCsb.ConnectionString))
            {
                Assert.Same(standbyConnector, preferPrimaryConnection.Connector);
            }

            using (var preferStandbyConnection = await OpenConnectionAsync(preferStandbyCsb.ConnectionString))
            {
                Assert.Same(standbyConnector, preferStandbyConnection.Connector);
            }

            Assert.NotSame(primaryConnector, standbyConnector);

            await primaryPostmaster.WaitForServerConnection();
            await standbyPostmaster.WaitForServerConnection();
        }

        [SkippableFact]
        public void All_hosts_are_down()
        {
            var endpoint = new IPEndPoint(IPAddress.Loopback, 0);

            using var socket1 = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket1.Bind(endpoint);
            var localEndPoint1 = (IPEndPoint)socket1.LocalEndPoint!;

            using var socket2 = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket2.Bind(endpoint);
            var localEndPoint2 = (IPEndPoint)socket2.LocalEndPoint!;

            // Note that we Bind (to reserve the port), but do not Listen - connection attempts will fail.

            var connectionString = new OpenGaussConnectionStringBuilder
            {
                Host = $"{localEndPoint1.Address}:{localEndPoint1.Port},{localEndPoint2.Address}:{localEndPoint2.Port}"
            }.ConnectionString;

            var exception = Assert.ThrowsAsync<OpenGaussException>(async () => await OpenConnectionAsync(connectionString)).GetAwaiter().GetResult()!;
            var aggregateException = (AggregateException)exception.InnerException!;
            Assert.Equal(2, aggregateException.InnerExceptions.Count);

            for (var i = 0; i < aggregateException.InnerExceptions.Count; i++)
            {
                {
                    var __ex = Assert.IsType<OpenGaussException>(aggregateException.InnerExceptions[i]);
                    Assert.IsType<SocketException>(__ex.InnerException);
                    Assert.Equal(SocketError.ConnectionRefused, ((SocketException)__ex.InnerException!).SocketErrorCode);
                }

            }
        }

        [SkippableTheory(Timeout = 60000)]
        [InlineData(true, PostgresErrorCodes.InvalidCatalogName)]
        [InlineData(true, PostgresErrorCodes.CannotConnectNow)]
        [InlineData(false, PostgresErrorCodes.InvalidCatalogName)]
        [InlineData(false, PostgresErrorCodes.CannotConnectNow)]
        public async Task All_hosts_are_unavailable(bool pooling, string errorCode)
        {
            await using var primaryPostmaster = PgPostmasterMock.Start(state: Primary, startupErrorCode: errorCode);
            await using var standbyPostmaster = PgPostmasterMock.Start(state: Standby, startupErrorCode: errorCode);

            var builder = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(primaryPostmaster, standbyPostmaster),
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                TargetSessionAttributes = "any",
                Pooling = pooling,
            };

            using var _ = CreateTempPool(builder.ConnectionString, out var connectionString);

            var ex = Assert.ThrowsAsync<PostgresException>(async () => await OpenConnectionAsync(connectionString)).GetAwaiter().GetResult()!;
            Assert.Equal(errorCode, ex.SqlState);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task First_host_is_down()
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            var endpoint = new IPEndPoint(IPAddress.Loopback, 0);
            socket.Bind(endpoint);
            var localEndPoint = (IPEndPoint)socket.LocalEndPoint!;
            // Note that we Bind (to reserve the port), but do not Listen - connection attempts will fail.

            await using var postmaster = PgPostmasterMock.Start(state: Primary);

            var connectionString = new OpenGaussConnectionStringBuilder
            {
                Host = $"{localEndPoint.Address}:{localEndPoint.Port},{postmaster.Host}:{postmaster.Port}",
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading
            }.ConnectionString;

            await using var conn = await OpenConnectionAsync(connectionString);
            Assert.Equal(postmaster.Port, conn.Port);
        }

        [SkippableTheory(Timeout = 60000)]
        [InlineData("any")]
        [InlineData("primary")]
        [InlineData("standby")]
        [InlineData("prefer-primary")]
        [InlineData("prefer-standby")]
        [InlineData("read-write")]
        [InlineData("read-only")]
        public async Task TargetSessionAttributes_with_single_host(string targetSessionAttributes)
        {
            var connectionString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                TargetSessionAttributes = targetSessionAttributes
            }.ConnectionString;

            if (targetSessionAttributes == "any")
            {
                await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
                using var pool = CreateTempPool(postmasterMock.ConnectionString, out connectionString);
                await using var conn = await OpenConnectionAsync(connectionString);
                _ = await postmasterMock.WaitForServerConnection();
            }
            else
            {
                Assert.ThrowsAsync<NotSupportedException>(async () => await OpenConnectionAsync(connectionString))
                    .GetAwaiter().GetResult();
            }
        }

        [SkippableFact]
        public void TargetSessionAttributes_default_is_null()
    => Assert.Null(new OpenGaussConnectionStringBuilder().TargetSessionAttributes);

        [SkippableFact(Timeout = 60000)]
        public async Task TargetSessionAttributes_uses_environment_variable()
        {
            using var envVarResetter = SetEnvironmentVariable("PGTARGETSESSIONATTRS", "prefer-standby");

            await using var primaryPostmaster = PgPostmasterMock.Start(state: Primary);
            await using var standbyPostmaster = PgPostmasterMock.Start(state: Standby);

            var builder = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(primaryPostmaster, standbyPostmaster),
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading
            };

            Assert.Null(builder.TargetSessionAttributes);

            using var _ = CreateTempPool(builder.ConnectionString, out var connectionString);

            await using var conn = await OpenConnectionAsync(connectionString);
            Assert.Equal(standbyPostmaster.Port, conn.Port);
        }

        [SkippableFact]
        public void TargetSessionAttributes_invalid_throws()
    => Assert.Throws<ArgumentException>(() =>
        new OpenGaussConnectionStringBuilder
        {
            TargetSessionAttributes = nameof(TargetSessionAttributes_invalid_throws)
        });

        [SkippableFact]
        public void HostRecheckSeconds_default_value()
        {
            var builder = new OpenGaussConnectionStringBuilder();
            Assert.Equal(10, builder.HostRecheckSeconds);
            Assert.Equal(TimeSpan.FromSeconds(10), builder.HostRecheckSecondsTranslated);
        }

        [SkippableFact]
        public void HostRecheckSeconds_zero_value()
        {
            var builder = new OpenGaussConnectionStringBuilder
            {
                HostRecheckSeconds = 0,
            };
            Assert.Equal(0, builder.HostRecheckSeconds);
            Assert.Equal(TimeSpan.FromSeconds(-1), builder.HostRecheckSecondsTranslated);
        }

        [SkippableFact]
        public void HostRecheckSeconds_invalid_throws()
    => Assert.Throws<ArgumentException>(() =>
        new OpenGaussConnectionStringBuilder
        {
            HostRecheckSeconds = -1
        });

        [SkippableFact(Timeout = 60000)]
        public async Task Connect_with_load_balancing()
        {
            await using var primaryPostmaster = PgPostmasterMock.Start(state: Primary);
            await using var standbyPostmaster = PgPostmasterMock.Start(state: Standby);

            var defaultCsb = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(primaryPostmaster, standbyPostmaster),
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                MaxPoolSize = 1,
                LoadBalanceHosts = true,
            };

            using var _ = CreateTempPool(defaultCsb.ConnectionString, out var defaultConnectionString);

            PhysicalConnector firstConnector;
            PhysicalConnector secondConnector;

            await using (var firstConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                firstConnector = firstConnection.Connector!;
            }

            await using (var secondConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                secondConnector = secondConnection.Connector!;
            }

            Assert.NotSame(firstConnector, secondConnector);

            await using (var firstBalancedConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                Assert.Same(firstConnector, firstBalancedConnection.Connector);
            }

            await using (var secondBalancedConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                Assert.Same(secondConnector, secondBalancedConnection.Connector);
            }

            await using (var thirdBalancedConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                Assert.Same(firstConnector, thirdBalancedConnection.Connector);
            }
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Connect_without_load_balancing()
        {
            await using var primaryPostmaster = PgPostmasterMock.Start(state: Primary);
            await using var standbyPostmaster = PgPostmasterMock.Start(state: Standby);

            var defaultCsb = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(primaryPostmaster, standbyPostmaster),
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                MaxPoolSize = 1,
                LoadBalanceHosts = false,
            };

            using var _ = CreateTempPool(defaultCsb.ConnectionString, out var defaultConnectionString);

            PhysicalConnector firstConnector;
            PhysicalConnector secondConnector;

            await using (var firstConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                firstConnector = firstConnection.Connector!;
            }
            await using (var secondConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                Assert.Same(firstConnector, secondConnection.Connector);
            }
            await using (var firstConnection = await OpenConnectionAsync(defaultConnectionString))
            await using (var secondConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                secondConnector = secondConnection.Connector!;
            }

            Assert.NotSame(firstConnector, secondConnector);

            await using (var firstUnbalancedConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                Assert.Same(firstConnector, firstUnbalancedConnection.Connector);
            }

            await using (var secondUnbalancedConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                Assert.Same(firstConnector, secondUnbalancedConnection.Connector);
            }
        }

        [SkippableTheory(Timeout = 60000)]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Connect_state_changing_hosts(bool alwaysCheckHostState)
        {
            await using var primaryPostmaster = PgPostmasterMock.Start(state: Primary);
            await using var standbyPostmaster = PgPostmasterMock.Start(state: Standby);

            var defaultCsb = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(primaryPostmaster, standbyPostmaster),
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                MaxPoolSize = 1,
                HostRecheckSeconds = alwaysCheckHostState ? 0 : int.MaxValue,
                TargetSessionAttributes = "prefer-primary",
                NoResetOnClose = true,
            };

            using var _ = CreateTempPool(defaultCsb.ConnectionString, out var defaultConnectionString);

            PhysicalConnector firstConnector;
            PhysicalConnector secondConnector;
            var firstServerTask = Task.Run(async () =>
            {
                var server = await primaryPostmaster.WaitForServerConnection();
                if (!alwaysCheckHostState)
                    return;

                // Update the state after a 'failover'
                await server.SendMockState(Standby);
            });
            var secondServerTask = Task.Run(async () =>
            {
                var server = await standbyPostmaster.WaitForServerConnection();
                if (!alwaysCheckHostState)
                    return;

                // As TargetSessionAttributes is 'prefer', it does another cycle for the 'unpreferred'
                await server.SendMockState(Standby);
                // Update the state after a 'failover'
                await server.SendMockState(Primary);
            });

            await using (var firstConnection = await OpenConnectionAsync(defaultConnectionString))
            await using (var secondConnection = await OpenConnectionAsync(defaultConnectionString))
            {
                firstConnector = firstConnection.Connector!;
                secondConnector = secondConnection.Connector!;
            }

            await using var thirdConnection = await OpenConnectionAsync(defaultConnectionString);
            Assert.Same(alwaysCheckHostState ? secondConnector : firstConnector, thirdConnection.Connector);

            await firstServerTask;
            await secondServerTask;
        }

        [SkippableFact]
        public void Cluster_state_cache_basic()
        {
            const string host = nameof(Cluster_state_cache_basic);
            var timeStamp = DateTime.UtcNow;

            ClusterStateCache.UpdateClusterState(host, 5432, ClusterState.PrimaryReadWrite, timeStamp, TimeSpan.Zero);
            Assert.Equal(ClusterState.PrimaryReadWrite, ClusterStateCache.GetClusterState(host, 5432, ignoreExpiration: false));

            // Update with the same timestamp - shouldn't change anything
            ClusterStateCache.UpdateClusterState(host, 5432, ClusterState.Standby, timeStamp, TimeSpan.Zero);
            Assert.Equal(ClusterState.PrimaryReadWrite, ClusterStateCache.GetClusterState(host, 5432, ignoreExpiration: false));
            // Update with a new timestamp
            timeStamp = timeStamp.AddSeconds(1);
            ClusterStateCache.UpdateClusterState(host, 5432, ClusterState.PrimaryReadOnly, timeStamp, TimeSpan.Zero);
            Assert.Equal(ClusterState.PrimaryReadOnly, ClusterStateCache.GetClusterState(host, 5432, ignoreExpiration: false));

            // Expired state returns as Unknown (depending on ignoreExpiration)
            timeStamp = timeStamp.AddSeconds(1);
            ClusterStateCache.UpdateClusterState(host, 5432, ClusterState.PrimaryReadWrite, timeStamp, TimeSpan.FromSeconds(-1));
            Assert.Equal(ClusterState.Unknown, ClusterStateCache.GetClusterState(host, 5432, ignoreExpiration: false));
            Assert.Equal(ClusterState.PrimaryReadWrite, ClusterStateCache.GetClusterState(host, 5432, ignoreExpiration: true));
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_offline_state_on_connection_failure()
        {
            await using var server = PgPostmasterMock.Start(ConnectionString, startupErrorCode: PostgresErrorCodes.ConnectionFailure);
            var csb = new OpenGaussConnectionStringBuilder(server.ConnectionString);
            await using var conn = new OpenGaussConnection(csb.ConnectionString);

            var ex = Assert.ThrowsAsync<PostgresException>(conn.OpenAsync).GetAwaiter().GetResult()!;
            Assert.Equal(PostgresErrorCodes.ConnectionFailure, ex.SqlState);

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Offline, state);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_unknown_state_on_connection_authentication_failure()
        {
            await using var server = PgPostmasterMock.Start(ConnectionString, startupErrorCode: PostgresErrorCodes.InvalidAuthorizationSpecification);
            var csb = new OpenGaussConnectionStringBuilder(server.ConnectionString);
            await using var conn = new OpenGaussConnection(csb.ConnectionString);

            var ex = Assert.ThrowsAsync<PostgresException>(conn.OpenAsync).GetAwaiter().GetResult()!;
            Assert.Equal(PostgresErrorCodes.InvalidAuthorizationSpecification, ex.SqlState);

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_offline_state_on_query_execution_pg_critical_failure()
        {
            await using var postmaster = PgPostmasterMock.Start(ConnectionString);
            var csb = new OpenGaussConnectionStringBuilder(postmaster.ConnectionString);
            await using var conn = await OpenConnectionAsync(csb);
            await using var anotherConn = await OpenConnectionAsync(csb);
            await anotherConn.CloseAsync();

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(2, conn.Pool.Statistics.Total);

            var server = await postmaster.WaitForServerConnection();
            await server.WriteErrorResponse(PostgresErrorCodes.CrashShutdown).FlushAsync();

            var ex = Assert.ThrowsAsync<PostgresException>(() => conn.ExecuteNonQueryAsync("SELECT 1")).GetAwaiter().GetResult()!;
            Assert.Equal(PostgresErrorCodes.CrashShutdown, ex.SqlState);
            Assert.Equal(ConnectionState.Closed, conn.State);

            state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Offline, state);
            Assert.Equal(0, conn.Pool.Statistics.Total);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_offline_state_on_query_execution_pg_non_critical_failure()
        {
            PoolManager.Reset();
            // We reset the cluster's state
            // Because other tests might have marked the host as disabled
            ClusterStateCache.Clear();

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString);
            await using var conn = await OpenConnectionAsync(csb);

            // Starting with PG14 we get the cluster's state from PG automatically
            var expectedState = conn.PostgreSqlVersion.Major > 13 ? ClusterState.PrimaryReadWrite : ClusterState.Unknown;

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(expectedState, state);
            Assert.Equal(1, conn.Pool.Statistics.Total);

            var ex = Assert.ThrowsAsync<PostgresException>(() => conn.ExecuteNonQueryAsync("SELECT abc")).GetAwaiter().GetResult()!;
            Assert.Equal(PostgresErrorCodes.UndefinedColumn, ex.SqlState);
            Assert.Equal(ConnectionState.Open, conn.State);

            state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(expectedState, state);
            Assert.Equal(1, conn.Pool.Statistics.Total);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_offline_state_on_query_execution_IOException()
        {
            await using var postmaster = PgPostmasterMock.Start(ConnectionString);
            var csb = new OpenGaussConnectionStringBuilder(postmaster.ConnectionString);
            await using var conn = await OpenConnectionAsync(csb);
            await using var anotherConn = await OpenConnectionAsync(csb);
            await anotherConn.CloseAsync();

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(2, conn.Pool.Statistics.Total);

            var server = await postmaster.WaitForServerConnection();
            server.Close();

            var ex = Assert.ThrowsAsync<OpenGaussException>(() => conn.ExecuteNonQueryAsync("SELECT 1")).GetAwaiter().GetResult()!;
            Assert.IsAssignableFrom<IOException>(ex.InnerException);
            Assert.Equal(ConnectionState.Closed, conn.State);

            state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Offline, state);
            Assert.Equal(0, conn.Pool.Statistics.Total);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_offline_state_on_query_execution_TimeoutException()
        {
            await using var postmaster = PgPostmasterMock.Start(ConnectionString);
            var csb = new OpenGaussConnectionStringBuilder(postmaster.ConnectionString)
            {
                CommandTimeout = 1,
                CancellationTimeout = 1,
            };
            await using var conn = await OpenConnectionAsync(csb);
            await using var anotherConn = await OpenConnectionAsync(csb);
            await anotherConn.CloseAsync();

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(2, conn.Pool.Statistics.Total);

            var ex = Assert.ThrowsAsync<OpenGaussException>(() => conn.ExecuteNonQueryAsync("SELECT 1")).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(ex.InnerException);
            Assert.Equal(ConnectionState.Closed, conn.State);

            state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Offline, state);
            Assert.Equal(0, conn.Pool.Statistics.Total);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_unknown_state_on_query_execution_TimeoutException_with_disabled_cancellation()
        {
            await using var postmaster = PgPostmasterMock.Start(ConnectionString);
            var csb = new OpenGaussConnectionStringBuilder(postmaster.ConnectionString)
            {
                CommandTimeout = 1,
                CancellationTimeout = -1,
            };
            await using var conn = await OpenConnectionAsync(csb);
            await using var anotherConn = await OpenConnectionAsync(csb);
            await anotherConn.CloseAsync();

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(2, conn.Pool.Statistics.Total);

            var ex = Assert.ThrowsAsync<OpenGaussException>(() => conn.ExecuteNonQueryAsync("SELECT 1")).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(ex.InnerException);
            Assert.Equal(ConnectionState.Closed, conn.State);

            state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(1, conn.Pool.Statistics.Total);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_unknown_state_on_query_execution_cancellation_with_disabled_cancellation_timeout()
        {
            await using var postmaster = PgPostmasterMock.Start(ConnectionString);
            var csb = new OpenGaussConnectionStringBuilder(postmaster.ConnectionString)
            {
                CommandTimeout = 30,
                CancellationTimeout = -1,
            };
            await using var conn = await OpenConnectionAsync(csb);
            await using var anotherConn = await OpenConnectionAsync(csb);
            await anotherConn.CloseAsync();

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(2, conn.Pool.Statistics.Total);

            using var cts = new CancellationTokenSource();

            var query = conn.ExecuteNonQueryAsync("SELECT 1", cancellationToken: cts.Token);
            cts.Cancel();
            var ex = Assert.ThrowsAsync<OperationCanceledException>(async () => await query).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(ex.InnerException);
            Assert.Equal(ConnectionState.Closed, conn.State);

            state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(1, conn.Pool.Statistics.Total);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Cluster_unknown_state_on_query_execution_TimeoutException_with_cancellation_failure()
        {
            await using var postmaster = PgPostmasterMock.Start(ConnectionString);
            var csb = new OpenGaussConnectionStringBuilder(postmaster.ConnectionString)
            {
                CommandTimeout = 1,
                CancellationTimeout = 0,
            };
            await using var conn = await OpenConnectionAsync(csb);

            var state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(1, conn.Pool.Statistics.Total);

            var server = await postmaster.WaitForServerConnection();

            var query = conn.ExecuteNonQueryAsync("SELECT 1");

            await postmaster.WaitForCancellationRequest();
            await server.WriteCancellationResponse().WriteReadyForQuery().FlushAsync();

            var ex = Assert.ThrowsAsync<OpenGaussException>(async () => await query).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(ex.InnerException);
            Assert.Equal(ConnectionState.Open, conn.State);

            state = ClusterStateCache.GetClusterState(csb.Host!, csb.Port, ignoreExpiration: false);
            Assert.Equal(ClusterState.Unknown, state);
            Assert.Equal(1, conn.Pool.Statistics.Total);
        }

        [SkippableFact(Timeout = 60000)]
        public async Task Clear_pool_one_host_only_on_admin_shutdown()
        {
            await using var primaryPostmaster = PgPostmasterMock.Start(ConnectionString, state: Primary);
            await using var standbyPostmaster = PgPostmasterMock.Start(ConnectionString, state: Standby);
            var csb = new OpenGaussConnectionStringBuilder
            {
                Host = MultipleHosts(primaryPostmaster, standbyPostmaster),
                TargetSessionAttributes = "prefer-primary",
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading,
                MaxPoolSize = 2,
            };
            await using var primaryConn = await OpenConnectionAsync(csb);
            await using var anotherPrimaryConn = await OpenConnectionAsync(csb);
            await using var standbyConn = await OpenConnectionAsync(csb);
            await anotherPrimaryConn.CloseAsync();
            await standbyConn.CloseAsync();

            Assert.Equal(ClusterState.PrimaryReadWrite, ClusterStateCache.GetClusterState(primaryPostmaster.Host, primaryPostmaster.Port, ignoreExpiration: false));
            Assert.Equal(ClusterState.Standby, ClusterStateCache.GetClusterState(standbyPostmaster.Host, standbyPostmaster.Port, ignoreExpiration: false));
            Assert.Equal(3, primaryConn.Pool.Statistics.Total);

            var server = await primaryPostmaster.WaitForServerConnection();
            await server.WriteErrorResponse(PostgresErrorCodes.AdminShutdown).FlushAsync();

            var ex = Assert.ThrowsAsync<PostgresException>(() => primaryConn.ExecuteNonQueryAsync("SELECT 1")).GetAwaiter().GetResult()!;
            Assert.Equal(PostgresErrorCodes.AdminShutdown, ex.SqlState);
            Assert.Equal(ConnectionState.Closed, primaryConn.State);

            Assert.Equal(ClusterState.Offline, ClusterStateCache.GetClusterState(primaryPostmaster.Host, primaryPostmaster.Port, ignoreExpiration: false));
            Assert.Equal(ClusterState.Standby, ClusterStateCache.GetClusterState(standbyPostmaster.Host, standbyPostmaster.Port, ignoreExpiration: false));
            Assert.Equal(1, primaryConn.Pool.Statistics.Total);
        }

        // This is the only test in this class which actually connects to PostgreSQL (the others use the PostgreSQL mock)
        [SkippableTheory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public void IntegrationTest(bool loadBalancing, bool alwaysCheckHostState)
        {
            PoolManager.Reset();
            // We reset the cluster's state for multiple hosts
            // Because other tests might have marked some of the hosts as disabled
            ClusterStateCache.Clear();

            var environment = new OpenGaussConnectionStringBuilder(ConnectionString);
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Host = $"{environment.Host},{environment.Host}",
                Port = environment.Port,
                Pooling = true,
                MaxPoolSize = 2,
                LoadBalanceHosts = loadBalancing,
                HostRecheckSeconds = alwaysCheckHostState ? 0 : 10,
            };

            var queriesDone = 0;

            var clientsTask = Task.WhenAll(
                Client(csb, "any"),
                Client(csb, "primary"),
                Client(csb, "prefer-primary"),
                Client(csb, "prefer-standby"),
                Client(csb, "read-write"));

            var onlyStandbyClient = Client(csb, "standby");
            var readOnlyClient = Client(csb, "read-only");

            Assert.Null(Record.ExceptionAsync(() => clientsTask).GetAwaiter().GetResult());
            Assert.ThrowsAsync<OpenGaussException>(() => onlyStandbyClient).GetAwaiter().GetResult();
            Assert.ThrowsAsync<OpenGaussException>(() => readOnlyClient).GetAwaiter().GetResult();
            Assert.Equal(125, queriesDone);

            Assert.Equal(8, PoolManager.Pools.Count(x => x.Key is not null));

            PoolManager.Reset();

            Task Client(OpenGaussConnectionStringBuilder csb, string targetSessionAttributes)
            {
                csb = csb.Clone();
                csb.TargetSessionAttributes = targetSessionAttributes;
                var tasks = new List<Task>(5);

                for (var i = 0; i < 5; i++)
                {
                    tasks.Add(Task.Run(() => Query(csb.ToString())));
                }

                return Task.WhenAll(tasks);
            }

            async Task Query(string connectionString)
            {
                await using var conn = new OpenGaussConnection(connectionString);
                for (var i = 0; i < 5; i++)
                {
                    await conn.OpenAsync();
                    await conn.ExecuteNonQueryAsync("SELECT 1");
                    await conn.CloseAsync();
                    Interlocked.Increment(ref queriesDone);
                }
            }
        }

        static string MultipleHosts(params PgPostmasterMock[] postmasters)
            => string.Join(",", postmasters.Select(p => $"{p.Host}:{p.Port}"));

        class DisposableWrapper : IAsyncDisposable
        {
            readonly IEnumerable<IAsyncDisposable> _disposables;

            public DisposableWrapper(IEnumerable<IAsyncDisposable> disposables) => _disposables = disposables;

            public async ValueTask DisposeAsync()
            {
                foreach (var disposable in _disposables)
                    await disposable.DisposeAsync();
            }
        }
    }
}
