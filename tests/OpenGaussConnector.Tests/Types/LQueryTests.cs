using System.Collections.Generic;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;

namespace OpenGaussConnector.Tests.Types
{

    public abstract class LQueryTests : TypeHandlerTestBase<string>
    , IAsyncLifetime
    {
        public LQueryTests(MultiplexingMode multiplexingMode, bool useTypeName) : base(
            multiplexingMode,
            useTypeName ? null : OpenGaussDbType.LQuery,
            useTypeName ? "lquery" : null)
        { }

        public static IEnumerable<object[]> TestCases() => new[]
        {
            new object[] { "'Top.Science.*'::lquery", "Top.Science.*" }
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
    public class LQueryTests_Case0 : LQueryTests
    {
        public LQueryTests_Case0() : base(MultiplexingMode.NonMultiplexing, false) { }
    }

    public class LQueryTests_Case1 : LQueryTests
    {
        public LQueryTests_Case1() : base(MultiplexingMode.NonMultiplexing, true) { }
    }

    public class LQueryTests_Case2 : LQueryTests
    {
        public LQueryTests_Case2() : base(MultiplexingMode.Multiplexing, false) { }
    }

    public class LQueryTests_Case3 : LQueryTests
    {
        public LQueryTests_Case3() : base(MultiplexingMode.Multiplexing, true) { }
    }

}
