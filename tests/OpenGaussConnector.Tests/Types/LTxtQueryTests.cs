using System.Collections.Generic;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;

namespace OpenGaussConnector.Tests.Types
{

    public abstract class LTxtQueryTests : TypeHandlerTestBase<string>
    , IAsyncLifetime
    {
        public LTxtQueryTests(MultiplexingMode multiplexingMode, bool useTypeName) : base(
            multiplexingMode,
            useTypeName ? null : OpenGaussDbType.LTxtQuery,
            useTypeName ? "ltxtquery" : null)
        { }

        public static IEnumerable<object[]> TestCases() => new[]
        {
            new object[] { "'Science & Astronomy'::ltxtquery", "Science & Astronomy" }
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
    public class LTxtQueryTests_Case0 : LTxtQueryTests
    {
        public LTxtQueryTests_Case0() : base(MultiplexingMode.NonMultiplexing, false) { }
    }

    public class LTxtQueryTests_Case1 : LTxtQueryTests
    {
        public LTxtQueryTests_Case1() : base(MultiplexingMode.NonMultiplexing, true) { }
    }

    public class LTxtQueryTests_Case2 : LTxtQueryTests
    {
        public LTxtQueryTests_Case2() : base(MultiplexingMode.Multiplexing, false) { }
    }

    public class LTxtQueryTests_Case3 : LTxtQueryTests
    {
        public LTxtQueryTests_Case3() : base(MultiplexingMode.Multiplexing, true) { }
    }

}
