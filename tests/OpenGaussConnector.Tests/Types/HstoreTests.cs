using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class HstoreTests : MultiplexingTestBase
    , IAsyncLifetime
    {
        [SkippableFact]
        public async Task Basic()
        {
            using var conn = await OpenConnectionAsync();

            var expected = new Dictionary<string, string> {
                {"a", "3"},
                {"b", null!},
                {"cd", "hello"}
            };

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Hstore, expected);
            cmd.Parameters.AddWithValue("p2", expected);

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(Dictionary<string, string>), reader.GetFieldType(i));
                Assert.Equal(expected, reader.GetFieldValue<Dictionary<string, string>>(i));
                Assert.Equal(expected, reader.GetFieldValue<IDictionary<string, string>>(i));
            }
        }

        [SkippableFact]
        public async Task Empty()
        {
            using var conn = await OpenConnectionAsync();

            var expected = new Dictionary<string, string>();

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Hstore, expected);
            cmd.Parameters.AddWithValue("p2", expected);

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(Dictionary<string, string>), reader.GetFieldType(i));
                Assert.Equal(expected, reader.GetFieldValue<Dictionary<string, string>>(i));
                Assert.Equal(expected, reader.GetFieldValue<IDictionary<string, string>>(i));
            }
        }

        [SkippableFact]
        public async Task ImmutableDictionary()
        {
            using var conn = await OpenConnectionAsync();

            var builder = ImmutableDictionary<string, string?>.Empty;
            builder.Add("a", "3");
            builder.Add("b", null);
            builder.Add("cd", "hello");
            var expected = builder.ToImmutableDictionary();

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Hstore, expected);
            cmd.Parameters.AddWithValue("p2", expected);

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(Dictionary<string, string>), reader.GetFieldType(i));
                Assert.Equal(expected, reader.GetFieldValue<ImmutableDictionary<string, string?>>(i));
                Assert.Equal(expected, reader.GetFieldValue<ImmutableDictionary<string, string?>>(i));
            }
        }

        public async Task SetUp()
        {
            using var conn = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(conn, "9.1", "Hstore introduced in PostgreSQL 9.1");
            await TestUtil.EnsureExtensionAsync(conn, "hstore", "9.1");
        }

        public HstoreTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }

        public async Task InitializeAsync()
        {
            await SetUp();
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }
    }
    public class HstoreTests_Case0 : HstoreTests
    {
        public HstoreTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class HstoreTests_Case1 : HstoreTests
    {
        public HstoreTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
