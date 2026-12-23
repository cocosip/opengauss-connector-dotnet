using System.Collections.Generic;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;

namespace OpenGaussConnector.Tests.Types
{

    public abstract class LTreeTests : TypeHandlerTestBase<string>
    , IAsyncLifetime
    {
        public LTreeTests(MultiplexingMode multiplexingMode, bool useTypeName) : base(
            multiplexingMode,
            useTypeName ? null : OpenGaussDbType.LTree,
            useTypeName ? "ltree" : null)
        { }

        public static IEnumerable<object[]> TestCases() => new[]
        {
            new object[] { "'Top.Science.Astronomy'::ltree", "Top.Science.Astronomy" }
        };

        [SkippableTheory]
        [MemberData(nameof(TestCases))]
        public Task Read(string query, string expected) => ReadCore(query, expected);

        [SkippableTheory]
        [MemberData(nameof(TestCases))]
        public Task Write(string query, string expected) => WriteCore(query, expected);

        public async Task SetUp()
        {
            using var conn = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(conn, "13.0");
            await TestUtil.EnsureExtensionAsync(conn, "ltree");
        }

        public async Task InitializeAsync()
        {
            await SetUp();
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }
    }
    public class LTreeTests_Case0 : LTreeTests
    {
        public LTreeTests_Case0() : base(MultiplexingMode.NonMultiplexing, false) { }
    }

    public class LTreeTests_Case1 : LTreeTests
    {
        public LTreeTests_Case1() : base(MultiplexingMode.NonMultiplexing, true) { }
    }

    public class LTreeTests_Case2 : LTreeTests
    {
        public LTreeTests_Case2() : base(MultiplexingMode.Multiplexing, false) { }
    }

    public class LTreeTests_Case3 : LTreeTests
    {
        public LTreeTests_Case3() : base(MultiplexingMode.Multiplexing, true) { }
    }

}
