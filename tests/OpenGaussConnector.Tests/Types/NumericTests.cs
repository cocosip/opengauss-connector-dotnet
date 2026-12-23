using System;
using System.Data;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class NumericTests : MultiplexingTestBase
    {
        public static readonly object[][] ReadWriteCases = new[]
        {
            new object[] { "0.0000000000000000000000000001::numeric", 0.0000000000000000000000000001M },
            new object[] { "0.000000000000000000000001::numeric", 0.000000000000000000000001M },
            new object[] { "0.00000000000000000001::numeric", 0.00000000000000000001M },
            new object[] { "0.0000000000000001::numeric", 0.0000000000000001M },
            new object[] { "0.000000000001::numeric", 0.000000000001M },
            new object[] { "0.00000001::numeric", 0.00000001M },
            new object[] { "0.0001::numeric", 0.0001M },
            new object[] { "1::numeric", 1M },
            new object[] { "10000::numeric", 10000M },
            new object[] { "100000000::numeric", 100000000M },
            new object[] { "1000000000000::numeric", 1000000000000M },
            new object[] { "10000000000000000::numeric", 10000000000000000M },
            new object[] { "100000000000000000000::numeric", 100000000000000000000M },
            new object[] { "1000000000000000000000000::numeric", 1000000000000000000000000M },
            new object[] { "10000000000000000000000000000::numeric", 10000000000000000000000000000M },

            new object[] { "1E-28::numeric", 0.0000000000000000000000000001M },
            new object[] { "1E-24::numeric", 0.000000000000000000000001M },
            new object[] { "1E-20::numeric", 0.00000000000000000001M },
            new object[] { "1E-16::numeric", 0.0000000000000001M },
            new object[] { "1E-12::numeric", 0.000000000001M },
            new object[] { "1E-8::numeric", 0.00000001M },
            new object[] { "1E-4::numeric", 0.0001M },
            new object[] { "1E+0::numeric", 1M },
            new object[] { "1E+4::numeric", 10000M },
            new object[] { "1E+8::numeric", 100000000M },
            new object[] { "1E+12::numeric", 1000000000000M },
            new object[] { "1E+16::numeric", 10000000000000000M },
            new object[] { "1E+20::numeric", 100000000000000000000M },
            new object[] { "1E+24::numeric", 1000000000000000000000000M },
            new object[] { "1E+28::numeric", 10000000000000000000000000000M },

            new object[] { "11.222233334444555566667777888::numeric", 11.222233334444555566667777888M },
            new object[] { "111.22223333444455556666777788::numeric", 111.22223333444455556666777788M },
            new object[] { "1111.2222333344445555666677778::numeric", 1111.2222333344445555666677778M },

            new object[] { "+79228162514264337593543950335::numeric", +79228162514264337593543950335M },
            new object[] { "-79228162514264337593543950335::numeric", -79228162514264337593543950335M },

            // It is important to test rounding on both even and odd
            // numbers to make sure midpoint rounding is away from zero.
            new object[] { "1::numeric(10,2)", 1.00M },
            new object[] { "2::numeric(10,2)", 2.00M },

            new object[] { "1.2::numeric(10,1)", 1.2M },
            new object[] { "1.2::numeric(10,2)", 1.20M },
            new object[] { "1.2::numeric(10,3)", 1.200M },
            new object[] { "1.2::numeric(10,4)", 1.2000M },
            new object[] { "1.2::numeric(10,5)", 1.20000M },

            new object[] { "1.4::numeric(10,0)", 1M },
            new object[] { "1.5::numeric(10,0)", 2M },
            new object[] { "2.4::numeric(10,0)", 2M },
            new object[] { "2.5::numeric(10,0)", 3M },

            new object[] { "-1.4::numeric(10,0)", -1M },
            new object[] { "-1.5::numeric(10,0)", -2M },
            new object[] { "-2.4::numeric(10,0)", -2M },
            new object[] { "-2.5::numeric(10,0)", -3M },

            // Bug 2033
            new object[] { "0.0036882500000000000000000000", 0.0036882500000000000000000000M },

            new object[] { "936490726837837729197", 936490726837837729197M },
            new object[] { "9364907268378377291970000", 9364907268378377291970000M },
            new object[] { "3649072683783772919700000000", 3649072683783772919700000000M },
            new object[] { "1234567844445555.000000000", 1234567844445555.000000000M },
            new object[] { "11112222000000000000", 11112222000000000000M },
            new object[] { "0::numeric", 0M },
        };

        [SkippableTheory]
        [MemberData(nameof(ReadWriteCases))]
        public async Task Read_decimal(string query, decimal expected)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT " + query, conn);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(decimal.GetBits(expected), decimal.GetBits((decimal)(await cmd.ExecuteScalarAsync())!));
        }

        [SkippableTheory]
        [MemberData(nameof(ReadWriteCases))]
        public async Task Write_decimal(string query, decimal expected)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p, @p = " + query, conn);
            cmd.Parameters.AddWithValue("p", expected);
            using var rdr = await cmd.ExecuteReaderAsync();
            rdr.Read();
            Assert.Equal(decimal.GetBits(expected), decimal.GetBits(rdr.GetFieldValue<decimal>(0)));
            Assert.True(rdr.GetFieldValue<bool>(1));
        }

        [SkippableFact]
        public async Task Mapping()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Numeric) { Value = 8M });
            cmd.Parameters.Add(new OpenGaussParameter("p2", DbType.Decimal) { Value = 8M });
            cmd.Parameters.Add(new OpenGaussParameter("p3", DbType.VarNumeric) { Value = 8M });
            cmd.Parameters.Add(new OpenGaussParameter("p4", 8M));

            using var rdr = await cmd.ExecuteReaderAsync();
            rdr.Read();
            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(decimal), rdr.GetFieldType(i));
                Assert.Equal("numeric", rdr.GetDataTypeName(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8M, rdr.GetValue(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8M, rdr.GetProviderSpecificValue(i));
                Assert.Equal(8M, rdr.GetFieldValue<decimal>(i));
                Assert.Equal(8, rdr.GetFieldValue<byte>(i));
                Assert.Equal(8, rdr.GetFieldValue<short>(i));
                Assert.Equal(8, rdr.GetFieldValue<int>(i));
                Assert.Equal(8, rdr.GetFieldValue<long>(i));
                Assert.Equal(8.0f, rdr.GetFieldValue<float>(i));
                Assert.Equal(8.0d, rdr.GetFieldValue<double>(i));
            }
        }

        [SkippableFact(Timeout = 5000)]
        public async Task Read_overflow_is_safe()
        {
            using var conn = await OpenConnectionAsync();
            //This 29-digit number causes OverflowException. Here it is important to have unread column after failing one to leave it ReaderState.InResult
            using var cmd = new OpenGaussCommand(@"SELECT (0.20285714285714285714285714285)::numeric, generate_series FROM generate_series(1, 2)", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            var i = 1;

            while (reader.Read())
            {
                {
                    var __ex = Assert.Throws<OverflowException>(() => reader.GetDecimal(0));
                    Assert.Equal("Numeric value does not fit in a System.Decimal", __ex.Message);
                }

                var intValue = reader.GetInt32(1);

                Assert.Equal(i++, intValue);
                Assert.Equal(ConnectionState.Open | ConnectionState.Fetching, conn.FullState);
                Assert.Equal(ConnectionState.Open, conn.State);
                Assert.Equal(ReaderState.InResult, reader.State);
            }
        }

        [SkippableTheory]
        [MemberData(nameof(ReadWriteCases))]
        public async Task Read_BigInteger(string query, decimal expected)
        {
            if (decimal.Floor(expected) == expected)
            {
                var bigInt = new BigInteger(expected);
                using var conn = await OpenConnectionAsync();
                using var cmd = new OpenGaussCommand("SELECT " + query, conn);
                using var rdr = await cmd.ExecuteReaderAsync();
                await rdr.ReadAsync();
                Assert.Equal(bigInt, rdr.GetFieldValue<BigInteger>(0));
            }
        }

        [SkippableTheory]
        [MemberData(nameof(ReadWriteCases))]
        public async Task Write_BigInteger(string query, decimal expected)
        {
            if (decimal.Floor(expected) == expected)
            {
                var bigInt = new BigInteger(expected);
                using var conn = await OpenConnectionAsync();
                using var cmd = new OpenGaussCommand("SELECT @p, @p = " + query, conn);
                cmd.Parameters.AddWithValue("p", bigInt);
                using var rdr = await cmd.ExecuteReaderAsync();
                await rdr.ReadAsync();
                Assert.Equal(bigInt, rdr.GetFieldValue<BigInteger>(0));
                Assert.True(rdr.GetFieldValue<bool>(1));
            }
        }

        [SkippableFact]
        public async Task BigInteger_large()
        {
            var num = BigInteger.Parse(string.Join("", Enumerable.Range(0, 17).Select(i => ((i + 1) % 10).ToString())));
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT '0.1'::numeric, @p", conn);
            cmd.Parameters.AddWithValue("p", num);
            using var rdr = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            await rdr.ReadAsync();
            Assert.Throws<InvalidCastException>(() => rdr.GetFieldValue<BigInteger>(0));
            Assert.Equal(num, rdr.GetFieldValue<BigInteger>(1));
        }

        public NumericTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class NumericTests_Case0 : NumericTests
    {
        public NumericTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class NumericTests_Case1 : NumericTests
    {
        public NumericTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
