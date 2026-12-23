using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{

    public class PoolManagerTests : TestBase
    , IAsyncLifetime
    {
        [SkippableFact]
        public void With_canonical_connection_string()
        {
            var connString = new OpenGaussConnectionStringBuilder(ConnectionString).ToString();
            using (var conn = new OpenGaussConnection(connString))
                conn.Open();
            var connString2 = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = "Another connstring"
            }.ToString();
            using (var conn = new OpenGaussConnection(connString2))
                conn.Open();
        }

#if DEBUG
        [SkippableFact]
        public void Many_pools()
        {
            PoolManager.Reset();
            for (var i = 0; i < PoolManager.InitialPoolsSize + 1; i++)
            {
                var connString = new OpenGaussConnectionStringBuilder(ConnectionString)
                {
                    ApplicationName = "App" + i
                }.ToString();
                using var conn = new OpenGaussConnection(connString);
                conn.Open();
            }
            PoolManager.Reset();
        }
#endif

        [SkippableFact]
        public void ClearAllPools()
        {
            using (OpenConnection()) { }
            // Now have one connection in the pool
            Assert.True(PoolManager.TryGetValue(ConnectionString, out var pool));
            Assert.Equal(1, pool!.Statistics.Idle);

            OpenGaussConnection.ClearAllPools();
            Assert.Equal(0, pool.Statistics.Idle);
            Assert.Equal(0, pool.Statistics.Total);
        }

        [SkippableFact]
        public void ClearAllPools_with_busy()
        {
            ConnectorSource? pool;
            using (OpenConnection())
            {
                using (OpenConnection()) { }
                // We have one idle, one busy

                OpenGaussConnection.ClearAllPools();
                Assert.True(PoolManager.TryGetValue(ConnectionString, out pool));
                Assert.Equal(0, pool!.Statistics.Idle);
                Assert.Equal(1, pool.Statistics.Total);
            }
            Assert.Equal(0, pool.Statistics.Idle);
            Assert.Equal(0, pool.Statistics.Total);
        }

        public void Setup() => PoolManager.Reset();

        public void Teardown() => PoolManager.Reset();

        public Task InitializeAsync()
        {
            Setup();
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            Teardown();
            return Task.CompletedTask;
        }
    }
}
