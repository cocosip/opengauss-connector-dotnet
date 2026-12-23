using System;
using Xunit;
using OpenGaussConnector.Internal;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Identification of the openGauss product version and validation of the Server Version setting.
    /// Needs no server: everything here is parsing and configuration.
    /// </summary>
    public class ServerVersionTests
    {
        [SkippableFact]
        public void Parses_product_version_without_a_postgresql_prefix()
    => Assert.Equal(new Version(6, 0, 6), OpenGaussServerVersion.TryParseProductVersion(
            "(openGauss 6.0.6 build 25f7a4d0) compiled at 2024-03-30 11:00:00 commit 0 last mr "));

        [SkippableFact]
        public void Parses_product_version_after_a_postgresql_prefix()
    => Assert.Equal(new Version(7, 0, 0), OpenGaussServerVersion.TryParseProductVersion(
            "PostgreSQL 9.2.4 (openGauss 7.0.0 build 6a35e83b) on x86_64-pc-linux-gnu, compiled by gcc"));

        [SkippableFact]
        public void Parses_a_two_component_product_version()
    => Assert.Equal(new Version(6, 0), OpenGaussServerVersion.TryParseProductVersion("openGauss 6.0 build 1"));

        [SkippableTheory]
        [InlineData("PostgreSQL 14.2 on x86_64-pc-linux-gnu, compiled by gcc")]
        [InlineData("openGauss")]
        [InlineData("openGauss build 25f7a4d0")]
        [InlineData("")]
        [InlineData(null)]
        public void Does_not_invent_a_product_version(string? longVersion)
    => Assert.Null(OpenGaussServerVersion.TryParseProductVersion(longVersion));

        [SkippableTheory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Auto")]
        [InlineData("auto")]
        public void Auto_means_identify_the_server(string? configured)
    => Assert.Null(OpenGaussServerVersion.ParseConfigured(configured, "Server Version"));

        [SkippableTheory]
        [InlineData("6.0.6", 6, 0, 6)]
        [InlineData("7.0", 7, 0, -1)]
        [InlineData(" 5.0.0 ", 5, 0, 0)]
        public void Parses_a_configured_version(string configured, int major, int minor, int build)
    => Assert.Equal(build < 0 ? new Version(major, minor) : new Version(major, minor, build), OpenGaussServerVersion.ParseConfigured(configured, "Server Version"));

        [SkippableTheory]
        [InlineData("6")]
        [InlineData("not-a-version")]
        [InlineData("6.x")]
        public void Rejects_a_configured_value_that_is_not_a_version(string configured)
        {
            var __ex = Assert.Throws<ArgumentException>(() => OpenGaussServerVersion.ParseConfigured(configured, "Server Version"));
            Assert.Contains("Server Version", __ex.Message);
        }

        [SkippableTheory]
        [InlineData(6, 0, 6, 6, 0, 6, true)]
        [InlineData(6, 0, 6, 6, 0, 5, false)]
        [InlineData(6, 0, 6, 7, 0, 0, false)]
        [InlineData(6, 0, -1, 6, 0, 6, true)]
        [InlineData(6, 0, -1, 6, 1, 0, false)]
        [InlineData(6, 0, 0, 6, 0, 6, false)]
        public void Compares_only_the_components_that_were_configured(
    int major, int minor, int build, int productMajor, int productMinor, int productBuild, bool compatible)
        {
            var configured = build < 0 ? new Version(major, minor) : new Version(major, minor, build);
            var product = new Version(productMajor, productMinor, productBuild);

            Assert.Equal(compatible, OpenGaussServerVersion.IsCompatible(configured, product));
        }

        [SkippableFact]
        public void A_two_component_setting_stays_two_components_so_it_keeps_matching_any_patch()
        {
            var builder = new OpenGaussConnectionStringBuilder { Host = "h", ServerVersion = "6.0" };

            Assert.Contains("Server Version=6.0", builder.ConnectionString);
            var reparsed = new OpenGaussConnectionStringBuilder(builder.ConnectionString);
            Assert.Equal(new Version(6, 0), reparsed.ServerVersionParsed);
            Assert.True(OpenGaussServerVersion.IsCompatible(reparsed.ServerVersionParsed!, new Version(6, 0, 6)));
        }

        [SkippableFact]
        public void An_unknown_product_version_accepts_any_configuration()
    => Assert.True(OpenGaussServerVersion.IsCompatible(new Version(6, 0, 6), null));

        [SkippableFact]
        public void Connection_string_round_trips_the_version()
        {
            var builder = new OpenGaussConnectionStringBuilder { Host = "h", ServerVersion = "6.0.6" };

            Assert.Equal("6.0.6", builder.ServerVersion);
            Assert.Equal(new Version(6, 0, 6), builder.ServerVersionParsed);
            Assert.Contains("Server Version=6.0.6", builder.ConnectionString);
            Assert.Equal("6.0.6", new OpenGaussConnectionStringBuilder(builder.ConnectionString).ServerVersion);
        }

        [SkippableFact]
        public void Connection_string_keeps_auto_out_of_the_canonical_form()
        {
            var builder = new OpenGaussConnectionStringBuilder { Host = "h", ServerVersion = "Auto" };

            Assert.Null(builder.ServerVersion);
            Assert.DoesNotContain("Server Version", builder.ConnectionString);
        }

        [SkippableFact]
        public void Connection_string_rejects_an_invalid_version()
        {
            var __ex = Assert.Throws<ArgumentException>(() => new OpenGaussConnectionStringBuilder { ServerVersion = "latest" });
            Assert.Contains("Server Version", __ex.Message);
        }

        [SkippableTheory]
        [InlineData("4", null, true)]
        [InlineData(" 4 ", null, true)]
        [InlineData("64", null, true)]
        [InlineData("1", null, false)]
        [InlineData("0", null, false)]
        [InlineData("-1", null, false)]
        [InlineData("", null, false)]
        [InlineData("off", null, false)]
        [InlineData(null, null, false)]
        [InlineData("4", "-c query_dop=4", false)]
        [InlineData("4", "-c QUERY_DOP=2", false)]
        [InlineData("4", "-c statement_timeout=5000", true)]
        public void Smp_workaround_only_overrides_a_parallel_session_without_an_explicit_query_dop_option(
    string? queryDopValue, string? startupOptions, bool expected)
    => Assert.Equal(expected, OpenGaussQueryDopWorkaround.ShouldDisableSmp(queryDopValue, startupOptions));
    }
}
