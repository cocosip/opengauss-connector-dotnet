using System;
using Xunit;

namespace OpenGaussConnector.Tests
{
    public class TestEnvironmentTests
    {
        [SkippableFact]
        public void Primary_variable_wins_over_the_legacy_one()
    => Assert.Equal("Host=primary", TestEnvironment.Resolve("Host=primary", "Host=legacy"));

        [SkippableFact]
        public void Legacy_variable_is_the_fallback_when_the_primary_is_missing()
    => Assert.Equal("Host=legacy", TestEnvironment.Resolve(null, "Host=legacy"));

        [SkippableFact]
        public void Missing_both_variables_is_a_configuration_error()
        {
            var exception = Assert.Throws<InvalidOperationException>(
                () => TestEnvironment.Resolve(" ", null));

            Assert.Contains("OPENGAUSS_TEST_DB", exception!.Message);
            Assert.Contains("NPGSQL_TEST_DB", exception.Message);
        }
    }
}
