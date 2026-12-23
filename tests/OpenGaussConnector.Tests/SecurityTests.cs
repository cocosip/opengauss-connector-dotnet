using System;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{
    public class SecurityTests : TestBase
    , IAsyncLifetime
    {
        [SkippableFact]
        public void Basic_ssl()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Require,
                TrustServerCertificate = true
            };

            using var conn = OpenConnection(csb);
            Assert.True(conn.IsSecure);
        }

        [SkippableFact]
        public void Default_user_uses_md5_password()
        {
            if (!TestUtil.IsOnBuildServer)
                Skip.If(true, "Only executed in CI");

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Require,
                TrustServerCertificate = true
            };

            using var conn = OpenConnection(csb);
            Assert.False(conn.IsScram);
            Assert.False(conn.IsScramPlus);
        }

        [SkippableTheory]
        [InlineData(SslMode.VerifyCA)]
        [InlineData(SslMode.VerifyFull)]
        public void Reject_self_signed_certificate(SslMode sslMode)
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = sslMode,
                CheckCertificateRevocation = false,
            };

            using var _ = CreateTempPool(csb, out var connString);
            using var conn = new OpenGaussConnection(connString);

            var ex = Assert.Throws<OpenGaussException>(conn.Open)!;
            Assert.IsType<AuthenticationException>(ex.InnerException);
        }

        [SkippableFact]
        public void VerifyCA_accepts_certificate_with_trusted_root()
    => AssertTrustedRoot(SslMode.VerifyCA);

        [SkippableFact]
        public void VerifyFull_accepts_certificate_with_trusted_root()
    => AssertTrustedRoot(SslMode.VerifyFull);

        void AssertTrustedRoot(SslMode sslMode)
        {
            var root = Environment.GetEnvironmentVariable("OPENGAUSS_TEST_CA");
            if (string.IsNullOrWhiteSpace(root))
            {
                Skip.If(true, "Set OPENGAUSS_TEST_CA to the server CA certificate path to run TLS root verification.");
                return;
            }

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = sslMode,
                RootCertificate = root,
                CheckCertificateRevocation = false
            };

            using var conn = OpenConnection(csb);
            Assert.True(conn.IsSecure);
        }

        [SkippableFact]
        public void No_ssl_renegotiation()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Require,
                TrustServerCertificate = true
            };

            using var conn = OpenConnection(csb);
            if (conn.OpenGaussVersion is not null)
                Skip.If(true, "openGauss does not support DISCARD ALL.");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("0", conn.ExecuteScalar("SHOW ssl_renegotiation_limit"));
            conn.ExecuteNonQuery("DISCARD ALL");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("0", conn.ExecuteScalar("SHOW ssl_renegotiation_limit"));
        }

        [SkippableFact]
        public void IsSecure_without_ssl()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Disable
            };
            using var conn = OpenConnection(csb);
            Assert.False(conn.IsSecure);
        }

        [SkippableFact(Skip = "Explicit: Needs to be set up (and run with with Kerberos credentials on Linux)")]
        public void IntegratedSecurity_with_Username()
        {
            var username = Environment.UserName;
            if (username == null)
                throw new Exception("Could find username");

            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                IntegratedSecurity = true,
                Username = username,
                Password = null
            }.ToString();
            using var conn = new OpenGaussConnection(connString);
            try
            {
                conn.Open();
            }
            catch (Exception e)
            {
                if (TestUtil.IsOnBuildServer)
                    throw;
                Console.WriteLine(e);
                Skip.If(true, "Integrated security (GSS/SSPI) doesn't seem to be set up");
            }
        }

        [SkippableFact(Skip = "Explicit: Needs to be set up (and run with with Kerberos credentials on Linux)")]
        public void IntegratedSecurity_without_Username()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                IntegratedSecurity = true,
                Username = null,
                Password = null
            }.ToString();
            using var conn = new OpenGaussConnection(connString);
            try
            {
                conn.Open();
            }
            catch (Exception e)
            {
                if (TestUtil.IsOnBuildServer)
                    throw;
                Console.WriteLine(e);
                Skip.If(true, "Integrated security (GSS/SSPI) doesn't seem to be set up");
            }
        }

        [SkippableFact(Skip = "Explicit: Needs to be set up (and run with with Kerberos credentials on Linux)")]
        public void Connection_database_is_populated_on_Open()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                IntegratedSecurity = true,
                Username = null,
                Password = null,
                Database = null
            }.ToString();
            using var conn = new OpenGaussConnection(connString);
            try
            {
                conn.Open();
            }
            catch (Exception e)
            {
                if (TestUtil.IsOnBuildServer)
                    throw;
                Console.WriteLine(e);
                Skip.If(true, "Integrated security (GSS/SSPI) doesn't seem to be set up");
            }
            Assert.NotNull(conn.Database);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1718")]
        public void Bug1718()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Require,
                TrustServerCertificate = true
            };

            using var conn = OpenConnection(csb);
            using var cmd = CreateSleepCommand(conn, 10000);
            var cts = new CancellationTokenSource(1000).Token;
            {
                var __ex = Assert.ThrowsAsync<OperationCanceledException>(async () => await cmd.ExecuteNonQueryAsync(cts)).GetAwaiter().GetResult();
                Assert.IsType<PostgresException>(__ex.InnerException);
                Assert.Equal(PostgresErrorCodes.QueryCanceled, ((PostgresException)__ex.InnerException!).SqlState);
            }

        }

        [SkippableFact]
        public void ScramPlus()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Require,
                Username = "opengauss_tests_scram",
                Password = "opengauss_tests_scram",
                TrustServerCertificate = true
            };

            try
            {
                using var conn = OpenConnection(csb);
                // scram-sha-256-plus only works begining from PostgreSQL 11
                if (conn.PostgreSqlVersion.Major >= 11)
                {
                    Assert.True(conn.IsScramPlus);
                }
            }
            catch (Exception e) when (!TestUtil.IsOnBuildServer)
            {
                Console.WriteLine(e);
                Skip.If(true, "scram-sha-256-plus doesn't seem to be set up");
            }
        }

        [SkippableTheory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public async Task Connect_with_only_ssl_allowed_user(bool multiplexing, bool keepAlive)
        {
            if (multiplexing && keepAlive)
            {
                Skip.If(true, "Multiplexing doesn't support keepalive");
            }

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Allow,
                Username = "opengauss_tests_ssl",
                Password = "opengauss_tests_ssl",
                Multiplexing = multiplexing,
                KeepAlive = keepAlive ? 10 : 0
            };

            try
            {
                await using var conn = await OpenConnectionAsync(csb);
                Assert.True(conn.IsSecure);
            }
            catch (Exception e) when (!TestUtil.IsOnBuildServer)
            {
                Console.WriteLine(e);
                Skip.If(true, "Only ssl user doesn't seem to be set up");
            }
        }

        [SkippableFact]
        public void SslMode_Require_throws_without_TSC()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Require
            };

            var ex = Assert.ThrowsAsync<OpenGaussException>(async () => await OpenConnectionAsync(csb)).GetAwaiter().GetResult()!;
            Assert.Equal("To validate server certificates, please use VerifyFull or VerifyCA instead of Require. " +
                    "To disable validation, explicitly set 'Trust Server Certificate' to true. " +
                    "See https://www.opengauss.org/doc/release-notes/6.0.html for more details.", ex.Message);
        }

        [SkippableTheory]
        [InlineData(true, true)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(false, false)]
        public async Task Connect_with_only_non_ssl_allowed_user(bool multiplexing, bool keepAlive)
        {
            if (multiplexing && keepAlive)
            {
                Skip.If(true, "Multiplexing doesn't support keepalive");
            }

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                SslMode = SslMode.Prefer,
                Username = "opengauss_tests_nossl",
                Password = "opengauss_tests_nossl",
                Multiplexing = multiplexing,
                KeepAlive = keepAlive ? 10 : 0
            };

            try
            {
                await using var conn = await OpenConnectionAsync(csb);
                Assert.False(conn.IsSecure);
            }
            catch (Exception e) when (!TestUtil.IsOnBuildServer)
            {
                Console.WriteLine(e);
                Skip.If(true, "Only nonssl user doesn't seem to be set up");
            }
        }

        #region Setup / Teardown / Utils

        public void CheckSslSupport()
        {
            using var conn = OpenConnection();
            var sslSupport = (string)conn.ExecuteScalar("SHOW ssl")!;
            if (sslSupport == "off")
                TestUtil.IgnoreExceptOnBuildServer("SSL support isn't enabled at the backend");
        }

        #endregion

        public Task InitializeAsync()
        {
            CheckSslSupport();
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }
    }
}
