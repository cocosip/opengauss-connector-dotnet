using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public class MultirangeTests : TestBase
    , IAsyncLifetime
    {
        [SkippableFact]
        public async Task Read()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT '{[3,7), (8,]}'::int4multirange", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("int4multirange", reader.GetDataTypeName(0));

            var multirangeArray = (OpenGaussRange<int>[])reader[0];
            Assert.Equal(2, multirangeArray.Length);
            Assert.Equal(new OpenGaussRange<int>(3, true, false, 7, false, false), multirangeArray[0]);
            Assert.Equal(new OpenGaussRange<int>(9, true, false, 0, false, true), multirangeArray[1]);

            var multirangeList = reader.GetFieldValue<List<OpenGaussRange<int>>>(0);
            Assert.Equal(2, multirangeList.Count);
            Assert.Equal(new OpenGaussRange<int>(3, true, false, 7, false, false), multirangeList[0]);
            Assert.Equal(new OpenGaussRange<int>(9, true, false, 0, false, true), multirangeList[1]);
        }

        [SkippableFact]
        public async Task Write()
        {
            var multirangeArray = new OpenGaussRange<int>[]
            {
                new(3, true, false, 7, false, false),
                new(8, false, false, 0, false, true)
            };

            var multirangeList = new List<OpenGaussRange<int>>(multirangeArray);

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn);

            await WriteInternal(multirangeArray);
            await WriteInternal(multirangeList);

            async Task WriteInternal(IList<OpenGaussRange<int>> multirange)
            {
                conn.ReloadTypes();
                cmd.Parameters.Add(new() { Value = multirange });
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[3,7),[9,)}", await cmd.ExecuteScalarAsync());

                conn.ReloadTypes();
                cmd.Parameters[0] = new() { Value = multirange, OpenGaussDbType = OpenGaussDbType.IntegerMultirange };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[3,7),[9,)}", await cmd.ExecuteScalarAsync());

                conn.ReloadTypes();
                cmd.Parameters[0] = new() { Value = multirange, DataTypeName = "int4multirange" };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[3,7),[9,)}", await cmd.ExecuteScalarAsync());
            }
        }

        [SkippableFact]
        public async Task Write_nummultirange()
        {
            var multirangeArray = new OpenGaussRange<decimal>[]
            {
                new(3, true, false, 7, false, false),
                new(8, false, false, 0, false, true)
            };

            var multirangeList = new List<OpenGaussRange<decimal>>(multirangeArray);

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn);

            await WriteInternal(multirangeArray);
            await WriteInternal(multirangeList);

            async Task WriteInternal(IList<OpenGaussRange<decimal>> multirange)
            {
                conn.ReloadTypes();
                cmd.Parameters.Add(new() { Value = multirange });
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[3,7),(8,)}", await cmd.ExecuteScalarAsync());

                conn.ReloadTypes();
                cmd.Parameters[0] = new() { Value = multirange, OpenGaussDbType = OpenGaussDbType.NumericMultirange };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[3,7),(8,)}", await cmd.ExecuteScalarAsync());

                conn.ReloadTypes();
                cmd.Parameters[0] = new() { Value = multirange, DataTypeName = "nummultirange" };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[3,7),(8,)}", await cmd.ExecuteScalarAsync());
            }
        }

        [SkippableFact]
        public async Task Read_Datemultirange()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT '{[2020-01-01,2020-01-05), (2020-01-10,]}'::datemultirange", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("datemultirange", reader.GetDataTypeName(0));

            var multirangeDateTimeArray = (OpenGaussRange<DateTime>[])reader[0];
            Assert.Equal(2, multirangeDateTimeArray.Length);
            Assert.Equal(new OpenGaussRange<DateTime>(new(2020, 1, 1), true, false, new(2020, 1, 5), false, false), multirangeDateTimeArray[0]);
            Assert.Equal(new OpenGaussRange<DateTime>(new(2020, 1, 11), true, false, default, false, true), multirangeDateTimeArray[1]);

            var multirangeDateTimeList = reader.GetFieldValue<List<OpenGaussRange<DateTime>>>(0);
            Assert.Equal(2, multirangeDateTimeList.Count);
            Assert.Equal(new OpenGaussRange<DateTime>(new(2020, 1, 1), true, false, new(2020, 1, 5), false, false), multirangeDateTimeList[0]);
            Assert.Equal(new OpenGaussRange<DateTime>(new(2020, 1, 11), true, false, default, false, true), multirangeDateTimeList[1]);

#if NET6_0_OR_GREATER
            var multirangeDateOnlyArray = reader.GetFieldValue<OpenGaussRange<DateOnly>[]>(0);
            Assert.Equal(2, multirangeDateOnlyArray.Length);
            Assert.Equal(new OpenGaussRange<DateOnly>(new(2020, 1, 1), true, false, new(2020, 1, 5), false, false), multirangeDateOnlyArray[0]);
            Assert.Equal(new OpenGaussRange<DateOnly>(new(2020, 1, 11), true, false, default, false, true), multirangeDateOnlyArray[1]);

            var multirangeDateOnlyList = reader.GetFieldValue<List<OpenGaussRange<DateOnly>>>(0);
            Assert.Equal(2, multirangeDateOnlyList.Count);
            Assert.Equal(new OpenGaussRange<DateOnly>(new(2020, 1, 1), true, false, new(2020, 1, 5), false, false), multirangeDateOnlyList[0]);
            Assert.Equal(new OpenGaussRange<DateOnly>(new(2020, 1, 11), true, false, default, false, true), multirangeDateOnlyList[1]);
#endif
        }

        [SkippableFact]
        public async Task Write_Datemultirange_DateOnly()
        {
            var multirangeArray = new OpenGaussRange<DateOnly>[]
            {
                new(new(2020, 1, 1), true, false, new(2020, 1, 5), false, false),
                new(new(2020, 1, 10), false, false, default, false, true)
            };

            var multirangeList = new List<OpenGaussRange<DateOnly>>(multirangeArray);

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn);

            await WriteInternal(multirangeArray);
            await WriteInternal(multirangeList);

            async Task WriteInternal(IList<OpenGaussRange<DateOnly>> multirange)
            {
                conn.ReloadTypes();
                cmd.Parameters.Add(new() { Value = multirange });
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[2020-01-01,2020-01-05),[2020-01-11,)}", await cmd.ExecuteScalarAsync());

                conn.ReloadTypes();
                cmd.Parameters[0] = new() { Value = multirange, OpenGaussDbType = OpenGaussDbType.DateMultirange };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[2020-01-01,2020-01-05),[2020-01-11,)}", await cmd.ExecuteScalarAsync());

                conn.ReloadTypes();
                cmd.Parameters[0] = new() { Value = multirange, DataTypeName = "datemultirange" };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[2020-01-01,2020-01-05),[2020-01-11,)}", await cmd.ExecuteScalarAsync());
            }
        }

        [SkippableFact]
        public async Task Write_Datemultirange_DateTime()
        {
            var multirangeArray = new OpenGaussRange<DateTime>[]
            {
                new(new(2020, 1, 1), true, false, new(2020, 1, 5), false, false),
                new(new(2020, 1, 10), false, false, default, false, true)
            };

            var multirangeList = new List<OpenGaussRange<DateTime>>(multirangeArray);

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn);

            await WriteInternal(multirangeArray);
            await WriteInternal(multirangeList);

            async Task WriteInternal(IList<OpenGaussRange<DateTime>> multirange)
            {
                conn.ReloadTypes();
                cmd.Parameters.Add(new() { Value = multirange, OpenGaussDbType = OpenGaussDbType.DateMultirange });
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[2020-01-01,2020-01-05),[2020-01-11,)}", await cmd.ExecuteScalarAsync());

                conn.ReloadTypes();
                cmd.Parameters[0] = new() { Value = multirange, DataTypeName = "datemultirange" };
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[2020-01-01,2020-01-05),[2020-01-11,)}", await cmd.ExecuteScalarAsync());
            }
        }

        public async Task Setup()
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");
        }

        public async Task InitializeAsync()
        {
            await Setup();
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }
    }
}
