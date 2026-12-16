using System;
using NUnit.Framework;

namespace OpenGaussConnector.Tests
{
    [TestFixture]
    public class TestEnvironmentTests
    {
        [Test]
        public void Primary_variable_wins_over_the_legacy_one()
            => Assert.That(
                TestEnvironment.Resolve("Host=primary", "Host=legacy"),
                Is.EqualTo("Host=primary"));

        [Test]
        public void Legacy_variable_is_the_fallback_when_the_primary_is_missing()
            => Assert.That(
                TestEnvironment.Resolve(null, "Host=legacy"),
                Is.EqualTo("Host=legacy"));

        [Test]
        public void Missing_both_variables_is_a_configuration_error()
        {
            var exception = Assert.Throws<InvalidOperationException>(
                () => TestEnvironment.Resolve(" ", null));

            Assert.That(exception!.Message, Does.Contain("OPENGAUSS_TEST_DB"));
            Assert.That(exception.Message, Does.Contain("NPGSQL_TEST_DB"));
        }
    }
}
