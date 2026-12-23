using System;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    // This test class has global effects on case sensitive matching in param collection.

    public abstract class OpenGaussParameterCollectionTests
    {
        readonly CompatMode _compatMode;
        const int LookupThreshold = OpenGaussParameterCollection.LookupThreshold;

        [SkippableFact]
        public void Can_only_add_OpenGaussParameter()
        {
            using var command = new OpenGaussCommand();
            {
                var __ex = Assert.Throws<InvalidCastException>(() => command.Parameters.Add("hello"));
            }

            {
                var __ex = Assert.Throws<InvalidCastException>(() => command.Parameters.Add(new SomeOtherDbParameter()));
            }

            {
                var __ex = Assert.Throws<ArgumentNullException>(() => command.Parameters.Add(null!));
            }

        }

        /// <summary>
        /// Test which validates that Clear() indeed cleans up the parameters in a command so they can be added to other commands safely.
        /// </summary>
        [SkippableFact]
        public void Clear()
        {
            var p = new OpenGaussParameter();
            var c1 = new OpenGaussCommand();
            var c2 = new OpenGaussCommand();
            c1.Parameters.Add(p);
            Assert.Single(c1.Parameters);
            Assert.Empty(c2.Parameters);
            c1.Parameters.Clear();
            Assert.Empty(c1.Parameters);
            c2.Parameters.Add(p);
            Assert.Empty(c1.Parameters);
            Assert.Single(c2.Parameters);
        }

        [SkippableFact]
        public void Hash_lookup_parameter_rename_bug()
        {
            if (_compatMode == CompatMode.TwoPass)
                return;

            using var command = new OpenGaussCommand();
            // Put plenty of parameters in the collection to turn on hash lookup functionality.
            for (var i = 0; i < LookupThreshold; i++)
            {
                command.Parameters.AddWithValue(string.Format("p{0:00}", i + 1), OpenGaussDbType.Text,
                    string.Format("String parameter value {0}", i + 1));
            }

            // Make sure hash lookup is generated.
            Assert.Equal("p03", command.Parameters["p03"].ParameterName);

            // Rename the target parameter.
            command.Parameters["p03"].ParameterName = "a_new_name";

            // Try to exploit the hash lookup bug.
            // If the bug exists, the hash lookups will be out of sync with the list, and be unable
            // to find the parameter by its new name.
            Assert.True(command.Parameters.IndexOf("a_new_name") >= 0);
        }

        [SkippableTheory]
        [InlineData(LookupThreshold)]
        [InlineData(LookupThreshold - 2)]
        public void Remove_duplicate_parameter(int count)
        {
            if (_compatMode == CompatMode.OnePass)
                return;

            using var command = new OpenGaussCommand();
            // Put plenty of parameters in the collection to turn on hash lookup functionality.
            for (var i = 0; i < count; i++)
            {
                command.Parameters.AddWithValue(string.Format("p{0:00}", i + 1), OpenGaussDbType.Text,
                    string.Format("String parameter value {0}", i + 1));
            }

            // Make sure lookup is generated.
            Assert.Equal("p02", command.Parameters["p02"].ParameterName);

            // Add uppercased version causing a list to be created.
            command.Parameters.AddWithValue("P02", OpenGaussDbType.Text, "String parameter value 2");

            // Remove the original parameter by its name causing the multivalue to use a single value again.
            command.Parameters.Remove(command.Parameters["p02"]);

            // Test whether we can still find the last added parameter, and if its index is correctly shifted in the lookup.
            Assert.True(command.Parameters.IndexOf("p02") == count - 1);
            Assert.True(command.Parameters.IndexOf("P02") == count - 1);
            // And finally test whether other parameters were also correctly shifted.
            Assert.True(command.Parameters.IndexOf("p03") == 1);
        }

        [SkippableTheory]
        [InlineData(LookupThreshold)]
        [InlineData(LookupThreshold - 2)]
        public void Remove_parameter(int count)
        {
            using var command = new OpenGaussCommand();
            // Put plenty of parameters in the collection to turn on hash lookup functionality.
            for (var i = 0; i < count; i++)
            {
                command.Parameters.AddWithValue(string.Format("p{0:00}", i + 1), OpenGaussDbType.Text,
                    string.Format("String parameter value {0}", i + 1));
            }

            // Remove the parameter by its name
            command.Parameters.Remove(command.Parameters["p02"]);

            // Make sure we cannot find it, also not case insensitively.
            Assert.True(command.Parameters.IndexOf("p02") == -1);
            Assert.True(command.Parameters.IndexOf("P02") == -1);
        }

        [SkippableTheory]
        [InlineData(LookupThreshold)]
        [InlineData(LookupThreshold - 2)]
        public void Remove_case_differing_parameter(int count)
        {
            // We add two case-differing parameters which will match as well, before adding the others.
            using var command = new OpenGaussCommand();
            command.Parameters.Add(new OpenGaussParameter("PP0", 1));
            command.Parameters.Add(new OpenGaussParameter("Pp0", 1));
            for (var i = 0; i < count - 2; i++)
                command.Parameters.Add(new OpenGaussParameter($"pp{i}", i));

            // Removing Pp0.
            command.Parameters.RemoveAt(1);

            // Exact match to pp0 or case insensitive match to PP0 depending on mode.
            Assert.Equal(_compatMode == CompatMode.TwoPass ? 1 : 0, command.Parameters.IndexOf("pp0"));
            // Exact match to PP0.
            Assert.Equal(0, command.Parameters.IndexOf("PP0"));
            // Case insensitive match to PP0.
            Assert.Equal(0, command.Parameters.IndexOf("Pp0"));
        }


        [SkippableTheory]
        [InlineData(LookupThreshold)]
        [InlineData(LookupThreshold - 2)]
        public void Correct_index_returned_for_duplicate_ParameterName(int count)
        {
            if (_compatMode == CompatMode.OnePass)
                return;

            using var command = new OpenGaussCommand();
            // Put plenty of parameters in the collection to turn on hash lookup functionality.
            for (var i = 0; i < count; i++)
            {
                command.Parameters.AddWithValue(string.Format("parameter{0:00}", i + 1), OpenGaussDbType.Text,
                    string.Format("String parameter value {0}", i + 1));
            }

            // Make sure lookup is generated.
            Assert.Equal("parameter02", command.Parameters["parameter02"].ParameterName);

            // Add uppercased version.
            command.Parameters.AddWithValue("Parameter02", OpenGaussDbType.Text, "String parameter value 2");

            // Insert another case insensitive before the original.
            command.Parameters.Insert(0, new OpenGaussParameter("ParameteR02", OpenGaussDbType.Text) { Value = "String parameter value 2" });

            // Try to find the exact index.
            Assert.True(command.Parameters.IndexOf("parameter02") == 2);
            Assert.True(command.Parameters.IndexOf("Parameter02") == command.Parameters.Count - 1);
            Assert.True(command.Parameters.IndexOf("ParameteR02") == 0);
            // This name does not exist so we expect the first case insensitive match to be returned.
            Assert.True(command.Parameters.IndexOf("ParaMeteR02") == 0);

            // And finally test whether other parameters were also correctly shifted.
            Assert.True(command.Parameters.IndexOf("parameter03") == 3);
        }

        [SkippableTheory]
        [InlineData(LookupThreshold)]
        [InlineData(LookupThreshold - 2)]
        public void Finds_case_insensitive_lookups(int count)
        {
            using var command = new OpenGaussCommand();
            var parameters = command.Parameters;
            for (var i = 0; i < count; i++)
                parameters.Add(new OpenGaussParameter($"p{i}", i));

            Assert.Equal(1, command.Parameters.IndexOf("P1"));
        }

        [SkippableTheory]
        [InlineData(LookupThreshold)]
        [InlineData(LookupThreshold - 2)]
        public void Finds_case_sensitive_lookups(int count)
        {
            using var command = new OpenGaussCommand();
            var parameters = command.Parameters;
            for (var i = 0; i < count; i++)
                parameters.Add(new OpenGaussParameter($"p{i}", i));

            Assert.Equal(1, command.Parameters.IndexOf("p1"));
        }

        [SkippableTheory]
        [InlineData(LookupThreshold)]
        [InlineData(LookupThreshold - 2)]
        public void Throws_on_indexer_mismatch(int count)
        {
            using var command = new OpenGaussCommand();
            var parameters = command.Parameters;
            for (var i = 0; i < count; i++)
                parameters.Add(new OpenGaussParameter($"p{i}", i));

            Assert.Null(Record.Exception(() =>
            {
                command.Parameters["p1"] = new OpenGaussParameter("p1", 1);
                command.Parameters["p1"] = new OpenGaussParameter("P1", 1);
            }));

            Assert.Throws<ArgumentException>(() => { command.Parameters["p1"] = new OpenGaussParameter("p2", 1); });
        }

        [SkippableTheory]
        [InlineData(LookupThreshold)]
        [InlineData(LookupThreshold - 2)]
        public void Positional_parameter_lookup_returns_first_match(int count)
        {
            using var command = new OpenGaussCommand();
            var parameters = command.Parameters;
            for (var i = 0; i < count; i++)
                parameters.Add(new OpenGaussParameter(OpenGaussParameter.PositionalName, i));

            Assert.Equal(0, command.Parameters.IndexOf(""));
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public void IndexOf_falls_back_to_first_insensitive_match(bool manyParams)
        {
            if (_compatMode == CompatMode.OnePass)
                return;

            using var command = new OpenGaussCommand();
            var parameters = command.Parameters;

            parameters.Add(new OpenGaussParameter("foo", 8));
            parameters.Add(new OpenGaussParameter("bar", 8));
            parameters.Add(new OpenGaussParameter("BAR", 8));
            Assert.True(parameters.Count < LookupThreshold);

            if (manyParams)
                for (var i = 0; i < LookupThreshold; i++)
                    parameters.Add(new OpenGaussParameter($"p{i}", i));

            Assert.Equal(1, parameters.IndexOf("Bar"));
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public void IndexOf_prefers_case_sensitive_match(bool manyParams)
        {
            if (_compatMode == CompatMode.OnePass)
                return;

            using var command = new OpenGaussCommand();
            var parameters = command.Parameters;

            parameters.Add(new OpenGaussParameter("FOO", 8));
            parameters.Add(new OpenGaussParameter("foo", 8));
            Assert.True(parameters.Count < LookupThreshold);

            if (manyParams)
                for (var i = 0; i < LookupThreshold; i++)
                    parameters.Add(new OpenGaussParameter($"p{i}", i));

            Assert.Equal(1, parameters.IndexOf("foo"));
        }

        [SkippableFact]
        public void IndexOf_matches_all_parameter_syntaxes()
        {
            using var command = new OpenGaussCommand();
            var parameters = command.Parameters;

            parameters.Add(new OpenGaussParameter("@foo0", 8));
            parameters.Add(new OpenGaussParameter(":foo1", 8));
            parameters.Add(new OpenGaussParameter("foo2", 8));

            for (var i = 0; i < parameters.Count; i++)
            {
                Assert.Equal(i, parameters.IndexOf("foo" + i));
                Assert.Equal(i, parameters.IndexOf("@foo" + i));
                Assert.Equal(i, parameters.IndexOf(":foo" + i));
            }
        }

        [SkippableFact]
        public void Clean_name()
        {
            var param = new OpenGaussParameter();
            var command = new OpenGaussCommand();
            command.Parameters.Add(param);

            param.ParameterName = null;

            // These should not throw exceptions
            Assert.Equal(0, command.Parameters.IndexOf(param.ParameterName));
            Assert.Equal(OpenGaussParameter.PositionalName, param.ParameterName);
        }

        public OpenGaussParameterCollectionTests(CompatMode compatMode)
        {
            _compatMode = compatMode;

#if DEBUG
            OpenGaussParameterCollection.TwoPassCompatMode = compatMode == CompatMode.TwoPass;
#else
            if (compatMode == CompatMode.TwoPass)
                Skip.If(true, "Cannot test case-insensitive OpenGaussParameterCollection behavior in RELEASE");
#endif
        }

        class SomeOtherDbParameter : DbParameter
        {
            public override void ResetDbType()
            {
            }

            public override DbType DbType { get; set; }
            public override ParameterDirection Direction { get; set; }
            public override bool IsNullable { get; set; }

            [AllowNull]
            public override string ParameterName { get; set; } = "";

            [AllowNull]
            public override string SourceColumn { get; set; } = "";

            public override object? Value { get; set; }
            public override bool SourceColumnNullMapping { get; set; }
            public override int Size { get; set; }
        }
    }

    public enum CompatMode
    {
        TwoPass,
        OnePass
    }
    public class OpenGaussParameterCollectionTests_Case0 : OpenGaussParameterCollectionTests
    {
        public OpenGaussParameterCollectionTests_Case0() : base(CompatMode.OnePass) { }
    }

    public class OpenGaussParameterCollectionTests_Case1 : OpenGaussParameterCollectionTests
    {
        public OpenGaussParameterCollectionTests_Case1() : base(CompatMode.TwoPass) { }
    }

}
