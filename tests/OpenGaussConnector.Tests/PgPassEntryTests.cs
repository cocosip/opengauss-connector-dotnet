using System;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class PgPassEntryTests
    {
        [SkippableFact]
        public void Parses_well_formed_entry()
        {
            var input = "test:1234:test2:test3:test4";
            var entry = PgPassFile.Entry.Parse(input);

            Assert.NotNull(entry);
            Assert.Equal("test", entry.Host);
            Assert.Equal(entry.Port, 1234);
            Assert.Equal("test2", entry.Database);
            Assert.Equal("test3", entry.Username);
            Assert.Equal("test4", entry.Password);
        }

        [SkippableTheory]
        [InlineData("test:1234:test2:test3")]
        [InlineData("test:myport:test2:test3:test4")]
        public void Bad_entry_throws(string input)
        {
            Assert.Throws<FormatException>(() => PgPassFile.Entry.Parse(input));
        }

        [SkippableFact]
        public void Escaped_characters()
        {
            var input = "t\\:est:1234:test2:test3:test\\\\4";
            var entry = PgPassFile.Entry.Parse(input);

            Assert.NotNull(entry);
            Assert.Equal("t:est", entry.Host);
            Assert.Equal(entry.Port, 1234);
            Assert.Equal("test2", entry.Database);
            Assert.Equal("test3", entry.Username);
            Assert.Equal("test\\4", entry.Password);
        }

        [SkippableFact]
        public void Match_true_for_exact_match()
        {
            var input = "test:1234:test2:test3:test4";
            var entry = PgPassFile.Entry.Parse(input);

            var isMatch = entry.IsMatch("test", 1234, "test2", "test3");

            Assert.True(isMatch);
        }

        [SkippableFact]
        public void Match_true_for_wildcard_entry()
        {
            var input = "*:1234:test2:test3:test4";
            var entry = PgPassFile.Entry.Parse(input);

            var isMatch = entry.IsMatch("test", 1234, "test2", "test3");

            Assert.True(isMatch);
        }

        [SkippableFact]
        public void Match_true_for_wildcard_query()
        {
            var input = "test:1234:test2:test3:test4";
            var entry = PgPassFile.Entry.Parse(input);

            var isMatch = entry.IsMatch(null, 1234, "test2", "test3");

            Assert.True(isMatch);
        }

        [SkippableFact]
        public void Match_false_for_bad_query()
        {
            var input = "test:1234:test2:test3:test4";
            var entry = PgPassFile.Entry.Parse(input);

            var isMatch = entry.IsMatch("notamatch", 1234, "test2", "test3");

            Assert.False(isMatch);
        }

        [SkippableFact]
        public void Match_true_for_null_query()
        {
            var input = "test:1234:test2:test3:test4";
            var entry = PgPassFile.Entry.Parse(input);

            var isMatch = entry.IsMatch(null, 1234, "test2", "test3");

            Assert.True(isMatch);
        }
    }
}
