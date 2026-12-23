using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    /// <summary>
    /// Tests on the PostgreSQL bytea type
    /// </summary>
    /// <summary>
    /// https://www.postgresql.org/docs/current/static/datatype-binary.html
    /// </summary>
    public abstract class ByteaTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Roundtrip()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            byte[] expected = { 1, 2, 3, 4, 5 };
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Bytea);
            var p2 = new OpenGaussParameter("p2", DbType.Binary);
            var p3 = new OpenGaussParameter { ParameterName = "p3", Value = expected };
            Assert.Equal(OpenGaussDbType.Bytea, p3.OpenGaussDbType);
            Assert.Equal(DbType.Binary, p3.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            p1.Value = p2.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(byte[]), reader.GetFieldType(i));
                Assert.Equal(expected, reader.GetFieldValue<byte[]>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
            }
        }

        [SkippableFact]
        public async Task Roundtrip_large()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p::BYTEA", conn);
            var expected = new byte[conn.Settings.WriteBufferSize + 100];
            for (var i = 0; i < expected.Length; i++)
                expected[i] = 8;
            cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType.Bytea) { Value = expected });
            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(typeof(byte[]), reader.GetFieldType(0));
            Assert.Equal(expected, reader.GetFieldValue<byte[]>(0));
        }

        [SkippableTheory]
        [InlineData(CommandBehavior.Default)]
        [InlineData(CommandBehavior.SequentialAccess)]
        public async Task Read(CommandBehavior behavior)
        {
            using var conn = await OpenConnectionAsync();
            await using (await CreateTempTable(conn, "bytes BYTEA", out var table))
            {
                // TODO: This is too small to actually test any interesting sequential behavior
                byte[] expected = { 1, 2, 3, 4, 5 };
                await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (bytes) VALUES ({EncodeByteaHex(expected)})");

                string queryText = $"SELECT bytes, 'foo', bytes, bytes, bytes FROM {table}";
                using (var cmd = new OpenGaussCommand(queryText, conn))
                using (var reader = await cmd.ExecuteReaderAsync(behavior))
                {
                    reader.Read();

                    var actual = reader.GetFieldValue<byte[]>(0);
                    Assert.Equal(expected, actual);

                    if (behavior.IsSequential())
                    {
                        var __ex = Assert.Throws<InvalidOperationException>(() => reader[0]);
                    }

                    else
                        Assert.Equal(expected, reader.GetFieldValue<byte[]>(0));

                    Assert.Equal("foo", reader.GetString(1));

                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader[2]);
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(3));
                    Assert.Equal(expected, reader.GetFieldValue<byte[]>(4));
                }
            }
        }

        [SkippableFact]
        public async Task Empty_roundtrip()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT :val::BYTEA", conn);
            var expected = new byte[0];
            cmd.Parameters.Add("val", OpenGaussDbType.Bytea);
            cmd.Parameters["val"].Value = expected;
            var result = (byte[]?)await cmd.ExecuteScalarAsync();
            Assert.Equal(expected, result);
        }

        [SkippableFact]
        public async Task Truncate()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            byte[] data = { 1, 2, 3, 4, 5, 6 };
            var p = new OpenGaussParameter("p", data) { Size = 4 };
            cmd.Parameters.Add(p);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new byte[] { 1, 2, 3, 4 }, await cmd.ExecuteScalarAsync());

            // OpenGaussParameter.Size needs to persist when value is changed
            byte[] data2 = { 11, 12, 13, 14, 15, 16 };
            p.Value = data2;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new byte[] { 11, 12, 13, 14 }, await cmd.ExecuteScalarAsync());

            // OpenGaussParameter.Size larger than the value size should mean the value size, as well as 0 and -1
            p.Size = data2.Length + 10;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data2, await cmd.ExecuteScalarAsync());
            p.Size = 0;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data2, await cmd.ExecuteScalarAsync());
            p.Size = -1;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data2, await cmd.ExecuteScalarAsync());

            {
                var __ex = Assert.Throws<ArgumentException>(() => p.Size = -2);
            }

        }

        [SkippableFact]
        public async Task Bytea_over_array_of_bytes()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", new byte[3]);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal("bytea", reader.GetDataTypeName(0));
        }

        [SkippableFact]
        public async Task Array_of_bytea()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT :p1", conn);
            var bytes = new byte[] { 1, 2, 3, 4, 5, 34, 39, 48, 49, 50, 51, 52, 92, 127, 128, 255, 254, 253, 252, 251 };
            var inVal = new[] { bytes, bytes };
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Bytea | OpenGaussDbType.Array, inVal);
            var retVal = (byte[][]?)await cmd.ExecuteScalarAsync();
            Assert.Equal(inVal.Length, retVal!.Length);
            Assert.Equal(inVal[0], retVal[0]);
            Assert.Equal(inVal[1], retVal[1]);
        }

#if !NETSTANDARD2_0
        [SkippableFact]
        public async Task Memory()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var bytes = new byte[] { 1, 2, 3 };
            cmd.Parameters.AddWithValue("p1", new ReadOnlyMemory<byte>(bytes));
            cmd.Parameters.AddWithValue("p2", new Memory<byte>(bytes));
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(bytes, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(bytes, reader[1]);
            {
                var __ex = Assert.Throws<NotSupportedException>(() => reader.GetFieldValue<ReadOnlyMemory<byte>>(0));
            }

            {
                var __ex = Assert.Throws<NotSupportedException>(() => reader.GetFieldValue<Memory<byte>>(0));
            }

        }
#endif

        // Older tests from here

        [SkippableFact]
        public async Task Insert1()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @bytes", conn);
            byte[] toStore = { 0, 1, 255, 254 };
            cmd.Parameters.AddWithValue("@bytes", toStore);
            var result = (byte[]?)await cmd.ExecuteScalarAsync();
            Assert.Equal(toStore, result!);
        }

        [SkippableFact]
        public async Task ArraySegment()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand("select :bytearr", conn))
            {
                var arr = new byte[20000];
                for (var i = 0; i < arr.Length; i++)
                {
                    arr[i] = (byte)(i & 0xff);
                }

                // Big value, should go through "direct buffer"
                var segment = new ArraySegment<byte>(arr, 17, 18000);
                cmd.Parameters.Add(new OpenGaussParameter("bytearr", DbType.Binary) { Value = segment });
                var returned = (byte[]?)await cmd.ExecuteScalarAsync();
                Assert.True(segment.SequenceEqual(returned!));

                cmd.Parameters[0].Size = 17000;
                returned = (byte[]?)await cmd.ExecuteScalarAsync();
                Assert.True(returned!.SequenceEqual(new ArraySegment<byte>(segment.Array!, segment.Offset, 17000)));

                // Small value, should be written normally through the OpenGaussBuffer
                segment = new ArraySegment<byte>(arr, 6, 10);
                cmd.Parameters[0].Value = segment;
                returned = (byte[]?)await cmd.ExecuteScalarAsync();
                Assert.True(segment.SequenceEqual(returned!));

                cmd.Parameters[0].Size = 2;
                returned = (byte[]?)await cmd.ExecuteScalarAsync();
                Assert.True(returned!.SequenceEqual(new ArraySegment<byte>(segment.Array!, segment.Offset, 2)));
            }

            using (var cmd = new OpenGaussCommand("select :bytearr", conn))
            {
                var segment = new ArraySegment<byte>(new byte[] { 1, 2, 3 }, 1, 2);
                cmd.Parameters.AddWithValue("bytearr", segment);
                Assert.True(segment.SequenceEqual((byte[])(await cmd.ExecuteScalarAsync())!));
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/654")]
        public async Task Write_does_not_fit_initially_but_fits_later()
        {
            using var conn = await OpenConnectionAsync();
            await using (await CreateTempTable(conn, "field BYTEA", out var table))
            {
                var bytea = new byte[8180];
                for (var i = 0; i < bytea.Length; i++)
                {
                    bytea[i] = (byte)(i % 256);
                }

                using (var cmd = new OpenGaussCommand($"INSERT INTO {table} (field) VALUES (@p)", conn))
                {
                    cmd.Parameters.AddWithValue("@p", bytea);
                    await cmd.ExecuteNonQueryAsync();
                }
            }
        }

        public ByteaTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class ByteaTests_Case0 : ByteaTests
    {
        public ByteaTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class ByteaTests_Case1 : ByteaTests
    {
        public ByteaTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
