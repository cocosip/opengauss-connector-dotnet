using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Xunit;
using OpenGaussConnector;
using OpenGaussConnector.Internal;
using OpenGaussConnector.PostgresTypes;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Offline coverage for the CompatibilityMode connection setting, server-mode validation and mode-aware
    /// placeholder handling. Needs no server.
    /// </summary>
    public class CompatibilityModeTests
    {
        [SkippableFact]
        public void Defaults_to_Auto_and_keeps_it_out_of_the_connection_string()
        {
            var builder = new OpenGaussConnectionStringBuilder { Host = "h" };

            Assert.Equal(OpenGaussCompatibilityMode.Auto, builder.CompatibilityMode);
            Assert.DoesNotContain("CompatibilityMode", builder.ConnectionString);

            builder.CompatibilityMode = OpenGaussCompatibilityMode.Auto;
            Assert.DoesNotContain("CompatibilityMode", builder.ConnectionString);
        }

        [SkippableTheory]
        [InlineData("Auto", OpenGaussCompatibilityMode.Auto)]
        [InlineData("auto", OpenGaussCompatibilityMode.Auto)]
        [InlineData("PG", OpenGaussCompatibilityMode.PG)]
        [InlineData("pg", OpenGaussCompatibilityMode.PG)]
        [InlineData("A", OpenGaussCompatibilityMode.A)]
        [InlineData("b", OpenGaussCompatibilityMode.B)]
        [InlineData("C", OpenGaussCompatibilityMode.C)]
        [InlineData("d", OpenGaussCompatibilityMode.D)]
        public void Connection_string_parses_mode_names_case_insensitively(string text, OpenGaussCompatibilityMode expected)
        {
            var builder = new OpenGaussConnectionStringBuilder("Host=h;CompatibilityMode=" + text);

            Assert.Equal(expected, builder.CompatibilityMode);
            if (expected == OpenGaussCompatibilityMode.Auto)
                Assert.DoesNotContain("CompatibilityMode", builder.ConnectionString);
            else
                Assert.Contains("CompatibilityMode=" + expected, builder.ConnectionString);
        }

        [SkippableFact]
        public void Connection_string_round_trips_an_explicit_mode()
        {
            var builder = new OpenGaussConnectionStringBuilder { Host = "h", CompatibilityMode = OpenGaussCompatibilityMode.B };

            Assert.Contains("CompatibilityMode=B", builder.ConnectionString);
            Assert.Equal(OpenGaussCompatibilityMode.B, new OpenGaussConnectionStringBuilder(builder.ConnectionString).CompatibilityMode);
        }

        [SkippableTheory]
        [InlineData("M")]
        [InlineData("not-a-mode")]
        public void Connection_string_rejects_an_unknown_mode(string text)
        {
            var __ex = Assert.Throws<ArgumentException>(() => new OpenGaussConnectionStringBuilder("Host=h;CompatibilityMode=" + text));
        }

        [SkippableTheory]
        [InlineData("PG", OpenGaussCompatibilityMode.PG)]
        [InlineData("pg", OpenGaussCompatibilityMode.PG)]
        [InlineData("A", OpenGaussCompatibilityMode.A)]
        [InlineData("ORA", OpenGaussCompatibilityMode.A)]
        [InlineData("B", OpenGaussCompatibilityMode.B)]
        [InlineData("C", OpenGaussCompatibilityMode.C)]
        [InlineData("D", OpenGaussCompatibilityMode.D)]
        public void Parses_the_server_reported_mode(string text, OpenGaussCompatibilityMode expected)
        {
            Assert.True(OpenGaussServerVersion.TryParseCompatibilityMode(text, out var mode));
            Assert.Equal(expected, mode);
        }

        [SkippableTheory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("M")]
        [InlineData("unknown")]
        public void Unknown_server_mode_is_not_guessed(string? text)
    => Assert.False(OpenGaussServerVersion.TryParseCompatibilityMode(text, out _));

        [SkippableTheory]
        [InlineData("PG", OpenGaussCompatibilityMode.Auto, OpenGaussCompatibilityMode.PG)]
        [InlineData("B", OpenGaussCompatibilityMode.Auto, OpenGaussCompatibilityMode.B)]
        [InlineData("A", OpenGaussCompatibilityMode.A, OpenGaussCompatibilityMode.A)]
        [InlineData("B", OpenGaussCompatibilityMode.B, OpenGaussCompatibilityMode.B)]
        [InlineData(null, OpenGaussCompatibilityMode.Auto, null)]
        [InlineData(null, OpenGaussCompatibilityMode.B, OpenGaussCompatibilityMode.B)]
        public void Resolves_auto_or_matching_explicit_mode(
    string? reported, OpenGaussCompatibilityMode configured, OpenGaussCompatibilityMode? expected)
        {
            var settings = new OpenGaussConnectionStringBuilder { Host = "h", CompatibilityMode = configured };
            var database = new FakeDatabaseInfo(reported);

            Assert.Equal(expected, OpenGaussServerVersion.ResolveCompatibilityMode(settings, database, 0));
        }

        [SkippableTheory]
        [InlineData("PG", OpenGaussCompatibilityMode.A)]
        [InlineData("A", OpenGaussCompatibilityMode.B)]
        [InlineData("ORA", OpenGaussCompatibilityMode.B)]
        [InlineData("M", OpenGaussCompatibilityMode.A)]
        public void Explicit_mode_conflicting_with_the_server_fails(string reported, OpenGaussCompatibilityMode configured)
        {
            var settings = new OpenGaussConnectionStringBuilder { Host = "h", CompatibilityMode = configured };
            var database = new FakeDatabaseInfo(reported);

            var ex = Assert.Throws<OpenGaussException>(
                () => OpenGaussServerVersion.ResolveCompatibilityMode(settings, database, 0))!;
            Assert.Contains($"CompatibilityMode {configured} was configured", ex.Message);
            Assert.Contains(reported, ex.Message);
        }

        [SkippableFact]
        public void B_mode_passes_question_mark_sql_through_and_binds_parameters_in_order()
        {
            var first = new OpenGaussParameter("@user_variable", 40);
            var second = new OpenGaussParameter("@second", 2);
            var command = new OpenGaussCommand("SELECT @user_variable, ? + ?");
            command.Parameters.Add(first);
            command.Parameters.Add(second);
            command.Parameters.CalculatePlaceholderType(first);
            command.Parameters.CalculatePlaceholderType(second);

            command.ProcessRawQuery(null, standardConformingStrings: true,
                OpenGaussCompatibilityMode.B, batchCommand: null);

            var batch = command.InternalBatchCommands.Single();
            Assert.Equal("SELECT @user_variable, ? + ?", batch.FinalCommandText);
            Assert.Equal(new[] { first, second }, batch.PositionalParameters);
        }

        [SkippableFact]
        public void PG_mode_still_rewrites_named_parameters_to_dollar_placeholders()
        {
            var parameter = new OpenGaussParameter("@p", 42);
            var command = new OpenGaussCommand("SELECT @p");
            command.Parameters.Add(parameter);
            command.Parameters.CalculatePlaceholderType(parameter);

            command.ProcessRawQuery(null, standardConformingStrings: true,
                OpenGaussCompatibilityMode.PG, batchCommand: null);

            var batch = command.InternalBatchCommands.Single();
            Assert.Equal("SELECT $1", batch.FinalCommandText);
            Assert.Equal(new[] { parameter }, batch.PositionalParameters);
        }

        [SkippableFact]
        public void B_mode_without_question_mark_keeps_named_parameter_rewriting()
        {
            var parameter = new OpenGaussParameter("@p", 42);
            var command = new OpenGaussCommand("SELECT @p");
            command.Parameters.Add(parameter);
            command.Parameters.CalculatePlaceholderType(parameter);

            command.ProcessRawQuery(null, standardConformingStrings: true,
                OpenGaussCompatibilityMode.B, batchCommand: null);

            var batch = command.InternalBatchCommands.Single();
            Assert.Equal("SELECT $1", batch.FinalCommandText);
            Assert.Equal(new[] { parameter }, batch.PositionalParameters);
        }

        [SkippableFact]
        public void B_mode_ignores_a_question_mark_inside_a_string_literal()
        {
            var parameter = new OpenGaussParameter("@p", 42);
            var command = new OpenGaussCommand("SELECT @p, 'what?'");
            command.Parameters.Add(parameter);
            command.Parameters.CalculatePlaceholderType(parameter);

            command.ProcessRawQuery(null, standardConformingStrings: true,
                OpenGaussCompatibilityMode.B, batchCommand: null);

            var batch = command.InternalBatchCommands.Single();
            Assert.Equal("SELECT $1, 'what?'", batch.FinalCommandText);
            Assert.Equal(new[] { parameter }, batch.PositionalParameters);
        }

        [SkippableTheory]
        [InlineData("SELECT ?", true)]
        [InlineData("SELECT 1; SELECT ?", true)]
        [InlineData("SELECT $1", false)]
        [InlineData("SELECT '?'", false)]
        [InlineData("SELECT \"?\"", false)]
        [InlineData("SELECT $$?$$", false)]
        [InlineData("SELECT $tag$?$tag$", false)]
        [InlineData("SELECT 1 -- ?", false)]
        [InlineData("SELECT /* ? */ 1", false)]
        [InlineData("SELECT /* /* ? */ */ 1", false)]
        public void Question_mark_scanner_ignores_literals_and_comments(string sql, bool expected)
    => Assert.Equal(expected, SqlQueryParser.ContainsQuestionMarkPlaceholder(sql, standardConformingStrings: true));

        [SkippableFact]
        public void Parameter_clone_preserves_the_mode_snapshot()
        {
            var parameter = new OpenGaussParameter("p", 1) { CompatibilityMode = OpenGaussCompatibilityMode.B };

            Assert.Null(new OpenGaussParameter("p", 1).CompatibilityMode);
            Assert.Equal(OpenGaussCompatibilityMode.B, parameter.Clone().CompatibilityMode);
        }

        sealed class FakeDatabaseInfo : OpenGaussDatabaseInfo
        {
            public FakeDatabaseInfo(string? mode) : base("h", 5432, "d", "1.0")
                => CompatibilityMode = mode;

            protected override IEnumerable<PostgresType> GetTypes() => Array.Empty<PostgresType>();
        }
    }
}
