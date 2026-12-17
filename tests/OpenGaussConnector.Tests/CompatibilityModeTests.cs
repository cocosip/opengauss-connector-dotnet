using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using NUnit.Framework;
using OpenGaussConnector;
using OpenGaussConnector.Internal;
using OpenGaussConnector.PostgresTypes;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Offline coverage for the CompatibilityMode connection setting, server-mode validation and mode-aware
    /// placeholder handling. Needs no server.
    /// </summary>
    class CompatibilityModeTests
    {
        [Test]
        public void Defaults_to_Auto_and_keeps_it_out_of_the_connection_string()
        {
            var builder = new OpenGaussConnectionStringBuilder { Host = "h" };

            Assert.That(builder.CompatibilityMode, Is.EqualTo(OpenGaussCompatibilityMode.Auto));
            Assert.That(builder.ConnectionString, Does.Not.Contain("CompatibilityMode"));

            builder.CompatibilityMode = OpenGaussCompatibilityMode.Auto;
            Assert.That(builder.ConnectionString, Does.Not.Contain("CompatibilityMode"));
        }

        [TestCase("Auto", OpenGaussCompatibilityMode.Auto)]
        [TestCase("auto", OpenGaussCompatibilityMode.Auto)]
        [TestCase("PG", OpenGaussCompatibilityMode.PG)]
        [TestCase("pg", OpenGaussCompatibilityMode.PG)]
        [TestCase("A", OpenGaussCompatibilityMode.A)]
        [TestCase("b", OpenGaussCompatibilityMode.B)]
        [TestCase("C", OpenGaussCompatibilityMode.C)]
        [TestCase("d", OpenGaussCompatibilityMode.D)]
        public void Connection_string_parses_mode_names_case_insensitively(string text, OpenGaussCompatibilityMode expected)
        {
            var builder = new OpenGaussConnectionStringBuilder("Host=h;CompatibilityMode=" + text);

            Assert.That(builder.CompatibilityMode, Is.EqualTo(expected));
            if (expected == OpenGaussCompatibilityMode.Auto)
                Assert.That(builder.ConnectionString, Does.Not.Contain("CompatibilityMode"));
            else
                Assert.That(builder.ConnectionString, Does.Contain("CompatibilityMode=" + expected));
        }

        [Test]
        public void Connection_string_round_trips_an_explicit_mode()
        {
            var builder = new OpenGaussConnectionStringBuilder { Host = "h", CompatibilityMode = OpenGaussCompatibilityMode.B };

            Assert.That(builder.ConnectionString, Does.Contain("CompatibilityMode=B"));
            Assert.That(new OpenGaussConnectionStringBuilder(builder.ConnectionString).CompatibilityMode,
                Is.EqualTo(OpenGaussCompatibilityMode.B));
        }

        [TestCase("M")]
        [TestCase("not-a-mode")]
        public void Connection_string_rejects_an_unknown_mode(string text)
            => Assert.That(
                () => new OpenGaussConnectionStringBuilder("Host=h;CompatibilityMode=" + text),
                Throws.ArgumentException);

        [TestCase("PG", OpenGaussCompatibilityMode.PG)]
        [TestCase("pg", OpenGaussCompatibilityMode.PG)]
        [TestCase("A", OpenGaussCompatibilityMode.A)]
        [TestCase("ORA", OpenGaussCompatibilityMode.A)]
        [TestCase("B", OpenGaussCompatibilityMode.B)]
        [TestCase("C", OpenGaussCompatibilityMode.C)]
        [TestCase("D", OpenGaussCompatibilityMode.D)]
        public void Parses_the_server_reported_mode(string text, OpenGaussCompatibilityMode expected)
        {
            Assert.That(OpenGaussServerVersion.TryParseCompatibilityMode(text, out var mode), Is.True);
            Assert.That(mode, Is.EqualTo(expected));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("M")]
        [TestCase("unknown")]
        public void Unknown_server_mode_is_not_guessed(string? text)
            => Assert.That(OpenGaussServerVersion.TryParseCompatibilityMode(text, out _), Is.False);

        [TestCase("PG", OpenGaussCompatibilityMode.Auto, OpenGaussCompatibilityMode.PG)]
        [TestCase("B", OpenGaussCompatibilityMode.Auto, OpenGaussCompatibilityMode.B)]
        [TestCase("A", OpenGaussCompatibilityMode.A, OpenGaussCompatibilityMode.A)]
        [TestCase("B", OpenGaussCompatibilityMode.B, OpenGaussCompatibilityMode.B)]
        [TestCase(null, OpenGaussCompatibilityMode.Auto, null)]
        [TestCase(null, OpenGaussCompatibilityMode.B, OpenGaussCompatibilityMode.B)]
        public void Resolves_auto_or_matching_explicit_mode(
            string? reported, OpenGaussCompatibilityMode configured, OpenGaussCompatibilityMode? expected)
        {
            var settings = new OpenGaussConnectionStringBuilder { Host = "h", CompatibilityMode = configured };
            var database = new FakeDatabaseInfo(reported);

            Assert.That(OpenGaussServerVersion.ResolveCompatibilityMode(settings, database, 0), Is.EqualTo(expected));
        }

        [TestCase("PG", OpenGaussCompatibilityMode.A)]
        [TestCase("A", OpenGaussCompatibilityMode.B)]
        [TestCase("ORA", OpenGaussCompatibilityMode.B)]
        [TestCase("M", OpenGaussCompatibilityMode.A)]
        public void Explicit_mode_conflicting_with_the_server_fails(string reported, OpenGaussCompatibilityMode configured)
        {
            var settings = new OpenGaussConnectionStringBuilder { Host = "h", CompatibilityMode = configured };
            var database = new FakeDatabaseInfo(reported);

            var ex = Assert.Throws<OpenGaussException>(
                () => OpenGaussServerVersion.ResolveCompatibilityMode(settings, database, 0))!;
            Assert.That(ex.Message, Does.Contain($"CompatibilityMode {configured} was configured"));
            Assert.That(ex.Message, Does.Contain(reported));
        }

        [Test]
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
            Assert.That(batch.FinalCommandText, Is.EqualTo("SELECT @user_variable, ? + ?"));
            Assert.That(batch.PositionalParameters, Is.EqualTo(new[] { first, second }));
        }

        [Test]
        public void PG_mode_still_rewrites_named_parameters_to_dollar_placeholders()
        {
            var parameter = new OpenGaussParameter("@p", 42);
            var command = new OpenGaussCommand("SELECT @p");
            command.Parameters.Add(parameter);
            command.Parameters.CalculatePlaceholderType(parameter);

            command.ProcessRawQuery(null, standardConformingStrings: true,
                OpenGaussCompatibilityMode.PG, batchCommand: null);

            var batch = command.InternalBatchCommands.Single();
            Assert.That(batch.FinalCommandText, Is.EqualTo("SELECT $1"));
            Assert.That(batch.PositionalParameters, Is.EqualTo(new[] { parameter }));
        }

        [Test]
        public void B_mode_without_question_mark_keeps_named_parameter_rewriting()
        {
            var parameter = new OpenGaussParameter("@p", 42);
            var command = new OpenGaussCommand("SELECT @p");
            command.Parameters.Add(parameter);
            command.Parameters.CalculatePlaceholderType(parameter);

            command.ProcessRawQuery(null, standardConformingStrings: true,
                OpenGaussCompatibilityMode.B, batchCommand: null);

            var batch = command.InternalBatchCommands.Single();
            Assert.That(batch.FinalCommandText, Is.EqualTo("SELECT $1"));
            Assert.That(batch.PositionalParameters, Is.EqualTo(new[] { parameter }));
        }

        [Test]
        public void B_mode_ignores_a_question_mark_inside_a_string_literal()
        {
            var parameter = new OpenGaussParameter("@p", 42);
            var command = new OpenGaussCommand("SELECT @p, 'what?'");
            command.Parameters.Add(parameter);
            command.Parameters.CalculatePlaceholderType(parameter);

            command.ProcessRawQuery(null, standardConformingStrings: true,
                OpenGaussCompatibilityMode.B, batchCommand: null);

            var batch = command.InternalBatchCommands.Single();
            Assert.That(batch.FinalCommandText, Is.EqualTo("SELECT $1, 'what?'"));
            Assert.That(batch.PositionalParameters, Is.EqualTo(new[] { parameter }));
        }

        [TestCase("SELECT ?", true)]
        [TestCase("SELECT 1; SELECT ?", true)]
        [TestCase("SELECT $1", false)]
        [TestCase("SELECT '?'", false)]
        [TestCase("SELECT \"?\"", false)]
        [TestCase("SELECT $$?$$", false)]
        [TestCase("SELECT $tag$?$tag$", false)]
        [TestCase("SELECT 1 -- ?", false)]
        [TestCase("SELECT /* ? */ 1", false)]
        [TestCase("SELECT /* /* ? */ */ 1", false)]
        public void Question_mark_scanner_ignores_literals_and_comments(string sql, bool expected)
            => Assert.That(SqlQueryParser.ContainsQuestionMarkPlaceholder(sql, standardConformingStrings: true),
                Is.EqualTo(expected));

        [Test]
        public void Parameter_clone_preserves_the_mode_snapshot()
        {
            var parameter = new OpenGaussParameter("p", 1) { CompatibilityMode = OpenGaussCompatibilityMode.B };

            Assert.That(new OpenGaussParameter("p", 1).CompatibilityMode, Is.Null);
            Assert.That(parameter.Clone().CompatibilityMode, Is.EqualTo(OpenGaussCompatibilityMode.B));
        }

        sealed class FakeDatabaseInfo : OpenGaussDatabaseInfo
        {
            public FakeDatabaseInfo(string? mode) : base("h", 5432, "d", "1.0")
                => CompatibilityMode = mode;

            protected override IEnumerable<PostgresType> GetTypes() => Array.Empty<PostgresType>();
        }
    }
}
