using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    /// <summary>
    /// Tests on PostgreSQL numeric types
    /// </summary>
    /// <summary>
    /// https://www.postgresql.org/docs/current/static/datatype-numeric.html
    /// </summary>
    public abstract class NumericTypeTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Int16()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4, @p5", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Smallint);
            var p2 = new OpenGaussParameter("p2", DbType.Int16);
            var p3 = new OpenGaussParameter("p3", DbType.Byte);
            var p4 = new OpenGaussParameter { ParameterName = "p4", Value = (short)8 };
            var p5 = new OpenGaussParameter { ParameterName = "p5", Value = (byte)8 };
            Assert.Equal(OpenGaussDbType.Smallint, p4.OpenGaussDbType);
            Assert.Equal(DbType.Int16, p4.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            cmd.Parameters.Add(p4);
            cmd.Parameters.Add(p5);
            p1.Value = p2.Value = p3.Value = (long)8;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(8, reader.GetInt16(i));
                Assert.Equal(8, reader.GetInt32(i));
                Assert.Equal(8, reader.GetInt64(i));
                Assert.Equal(8, reader.GetByte(i));
                Assert.Equal(8.0f, reader.GetFloat(i));
                Assert.Equal(8.0d, reader.GetDouble(i));
                Assert.Equal(8.0m, reader.GetDecimal(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader.GetValue(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader.GetProviderSpecificValue(i));
                Assert.Equal(typeof(short), reader.GetFieldType(i));
                Assert.Equal("smallint", reader.GetDataTypeName(i));
            }
        }

        [SkippableFact]
        public async Task Int32()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Integer);
            var p2 = new OpenGaussParameter("p2", DbType.Int32);
            var p3 = new OpenGaussParameter { ParameterName = "p3", Value = 8 };
            Assert.Equal(OpenGaussDbType.Integer, p3.OpenGaussDbType);
            Assert.Equal(DbType.Int32, p3.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            p1.Value = p2.Value = (long)8;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(8, reader.GetInt32(i));
                Assert.Equal(8, reader.GetInt64(i));
                Assert.Equal(8, reader.GetInt16(i));
                Assert.Equal(8, reader.GetByte(i));
                Assert.Equal(8.0f, reader.GetFloat(i));
                Assert.Equal(8.0d, reader.GetDouble(i));
                Assert.Equal(8.0m, reader.GetDecimal(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader.GetValue(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader.GetProviderSpecificValue(i));
                Assert.Equal(typeof(int), reader.GetFieldType(i));
                Assert.Equal("integer", reader.GetDataTypeName(i));
            }
        }

        [SkippableTheory]
        [InlineData(OpenGaussDbType.Oid)]
        [InlineData(OpenGaussDbType.Cid)]
        public async Task UInt32(OpenGaussDbType opengaussDbType)
        {
            var expected = 8u;
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p", opengaussDbType) { Value = expected });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetProviderSpecificValue(0));
            Assert.Equal(typeof(uint), reader.GetFieldType(0));
        }

        //[Test]
        //[TestCase(OpenGaussDbType.Xid8, TestName="XID8")]
        public async Task UInt64(OpenGaussDbType opengaussDbType)
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "13.0", "The xid8 type was introduced in PostgreSQL 13");

            var expected = 8ul;
            await using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p", opengaussDbType) { Value = expected });
            await using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetProviderSpecificValue(0));
            Assert.Equal(typeof(ulong), reader.GetFieldType(0));
        }

        [SkippableFact]
        public async Task Int64()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Bigint);
            var p2 = new OpenGaussParameter("p2", DbType.Int64);
            var p3 = new OpenGaussParameter { ParameterName = "p3", Value = (long)8 };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            p1.Value = p2.Value = (short)8;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(8, reader.GetInt64(i));
                Assert.Equal(8, reader.GetInt16(i));
                Assert.Equal(8, reader.GetInt32(i));
                Assert.Equal(8, reader.GetByte(i));
                Assert.Equal(8.0f, reader.GetFloat(i));
                Assert.Equal(8.0d, reader.GetDouble(i));
                Assert.Equal(8.0m, reader.GetDecimal(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader.GetValue(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader.GetProviderSpecificValue(i));
                Assert.Equal(typeof(long), reader.GetFieldType(i));
                Assert.Equal("bigint", reader.GetDataTypeName(i));
            }
        }

        [SkippableFact]
        public async Task Double()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            const double expected = 4.123456789012345;
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Double);
            var p2 = new OpenGaussParameter("p2", DbType.Double);
            var p3 = new OpenGaussParameter { ParameterName = "p3", Value = expected };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            p1.Value = p2.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(expected, reader.GetDouble(i), 10E-07);
                Assert.Equal(typeof(double), reader.GetFieldType(i));
            }
        }

        [SkippableTheory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public async Task Double_special_values(double value)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.Double, value);
            var actual = await cmd.ExecuteScalarAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, actual);
        }

        [SkippableFact]
        public async Task Float()
        {
            const float expected = .123456F;
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Real);
            var p2 = new OpenGaussParameter("p2", DbType.Single);
            var p3 = new OpenGaussParameter { ParameterName = "p3", Value = expected };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            p1.Value = p2.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(expected, reader.GetFloat(i), 10E-07);
                Assert.Equal(typeof(float), reader.GetFieldType(i));
            }
        }

        [SkippableTheory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public async Task Double_as_float(double value)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.Real, value);
            var actual = await cmd.ExecuteScalarAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, actual);
        }

        [SkippableTheory]
        [InlineData(OpenGaussDbType.Smallint, 1 + short.MaxValue)]
        [InlineData(OpenGaussDbType.Smallint, 1L + short.MaxValue)]
        [InlineData(OpenGaussDbType.Smallint, 1F + short.MaxValue)]
        [InlineData(OpenGaussDbType.Smallint, 1D + short.MaxValue)]
        [InlineData(OpenGaussDbType.Integer, 1L + int.MaxValue)]
        [InlineData(OpenGaussDbType.Integer, 1F + int.MaxValue)]
        [InlineData(OpenGaussDbType.Integer, 1D + int.MaxValue)]
        [InlineData(OpenGaussDbType.Bigint, 1F + long.MaxValue)]
        [InlineData(OpenGaussDbType.Bigint, 1D + long.MaxValue)]
        [InlineData(OpenGaussDbType.InternalChar, 1 + byte.MaxValue)]
        public async Task Write_overflow(OpenGaussDbType type, object value)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1", conn);

            var p1 = new OpenGaussParameter("p1", type)
            {
                Value = value
            };
            cmd.Parameters.Add(p1);
            Assert.ThrowsAsync<OverflowException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableTheory]
        [InlineData((byte)0, OpenGaussDbType.Smallint, 1D + byte.MaxValue)]
        [InlineData((sbyte)0, OpenGaussDbType.Smallint, 1D + sbyte.MaxValue)]
        [InlineData((byte)0, OpenGaussDbType.Integer, 1D + byte.MaxValue)]
        [InlineData((short)0, OpenGaussDbType.Integer, 1D + short.MaxValue)]
        [InlineData((byte)0, OpenGaussDbType.Bigint, 1D + byte.MaxValue)]
        [InlineData((short)0, OpenGaussDbType.Bigint, 1D + short.MaxValue)]
        [InlineData(0, OpenGaussDbType.Bigint, 1D + int.MaxValue)]
        public async Task Read_overflow<T>(T readingType, OpenGaussDbType type, double value)
        {
            _ = readingType;
            var typeString = GetTypeAsString(type);
            using (var conn = await OpenConnectionAsync())
            using (var cmd = new OpenGaussCommand($"SELECT {value}::{typeString}", conn))
            {
                Assert.ThrowsAsync<OverflowException>(async () =>
                {
                    using var reader = await cmd.ExecuteReaderAsync();
                    Assert.True(reader.Read());
                    reader.GetFieldValue<T>(0);
                }).GetAwaiter().GetResult();
            }

            string GetTypeAsString(OpenGaussDbType dbType)
                => dbType switch
                {
                    OpenGaussDbType.Smallint => "int2",
                    OpenGaussDbType.Integer => "int4",
                    OpenGaussDbType.Bigint => "int8",
                    _ => throw new NotSupportedException()
                };
        }

        // Older tests

        [SkippableFact]
        public async Task Double_without_prepared()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("select :field_float8", conn);
            command.Parameters.Add(new OpenGaussParameter(":field_float8", OpenGaussDbType.Double));
            var x = 1d / 7d;
            command.Parameters[0].Value = x;
            var valueReturned = await command.ExecuteScalarAsync();
            TestUtil.AssertUlpsEqual(x, (double)valueReturned!, 100);
        }

        [SkippableFact]
        public async Task Money()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "select '1'::MONEY, '12345'::MONEY / 100, '123456789012345'::MONEY / 100";
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1M, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(123.45M, reader.GetValue(1));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1234567890123.45M, reader.GetValue(2));
        }

        public NumericTypeTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class NumericTypeTests_Case0 : NumericTypeTests
    {
        public NumericTypeTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class NumericTypeTests_Case1 : NumericTypeTests
    {
        public NumericTypeTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
