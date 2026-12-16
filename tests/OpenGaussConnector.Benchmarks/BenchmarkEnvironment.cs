using OpenGaussConnector.Tests;

namespace OpenGaussConnector.Benchmarks
{
    static class BenchmarkEnvironment
    {
        internal static string ConnectionString => TestEnvironment.GetConnectionString();

        internal static OpenGaussConnection GetConnection() => new(ConnectionString);

        internal static OpenGaussConnection OpenConnection()
        {
            var conn = GetConnection();
            conn.Open();
            return conn;
        } 
    }
}
