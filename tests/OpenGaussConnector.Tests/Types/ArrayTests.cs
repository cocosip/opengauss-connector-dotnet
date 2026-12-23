using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector.Internal.TypeHandlers;

namespace OpenGaussConnector.Tests.Types
{
    /// <summary>
    /// Tests on PostgreSQL arrays
    /// </summary>
    /// <remarks>
    /// https://www.postgresql.org/docs/current/static/arrays.html
    /// </remarks>
    public abstract class ArrayTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Array_resolution()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Array_resolution),  // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = await OpenConnectionAsync(csb);

            // Resolve type by OpenGaussDbType
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.AddWithValue("p", OpenGaussDbType.Array | OpenGaussDbType.Integer, DBNull.Value);
                using var reader = await cmd.ExecuteReaderAsync();

                reader.Read();
                Assert.Equal("integer[]", reader.GetDataTypeName(0));
            }

            // Resolve type by ClrType (type inference)
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", Value = new int[0] });
                using var reader = await cmd.ExecuteReaderAsync();

                reader.Read();
                Assert.Equal("integer[]", reader.GetDataTypeName(0));
            }

            // Resolve type by DataTypeName
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", DataTypeName = "integer[]", Value = DBNull.Value });
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("integer[]", reader.GetDataTypeName(0));
                }
            }

            // Resolve type by OID (read)
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT '{1, 3}'::INTEGER[]", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                Assert.Equal("integer[]", reader.GetDataTypeName(0));
                Assert.Equal(new[] { 1, 3 }, reader.GetFieldValue<int[]>(0));
            }
        }

        [SkippableFact]
        public async Task Bind_int_then_array_of_int()
        {
            using var pool = CreateTempPool(ConnectionString, out var connString);
            using var conn = new OpenGaussConnection(connString);
            await conn.OpenAsync();

            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            _ = await cmd.ExecuteScalarAsync();

            cmd.CommandText = "SELECT ARRAY[1,2]";
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new[] { 1, 2 }, await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Ints()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);

            var expected = new[] { 1, 5, 9 };
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Array | OpenGaussDbType.Integer);
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            var p3 = new OpenGaussParameter<int[]>("p3", expected);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            p1.Value = expected;
            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
                Assert.IsType<int[]>(reader.GetValue(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetProviderSpecificValue(i));
                Assert.Equal(expected, reader.GetFieldValue<int[]>(i));
                Assert.Equal(typeof(Array), reader.GetFieldType(i));
                Assert.Equal(typeof(Array), reader.GetProviderSpecificFieldType(i));
            }
        }

        [SkippableFact]
        public async Task Nullable_ints()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);

            var expected = new int?[] { 1, 5, null, 9 };
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Array | OpenGaussDbType.Integer);
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            var p3 = new OpenGaussParameter<int?[]>("p3", expected);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            p1.Value = expected;
            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(expected, reader.GetFieldValue<int?[]>(i));
                Assert.Equal(expected.ToList(), reader.GetFieldValue<List<int?>>(i));
                Assert.Equal(typeof(Array), reader.GetFieldType(i));
                Assert.Equal(typeof(Array), reader.GetProviderSpecificFieldType(i));
            }
        }

        [SkippableFact]
        public async Task Nullable_ints_cannot_be_read_as_non_nullable()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT '{1, NULL, 2}'::integer[]", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetFieldValue<int[]>(0));
            }

            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetFieldValue<List<int>>(0));
            }

            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetValue(0));
            }

        }

        [SkippableTheory]
        [InlineData(ArrayNullabilityMode.Always)]
        [InlineData(ArrayNullabilityMode.Never)]
        [InlineData(ArrayNullabilityMode.PerInstance)]
        public async Task Value_type_array_nullabilities(ArrayNullabilityMode mode)
        {
            using var pool = CreateTempPool(new OpenGaussConnectionStringBuilder(ConnectionString) { ArrayNullabilityMode = mode }, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            await using var cmd = new OpenGaussCommand("SELECT onedim, twodim FROM (VALUES" +
                                                    "('{1, 2, 3, 4}'::int[],'{{1, 2},{3, 4}}'::int[][])," +
                                                    "('{5, NULL, 6, 7}'::int[],'{{5, NULL},{6, 7}}'::int[][])" +
                                                    ") AS x(onedim,twodim)", conn);
            await using var reader = await cmd.ExecuteReaderAsync();

            switch (mode)
            {
                case ArrayNullabilityMode.Never:
                    reader.Read();
                    var value = reader.GetValue(0);
                    Assert.Equal(typeof(Array), reader.GetFieldType(0));
                    Assert.Equal(typeof(int[]), value.GetType());
                    Assert.Equal(new[] { 1, 2, 3, 4 }, value);
                    Assert.Equal(typeof(Array), reader.GetFieldType(1));
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(typeof(int[,]), reader.GetValue(1).GetType());
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new[,] { { 1, 2 }, { 3, 4 } }, reader.GetValue(1));
                    reader.Read();
                    Assert.Equal(typeof(Array), reader.GetFieldType(0));
                    {
                        var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetValue(0));
                    }

                    Assert.Equal(typeof(Array), reader.GetFieldType(1));
                    {
                        var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetValue(1));
                    }

                    break;
                case ArrayNullabilityMode.Always:
                    reader.Read();
                    value = reader.GetValue(0);
                    Assert.Equal(typeof(Array), reader.GetFieldType(0));
                    Assert.Equal(typeof(int?[]), value.GetType());
                    Assert.Equal(new int?[] { 1, 2, 3, 4 }, value);
                    value = reader.GetValue(1);
                    Assert.Equal(typeof(Array), reader.GetFieldType(1));
                    Assert.Equal(typeof(int?[,]), value.GetType());
                    Assert.Equal(new int?[,] { { 1, 2 }, { 3, 4 } }, value);
                    reader.Read();
                    value = reader.GetValue(0);
                    Assert.Equal(typeof(Array), reader.GetFieldType(0));
                    Assert.Equal(typeof(int?[]), value.GetType());
                    Assert.Equal(new int?[] { 5, null, 6, 7 }, value);
                    value = reader.GetValue(1);
                    Assert.Equal(typeof(Array), reader.GetFieldType(1));
                    Assert.Equal(typeof(int?[,]), value.GetType());
                    Assert.Equal(new int?[,] { { 5, null }, { 6, 7 } }, value);
                    break;
                case ArrayNullabilityMode.PerInstance:
                    reader.Read();
                    value = reader.GetValue(0);
                    Assert.Equal(typeof(Array), reader.GetFieldType(0));
                    Assert.Equal(typeof(int[]), value.GetType());
                    Assert.Equal(new[] { 1, 2, 3, 4 }, value);
                    value = reader.GetValue(1);
                    Assert.Equal(typeof(Array), reader.GetFieldType(1));
                    Assert.Equal(typeof(int[,]), value.GetType());
                    Assert.Equal(new[,] { { 1, 2 }, { 3, 4 } }, value);
                    reader.Read();
                    value = reader.GetValue(0);
                    Assert.Equal(typeof(Array), reader.GetFieldType(0));
                    Assert.Equal(typeof(int?[]), value.GetType());
                    Assert.Equal(new int?[] { 5, null, 6, 7 }, value);
                    value = reader.GetValue(1);
                    Assert.Equal(typeof(Array), reader.GetFieldType(1));
                    Assert.Equal(typeof(int?[,]), value.GetType());
                    Assert.Equal(new int?[,] { { 5, null }, { 6, 7 } }, value);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
            }
        }

        [SkippableFact]
        public async Task Empty_array()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);

            cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType.Array | OpenGaussDbType.Integer) { Value = new int[0] });
            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            Assert.Same(Array.Empty<int>(), reader.GetFieldValue<int[]>(0));
            Assert.Same(Array.Empty<int?>(), reader.GetFieldValue<int?[]>(0));
        }

        [SkippableFact]
        public async Task Empty_multidimensional_array()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);

            var expected = new int[0, 0];
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.Array | OpenGaussDbType.Integer, expected);

            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            Assert.Equal(expected, reader.GetFieldValue<int[,]>(0));
        }

        [SkippableFact]
        public async Task Wrong_array_dimensions_throws()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT ARRAY[[1], [2]]", conn);

            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            var ex = Assert.Throws<InvalidOperationException>(() => reader.GetFieldValue<int[]>(0))!;
            Assert.Equal("Cannot read an array with 1 dimension(s) from an array with 2 dimension(s)", ex.Message);
        }

        [SkippableFact]
        public async Task Read_null_as_non_nullable_array_throws()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1", conn);

            var expected = new int?[] { 1, 5, null, 9 };
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Array | OpenGaussDbType.Integer, expected);

            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetFieldValue<int[]>(0));
                Assert.Equal(ArrayHandler.ReadNonNullableCollectionWithNullsExceptionMessage, __ex.Message);
            }

        }


        [SkippableFact]
        public async Task Read_null_as_non_nullable_list_throws()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1", conn);

            var expected = new int?[] { 1, 5, null, 9 };
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Array | OpenGaussDbType.Integer, expected);

            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetFieldValue<List<int>>(0));
                Assert.Equal(ArrayHandler.ReadNonNullableCollectionWithNullsExceptionMessage, __ex.Message);
            }

        }

        [SkippableFact]
        public async Task Long_one_dimensional()
        {
            using var conn = await OpenConnectionAsync();

            var expected = new int[conn.Settings.WriteBufferSize / 4 + 100];
            for (var i = 0; i < expected.Length; i++)
                expected[i] = i;

            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var p = new OpenGaussParameter { ParameterName = "p", Value = expected };
            cmd.Parameters.Add(p);

            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader[0]);
        }

        [SkippableFact]
        public async Task Long_two_dimensional()
        {
            using var conn = await OpenConnectionAsync();
            var len = conn.Settings.WriteBufferSize / 2 + 100;
            var expected = new int[2, len];
            for (var i = 0; i < len; i++)
                expected[0, i] = i;
            for (var i = 0; i < len; i++)
                expected[1, i] = i;
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var p = new OpenGaussParameter { ParameterName = "p", Value = expected };
            cmd.Parameters.Add(p);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader[0]);
        }

        [SkippableFact]
        public async Task Strings_with_null()
        {
            using var conn = await OpenConnectionAsync();
            var largeString = new StringBuilder();
            largeString.Append('a', conn.Settings.WriteBufferSize);
            var expected = new[] { "value1", null, largeString.ToString(), "val3" };
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var p = new OpenGaussParameter("p", OpenGaussDbType.Array | OpenGaussDbType.Text) { Value = expected };
            cmd.Parameters.Add(p);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            reader.Read();
            Assert.Equal(expected, reader.GetFieldValue<string[]>(0));
        }

        [SkippableFact]
        public async Task Zero_dimensional()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var expected = new int[0];
            var p = new OpenGaussParameter("p", OpenGaussDbType.Array | OpenGaussDbType.Integer) { Value = expected };
            cmd.Parameters.Add(p);
            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetProviderSpecificValue(0));
            Assert.Equal(expected, reader.GetFieldValue<int[]>(0));
            cmd.Dispose();
        }

        [SkippableFact]
        public async Task Two_dimensional_ints()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var expected = new[,] { { 1, 2, 3 }, { 7, 8, 9 } };
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Array | OpenGaussDbType.Integer);
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            p1.Value = expected;
            var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetProviderSpecificValue(0));
            Assert.Equal(expected, reader.GetFieldValue<int[,]>(0));
        }

#pragma warning disable 618 // OpenGaussDate is obsolete, remove in 7.0
        [SkippableFact]
        public async Task Read_provider_specific_type()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand(@"SELECT '{ ""2014-01-04"", ""2014-01-08"" }'::DATE[]", conn);
            var expectedRegular = new[] { new DateTime(2014, 1, 4), new DateTime(2014, 1, 8) };
            var dateAsTimestamp = conn.CompatibilityMode == OpenGaussCompatibilityMode.A;
            Array expectedPsv = dateAsTimestamp
                ? new OpenGaussDateTime[] { new OpenGaussDateTime(2014, 1, 4, 0, 0, 0), new OpenGaussDateTime(2014, 1, 8, 0, 0, 0) }
                : new OpenGaussDate[] { new OpenGaussDate(2014, 1, 4), new OpenGaussDate(2014, 1, 8) };
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedRegular, reader.GetValue(0));
            Assert.Equal(expectedRegular, reader.GetFieldValue<DateTime[]>(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedPsv, reader.GetProviderSpecificValue(0));
            if (dateAsTimestamp)
                Assert.Equal(expectedPsv, reader.GetFieldValue<OpenGaussDateTime[]>(0));
            else
                Assert.Equal(expectedPsv, reader.GetFieldValue<OpenGaussDate[]>(0));
        }
#pragma warning restore 618

        [SkippableFact]
        public async Task Read_non_zero_lower_bounded()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand("SELECT '[2:3]={ 8, 9 }'::INT[]", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                Assert.Equal(new[] { 8, 9 }, reader.GetFieldValue<int[]>(0));
            }

            using (var cmd = new OpenGaussCommand("SELECT '[2:3][2:3]={ {8,9}, {1,2} }'::INT[][]", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                Assert.Equal(new[,] { { 8, 9 }, { 1, 2 } }, reader.GetFieldValue<int[,]>(0));
            }
        }

        [SkippableFact]
        public async Task Array_of_byte_arrays()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var expected = new[] { new byte[] { 1, 2 }, new byte[] { 3, 4, } };
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Array | OpenGaussDbType.Bytea);
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            p1.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetFieldValue<byte[][]>(0));
            Assert.Equal(typeof(Array), reader.GetFieldType(0));
            Assert.Equal(typeof(Array), reader.GetProviderSpecificFieldType(0));
        }


        [SkippableFact]
        // ReSharper disable once InconsistentNaming
        public async Task IList_non_generic()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var expected = new ArrayList(new[] { 1, 2, 3 });
            var p = new OpenGaussParameter("p", OpenGaussDbType.Array | OpenGaussDbType.Integer) { Value = expected };
            cmd.Parameters.Add(p);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected.ToArray(), await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        // ReSharper disable once InconsistentNaming
        public async Task IList_generic()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var expected = new[] { 1, 2, 3 }.ToList();
            var p1 = new OpenGaussParameter { ParameterName = "p1", Value = expected };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
            Assert.Equal(expected, reader.GetFieldValue<List<int>>(1));
        }

        [SkippableFact]
        // ReSharper disable once InconsistentNaming
        public async Task IList_generic_fails_for_multidimensional_array()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            var expected = new[,] { { 1, 2 }, { 3, 4 } };
            var p1 = new OpenGaussParameter { ParameterName = "p1", Value = expected };
            cmd.Parameters.Add(p1);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
            var exception = Assert.Throws<NotSupportedException>(() =>
            {
                reader.GetFieldValue<List<int>>(0);
            })!;
            Assert.Equal("Can't read multidimensional array as List<Int32>", exception.Message);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/844")]
        public async Task IEnumerable_throws_friendly_exception()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            cmd.Parameters.AddWithValue("p1", Enumerable.Range(1, 3));
            {
                var __ex = Assert.ThrowsAsync<NotSupportedException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
                Assert.Contains("array or List", __ex.Message);
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/960")]
        public async Task Mixed_element_types()
        {
            var mixedList = new ArrayList { 1, "yo" };
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Array | OpenGaussDbType.Integer, mixedList);
            {
                var __ex = Assert.ThrowsAsync<Exception>(async () => await cmd.ExecuteNonQueryAsync()).GetAwaiter().GetResult();
                Assert.Contains("mix", __ex.Message);
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/960")]
        public async Task Jagged_arrays_not_supported()
        {
            var jagged = new int[2][];
            jagged[0] = new[] { 8 };
            jagged[1] = new[] { 8, 10 };
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Array | OpenGaussDbType.Integer, jagged);
            {
                var __ex = Assert.ThrowsAsync<Exception>(async () => await cmd.ExecuteNonQueryAsync()).GetAwaiter().GetResult();
                Assert.Contains("jagged", __ex.Message);
            }

        }

        [SkippableFact]
        public async Task List_type_resolution()
        {
            using var conn = await OpenConnectionAsync(ConnectionString);
            await AssertIListRoundtrips(conn, new[] { 1, 2, 3 });
            await AssertIListRoundtrips(conn, new IntList { 1, 2, 3 });
            await AssertIListRoundtrips(conn, new MisleadingIntList<string>() { 1, 2, 3 });
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1546")]
        public void Generic_List_get_OpenGaussDbType()
        {
            var p = new OpenGaussParameter
            {
                ParameterName = "p1",
                Value = new List<int> { 1, 2, 3 }
            };
            Assert.Equal(OpenGaussDbType.Array | OpenGaussDbType.Integer, p.OpenGaussDbType);
        }

        [SkippableFact]
        public async Task Array_of_domain()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            using var conn = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(conn, "11.0", "Arrays of domains were introduced in PostgreSQL 11");
            conn.ExecuteNonQuery("CREATE DOMAIN pg_temp.posint AS integer CHECK (VALUE > 0);");
            conn.ReloadTypes();
            using var cmd = new OpenGaussCommand("SELECT @p1::posint[], @p2::posint[][]", conn);
            var oneDim = new[] { 1, 3, 5, 9 };
            var twoDim = new[,] { { 1, 3 }, { 5, 9 } };
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Integer | OpenGaussDbType.Array, oneDim);
            cmd.Parameters.AddWithValue("p2", OpenGaussDbType.Integer | OpenGaussDbType.Array, twoDim);
            using var reader = cmd.ExecuteReader();
            reader.Read();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(oneDim, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(oneDim, reader.GetProviderSpecificValue(0));
            Assert.Equal(oneDim, reader.GetFieldValue<int[]>(0));
            Assert.Equal(oneDim, reader.GetFieldValue<int[]>(0));
            Assert.Equal(typeof(Array), reader.GetFieldType(0));
            Assert.Equal(typeof(Array), reader.GetProviderSpecificFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(twoDim, reader.GetValue(1));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(twoDim, reader.GetProviderSpecificValue(1));
            Assert.Equal(twoDim, reader.GetFieldValue<int[,]>(1));
            Assert.Equal(typeof(Array), reader.GetFieldType(1));
            Assert.Equal(typeof(Array), reader.GetProviderSpecificFieldType(1));
        }

        [SkippableFact]
        public async Task Domain_of_array()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            using var conn = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(conn, "11.0", "Domains over arrays were introduced in PostgreSQL 11");
            conn.ExecuteNonQuery("CREATE DOMAIN pg_temp.int_array_1d  AS int[] CHECK(array_length(VALUE, 1) = 4);" +
                                 "CREATE DOMAIN pg_temp.int_array_2d  AS int[][] CHECK(array_length(VALUE, 2) = 2);");
            conn.ReloadTypes();
            using var cmd = new OpenGaussCommand("SELECT @p1::int_array_1d, @p2::int_array_2d", conn);
            var oneDim = new[] { 1, 3, 5, 9 };
            var twoDim = new[,] { { 1, 3 }, { 5, 9 } };
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Integer | OpenGaussDbType.Array, oneDim);
            cmd.Parameters.AddWithValue("p2", OpenGaussDbType.Integer | OpenGaussDbType.Array, twoDim);
            using var reader = cmd.ExecuteReader();
            reader.Read();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(oneDim, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(oneDim, reader.GetProviderSpecificValue(0));
            Assert.Equal(oneDim, reader.GetFieldValue<int[]>(0));
            Assert.Equal(typeof(Array), reader.GetFieldType(0));
            Assert.Equal(typeof(Array), reader.GetProviderSpecificFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(twoDim, reader.GetValue(1));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(twoDim, reader.GetProviderSpecificValue(1));
            Assert.Equal(twoDim, reader.GetFieldValue<int[,]>(1));
            Assert.Equal(typeof(Array), reader.GetFieldType(1));
            Assert.Equal(typeof(Array), reader.GetProviderSpecificFieldType(1));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3417")]
        public async Task Read_two_empty_arrays()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT '{}'::INT[], '{}'::INT[]", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            Assert.Same(reader.GetFieldValue<int[]>(0), reader.GetFieldValue<int[]>(1));
            // Unlike T[], List<T> is mutable so we should not return the same instance
            Assert.NotSame(reader.GetFieldValue<List<int>>(0), reader.GetFieldValue<List<int>>(1));
        }

        async Task AssertIListRoundtrips<TElement>(OpenGaussConnection conn, IEnumerable<TElement> value)
        {
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", Value = value });

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal("integer[]", reader.GetDataTypeName(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value.ToArray(), reader[0]);
        }

        class IntList : List<int> { }
        class MisleadingIntList<T> : List<int> { }

        public ArrayTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class ArrayTests_Case0 : ArrayTests
    {
        public ArrayTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class ArrayTests_Case1 : ArrayTests
    {
        public ArrayTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
