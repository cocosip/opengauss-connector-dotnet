using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class SqlQueryParserTests
    {
        [SkippableFact]
        public void Parameter_simple()
        {
            var parameters = new OpenGaussParameter[] { new(":p1", "foo"), new(":p2", "foo") };
            var result = ParseCommand("SELECT :p1, :p2", parameters).Single();
            Assert.Equal("SELECT $1, $2", result.FinalCommandText);
            Assert.Equivalent(parameters, result.PositionalParameters);
        }

        [SkippableFact]
        public void Parameter_name_with_dot()
        {
            var p = new OpenGaussParameter(":a.parameter", "foo");
            var results = ParseCommand("INSERT INTO data (field_char5) VALUES (:a.parameter)", p);
            Assert.Same(p, results.Single().PositionalParameters.Single());
        }

        [SkippableTheory]
        [InlineData(@"SELECT to_tsvector('fat cats ate rats') @@ to_tsquery('cat & rat')")]
        [InlineData(@"SELECT 'cat'::tsquery @> 'cat & rat'::tsquery")]
        [InlineData(@"SELECT 'cat'::tsquery <@ 'cat & rat'::tsquery")]
        [InlineData(@"SELECT 'b''la'")]
        [InlineData(@"SELECT 'type(''m.response'')#''O''%'")]
        [InlineData(@"SELECT 'abc'':str''a:str'")]
        [InlineData(@"SELECT 1 FROM "":str""")]
        [InlineData(@"SELECT 1 FROM 'yo'::str")]
        [InlineData("SELECT $\u00ffabc0$literal string :str :int$\u00ffabc0 $\u00ffabc0$")]
        [InlineData("SELECT $$:str$$")]
        public void Untouched(string sql)
        {
            var results = ParseCommand(sql, new OpenGaussParameter(":param", "foo"));
            Assert.Equal(sql, results.Single().FinalCommandText);
            Assert.Empty(results.Single().PositionalParameters);
        }

        [SkippableTheory]
        [InlineData(@"SELECT 1<:param")]
        [InlineData(@"SELECT 1>:param")]
        [InlineData(@"SELECT 1<>:param")]
        [InlineData("SELECT--comment\r:param")]
        public void Parameter_gets_bound(string sql)
        {
            var p = new OpenGaussParameter(":param", "foo");
            var results = ParseCommand(sql, p);
            Assert.Same(p, results.Single().PositionalParameters.Single());
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1177")]
        public void Parameter_gets_bound_non_ascii()
        {
            var p = new OpenGaussParameter("漢字", "foo");
            var results = ParseCommand("SELECT @漢字", p);
            Assert.Same(p, results.Single().PositionalParameters.Single());
        }

        [SkippableTheory]
        [InlineData(@"SELECT e'ab\'c:param'")]
        [InlineData(@"SELECT/*/* -- nested comment :int /*/* *//*/ **/*/*/*/1")]
        [InlineData(@"SELECT 1,
-- Comment, @param and also :param
2")]
        public void Parameter_does_not_get_bound(string sql)
        {
            var p = new OpenGaussParameter(":param", "foo");
            var results = ParseCommand(sql, p);
            Assert.Empty(results.Single().PositionalParameters);
        }

        [SkippableFact]
        public void Non_conforming_string()
        {
            var result = ParseCommand(@"SELECT 'abc\':str''a:str'").Single();
            Assert.Equal(@"SELECT 'abc\':str''a:str'", result.FinalCommandText);
            Assert.Empty(result.PositionalParameters);
        }

        [SkippableFact]
        public void Multiquery_with_parameters()
        {
            var parameters = new OpenGaussParameter[]
            {
                 new("p1", DbType.String),
                 new("p2", DbType.String),
                 new("p3", DbType.String),
            };

            var results = ParseCommand("SELECT @p3, @p1; SELECT @p2, @p3", parameters);

            Assert.Equal(2, results.Count);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SELECT $1, $2", results[0].FinalCommandText);
            Assert.Same(parameters[2], results[0].PositionalParameters[0]);
            Assert.Same(parameters[0], results[0].PositionalParameters[1]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SELECT $1, $2", results[1].FinalCommandText);
            Assert.Same(parameters[1], results[1].PositionalParameters[0]);
            Assert.Same(parameters[2], results[1].PositionalParameters[1]);
        }

        [SkippableFact]
        public void No_output_parameters()
        {
            var p = new OpenGaussParameter("p", DbType.String) { Direction = ParameterDirection.Output };
            {
                var __ex = Assert.ThrowsAny<Exception>(() => ParseCommand("SELECT @p", p));
            }

        }

        [SkippableFact]
        public void Missing_parameter_is_ignored()
        {
            var results = ParseCommand("SELECT @p; SELECT 1");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SELECT @p", results[0].FinalCommandText);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SELECT 1", results[1].FinalCommandText);
            Assert.Empty(results[0].PositionalParameters);
            Assert.Empty(results[1].PositionalParameters);
        }

        [SkippableFact]
        public void Consecutive_semicolons()
        {
            var results = ParseCommand(";;SELECT 1");
            Assert.Equal(3, results.Count);
            Assert.True(string.IsNullOrEmpty(results[0].FinalCommandText));
            Assert.True(string.IsNullOrEmpty(results[1].FinalCommandText));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SELECT 1", results[2].FinalCommandText);
        }

        [SkippableFact]
        public void Trailing_semicolon()
        {
            var results = ParseCommand("SELECT 1;");
            Assert.Single(results);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SELECT 1", results[0].FinalCommandText);
        }

        [SkippableFact]
        public void Empty()
        {
            var results = ParseCommand("");
            Assert.Single(results);
            Assert.True(string.IsNullOrEmpty(results[0].FinalCommandText));
        }

        [SkippableFact]
        public void Semicolon_in_parentheses()
        {
            var results = ParseCommand("CREATE OR REPLACE RULE test AS ON UPDATE TO test DO (SELECT 1; SELECT 1)");
            Assert.Single(results);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("CREATE OR REPLACE RULE test AS ON UPDATE TO test DO (SELECT 1; SELECT 1)", results[0].FinalCommandText);
        }

        [SkippableFact]
        public void Semicolon_after_parentheses()
        {
            var results = ParseCommand("CREATE OR REPLACE RULE test AS ON UPDATE TO test DO (SELECT 1); SELECT 1");
            Assert.Equal(2, results.Count);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("CREATE OR REPLACE RULE test AS ON UPDATE TO test DO (SELECT 1)", results[0].FinalCommandText);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SELECT 1", results[1].FinalCommandText);
        }

        [SkippableFact]
        public void Reduce_number_of_statements()
        {
            var parser = new SqlQueryParser();

            var cmd = new OpenGaussCommand("SELECT 1; SELECT 2");
            parser.ParseRawQuery(cmd);
            Assert.Equal(2, cmd.InternalBatchCommands.Count);

            cmd.CommandText = "SELECT 1";
            parser.ParseRawQuery(cmd);
            Assert.Single(cmd.InternalBatchCommands);
        }

#if TODO
                [SkippableFact]
        public void Trim_whitespace()
        {
            _parser.ParseRawQuery("   SELECT 1\t", _params, _queries, standardConformingStrings: true);
            Assert.Equal("SELECT 1", _queries.Single().Sql);
        }
#endif

        #region Setup / Teardown / Utils

        List<OpenGaussBatchCommand> ParseCommand(string sql, params OpenGaussParameter[] parameters)
            => ParseCommand(sql, parameters, standardConformingStrings: true);

        List<OpenGaussBatchCommand> ParseCommand(string sql, OpenGaussParameter[] parameters, bool standardConformingStrings)
        {
            var cmd = new OpenGaussCommand(sql);
            cmd.Parameters.AddRange(parameters);
            var parser = new SqlQueryParser();
            parser.ParseRawQuery(cmd, standardConformingStrings);
            return cmd.InternalBatchCommands;
        }

        #endregion
    }
}
