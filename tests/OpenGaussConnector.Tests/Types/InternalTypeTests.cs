using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class InternalTypeTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Read_internal_char()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT typdelim FROM pg_type WHERE typname='int4'", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(',', reader.GetChar(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(',', reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(',', reader.GetProviderSpecificValue(0));
            Assert.Equal(typeof(char), reader.GetFieldType(0));
        }

        [SkippableTheory]
        [InlineData(OpenGaussDbType.Oid)]
        [InlineData(OpenGaussDbType.Regtype)]
        [InlineData(OpenGaussDbType.Regconfig)]
        public async Task Internal_uint_types(OpenGaussDbType opengaussDbType)
        {
            var postgresType = opengaussDbType.ToString().ToLowerInvariant();
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT @max, 4294967295::{postgresType}, @eight, 8::{postgresType}", conn);
            cmd.Parameters.AddWithValue("max", opengaussDbType, uint.MaxValue);
            cmd.Parameters.AddWithValue("eight", opengaussDbType, 8u);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < reader.FieldCount; i++)
                Assert.Equal(typeof(uint), reader.GetFieldType(i));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(uint.MaxValue, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(uint.MaxValue, reader.GetValue(1));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8u, reader.GetValue(2));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8u, reader.GetValue(3));
        }

        [SkippableFact]
        public async Task Tid()
        {
            var expected = new OpenGaussTid(3, 5);
            using var conn = await OpenConnectionAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT '(1234,40000)'::tid, @p::tid";
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.Tid, expected);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal((uint)1234u, reader.GetFieldValue<OpenGaussTid>(0).BlockNumber);
            Assert.Equal(40000u, reader.GetFieldValue<OpenGaussTid>(0).OffsetNumber);
            Assert.Equal(expected.BlockNumber, reader.GetFieldValue<OpenGaussTid>(1).BlockNumber);
            Assert.Equal(expected.OffsetNumber, reader.GetFieldValue<OpenGaussTid>(1).OffsetNumber);
        }

        #region OpenGaussLogSequenceNumber / PgLsn

        public static readonly object[][] EqualsObjectCases = {
            new object[] { new OpenGaussLogSequenceNumber(1ul), null!, false },
            new object[] { new OpenGaussLogSequenceNumber(1ul), new object(), false },
            new object[] { new OpenGaussLogSequenceNumber(1ul), 1ul, false }, // no implicit cast
            new object[] { new OpenGaussLogSequenceNumber(1ul), "0/0", false }, // no implicit cast/parsing
            new object[] { new OpenGaussLogSequenceNumber(1ul), new OpenGaussLogSequenceNumber(1ul), true },
        };

        [SkippableTheory]
        [MemberData(nameof(EqualsObjectCases))]
        public void OpenGaussLogSequenceNumber_equals(OpenGaussLogSequenceNumber lsn, object? obj, bool expected)
    => Assert.Equal(expected, lsn.Equals(obj));


        // [Test]
        public async Task OpenGaussLogSequenceNumber()
        {
            var expected1 = new OpenGaussLogSequenceNumber(42949672971ul);
            Assert.Equal(expected1, OpenGaussConnector.Types.OpenGaussLogSequenceNumber.Parse("A/B"));
            await using var conn = await OpenConnectionAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 'A/B'::pg_lsn, @p::pg_lsn";
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.PgLsn, expected1);
            await using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            var result1 = reader.GetFieldValue<OpenGaussLogSequenceNumber>(0);
            var result2 = reader.GetFieldValue<OpenGaussLogSequenceNumber>(1);
            Assert.Equal(expected1, result1);
            Assert.Equal(42949672971ul, (ulong)result1);
            Assert.Equal("A/B", result1.ToString());
            Assert.Equal(expected1, result2);
            Assert.Equal(42949672971ul, (ulong)result2);
            Assert.Equal("A/B", result2.ToString());
        }

        #endregion OpenGaussLogSequenceNumber / PgLsn

        public InternalTypeTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class InternalTypeTests_Case0 : InternalTypeTests
    {
        public InternalTypeTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class InternalTypeTests_Case1 : InternalTypeTests
    {
        public InternalTypeTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
