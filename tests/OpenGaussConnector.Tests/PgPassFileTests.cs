using System.Threading.Tasks;
using System.IO;
using System.Linq;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class PgPassFileTests
     : IAsyncLifetime
    {
        [SkippableFact]
        public void Should_parse_all_entries()
        {
            var file = new PgPassFile(_pgpassFile);
            var entries = file.Entries.ToList();
            Assert.Equal(3, entries.Count);
        }

        [SkippableFact]
        public void Should_find_first_entry_when_multiple_match()
        {
            var file = new PgPassFile(_pgpassFile);
            var entry = file.GetFirstMatchingEntry("testhost")!;
            Assert.Equal("testpass", entry.Password);
        }

        [SkippableFact]
        public void Should_find_default_for_no_matches()
        {
            var file = new PgPassFile(_pgpassFile);
            var entry = file.GetFirstMatchingEntry("notarealhost")!;
            Assert.Equal("defaultpass", entry.Password);
        }

        readonly string _pgpassFile = Path.GetTempFileName();

        public void CreateTestFile()
        {
            // set up pgpass file with fake content that can be used for this test
            const string content = @"testhost:1234:testdatabase:testuser:testpass
testhost:*:*:*:testdefaultpass
# helpful comment goes here
*:*:*:*:defaultpass";

            File.WriteAllText(_pgpassFile, content);
        }

        public void DeleteTestFile()
        {
            if (File.Exists(_pgpassFile))
                File.Delete(_pgpassFile);
        }

        public Task InitializeAsync()
        {
            CreateTestFile();
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            DeleteTestFile();
            return Task.CompletedTask;
        }
    }
}
