using System;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class FullTextSearchTests : MultiplexingTestBase
    {
        public FullTextSearchTests(MultiplexingMode multiplexingMode)
            : base(multiplexingMode) { }

        [SkippableFact]
        public async Task TsVector()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = conn.CreateCommand();
            var inputVec = OpenGaussTsVector.Parse(" a:12345C  a:24D a:25B b c d 1 2 a:25A,26B,27,28");

            cmd.CommandText = "Select :p";
            cmd.Parameters.AddWithValue("p", inputVec);
            var outputVec = await cmd.ExecuteScalarAsync();
            Assert.Equal(inputVec.ToString(), outputVec!.ToString());
        }
    }
    public class FullTextSearchTests_Case0 : FullTextSearchTests
    {
        public FullTextSearchTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class FullTextSearchTests_Case1 : FullTextSearchTests
    {
        public FullTextSearchTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
