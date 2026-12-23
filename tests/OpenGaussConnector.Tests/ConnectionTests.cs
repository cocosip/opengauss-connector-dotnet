using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.PostgresTypes;
using OpenGaussConnector.Tests.Support;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using static OpenGaussConnector.Util.Statics;
using OpenGaussConnector.Internal;

namespace OpenGaussConnector.Tests
{
    public abstract class ConnectionTests : MultiplexingTestBase
    {
        [SkippableFact]
        //[Timeout(5000)]
        public async Task Basic_lifecycle()
        {
            using var conn = new OpenGaussConnection(ConnectionString);

            var eventOpen = false;
            var eventClosed = false;

            conn.StateChange += (s, e) =>
            {
                if (e.OriginalState == ConnectionState.Closed &&
                    e.CurrentState == ConnectionState.Open)
                    eventOpen = true;

                if (e.OriginalState == ConnectionState.Open &&
                    e.CurrentState == ConnectionState.Closed)
                    eventClosed = true;
            };

            Assert.Equal(ConnectionState.Closed, conn.State);
            Assert.Equal(ConnectionState.Closed, conn.FullState);

            await conn.OpenAsync();

            Assert.Equal(ConnectionState.Open, conn.State);
            Assert.Equal(ConnectionState.Open, conn.FullState);
            Assert.True(eventOpen);

            await using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                await reader.ReadAsync();

                Assert.Equal(ConnectionState.Open | ConnectionState.Fetching, conn.FullState);
                Assert.Equal(ConnectionState.Open, conn.State);
            }

            Assert.Equal(ConnectionState.Open, conn.FullState);
            Assert.Equal(ConnectionState.Open, conn.State);

            await conn.CloseAsync();

            Assert.Equal(ConnectionState.Closed, conn.State);
            Assert.Equal(ConnectionState.Closed, conn.FullState);
            Assert.True(eventClosed);
        }

        //[Test, Description("Makes sure the connection goes through the proper state lifecycle")]
        public async Task Broken_lifecycle(bool openFromClose)
        {
            if (IsMultiplexing)
                return;

            using var _ = CreateTempPool(ConnectionString, out var connString);
            await using var conn = new OpenGaussConnection(connString);

            var eventOpen = false;
            var eventClosed = false;

            conn.StateChange += (s, e) =>
            {
                if (e.OriginalState == ConnectionState.Closed &&
                    e.CurrentState == ConnectionState.Open)
                    eventOpen = true;

                if (e.OriginalState == ConnectionState.Open &&
                    e.CurrentState == ConnectionState.Closed)
                    eventClosed = true;
            };

            Assert.Equal(ConnectionState.Closed, conn.State);
            Assert.Equal(ConnectionState.Closed, conn.FullState);

            await conn.OpenAsync();
            await using var transaction = await conn.BeginTransactionAsync();

            Assert.Equal(ConnectionState.Open, conn.State);
            Assert.Equal(ConnectionState.Open, conn.FullState);
            Assert.True(eventOpen);

            var sleep = conn.ExecuteNonQueryAsync("SELECT pg_sleep(5)");

            await using (var killingConn = await OpenConnectionAsync())
                killingConn.ExecuteNonQuery($"SELECT pg_terminate_backend({conn.ProcessID})");

            Assert.ThrowsAsync<PostgresException>(() => sleep).GetAwaiter().GetResult();

            Assert.Equal(ConnectionState.Broken, conn.FullState);
            Assert.Equal(ConnectionState.Closed, conn.State);
            Assert.True(eventClosed);
            Assert.True(conn.Connector is null);
            Assert.Equal(0, conn.Pool.Statistics.Total);

            if (openFromClose)
            {
                await conn.CloseAsync();

                Assert.Equal(ConnectionState.Closed, conn.State);
                Assert.Equal(ConnectionState.Closed, conn.FullState);
                Assert.True(eventClosed);
            }

            Assert.Null(Record.ExceptionAsync(conn.OpenAsync).GetAwaiter().GetResult());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
            Assert.Equal(1, conn.Pool.Statistics.Total);
            Assert.Null(Record.ExceptionAsync(conn.CloseAsync).GetAwaiter().GetResult());
        }

        //[Test]
        public async Task Break_while_open()
        {
            if (IsMultiplexing)
                return;

            using var conn = new OpenGaussConnection(ConnectionString);

            conn.Open();

            using (var conn2 = await OpenConnectionAsync())
                conn2.ExecuteNonQuery($"SELECT pg_terminate_backend({conn.ProcessID})");

            // Allow some time for the pg_terminate to kill our connection
            using (var cmd = CreateSleepCommand(conn, 10))
            {
                var __ex = Assert.ThrowsAny<OpenGaussException>(() => cmd.ExecuteNonQuery());
            }


            Assert.Equal(ConnectionState.Closed, conn.State);
            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        #region Connection Errors

#if IGNORE
                [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Connection_refused(bool pooled)
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString) { Port = 44444, Pooling = pooled };
            using (var conn = new OpenGaussConnection(csb)) {
                                {
                    var __ex = Assert.Throws<SocketException>(() => conn.Open());
                    Assert.Equal(SocketError.ConnectionRefused, __ex.SocketErrorCode);
                }
                Assert.Equal(ConnectionState.Closed, conn.FullState);
            }
        }

                [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Connection_refused_async(bool pooled)
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString) { Port = 44444, Pooling = pooled };
            using (var conn = new OpenGaussConnection(csb))
            {
                                {
                    var __ex = Assert.Throws<SocketException>(async () => await conn.OpenAsync());
                    Assert.Equal(SocketError.ConnectionRefused, __ex.SocketErrorCode);
                }
                Assert.Equal(ConnectionState.Closed, conn.FullState);
            }
        }
#endif

        [SkippableFact(Skip = "Fails in a non-determinstic manner and only on the build server... investigate...")]
        public void Invalid_Username()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Username = "unknown",
                Pooling = false
            }.ToString();
            using var conn = new OpenGaussConnection(connString);
            {
                var __ex = Assert.Throws<PostgresException>(conn.Open);
                Assert.Equal("28P01", __ex.SqlState);
            }

            Assert.Equal(ConnectionState.Closed, conn.FullState);
        }

        [SkippableFact]
        public void Authentication_failure()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Password = "bad"
            };
            using (CreateTempPool(builder, out var connectionString))
            using (var conn = new OpenGaussConnection(connectionString))
            {
                {
                    var __ex = Assert.ThrowsAsync<PostgresException>(() => conn.OpenAsync()).GetAwaiter().GetResult();
                    Assert.StartsWith("28", __ex.SqlState);
                }

                Assert.Equal(ConnectionState.Closed, conn.FullState);
            }
        }

        #region ProvidePasswordCallback Tests

        [SkippableFact]
        public async Task ProvidePasswordCallback_is_used()
        {
            using var _ = CreateTempPool(ConnectionString, out var connString);
            var builder = new OpenGaussConnectionStringBuilder(connString);
            var goodPassword = builder.Password;
            var getPasswordDelegateWasCalled = false;
            builder.Password = null;

            Assert.NotNull(goodPassword);

            using (var conn = new OpenGaussConnection(builder.ConnectionString) { ProvidePasswordCallback = ProvidePasswordCallback })
            {
                conn.Open();
                Assert.True(getPasswordDelegateWasCalled, "ProvidePasswordCallback delegate not used");

                // Do this again, since with multiplexing the very first connection attempt is done via
                // the non-multiplexing path, to surface any exceptions.
                OpenGaussConnection.ClearPool(conn);
                conn.Close();
                getPasswordDelegateWasCalled = false;
                conn.Open();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
                Assert.True(getPasswordDelegateWasCalled, "ProvidePasswordCallback delegate not used");
            }

            string ProvidePasswordCallback(string host, int port, string database, string username)
            {
                getPasswordDelegateWasCalled = true;
                return goodPassword!;
            }
        }

        [SkippableFact]
        public void ProvidePasswordCallback_is_not_used()
        {
            using var _ = CreateTempPool(ConnectionString, out var connString);

            using (var conn = new OpenGaussConnection(connString) { ProvidePasswordCallback = ProvidePasswordCallback })
            {
                conn.Open();

                // Do this again, since with multiplexing the very first connection attempt is done via
                // the non-multiplexing path, to surface any exceptions.
                OpenGaussConnection.ClearPool(conn);
                conn.Close();
                conn.Open();
            }

            string ProvidePasswordCallback(string host, int port, string database, string username)
            {
                throw new Exception("password should come from connection string, not delegate");
            }
        }

        [SkippableFact]
        public void ProvidePasswordCallback_exceptions_are_wrapped()
        {
            using var _ = CreateTempPool(ConnectionString, out var connString);
            var builder = new OpenGaussConnectionStringBuilder(connString)
            {
                Password = null
            };

            using (var conn = new OpenGaussConnection(builder.ConnectionString) { ProvidePasswordCallback = ProvidePasswordCallback })
            {
                {
                    var __ex = Assert.Throws<OpenGaussException>(() => conn.Open());
                    Assert.Equal("inner exception from ProvidePasswordCallback", __ex.InnerException!.Message);
                }

            }

            string ProvidePasswordCallback(string host, int port, string database, string username)
            {
                throw new Exception("inner exception from ProvidePasswordCallback");
            }
        }

        [SkippableFact]
        public void ProvidePasswordCallback_gets_correct_arguments()
        {
            using var _ = CreateTempPool(ConnectionString, out var connString);
            var builder = new OpenGaussConnectionStringBuilder(connString);
            var goodPassword = builder.Password;
            builder.Password = null;

            Assert.NotNull(goodPassword);

            string? receivedHost = null;
            int? receivedPort = null;
            string? receivedDatabase = null;
            string? receivedUsername = null;

            using (var conn = new OpenGaussConnection(builder.ConnectionString) { ProvidePasswordCallback = ProvidePasswordCallback })
            {
                conn.Open();
                Assert.Equal(builder.Host, receivedHost);
                Assert.Equal(builder.Port, receivedPort);
                Assert.Equal(builder.Database, receivedDatabase);
                Assert.Equal(builder.Username, receivedUsername);
            }

            string ProvidePasswordCallback(string host, int port, string database, string username)
            {
                receivedHost = host;
                receivedPort = port;
                receivedDatabase = database;
                receivedUsername = username;

                return goodPassword!;
            }
        }
        #endregion

        [SkippableFact]
        public void Bad_database()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Database = "does_not_exist"
            };
            using (CreateTempPool(builder, out var connectionString))
            using (var conn = new OpenGaussConnection(connectionString))
            {
                var __ex = Assert.Throws<PostgresException>(() => conn.Open());
                Assert.Equal("3D000", __ex.SqlState);
            }

        }

        [SkippableFact]
        public void Mandatory_connection_string_params()
        {
            {
                var __ex = Assert.Throws<ArgumentException>(() => new OpenGaussConnection("User ID=opengauss_tests;Password=opengauss_tests;Database=opengauss_tests").Open());
            }

        }

        [SkippableFact]
        public async Task Fail_connect_then_succeed()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");

            var dbName = GetUniqueIdentifier(nameof(Fail_connect_then_succeed));
            using var conn1 = await OpenConnectionAsync();
            conn1.ExecuteNonQuery($"DROP DATABASE IF EXISTS \"{dbName}\"");
            try
            {
                var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
                {
                    Database = dbName,
                    Pooling = false
                }.ToString();

                using var conn2 = new OpenGaussConnection(connString);
                {
                    var __ex = Assert.Throws<PostgresException>(() => conn2.Open());
                    Assert.Equal("3D000", __ex.SqlState);
                }

                Assert.Equal(ConnectionState.Closed, conn2.FullState);

                conn1.ExecuteNonQuery($"CREATE DATABASE \"{dbName}\" TEMPLATE template0");

                conn2.Open();
                conn2.Close();
            }
            finally
            {
                //conn1.ExecuteNonQuery($"DROP DATABASE IF EXISTS \"{dbName}\"");
            }
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public void Open_timeout_unknown_ip(bool async)
        {
            var unknownIp = Environment.GetEnvironmentVariable("NPGSQL_UNKNOWN_IP");
            if (unknownIp is null)
            {
                Skip.If(true, "NPGSQL_UNKNOWN_IP isn't defined and is required for connection timeout tests");
                return;
            }

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Host = unknownIp,
                Timeout = 2
            };
            using var _ = CreateTempPool(csb, out var connString);
            using var conn = new OpenGaussConnection(connString);

            var sw = Stopwatch.StartNew();
            if (async)
            {
                {
                    var __ex = Assert.ThrowsAsync<OpenGaussException>(async () => await conn.OpenAsync()).GetAwaiter().GetResult();
                    Assert.IsType<TimeoutException>(__ex.InnerException);
                }

            }
            else
            {
                {
                    var __ex = Assert.Throws<OpenGaussException>(() => conn.Open());
                    Assert.IsType<TimeoutException>(__ex.InnerException);
                }

            }

            Assert.True(sw.Elapsed.TotalMilliseconds >= (csb.Timeout * 1000) - 100);
            Assert.Equal(ConnectionState.Closed, conn.State);
        }

        [SkippableFact]
        public void Connect_timeout_cancel()
        {
            var unknownIp = Environment.GetEnvironmentVariable("NPGSQL_UNKNOWN_IP");
            if (unknownIp is null)
            {
                Skip.If(true, "NPGSQL_UNKNOWN_IP isn't defined and is required for connection cancellation tests");
                return;
            }

            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Host = unknownIp,
                Pooling = false,
                Timeout = 30
            }.ToString();
            using var conn = new OpenGaussConnection(connString);
            var cts = new CancellationTokenSource(1000);
            {
                var __ex = Assert.ThrowsAsync<OperationCanceledException>(async () => await conn.OpenAsync(cts.Token)).GetAwaiter().GetResult();
            }

            Assert.Equal(ConnectionState.Closed, conn.State);
        }

        #endregion

        #region Client Encoding

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1065")]
        public async Task Client_encoding_is_UTF8_by_default()
        {
            using var conn = await OpenConnectionAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("UTF8", await conn.ExecuteScalarAsync("SHOW client_encoding"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1065")]
        public async Task Client_encoding_env_var()
        {
            using (var testConn = await OpenConnectionAsync())
                OpenGaussConnector.Tests.TestUtil.AssertValueNotEqual("SQL_ASCII", await testConn.ExecuteScalarAsync("SHOW client_encoding"));

            // Note that the pool is unaware of the environment variable, so if a connection is
            // returned from the pool it may contain the wrong client_encoding
            using var _ = SetEnvironmentVariable("PGCLIENTENCODING", "SQL_ASCII");
            using var __ = CreateTempPool(ConnectionString, out var connectionString);

            var connString = new OpenGaussConnectionStringBuilder(connectionString);
            using var conn = await OpenConnectionAsync(connString);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SQL_ASCII", await conn.ExecuteScalarAsync("SHOW client_encoding"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1065")]
        public async Task Client_encoding_connection_param()
        {
            using (var conn = await OpenConnectionAsync())
                OpenGaussConnector.Tests.TestUtil.AssertValueNotEqual("SQL_ASCII", await conn.ExecuteScalarAsync("SHOW client_encoding"));
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString) { ClientEncoding = "SQL_ASCII" };
            using (var conn = await OpenConnectionAsync(connString))
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SQL_ASCII", await conn.ExecuteScalarAsync("SHOW client_encoding"));
        }

        #endregion Client Encoding

        #region Timezone

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1634")]
        public async Task Timezone_env_var()
        {
            string newTimezone;
            using (var conn1 = await OpenConnectionAsync())
            {
                newTimezone = (string?)await conn1.ExecuteScalarAsync("SHOW TIMEZONE") == "Africa/Bamako"
                    ? "Africa/Lagos"
                    : "Africa/Bamako";
            }

            // Note that the pool is unaware of the environment variable, so if a connection is
            // returned from the pool it may contain the wrong timezone
            using var _ = SetEnvironmentVariable("PGTZ", newTimezone);
            using var __ = CreateTempPool(ConnectionString, out var connectionString);
            using var conn2 = await OpenConnectionAsync(connectionString);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(newTimezone, await conn2.ExecuteScalarAsync("SHOW TIMEZONE"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1634")]
        public async Task Timezone_connection_param()
        {
            string newTimezone;
            using (var conn = await OpenConnectionAsync())
            {
                newTimezone = (string?)await conn.ExecuteScalarAsync("SHOW TIMEZONE") == "Africa/Bamako"
                    ? "Africa/Lagos"
                    : "Africa/Bamako";
            }

            var _ = CreateTempPool(ConnectionString, out var connString);
            var builder = new OpenGaussConnectionStringBuilder(connString)
            {
                Timezone = newTimezone
            };
            using (var conn = await OpenConnectionAsync(builder.ConnectionString))
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(newTimezone, await conn.ExecuteScalarAsync("SHOW TIMEZONE"));
        }

        #endregion Timezone

        #region ConnectionString - Host

        [SkippableTheory(Skip = "Fails locally")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3802")]
        [InlineData("127.0.0.1", new[] { "tcp://127.0.0.1:5432" })]
        [InlineData("127.0.0.1:5432", new[] { "tcp://127.0.0.1:5432" })]
        [InlineData("::1", new[] { "tcp://::1:5432" })]
        [InlineData("[::1]", new[] { "tcp://[::1]:5432" })]
        [InlineData("[::1]:5432", new[] { "tcp://[::1]:5432" })]
        [InlineData("localhost", new[] { "tcp://localhost:5432" })]
        [InlineData("localhost:5432", new[] { "tcp://localhost:5432" })]
        [InlineData("127.0.0.1,127.0.0.1:5432,::1,[::1],[::1]:5432,localhost,localhost:5432",
            new[] { "tcp://127.0.0.1:5432", "tcp://127.0.0.1:5432", "tcp://::1:5432", "tcp://[::1]:5432", "tcp://[::1]:5432", "tcp://localhost:5432", "tcp://localhost:5432" })]
        public async Task ConnectionString_Host(string host, string[] expected)
        {
            var numberOfHosts = host.Split(',').Length;
            if (numberOfHosts > 1)
            {
                if (IsMultiplexing)
                    return;
                // We reset the cluster's state for multiple hosts
                // Because other tests might have marked some of the hosts as disabled
                ClusterStateCache.Clear();
            }

            var connectionString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Host = host,
                MaxPoolSize = 1
            }.ConnectionString;

            var connections = new OpenGaussConnection?[numberOfHosts];
            var returnValues = new string[numberOfHosts];
            try
            {
                for (var i = 0; i < connections.Length; i++)
                {
                    var c = new OpenGaussConnection(connectionString);
                    await c.OpenAsync();
                    returnValues[i] = c.DataSource;
                    connections[i] = c;
                }

                // When multiplexing OpenGaussConnection.DataSource is not set so we succeed
                // if we successfully connected and reached this point
                if (IsMultiplexing)
                    return;

                Assert.Equal(expected, returnValues);
            }
            finally
            {
                foreach (var connection in connections)
                {
                    if (connection != null)
                        await connection.DisposeAsync();
                }
            }
        }

        #endregion ConnectionString - Host

        [SkippableFact]
        public async Task Unix_domain_socket()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                if (Environment.OSVersion.Version.Major < 10 || Environment.OSVersion.Version.Build < 17093)
                    Skip.If(true, "Unix-domain sockets support was introduced in Windows build 17093");

                // On Windows we first need a classic IP connection to make sure we're running against the
                // right backend version
                using var versionConnection = await OpenConnectionAsync();
                MinimumPgVersion(versionConnection, "13.0", "Unix-domain sockets support on Windows was introduced in PostgreSQL 13");
            }

            var port = new OpenGaussConnectionStringBuilder(ConnectionString).Port;
            var candidateDirectories = new[] { "/var/run/postgresql", "/tmp", Environment.GetEnvironmentVariable("TMP") ?? "C:\\" };
            var dir = candidateDirectories.FirstOrDefault(d => File.Exists(Path.Combine(d, $".s.PGSQL.{port}")));
            if (dir == null)
            {
                IgnoreExceptOnBuildServer("No PostgreSQL unix domain socket was found");
                return;
            }

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Host = dir
            };

            try
            {
                await using var conn = await OpenConnectionAsync(csb);
                await using var tx = await conn.BeginTransactionAsync();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1", tx));
                Assert.Equal(Path.Combine(csb.Host, $".s.PGSQL.{port}"), conn.DataSource);
            }
            catch (Exception ex)
            {
                IgnoreExceptOnBuildServer($"Connection via unix domain socket failed: {ex}");
            }
        }

        [SkippableFact]
        public async Task Unix_abstract_domain_socket()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Skip.If(true, "Abstract unix-domain sockets are not supported on windows");
            }

            // We first need a classic IP connection to make sure we're running against the
            // right backend version
            using var versionConnection = await OpenConnectionAsync();
            MinimumPgVersion(versionConnection, "14.0", "Abstract unix-domain sockets support was introduced in PostgreSQL 14");

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Host = "@/opengauss_unix"
            };

            try
            {
                await using var conn = await OpenConnectionAsync(csb);
                await using var tx = await conn.BeginTransactionAsync();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1", tx));
                Assert.Equal(Path.Combine(csb.Host, $".s.PGSQL.{csb.Port}"), conn.DataSource);
            }
            catch (Exception ex)
            {
                IgnoreExceptOnBuildServer($"Connection via abstract unix domain socket failed: {ex}");
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/903")]
        public async Task DataSource()
        {
            using var conn = new OpenGaussConnection();
            Assert.Equal(string.Empty, conn.DataSource);

            conn.ConnectionString = ConnectionString;
            Assert.Equal(string.Empty, conn.DataSource);

            await conn.OpenAsync();
            await using var _ = await conn.BeginTransactionAsync();
            Assert.Equal($"tcp://{conn.Host}:{conn.Port}", conn.DataSource);
        }

        #region Server version

        [SkippableFact]
        public async Task PostgreSqlVersion_ServerVersion()
        {
            await using var c = new OpenGaussConnection(ConnectionString);

            {
                var __ex = Assert.Throws<InvalidOperationException>(() => c.PostgreSqlVersion);
                Assert.Equal("Connection is not open", __ex.Message);
            }


            {
                var __ex = Assert.Throws<InvalidOperationException>(() => c.ServerVersion);
                Assert.Equal("Connection is not open", __ex.Message);
            }


            await c.OpenAsync();
            var backendVersionString = (string)(await c.ExecuteScalarAsync("SHOW server_version"))!;

            Assert.Equal(c.ServerVersion, backendVersionString);

            Assert.Contains(new[] { "rc", "beta", "devel" }.Any(x => backendVersionString.Contains(x))
                    ? c.PostgreSqlVersion.Major.ToString()
                    : c.PostgreSqlVersion.ToString(), backendVersionString);
        }

        [SkippableFact]
        public async Task OpenGaussVersion_auto_identifies_product_and_mode()
        {
            await using var conn = await OpenConnectionAsync();
            Assert.NotNull(conn.OpenGaussVersion);
            Assert.Contains("openGauss", conn.LongServerVersion);
            Assert.NotNull(conn.CompatibilityMode);
            var reported = (string)(await conn.ExecuteScalarAsync("SHOW sql_compatibility"))!;
            Assert.Equal(reported, conn.CompatibilityMode.ToString());
        }

        [SkippableFact]
        public void ServerVersion_explicit_matching_version_connects()
        {
            using var probe = OpenConnection();
            var product = probe.OpenGaussVersion;
            if (product is null)
                Skip.If(true, "Server did not identify an openGauss product version.");

            var exact = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ServerVersion = product.ToString(),
                Pooling = false,
                Multiplexing = false
            };
            using (var conn = new OpenGaussConnection(exact.ConnectionString))
            {
                conn.Open();
                Assert.Equal(product, conn.OpenGaussVersion);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, conn.ExecuteScalar("SELECT 42"));
            }

            var majorMinor = new Version(product.Major, product.Minor).ToString();
            var wildcard = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ServerVersion = majorMinor,
                Pooling = false,
                Multiplexing = false
            };
            using (var conn = new OpenGaussConnection(wildcard.ConnectionString))
            {
                conn.Open();
                Assert.Equal(product, conn.OpenGaussVersion);
            }
        }

        [SkippableFact]
        public void ServerVersion_conflicting_version_fails_even_with_cached_info()
        {
            using var probe = OpenConnection();
            var product = probe.OpenGaussVersion;
            if (product is null)
                Skip.If(true, "Server did not identify an openGauss product version.");

            var conflicting = product.Major == 6 && product.Minor == 0 && product.Build == 6
                ? new Version(7, 0, 0)
                : new Version(6, 0, 6);
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ServerVersion = conflicting.ToString(),
                Pooling = false,
                Multiplexing = false
            };

            using (var conn = new OpenGaussConnection(csb.ConnectionString))
            {
                var ex = Assert.Throws<OpenGaussException>(conn.Open)!;
                Assert.Contains($"Server Version {conflicting} was configured, but the server reports openGauss {product}", ex.Message);
            }

            using var after = OpenConnection();
            Assert.Equal(product, after.OpenGaussVersion);
        }

        [SkippableFact]
        public void CompatibilityMode_explicit_match_connects_and_conflict_fails()
        {
            using var probe = OpenConnection();
            var actual = probe.CompatibilityMode;
            if (actual is null)
                Skip.If(true, "Server did not identify its compatibility mode.");

            var matching = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                CompatibilityMode = actual.Value,
                Pooling = false,
                Multiplexing = false
            };
            using (var conn = new OpenGaussConnection(matching.ConnectionString))
            {
                conn.Open();
                Assert.Equal(actual, conn.CompatibilityMode);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, conn.ExecuteScalar("SELECT 42"));
            }

            var conflicting = actual.Value == OpenGaussCompatibilityMode.A
                ? OpenGaussCompatibilityMode.PG
                : OpenGaussCompatibilityMode.A;
            var mismatch = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                CompatibilityMode = conflicting,
                Pooling = false,
                Multiplexing = false
            };
            using (var conn = new OpenGaussConnection(mismatch.ConnectionString))
            {
                var ex = Assert.Throws<OpenGaussException>(conn.Open)!;
                Assert.Contains($"CompatibilityMode {conflicting} was configured", ex.Message);
                Assert.Contains(actual.Value.ToString(), ex.Message);
            }

            using var after = OpenConnection();
            Assert.Equal(actual, after.CompatibilityMode);
        }

        [SkippableFact]
        public async Task B_mode_question_mark_placeholders_use_parameter_order()
        {
            await using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Skip.If(true, "Requires a B compatibility mode database.");

            await using var cmd = new OpenGaussCommand("SELECT ? + ?", conn);
            cmd.Parameters.AddWithValue("@second", 2);
            cmd.Parameters.AddWithValue("@first", 40);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, await cmd.ExecuteScalarAsync());

            // A B-mode statement without '?' keeps the existing named-parameter rewriting to $n.
            await using var named = new OpenGaussCommand("SELECT @p", conn);
            named.Parameters.AddWithValue("@p", 42);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, await named.ExecuteScalarAsync());
        }

        [SkippableTheory]
        [InlineData("X13.0")]
        [InlineData("13.")]
        [InlineData("13.1.")]
        [InlineData("13.1.1.")]
        [InlineData("13.1.1.1.")]
        [InlineData("13.1.1.1.1")]
        public void ParseVersion_fails(string versionString)
        {
            var __ex = Assert.ThrowsAny<Exception>(() => TestDbInfo.ParseServerVersion(versionString));
        }

        [SkippableTheory]
        [InlineData("13.3", "13.3")]
        [InlineData("13.3X", "13.3")]
        [InlineData("9.6.4", "9.6.4")]
        [InlineData("9.6.4X", "9.6.4")]
        [InlineData("9.5alpha2", "9.5")]
        [InlineData("9.5alpha2X", "9.5")]
        [InlineData("9.5devel", "9.5")]
        [InlineData("9.5develX", "9.5")]
        [InlineData("9.5deveX", "9.5")]
        [InlineData("9.4beta3", "9.4")]
        [InlineData("9.4rc1", "9.4")]
        [InlineData("9.4rc1X", "9.4")]
        [InlineData("13devel", "13.0")]
        [InlineData("13beta1", "13.0")]
        // The following should not occur as PostgreSQL version string in the wild these days but we support it.
        [InlineData("13", "13.0")]
        [InlineData("13X", "13.0")]
        [InlineData("13alpha1", "13.0")]
        [InlineData("13alpha", "13.0")]
        [InlineData("13alphX", "13.0")]
        [InlineData("13beta", "13.0")]
        [InlineData("13betX", "13.0")]
        [InlineData("13rc1", "13.0")]
        [InlineData("13rc", "13.0")]
        [InlineData("13rX", "13.0")]
        [InlineData("99999.99999.99999.99999", "99999.99999.99999.99999")]
        [InlineData("99999.99999.99999.99999X", "99999.99999.99999.99999")]
        [InlineData("99999.99999.99999.99999devel", "99999.99999.99999.99999")]
        [InlineData("99999.99999.99999.99999alpha99999", "99999.99999.99999.99999")]
        [InlineData("99999.99999.99999alpha99999", "99999.99999.99999")]
        [InlineData("99999.99999.99999.99999beta99999", "99999.99999.99999.99999")]
        [InlineData("99999.99999.99999beta99999", "99999.99999.99999")]
        [InlineData("99999.99999.99999.99999rc99999", "99999.99999.99999.99999")]
        [InlineData("99999.99999.99999rc99999", "99999.99999.99999")]
        public void ParseVersion_succeeds(string versionString, string expected)
            => Assert.Equal(expected, TestDbInfo.ParseServerVersion(versionString).ToString());

        class TestDbInfo : OpenGaussDatabaseInfo
        {
            public TestDbInfo(string host, int port, string databaseName, Version version) : base(host, port, databaseName, version)
                => throw new NotImplementedException();

            protected override IEnumerable<PostgresType> GetTypes()
                => throw new NotImplementedException();

            public new static Version ParseServerVersion(string versionString)
                => OpenGaussDatabaseInfo.ParseServerVersion(versionString);
        }

        #endregion Server version

        [SkippableFact]
        public void Set_connection_string()
        {
            using var conn = new OpenGaussConnection();
            conn.ConnectionString = ConnectionString;
            conn.Open();
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => conn.ConnectionString = "");
            }

        }

        [SkippableFact]
        public void Empty_constructor()
        {
            var conn = new OpenGaussConnection();
            Assert.Equal(OpenGaussConnectionStringBuilder.DefaultTimeout, conn.ConnectionTimeout);
            Assert.Same(string.Empty, conn.ConnectionString);
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => conn.Open());
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/703")]
        public async Task No_database_defaults_to_username()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString) { Database = "postgres" };
            using var conn = new OpenGaussConnection(csb.ToString());
            Assert.Equal(csb.Database, conn.Database);
            conn.Open();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(csb.Database, await conn.ExecuteScalarAsync("SELECT current_database()"));
            Assert.Equal(csb.Database, conn.Database);
        }

        //[Test, Description("Breaks a connector while it's in the pool, with a keepalive and without")]
        //[Platform(Exclude = "MacOsX", Reason = "Fails only on mac, needs to be investigated")]
        //[TestCase(false, TestName = "BreakConnectorInPoolWithoutKeepAlive")]
        //[TestCase(true, TestName = "BreakConnectorInPoolWithKeepAlive")]
        public async Task Break_connector_in_pool(bool keepAlive)
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, hanging");

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString) { MaxPoolSize = 1 };
            if (keepAlive)
                csb.KeepAlive = 1;
            using var conn = new OpenGaussConnection(csb.ToString());
            conn.Open();
            var connectorId = conn.ProcessID;
            conn.Close();

            // Use another connection to kill the connector currently in the pool
            using (var conn2 = await OpenConnectionAsync())
                conn2.ExecuteNonQuery($"SELECT pg_terminate_backend({connectorId})");

            // Allow some time for the terminate to occur
            Thread.Sleep(2000);

            conn.Open();
            Assert.Equal(ConnectionState.Open, conn.FullState);
            if (keepAlive)
            {
                Assert.NotEqual(connectorId, conn.ProcessID);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
            }
            else
            {
                Assert.Equal(connectorId, conn.ProcessID);
                //Assert.That(async () => await conn.ExecuteScalarAsync("SELECT 1"), Throws.Exception
                //    .AssignableTo<OpenGaussException>());
            }
        }

        #region ChangeDatabase

        [SkippableFact]
        public async Task ChangeDatabase()
        {
            using var conn = await OpenConnectionAsync();
            conn.ChangeDatabase("template1");
            using var cmd = new OpenGaussCommand("select current_database()", conn);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("template1", await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task ChangeDatabase_does_not_affect_other_connections()
        {
            using var conn1 = new OpenGaussConnection(ConnectionString);
            using var conn2 = new OpenGaussConnection(ConnectionString);
            // Connection 1 changes database
            conn1.Open();
            conn1.ChangeDatabase("template1");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("template1", await conn1.ExecuteScalarAsync("SELECT current_database()"));

            // Connection 2's database should not changed
            conn2.Open();
            OpenGaussConnector.Tests.TestUtil.AssertValueNotEqual(conn1.Database, await conn2.ExecuteScalarAsync("SELECT current_database()"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1331")]
        public void ChangeDatabase_connection_on_closed_connection_throws()
        {
            using var conn = new OpenGaussConnection(ConnectionString);
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => conn.ChangeDatabase("template1"));
                Assert.Equal("Connection is not open", __ex.Message);
            }

        }

        #endregion

        [SkippableTheory(Timeout = 10000)]
        [InlineData(PooledOrNot.Pooled)]
        [InlineData(PooledOrNot.Unpooled)]
        public async Task Close_during_read(PooledOrNot pooled)
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString);
            if (pooled == PooledOrNot.Unpooled)
            {
                if (IsMultiplexing)
                    return; // Multiplexing requires pooling
                csb.Pooling = false;
            }

            using var conn = await OpenConnectionAsync(csb);
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                conn.Close();
                Assert.Equal(ConnectionState.Closed, conn.State);
                Assert.True(reader.IsClosed);
            }

            conn.Open();
            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Search_path()
        {
            using var conn = await OpenConnectionAsync(new OpenGaussConnectionStringBuilder(ConnectionString) { SearchPath = "foo" });
            Assert.Contains("foo", (string)(await conn.ExecuteScalarAsync("SHOW search_path"))!);
        }

        //[Test]
        public async Task Set_options()
        {
            using var _ = CreateTempPool(new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Options = "-c default_transaction_isolation=serializable -c default_transaction_deferrable=on -c foo.bar=My\\ Famous\\\\Thing"
            }, out var connectionString);

            using var conn = await OpenConnectionAsync(connectionString);

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("serializable", await conn.ExecuteScalarAsync("SHOW default_transaction_isolation"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("on", await conn.ExecuteScalarAsync("SHOW default_transaction_deferrable"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("My Famous\\Thing", await conn.ExecuteScalarAsync("SHOW foo.bar"));
        }

        [SkippableFact]
        public async Task Connector_not_initialized_exception()
        {
            var command = new OpenGaussCommand();
            command.CommandText = @"SELECT 123";

            for (var i = 0; i < 2; i++)
            {
                using var connection = new OpenGaussConnection(ConnectionString);
                connection.Open();
                command.Connection = connection;
                var tx = connection.BeginTransaction();
                await command.ExecuteScalarAsync();
                await tx.CommitAsync();
            }
        }

        [SkippableFact]
        public void Bug1011001()
        {
            //[#1011001] Bug in OpenGaussConnectionStringBuilder affects on cache and connection pool

            var csb1 = new OpenGaussConnectionStringBuilder(@"Server=server;Port=5432;User Id=user;Password=passwor;Database=database;");
            var cs1 = csb1.ToString();
            var csb2 = new OpenGaussConnectionStringBuilder(cs1);
            var cs2 = csb2.ToString();
            Assert.True(cs1 == cs2);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/pull/164")]
        public void Connection_State_is_Closed_when_disposed()
        {
            var c = new OpenGaussConnection();
            c.Dispose();
            Assert.Equal(ConnectionState.Closed, c.State);
        }

        [SkippableFact]
        public void Change_ApplicationName_with_connection_string_builder()
        {
            // Test for issue #165 on github.
            var builder = new OpenGaussConnectionStringBuilder();
            builder.ApplicationName = "test";
        }

        [SkippableFact]
        public async Task Notice()
        {
            await using var conn = await OpenConnectionAsync(new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                // Make sure messages are in English
                Options = "-c lc_messages=en_US.UTF-8"
            });
            await using (GetTempFunctionName(conn, out var function))
            {
                await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {function}() RETURNS VOID AS
'BEGIN RAISE NOTICE ''testnotice''; END;'
LANGUAGE 'plpgsql'");

                var mre = new ManualResetEvent(false);
                PostgresNotice? notice = null;
                NoticeEventHandler action = (sender, args) =>
                {
                    notice = args.Notice;
                    mre.Set();
                };
                conn.Notice += action;
                try
                {
                    // See docs for CreateSleepCommand
                    await conn.ExecuteNonQueryAsync($"SELECT {function}()::TEXT");
                    mre.WaitOne(5000);
                    Assert.NotNull(notice);
                    Assert.Equal("testnotice", notice!.MessageText);
                    Assert.Equal("NOTICE", notice.Severity);
                }
                finally
                {
                    conn.Notice -= action;
                }
            }
        }

        [SkippableFact]
        public async Task Concurrent_use_throws()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            using (await cmd.ExecuteReaderAsync())
            {
                var __ex = Assert.ThrowsAsync<OpenGaussOperationInProgressException>(async () => await conn.ExecuteScalarAsync("SELECT 2")).GetAwaiter().GetResult();
                Assert.Same(cmd, __ex.CommandInProgress);
            }


            await conn.ExecuteNonQueryAsync("CREATE TEMP TABLE foo (bar INT)");
            using (conn.BeginBinaryImport("COPY foo (bar) FROM STDIN BINARY"))
            {
                {
                    var __ex = Assert.ThrowsAsync<OpenGaussOperationInProgressException>(async () => await conn.ExecuteScalarAsync("SELECT 2")).GetAwaiter().GetResult();
                    Assert.Contains("Copy", __ex.Message);
                }

            }
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/783")]
        [InlineData(true)]
        [InlineData(false)]
        public void PersistSecurityInfo_is_true(bool pooling)
        {
            if (IsMultiplexing && !pooling)
                return;

            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                PersistSecurityInfo = true,
                Pooling = pooling
            }.ToString();
            using var conn = new OpenGaussConnection(connString);
            var passwd = new OpenGaussConnectionStringBuilder(conn.ConnectionString).Password;
            Assert.NotNull(passwd);
            conn.Open();
            Assert.Equal(passwd, new OpenGaussConnectionStringBuilder(conn.ConnectionString).Password);
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/783")]
        [InlineData(true)]
        [InlineData(false)]
        public void No_password_without_PersistSecurityInfo(bool pooling)
        {
            if (IsMultiplexing && !pooling)
                return;

            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = pooling
            }.ToString();
            using var conn = new OpenGaussConnection(connString);
            var csb = new OpenGaussConnectionStringBuilder(conn.ConnectionString);
            Assert.False(csb.PersistSecurityInfo);
            Assert.NotNull(csb.Password);
            conn.Open();
            Assert.Null(new OpenGaussConnectionStringBuilder(conn.ConnectionString).Password);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2725")]
        public void Clone_with_PersistSecurityInfo()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                PersistSecurityInfo = true
            };
            using var _ = CreateTempPool(builder, out var connStringWithPersist);

            using var connWithPersist = new OpenGaussConnection(connStringWithPersist);

            // First un-persist, should work
            builder.PersistSecurityInfo = false;
            var connStringWithoutPersist = builder.ToString();
            using var clonedWithoutPersist = connWithPersist.CloneWith(connStringWithoutPersist);
            clonedWithoutPersist.Open();

            Assert.DoesNotContain("Password=", clonedWithoutPersist.ConnectionString);

            // Then attempt to re-persist, should not work
            using var clonedConn = clonedWithoutPersist.CloneWith(connStringWithPersist);
            clonedConn.Open();

            Assert.DoesNotContain("Password=", clonedConn.ConnectionString);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/743")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/783")]
        public void Clone()
        {
            using (CreateTempPool(ConnectionString, out var connectionString))
            using (var conn = new OpenGaussConnection(connectionString))
            {
                ProvideClientCertificatesCallback callback1 = certificates => { };
                conn.ProvideClientCertificatesCallback = callback1;
                RemoteCertificateValidationCallback callback2 = (sender, certificate, chain, errors) => true;
                conn.UserCertificateValidationCallback = callback2;

                conn.Open();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalarAsync("SELECT 1").GetAwaiter().GetResult());

                using (var conn2 = (OpenGaussConnection)((ICloneable)conn).Clone())
                {
                    Assert.Equal(conn.ConnectionString, conn2.ConnectionString);
                    Assert.Same(callback1, conn2.ProvideClientCertificatesCallback);
                    Assert.Same(callback2, conn2.UserCertificateValidationCallback);
                    conn2.Open();
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn2.ExecuteScalarAsync("SELECT 1").GetAwaiter().GetResult());
                }
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/824")]
        public async Task ReloadTypes()
        {
            if (IsMultiplexing)
                return;

            using (CreateTempPool(ConnectionString, out var connectionString))
            using (var conn = await OpenConnectionAsync(connectionString))
            using (var conn2 = await OpenConnectionAsync(connectionString))
            {
                Assert.False((bool)(await conn.ExecuteScalarAsync("SELECT EXISTS (SELECT * FROM pg_type WHERE typname='reload_types_enum')"))!);
                await conn.ExecuteNonQueryAsync("CREATE TYPE pg_temp.reload_types_enum AS ENUM ('First', 'Second')");
                {
                    var __ex = Assert.Throws<ArgumentException>(() => conn.TypeMapper.MapEnum<ReloadTypesEnum>());
                }

                conn.ReloadTypes();
                conn.TypeMapper.MapEnum<ReloadTypesEnum>();

                // Make sure conn2 picks up the new type after a pooled close
                var connId = conn2.ProcessID;
                conn2.Close();
                conn2.Open();
                Assert.Equal(connId, conn2.ProcessID);
                conn2.TypeMapper.MapEnum<ReloadTypesEnum>();
            }
        }
        enum ReloadTypesEnum { First, Second };

        [SkippableFact]
        public async Task DatabaseInfo_is_shared()
        {
            if (IsMultiplexing)
                return;
            using var conn1 = await OpenConnectionAsync();
            using var conn2 = await OpenConnectionAsync();
            Assert.Same(conn2.Connector!.DatabaseInfo, conn1.Connector!.DatabaseInfo);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/736")]
        public async Task ManyOpenClose()
        {
            // The connector's _sentRfqPrependedMessages is a byte, too many open/closes made it overflow
            for (var i = 0; i < 255; i++)
            {
                using var conn = new OpenGaussConnection(ConnectionString);
                conn.Open();
            }
            using (var conn = new OpenGaussConnection(ConnectionString))
            {
                conn.Open();
            }
            using (var conn = new OpenGaussConnection(ConnectionString))
            {
                conn.Open();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/736")]
        public async Task Many_open_close_with_transaction()
        {
            // The connector's _sentRfqPrependedMessages is a byte, too many open/closes made it overflow
            for (var i = 0; i < 255; i++)
            {
                using var conn = await OpenConnectionAsync();
                conn.BeginTransaction();
            }
            using (var conn = await OpenConnectionAsync())
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact(Skip = "Fails when running the entire test suite but not on its own...")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/927")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/736")]
        public async Task Rollback_on_close()
        {
            // OpenGauss 3.0.0 to 3.0.4 prepended a rollback for the next time the connector is used, as an optimization.
            // This caused some issues (#927) and was removed.

            // Clear connections in pool as we're going to need to reopen the same connection
            var dummyConn = new OpenGaussConnection(ConnectionString);
            OpenGaussConnection.ClearPool(dummyConn);

            int processId;
            using (var conn = await OpenConnectionAsync())
            {
                processId = conn.Connector!.BackendProcessId;
                conn.BeginTransaction();
                await conn.ExecuteNonQueryAsync("SELECT 1");
                Assert.Equal(TransactionStatus.InTransactionBlock, conn.Connector.TransactionStatus);
            }
            using (var conn = await OpenConnectionAsync())
            {
                Assert.Equal(processId, conn.Connector!.BackendProcessId);
                Assert.Equal(TransactionStatus.Idle, conn.Connector.TransactionStatus);
            }
        }

        [SkippableFact(Skip = "Flaky")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/777")]
        public async Task Exception_during_close()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString) { Pooling = false };
            using var conn = await OpenConnectionAsync(csb);
            var connectorId = conn.ProcessID;

            using (var conn2 = await OpenConnectionAsync())
                conn2.ExecuteNonQuery($"SELECT pg_terminate_backend({connectorId})");

            conn.Close();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1180")]
        public void Pool_by_password()
        {
            using var _ = CreateTempPool(ConnectionString, out var connectionString);
            using (var goodConn = new OpenGaussConnection(connectionString))
                goodConn.Open();

            var badConnectionString = new OpenGaussConnectionStringBuilder(connectionString)
            {
                Password = "badpasswd"
            }.ConnectionString;
            using (var conn = new OpenGaussConnection(badConnectionString))
            {
                var __ex = Assert.Throws<PostgresException>(conn.Open);
            }

        }

        [SkippableFact]
        public async Task NoTypeLoading()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ServerCompatibilityMode = ServerCompatibilityMode.NoTypeLoading
            };

            using var _ = CreateTempPool(builder, out var connectionString);
            using var conn = await OpenConnectionAsync(connectionString);
            // Arrays should not be supported in this mode
            {
                var __ex = Assert.ThrowsAsync<NotSupportedException>(async () => await conn.ExecuteScalarAsync("SELECT '{1,2,3}'::INTEGER[]")).GetAwaiter().GetResult();
            }

            // Test that some basic types do work
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await conn.ExecuteScalarAsync("SELECT 8"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", await conn.ExecuteScalarAsync("SELECT 'foo'"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(true, await conn.ExecuteScalarAsync("SELECT TRUE"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(IPAddress.Parse("192.168.1.1"), await conn.ExecuteScalarAsync("SELECT INET '192.168.1.1'"));
        }

        //[Test, IssueLink("https://github.com/opengauss/opengauss/issues/1158")]
        public async Task Table_named_record()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync(@"

DROP TABLE IF EXISTS record;
CREATE TABLE record ()");
            try
            {
                conn.ReloadTypes();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync("SELECT COUNT(*) FROM record"));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync("DROP TABLE record");
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/392")]
        public async Task Non_UTF8_Encoding()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            await using var adminConn = await OpenConnectionAsync();
            // Create the database with server encoding sql-ascii
            await adminConn.ExecuteNonQueryAsync("DROP DATABASE IF EXISTS sqlascii");
            await adminConn.ExecuteNonQueryAsync("CREATE DATABASE sqlascii ENCODING 'sql_ascii' TEMPLATE template0");
            try
            {
                // Insert some win1252 data
                var goodBuilder = new OpenGaussConnectionStringBuilder(ConnectionString)
                {
                    Database = "sqlascii",
                    Encoding = "windows-1252",
                    ClientEncoding = "sql-ascii",
                };

                using var _ = CreateTempPool(goodBuilder, out var goodConnectionString);

                await using (var conn = await OpenConnectionAsync(goodConnectionString))
                {
                    await conn.ExecuteNonQueryAsync("CREATE TABLE foo (bar TEXT)");
                    await conn.ExecuteNonQueryAsync("INSERT INTO foo (bar) VALUES ('éàç')");
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual("éàç", await conn.ExecuteScalarAsync("SELECT * FROM foo"));
                }

                // A normal connection with the default UTF8 encoding and client_encoding should fail
                var badBuilder = new OpenGaussConnectionStringBuilder(ConnectionString)
                {
                    Database = "sqlascii",
                };
                using var __ = CreateTempPool(badBuilder, out var badConnectionString);
                await using (var conn = await OpenConnectionAsync(badConnectionString))
                {
                    var ex = Record.ExceptionAsync(async () => await conn.ExecuteScalarAsync("SELECT * FROM foo")).GetAwaiter().GetResult();
                    Assert.True(ex is PostgresException { SqlState: "22021" } or DecoderFallbackException);
                }
            }
            finally
            {
                await adminConn.ExecuteNonQueryAsync("DROP DATABASE IF EXISTS sqlascii");
            }
        }

        [SkippableFact]
        public async Task Oversize_buffer()
        {
            if (IsMultiplexing)
                return;

            using (CreateTempPool(ConnectionString, out var connectionString))
            using (var conn = await OpenConnectionAsync(connectionString))
            {
                var csb = new OpenGaussConnectionStringBuilder(connectionString);

                Assert.Equal(csb.ReadBufferSize, conn.Connector!.ReadBuffer.Size);

                // Read a big row, we should now be using an oversize buffer
                var bigString1 = new string('x', conn.Connector.ReadBuffer.Size + 1);
                using (var cmd = new OpenGaussCommand($"SELECT '{bigString1}'", conn))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal(bigString1, reader.GetString(0));
                }
                var size1 = conn.Connector.ReadBuffer.Size;
                Assert.True(conn.Connector.ReadBuffer.Size > csb.ReadBufferSize);

                // Even bigger oversize buffer
                var bigString2 = new string('x', conn.Connector.ReadBuffer.Size + 1);
                using (var cmd = new OpenGaussCommand($"SELECT '{bigString2}'", conn))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal(bigString2, reader.GetString(0));
                }
                Assert.True(conn.Connector.ReadBuffer.Size > size1);

                var processId = conn.ProcessID;
                conn.Close();
                conn.Open();
                Assert.Equal(processId, conn.ProcessID);
                Assert.Equal(csb.ReadBufferSize, conn.Connector.ReadBuffer.Size);
            }
        }

        //[Test, Explicit, Description("Turns on TCP keepalive and sleeps forever, good for wiresharking")]
        public async Task TcpKeepaliveTime()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                TcpKeepAliveTime = 2
            };
            using (await OpenConnectionAsync(csb))
                Thread.Sleep(Timeout.Infinite);
        }

        //[Test, Explicit, Description("Turns on TCP keepalive and sleeps forever, good for wiresharking")]
        public async Task TcpKeepalive()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                TcpKeepAlive = true
            };
            using (await OpenConnectionAsync(csb))
                Thread.Sleep(Timeout.Infinite);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3511")]
        public async Task Keepalive_with_failed_transaction()
        {
            if (IsMultiplexing)
                return;

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                KeepAlive = 1
            };
            using var conn = await OpenConnectionAsync(csb);
            using var tx = await conn.BeginTransactionAsync();

            Assert.Throws<PostgresException>(() => conn.ExecuteScalar("SELECT non_existent_table"));
            // Connection is now in a failed transaction state. Wait a bit to allow for the keepalive to execute.
            Thread.Sleep(3000);

            await tx.RollbackAsync();

            // Confirm that the connection is still open and usable
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar("SELECT 1"));
        }

        [SkippableFact]
        public async Task Change_parameter()
        {
            if (IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            var defaultApplicationName = conn.PostgresParameters["application_name"];
            await conn.ExecuteNonQueryAsync("SET application_name = 'some_test_value'");
            Assert.Equal("some_test_value", conn.PostgresParameters["application_name"]);
            await conn.ExecuteNonQueryAsync("SET application_name = 'some_test_value2'");
            Assert.Equal("some_test_value2", conn.PostgresParameters["application_name"]);
            await conn.ExecuteNonQueryAsync($"SET application_name = '{defaultApplicationName}'");
            Assert.Equal(defaultApplicationName, conn.PostgresParameters["application_name"]);
        }

        [SkippableFact]
        public async Task Connect_UserNameFromEnvironment_Succeeds()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString) { IntegratedSecurity = false };
            using var _ = SetEnvironmentVariable("PGUSER", builder.Username);
            builder.Username = null;
            using var __ = CreateTempPool(builder.ConnectionString, out var connectionString);
            using var ___ = await OpenConnectionAsync(connectionString);
        }

        [SkippableFact]
        public async Task Connect_PasswordFromEnvironment_Succeeds()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString) { IntegratedSecurity = false };
            using var _ = SetEnvironmentVariable("PGPASSWORD", builder.Password);
            builder.Password = null;
            using var __ = CreateTempPool(builder.ConnectionString, out var connectionString);
            using var ___ = await OpenConnectionAsync(connectionString);
        }

        //[Test]
        //[NonParallelizable]
        public async Task Connect_OptionsFromEnvironment_Succeeds()
        {
            using (SetEnvironmentVariable("PGOPTIONS", "-c default_transaction_isolation=serializable -c default_transaction_deferrable=on -c foo.bar=My\\ Famous\\\\Thing"))
            {
                using var _ = CreateTempPool(ConnectionString, out var connectionString);
                using var conn = await OpenConnectionAsync(connectionString);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("serializable", await conn.ExecuteScalarAsync("SHOW default_transaction_isolation"));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("on", await conn.ExecuteScalarAsync("SHOW default_transaction_deferrable"));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("My Famous\\Thing", await conn.ExecuteScalarAsync("SHOW foo.bar"));
            }
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3030")]
        [InlineData(true)]
        [InlineData(false)]
        public async Task NoResetOnClose(bool noResetOnClose)
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MaxPoolSize = 1,
                NoResetOnClose = noResetOnClose
            };
            using var _ = CreateTempPool(builder, out var connectionString);
            var original = new OpenGaussConnectionStringBuilder(connectionString).ApplicationName;

            using var conn = await OpenConnectionAsync(connectionString);
            await conn.ExecuteNonQueryAsync("SET application_name = 'modified'");
            await conn.CloseAsync();
            await conn.OpenAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(noResetOnClose || IsMultiplexing
                    ? "modified"
                    : original, await conn.ExecuteScalarAsync("SHOW application_name"));
        }

        [SkippableFact]
        public async Task Use_pgpass_from_connection_string()
        {
            using var resetPassword = SetEnvironmentVariable("PGPASSWORD", null);
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString);

            var password = builder.Password;
            builder.Password = null;

            var passFile = Path.GetTempFileName();
            File.WriteAllText(passFile, $"*:*:*:{builder.Username}:{password}");
            builder.Passfile = passFile;

            try
            {
                using var pool = CreateTempPool(builder.ConnectionString, out var connectionString);
                using var conn = await OpenConnectionAsync(connectionString);
            }
            finally
            {
                File.Delete(passFile);
            }
        }

        [SkippableFact]
        public async Task Use_pgpass_from_environment_variable()
        {
            using var resetPassword = SetEnvironmentVariable("PGPASSWORD", null);
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString);

            var password = builder.Password;
            builder.Password = null;

            var passFile = Path.GetTempFileName();
            File.WriteAllText(passFile, $"*:*:*:{builder.Username}:{password}");
            using var passFileVariable = SetEnvironmentVariable("PGPASSFILE", passFile);

            try
            {
                using var pool = CreateTempPool(builder.ConnectionString, out var connectionString);
                using var conn = await OpenConnectionAsync(connectionString);
            }
            finally
            {
                File.Delete(passFile);
            }
        }

        [SkippableFact]
        public async Task Use_pgpass_from_homedir()
        {
            using var resetPassword = SetEnvironmentVariable("PGPASSWORD", null);
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString);

            var password = builder.Password;
            builder.Password = null;

            string? dirToDelete = null;
            string passFile;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var dir = Path.Combine(Environment.GetEnvironmentVariable("APPDATA")!, "postgresql");
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                    dirToDelete = dir;

                }
                passFile = Path.Combine(dir, "pgpass.conf");
            }
            else
            {
                passFile = Path.Combine(Environment.GetEnvironmentVariable("HOME")!, ".pgpass");
            }

            try
            {
                File.WriteAllText(passFile, $"*:*:*:{builder.Username}:{password}");
                using var pool = CreateTempPool(builder.ConnectionString, out var connectionString);
                using var conn = await OpenConnectionAsync(connectionString);
            }
            finally
            {
                File.Delete(passFile);
                if (dirToDelete is not null)
                    Directory.Delete(dirToDelete);
            }
        }

        [SkippableFact]
        public async Task Password_source_precedence()
        {
            using var resetPassword = SetEnvironmentVariable("PGPASSWORD", null);
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString);

            var password = builder.Password;
            var passwordBad = password + "_bad";

            var passFile = Path.GetTempFileName();
            var passFileBad = passFile + "_bad";

            using var deletePassFile = Defer(() => File.Delete(passFile));
            using var deletePassFileBad = Defer(() => File.Delete(passFileBad));

            File.WriteAllText(passFile, $"*:*:*:{builder.Username}:{password}");
            File.WriteAllText(passFileBad, $"*:*:*:{builder.Username}:{passwordBad}");

            using (var passFileVariable = SetEnvironmentVariable("PGPASSFILE", passFileBad))
            {
                // Password from the connection string goes first
                using (var passwordVariable = SetEnvironmentVariable("PGPASSWORD", passwordBad))
                    await OpenConnection(password, passFileBad)();

                // Password from the environment variable goes second
                using (var passwordVariable = SetEnvironmentVariable("PGPASSWORD", password))
                    await OpenConnection(password: null, passFileBad)();

                // Passfile from the connection string goes third
                await OpenConnection(password: null, passFile: passFile)();
            }

            // Passfile from the environment variable goes fourth
            using (var passFileVariable = SetEnvironmentVariable("PGPASSFILE", passFile))
                await OpenConnection(password: null, passFile: null)();

            Func<ValueTask> OpenConnection(string? password, string? passFile) => async () =>
            {
                builder.Password = password;
                builder.Passfile = passFile;
                builder.IntegratedSecurity = false;
                builder.ApplicationName = $"{nameof(Password_source_precedence)}:{Guid.NewGuid()}";

                using var pool = CreateTempPool(builder.ConnectionString, out var connectionString);
                using var connection = await OpenConnectionAsync(connectionString);
            };
        }

        [SkippableFact(Timeout = 10000)]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3227")]
        public async Task Timeout_during_authentication()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString) { Timeout = 1 };
            await using var postmasterMock = new PgPostmasterMock(builder.ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);

            var __ = postmasterMock.AcceptServer();

            // The server will accept a connection from the client, but will not respond to the client's authentication
            // request. This should trigger a timeout
            {
                var __ex = Assert.ThrowsAsync<OpenGaussException>(async () => await OpenConnectionAsync(connectionString)).GetAwaiter().GetResult();
                Assert.IsType<TimeoutException>(__ex.InnerException);
            }

        }

        [SkippableFact]
        public async Task Physical_open_callback_sync()
        {
            await using var defaultConn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(defaultConn, "ID INTEGER", out var table);

            using var __ = CreateTempPool(ConnectionString, out var connectionString);
            using var conn = new OpenGaussConnection(connectionString);
            conn.PhysicalOpenCallback = connector =>
            {
                using var cmd = connector.CreateCommand($"INSERT INTO \"{table}\" VALUES(1)");
                cmd.ExecuteNonQuery();
            };
            conn.PhysicalOpenAsyncCallback = _ => throw new NotImplementedException();

            Assert.Null(Record.Exception(conn.Open));

            var rowsCount = (long)(await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM \"{table}\""))!;
            Assert.Equal(1, rowsCount);
        }

        [SkippableFact]
        public async Task Physical_open_async_callback()
        {
            await using var defaultConn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(defaultConn, "ID INTEGER", out var table);

            using var __ = CreateTempPool(ConnectionString, out var connectionString);
            await using var conn = new OpenGaussConnection(connectionString);
            conn.PhysicalOpenAsyncCallback = async connector =>
            {
                using var cmd = connector.CreateCommand($"INSERT INTO \"{table}\" VALUES(1)");
                await cmd.ExecuteNonQueryAsync();
            };
            conn.PhysicalOpenCallback = _ => throw new NotImplementedException();

            Assert.Null(Record.ExceptionAsync(conn.OpenAsync).GetAwaiter().GetResult());

            var rowsCount = (long)(await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM \"{table}\""))!;
            Assert.Equal(1, rowsCount);
        }

        [SkippableFact]
        public async Task Physical_open_callback_throws()
        {
            using var _ = CreateTempPool(ConnectionString, out var connectionString);
            await using var conn = new OpenGaussConnection(connectionString);
            conn.PhysicalOpenCallback = _ => throw new NotImplementedException();

            Assert.Throws<NotImplementedException>(conn.Open);
        }

        [SkippableFact]
        public async Task Physical_open_async_callback_throws()
        {
            PhysicalOpenAsyncCallback callback = _ => throw new NotImplementedException();

            using var _ = CreateTempPool(ConnectionString, out var connectionString);
            await using var conn = new OpenGaussConnection(connectionString);
            conn.PhysicalOpenAsyncCallback = callback;

            Assert.ThrowsAsync<NotImplementedException>(conn.OpenAsync).GetAwaiter().GetResult();

            if (IsMultiplexing)
            {
                // With multiplexing a physical connection might open on OpenGaussConnection.OpenAsync (if there was no completed bootstrap beforehand)
                // or on OpenGaussCommand.ExecuteReaderAsync.
                // We've already tested the first case above, testing the second one below.
                conn.PhysicalOpenAsyncCallback = null;
                // Allow the bootstrap to complete
                Assert.Null(Record.ExceptionAsync(conn.OpenAsync).GetAwaiter().GetResult());

                OpenGaussConnection.ClearPool(conn);

                conn.PhysicalOpenAsyncCallback = callback;
                Assert.ThrowsAsync<NotImplementedException>(() => conn.ExecuteNonQueryAsync("SELECT 1")).GetAwaiter().GetResult();
            }
        }

        [SkippableFact]
        public async Task Physical_open_callback_idle_connection()
        {
            if (IsMultiplexing)
                return;

            using var _ = CreateTempPool(ConnectionString, out var connectionString);
            await using var conn = new OpenGaussConnection(connectionString);

            Assert.Null(Record.Exception(conn.Open));
            conn.Close();

            conn.PhysicalOpenCallback = _ => throw new NotImplementedException();

            Assert.Null(Record.Exception(conn.Open));
            Assert.Null(Record.Exception(() => conn.ExecuteNonQuery("SELECT 1")));
        }

        [SkippableFact]
        public async Task Physical_open_async_callback_idle_connection()
        {
            using var _ = CreateTempPool(ConnectionString, out var connectionString);
            await using var conn = new OpenGaussConnection(connectionString);

            Assert.Null(Record.ExceptionAsync(conn.OpenAsync).GetAwaiter().GetResult());
            await conn.CloseAsync();

            conn.PhysicalOpenAsyncCallback = _ => throw new NotImplementedException();

            Assert.Null(Record.ExceptionAsync(conn.OpenAsync).GetAwaiter().GetResult());
            Assert.Null(Record.ExceptionAsync(() => conn.ExecuteNonQueryAsync("SELECT 1")).GetAwaiter().GetResult());
        }

        public ConnectionTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class ConnectionTests_Case0 : ConnectionTests
    {
        public ConnectionTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class ConnectionTests_Case1 : ConnectionTests
    {
        public ConnectionTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
