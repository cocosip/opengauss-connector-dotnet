using Xunit;
using OpenGaussConnector;
using System;
using System.Threading.Tasks;

namespace OpenGaussConnector.Tests
{
    public class NestedDataReaderTests : TestBase
    {
        [SkippableFact]
        public async Task Basic()
        {
            await using var conn = await OpenConnectionAsync();
            await using var command = new OpenGaussCommand(@"SELECT ARRAY[ROW(1, 2, 3), ROW(4, 5, 6)]
                                                    UNION ALL
                                                    SELECT ARRAY[ROW(7, 8, 9), ROW(10, 11, 12)]", conn);
            await using var reader = await command.ExecuteReaderAsync();
            for (var i = 0; i < 2; i++)
            {
                await reader.ReadAsync();
                using var nestedReader = reader.GetData(0);
                Assert.True(nestedReader.HasRows);

                for (var j = 0; j < 2; j++)
                {
                    Assert.True(nestedReader.Read());
                    Assert.Equal(3, nestedReader.FieldCount);
                    Assert.Equal(typeof(int), nestedReader.GetFieldType(0));
                    Assert.Equal("integer", nestedReader.GetDataTypeName(0));
                    Assert.Equal("?column?", nestedReader.GetName(0));
                    Assert.Throws<NotSupportedException>(() => nestedReader.GetOrdinal("c0"));
                    for (var k = 0; k < 3; k++)
                    {
                        Assert.Equal(1 + 6 * i + j * 3 + k, nestedReader.GetInt32(k));
                        OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1 + 6 * i + j * 3 + k, nestedReader.GetValue(k));
                    }
                }
                if (i == 0)
                    Assert.False(nestedReader.Read());

                Assert.False(nestedReader.NextResult());
                Assert.False(nestedReader.HasRows);
            }
        }

        [SkippableFact]
        public async Task Different_field_count()
        {
            await using var conn = await OpenConnectionAsync();
            await using var command = new OpenGaussCommand(@"SELECT ARRAY[ROW(1), ROW(), ROW('2'::TEXT, 3), ROW(4)]", conn);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            using var nestedReader = reader.GetData(0);
            Assert.True(nestedReader.Read());
            Assert.Equal(1, nestedReader.FieldCount);
            Assert.Equal(typeof(int), nestedReader.GetFieldType(0));
            Assert.Equal(1, nestedReader.GetInt32(0));
            Assert.True(nestedReader.Read());
            Assert.Equal(0, nestedReader.FieldCount);
            Assert.True(nestedReader.Read());
            Assert.Equal(2, nestedReader.FieldCount);
            Assert.Equal(typeof(string), nestedReader.GetFieldType(0));
            Assert.Equal(typeof(int), nestedReader.GetFieldType(1));
            Assert.Equal("2", nestedReader.GetString(0));
            Assert.Equal(3, nestedReader.GetInt32(1));
            Assert.True(nestedReader.Read());
            Assert.Equal(typeof(int), nestedReader.GetFieldType(0));
            Assert.Equal(4, nestedReader.GetInt32(0));
            Assert.False(nestedReader.Read());
        }

        [SkippableFact]
        public async Task Nested()
        {
            await using var conn = await OpenConnectionAsync();
            await using var command = new OpenGaussCommand(@"SELECT
                ARRAY[
                    ROW(
                        ARRAY[
                            ROW('row000'::TEXT, NULL::TEXT),
                            ROW('row010'::TEXT, 'row011'::TEXT)
                        ]
                    ),
                    ROW(
                        ARRAY[
                            ROW('row100'::TEXT, NULL::TEXT),
                            ROW('row110'::TEXT, 'row111'::TEXT)
                        ]
                    )
                ], 2", conn);
            await using var reader = await command.ExecuteReaderAsync();

            for (var i = 0; i < 1; i++)
            {
                await reader.ReadAsync();
                using var nestedReader = reader.GetData(0);
                for (var j = 0; j < 2; j++)
                {
                    Assert.True(nestedReader.Read());
                    var nestedReader2 = nestedReader.GetData(0);
                    for (var k = 0; k < 2; k++)
                    {
                        Assert.True(nestedReader2.Read());
                        for (var l = 0; l < 2; l++)
                        {
                            if (k == 0 && l == 1)
                            {
                                Assert.True(nestedReader2.IsDBNull(l));
                                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, nestedReader2.GetValue(l));
                                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, nestedReader2.GetProviderSpecificValue(l));
                            }
                            else
                            {
                                Assert.Equal("row" + j + k + l, nestedReader2.GetString(l));
                            }
                        }
                    }
                }
                Assert.Equal(2, reader.GetInt32(1));
            }
        }

        [SkippableFact]
        public async Task Single_row()
        {
            await using var conn = await OpenConnectionAsync();
            await using var command = new OpenGaussCommand("SELECT ROW(1, ARRAY[ROW(2), ROW(3)])", conn);
            await using var reader = await command.ExecuteReaderAsync();
            await reader.ReadAsync();
            using var nestedReader = reader.GetData(0);
            Assert.True(nestedReader.Read());
            Assert.Equal(2, nestedReader.FieldCount);
            Assert.Equal(1, nestedReader.GetInt32(0));
            using var nestedReader2 = nestedReader.GetData(1);
            for (var i = 0; i < 2; i++)
            {
                Assert.True(nestedReader2.Read());
                Assert.Equal(1, nestedReader2.FieldCount);
                Assert.Equal(2 + i, nestedReader2.GetInt32(0));
            }
            Assert.False(nestedReader2.Read());
        }

        [SkippableFact]
        public async Task Empty_array()
        {
            await using var conn = await OpenConnectionAsync();
            await using var command = new OpenGaussCommand("SELECT ARRAY[]::RECORD[]", conn);
            await using var reader = await command.ExecuteReaderAsync();
            await reader.ReadAsync();
            using var nestedReader = reader.GetData(0);
            Assert.False(nestedReader.Read());
            Assert.False(nestedReader.NextResult());
        }

        [SkippableFact]
        public async Task Composite()
        {
            await using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync("DROP TYPE IF EXISTS nested_db_reader_composite");
            await conn.ExecuteNonQueryAsync("CREATE TYPE nested_db_reader_composite AS (c0 integer, c1 text)");
            await Task.Run(() => conn.ReloadTypes());
            var sqls = new string[] { "SELECT ROW('1', '2')::nested_db_reader_composite",
                                      "SELECT ARRAY[ROW('1', '2')::nested_db_reader_composite]"};
            foreach (var sql in sqls)
            {
                await using var command = new OpenGaussCommand(sql, conn);
                await using var reader = await command.ExecuteReaderAsync();
                await reader.ReadAsync();
                using var nestedReader = reader.GetData(0);
                nestedReader.Read();
                Assert.Equal("integer", nestedReader.GetDataTypeName(0));
                Assert.Equal("text", nestedReader.GetDataTypeName(1));
                Assert.Equal(1, nestedReader.GetInt32(0));
                Assert.Equal("2", nestedReader.GetString(1));
                Assert.Equal("c0", nestedReader.GetName(0));
                Assert.Equal("c1", nestedReader.GetName(1));
                Assert.Equal(1, nestedReader.GetOrdinal("C1"));
                Assert.Equal("2", nestedReader["C1"]);
                Assert.Throws<IndexOutOfRangeException>(() => nestedReader.GetOrdinal("ABC"));
            }
        }

        [SkippableFact]
        public void GetBytes()
        {
            using var conn = OpenConnection();
            using var command = new OpenGaussCommand(@"SELECT ROW('\x010203'::BYTEA, NULL::BYTEA)", conn);
            using var reader = command.ExecuteReader();
            reader.Read();
            using var nestedReader = reader.GetData(0);
            nestedReader.Read();
            Assert.Equal(typeof(byte[]), nestedReader.GetFieldType(0));
            var buf = new byte[4];
            Assert.Equal(3, nestedReader.GetBytes(0, 0, null, 0, 3));
            Assert.Equal(3, nestedReader.GetBytes(0, 0, null, 0, 4));
            Assert.Equal(3, nestedReader.GetBytes(0, 0, buf, 0, 3));
            Assert.Equal(3, nestedReader.GetBytes(0, 0, buf, 0, 4));
            Assert.Equal(new byte[] { 1, 2, 3, 0 }, buf);
            buf = new byte[2];
            Assert.Equal(2, nestedReader.GetBytes(0, 0, buf, 0, 2));
            Assert.Equal(new byte[] { 1, 2 }, buf);
            buf = new byte[2];
            Assert.Equal(1, nestedReader.GetBytes(0, 1, buf, 1, 1));
            Assert.Equal(new byte[] { 0, 2 }, buf);
            Assert.Equal(1, nestedReader.GetBytes(0, 2, buf, 1, 1));
            Assert.Equal(new byte[] { 0, 3 }, buf);
            Assert.Throws<InvalidCastException>(() => nestedReader.GetBytes(1, 0, buf, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => nestedReader.GetBytes(0, 4, buf, 0, 1));
        }

        [SkippableFact]
        public async Task Throw_after_next_row()
        {
            await using var conn = await OpenConnectionAsync();
            await using var command = new OpenGaussCommand(@"SELECT ROW(1) UNION ALL SELECT ROW(2) UNION ALL SELECT ROW(3)", conn);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            var nestedReader = reader.GetData(0);
            nestedReader.Read();
            await reader.ReadAsync();
            Assert.Throws<InvalidOperationException>(() => nestedReader.IsDBNull(0));
            nestedReader = reader.GetData(0);
            reader.Read();
            Assert.Throws<InvalidOperationException>(() => nestedReader.Read());
            nestedReader = reader.GetData(0);
            nestedReader.Read();
            Assert.False(nestedReader.IsDBNull(0));
        }
    }
}
