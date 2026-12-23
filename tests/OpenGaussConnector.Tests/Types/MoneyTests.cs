using System;
using System.Data;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class MoneyTests : MultiplexingTestBase
    {
        public static readonly object[][] ReadWriteCases = new[]
        {
            new object[] { "1.22::money", 1.22M },
            new object[] { "1000.22::money", 1000.22M },
            new object[] { "1000000.22::money", 1000000.22M },
            new object[] { "1000000000.22::money", 1000000000.22M },
            new object[] { "1000000000000.22::money", 1000000000000.22M },
            new object[] { "1000000000000000.22::money", 1000000000000000.22M },

            new object[] { "(+92233720368547758.07::numeric)::money", +92233720368547758.07M },
            new object[] { "(-92233720368547758.08::numeric)::money", -92233720368547758.08M },
        };

        [SkippableTheory]
        [MemberData(nameof(ReadWriteCases))]
        public async Task Read(string query, decimal expected)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT " + query, conn);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(decimal.GetBits(expected), decimal.GetBits((decimal)(await cmd.ExecuteScalarAsync())!));
        }

        [SkippableTheory]
        [MemberData(nameof(ReadWriteCases))]
        public async Task Write(string query, decimal expected)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p, @p = " + query, conn);
            cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType.Money) { Value = expected });
            using var rdr = await cmd.ExecuteReaderAsync();
            rdr.Read();
            Assert.Equal(decimal.GetBits(expected), decimal.GetBits(rdr.GetFieldValue<decimal>(0)));
            Assert.True(rdr.GetFieldValue<bool>(1));
        }

        public static readonly object[][] WriteWithLargeScaleCases = new[]
        {
            new object[] { "0.004::money", 0.004M, 0.00M },
            new object[] { "0.005::money", 0.005M, 0.01M },
        };

        [SkippableTheory]
        [MemberData(nameof(WriteWithLargeScaleCases))]
        public async Task Write_with_large_scale(string query, decimal parameter, decimal expected)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p, @p = " + query, conn);
            cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType.Money) { Value = parameter });
            using var rdr = await cmd.ExecuteReaderAsync();
            rdr.Read();
            Assert.Equal(decimal.GetBits(expected), decimal.GetBits(rdr.GetFieldValue<decimal>(0)));
            Assert.True(rdr.GetFieldValue<bool>(1));
        }

        [SkippableFact]
        public async Task Mapping()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Money) { Value = 8M });
            cmd.Parameters.Add(new OpenGaussParameter("p2", DbType.Currency) { Value = 8M });

            using var rdr = await cmd.ExecuteReaderAsync();
            rdr.Read();
            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(decimal), rdr.GetFieldType(i));
                Assert.Equal("money", rdr.GetDataTypeName(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8M, rdr.GetValue(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8M, rdr.GetProviderSpecificValue(i));
                Assert.Equal(8M, rdr.GetFieldValue<decimal>(i));
                {
                    var __ex = Assert.ThrowsAny<InvalidCastException>(() => rdr.GetFieldValue<byte>(i));
                }

                {
                    var __ex = Assert.ThrowsAny<InvalidCastException>(() => rdr.GetFieldValue<short>(i));
                }

                {
                    var __ex = Assert.ThrowsAny<InvalidCastException>(() => rdr.GetFieldValue<int>(i));
                }

                {
                    var __ex = Assert.ThrowsAny<InvalidCastException>(() => rdr.GetFieldValue<long>(i));
                }

                {
                    var __ex = Assert.ThrowsAny<InvalidCastException>(() => rdr.GetFieldValue<float>(i));
                }

                {
                    var __ex = Assert.ThrowsAny<InvalidCastException>(() => rdr.GetFieldValue<double>(i));
                }

            }
        }

        public MoneyTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class MoneyTests_Case0 : MoneyTests
    {
        public MoneyTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class MoneyTests_Case1 : MoneyTests
    {
        public MoneyTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
