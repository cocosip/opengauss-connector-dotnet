using System;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Resolves the connection string for tests that require a live openGauss server. A missing configuration is
    /// an explicit error: a test run must never silently try a hard-coded host or credential.
    /// </summary>
    internal static class TestEnvironment
    {
        internal const string PrimaryVariable = "OPENGAUSS_TEST_DB";
        internal const string LegacyVariable = "NPGSQL_TEST_DB";

        internal static string GetConnectionString()
            => Resolve(
                Environment.GetEnvironmentVariable(PrimaryVariable),
                Environment.GetEnvironmentVariable(LegacyVariable));

        internal static string Resolve(string? primary, string? legacy)
        {
            if (!string.IsNullOrWhiteSpace(primary))
                return primary;

            if (!string.IsNullOrWhiteSpace(legacy))
                return legacy;

            throw new InvalidOperationException(
                $"No live openGauss test database is configured. Set {PrimaryVariable} " +
                $"(or the legacy {LegacyVariable}) to a connection string for the test server.");
        }
    }
}
