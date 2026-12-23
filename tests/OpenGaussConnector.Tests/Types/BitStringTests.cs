using System;
using System.Collections;
using System.Collections.Specialized;
using System.Data;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    /// <summary>
    /// Tests on the PostgreSQL BitString type
    /// </summary>
    /// <remarks>
    /// https://www.postgresql.org/docs/current/static/datatype-bit.html
    /// </remarks>
    public abstract class BitStringTests : MultiplexingTestBase
    {
        [SkippableTheory]
        [InlineData("1011011000101111010110101101011011")]
        [InlineData(// 34 bits
        "10110110")]
        [InlineData("")]
        public async Task Roundtrip_BitArray(string bits)
        {
            var expected = new BitArray(bits.Length);
            for (var i = 0; i < bits.Length; i++)
                expected[i] = bits[i] == '1';

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Varbit);
            var p2 = new OpenGaussParameter("p2", OpenGaussDbType.Bit);
            var p3 = new OpenGaussParameter("p3", OpenGaussDbType.Varbit) { Value = bits };
            var p4 = new OpenGaussParameter { ParameterName = "p4", Value = expected };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            cmd.Parameters.Add(p4);
            p1.Value = p2.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(expected, reader.GetFieldValue<BitArray>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<bool>(i));
                }

            }
        }

        [SkippableFact]
        public async Task Long()
        {
            using var conn = await OpenConnectionAsync();
            var bitLen = (conn.Settings.WriteBufferSize + 10) * 8;
            var chars = new char[bitLen];
            for (var i = 0; i < bitLen; i++)
                chars[i] = i % 2 == 0 ? '0' : '1';
            await Roundtrip_BitArray(new string(chars));
        }

        [SkippableTheory]
        [InlineData(15)]
        [InlineData(0)]
        public async Task Roundtrip_BitVector32(int bits)
        {
            var expected = new BitVector32(bits);

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", expected);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(expected, reader.GetFieldValue<BitVector32>(0));
        }

        [SkippableFact]
        public async Task BitVector32_too_long()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand($"SELECT B'{new string('0', 34)}'", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<BitVector32>(0));
                }

            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Single_bit()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p::BIT(1), B'01'::BIT(2)", conn);
            const bool expected = true;
            var p = new OpenGaussParameter("p", OpenGaussDbType.Bit);
            // Type inference? But bool is mapped to PG bool
            cmd.Parameters.Add(p);
            p.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            Assert.True(reader.GetBoolean(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(true, reader.GetValue(0));
            Assert.True(reader.GetFieldValue<bool>(0));
            Assert.Equal(typeof(bool), reader.GetFieldType(0));
        }

        [SkippableFact]
        public async Task Bitstring_with_multiple_bits_as_bool_throws()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand("SELECT B'01'::BIT(2)", conn))
            using (var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess))
            {
                reader.Read();
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader.GetBoolean(0));
                }


            }
            // Connection should still be OK
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Array()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var expected = new[] { new BitArray(new[] { true, false, true }), new BitArray(new[] { false }) };
            var p = new OpenGaussParameter("p", OpenGaussDbType.Array | OpenGaussDbType.Varbit) { Value = expected };
            cmd.Parameters.Add(p);
            p.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
            Assert.Equal(expected, reader.GetFieldValue<BitArray[]>(0));
            Assert.Equal(typeof(Array), reader.GetFieldType(0));
        }

        [SkippableFact]
        public async Task Array_of_single_bits()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p::BIT(1)[]", conn);
            var expected = new[] { true, false };
            var p = new OpenGaussParameter("p", OpenGaussDbType.Array | OpenGaussDbType.Bit) { Value = expected };
            cmd.Parameters.Add(p);
            p.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            var x = reader.GetValue(0);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
            Assert.Equal(expected, reader.GetFieldValue<bool[]>(0));
            Assert.Equal(typeof(Array), reader.GetFieldType(0));
        }

        [SkippableFact]
        public async Task Validation()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1::BIT VARYING", conn);
            var p = new OpenGaussParameter("p1", OpenGaussDbType.Bit);
            cmd.Parameters.Add(p);
            p.Value = "001q0";
            {
                var __ex = Assert.ThrowsAsync<FormatException>(async () => await cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }


            // Make sure the connection state is OK
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await conn.ExecuteScalarAsync("SELECT 8"));
        }

        [SkippableFact(Timeout = 3000)]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2766")]
        public async Task Sequential_read_of_oversized_bit_array()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1::bit(100000)", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);

            reader.Read();

            var actual = reader.GetFieldValue<BitArray>(0);
            Assert.Equal(100000, actual.Length);
        }

        // Older tests from here

        // TODO: Bring this test back
#if FIX
                [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Bitstring(bool prepareCommand)
        {
            using (var cmd = Conn.CreateCommand())
            {
                cmd.CommandText = "Select :bs1 as output, :bs2, :bs3, :bs4, :bs5, array [1::bit, 0::bit], array [bit '10', bit '01'], :ba1, :ba2, :ba3";
                var output = new OpenGaussParameter() { ParameterName = "output", Direction = ParameterDirection.Output };
                cmd.Parameters.Add(output);
                cmd.Parameters.Add(new OpenGaussParameter("bs1", OpenGaussDbType.Bit) { Value = new BitString("1011") });
                cmd.Parameters.Add(new OpenGaussParameter("bs2", OpenGaussDbType.Bit, 1) { Value = true });
                cmd.Parameters.Add(new OpenGaussParameter("bs3", OpenGaussDbType.Bit, 1) { Value = false });
                cmd.Parameters.Add(new OpenGaussParameter("bs4", OpenGaussDbType.Bit, 2) { Value = new BitString("01") });
                cmd.Parameters.Add(new OpenGaussParameter("bs5", OpenGaussDbType.Varbit) { Value = new BitString("01") });
                cmd.Parameters.Add(new OpenGaussParameter("ba1", OpenGaussDbType.Varbit | OpenGaussDbType.Array) { Value = new BitString[] { new BitString("10"), new BitString("01") } });
                cmd.Parameters.Add(new OpenGaussParameter("ba2", OpenGaussDbType.Bit | OpenGaussDbType.Array, 1) { Value = new bool[] { true, false } });
                cmd.Parameters.Add(new OpenGaussParameter("ba3", OpenGaussDbType.Bit | OpenGaussDbType.Array, 1) { Value = new BitString[] { new BitString("1"), new BitString("0") } });
                if (prepareCommand)
                    cmd.Prepare();
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.True(new BitString("1011") == (BitString)output.Value);
                    Assert.True(new BitString("1011") == (BitString)reader.GetValue(0));
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(true, reader.GetValue(1));
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(false, reader.GetValue(2));
                    Assert.True(new BitString("01") == (BitString)reader.GetValue(3));
                    Assert.True(new BitString("01") == (BitString)reader.GetValue(4));
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(true, ((bool[])reader.GetValue(5))[0]);
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(false, ((bool[])reader.GetValue(5))[1]);
                    for (int i = 6; i <= 7; i++)
                    {
                        OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new BitString("10"), ((BitString[])reader.GetValue(i))[0]);
                        OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new BitString("01"), ((BitString[])reader.GetValue(i))[1]);
                    }
                    for (int i = 8; i <= 9; i++)
                    {
                        OpenGaussConnector.Tests.TestUtil.AssertValueEqual(true, ((bool[])reader.GetValue(i))[0]);
                        OpenGaussConnector.Tests.TestUtil.AssertValueEqual(false, ((bool[])reader.GetValue(i))[1]);
                    }
                }
            }
        }
#endif

        public BitStringTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class BitStringTests_Case0 : BitStringTests
    {
        public BitStringTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class BitStringTests_Case1 : BitStringTests
    {
        public BitStringTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
