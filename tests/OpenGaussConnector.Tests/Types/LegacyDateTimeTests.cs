using System.Linq;
using System.Collections.Generic;
using System;
using System.Data;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Util.Statics;
using OpenGaussConnector.TypeMapping;

#pragma warning disable 618 // OpenGaussDateTime is obsolete, remove in 7.0

namespace OpenGaussConnector.Tests.Types
{
    // Since this test suite manipulates TimeZone, it is incompatible with multiplexing

    public class LegacyDateTimeTests : TestBase
    , IAsyncLifetime
    {
        public static readonly object[][] TimestampValues =
        {
            new object[] { new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc), "1998-04-12 13:26:38" },
            new object[] { new DateTime(2015, 1, 27, 8, 45, 12, 345, DateTimeKind.Utc), "2015-01-27 08:45:12.345" },
            new object[] { new DateTime(2013, 7, 25, 0, 0, 0, DateTimeKind.Utc), "2013-07-25 00:00:00" },
        };

        [SkippableTheory]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamp_read(DateTime dateTime, string s)
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand($"SELECT '{s}'::timestamp without time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("timestamp without time zone", reader.GetDataTypeName(0));
            Assert.Equal(typeof(DateTime), reader.GetFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateTime, reader[0]);
            Assert.Equal(dateTime, reader.GetDateTime(0));
            Assert.Equal(DateTimeKind.Unspecified, reader.GetDateTime(0).Kind);
            Assert.Equal(dateTime, reader.GetFieldValue<DateTime>(0));

            // Provider-specific type (OpenGaussTimeStamp)
            var opengaussDateTime = new OpenGaussDateTime(dateTime.Ticks);
            Assert.Equal(typeof(OpenGaussDateTime), reader.GetProviderSpecificFieldType(0));
            Assert.Equal(opengaussDateTime, reader.GetTimeStamp(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(opengaussDateTime, reader.GetProviderSpecificValue(0));
            Assert.Equal(opengaussDateTime, reader.GetFieldValue<OpenGaussDateTime>(0));

            // DateTimeOffset
            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<DateTimeOffset>(0));
            }

        }

        [SkippableTheory]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamp_write_values(DateTime dateTime, string expected)
        {
            Assert.Equal(DateTimeKind.Utc, dateTime.Kind);

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters =
                {
                    new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified), OpenGaussDbType = OpenGaussDbType.Timestamp }
                }
            };

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, await cmd.ExecuteScalarAsync());
        }

        static Func<OpenGaussParameter>[] TimestampParameters
        {
            get
            {
                var dateTime = new DateTime(1998, 4, 12, 13, 26, 38);

                return new Func<OpenGaussParameter>[]
                {
                    () => new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified) },
                    () => new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Local) },
                    () => new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Utc) },
                    () => new() { Value = dateTime, OpenGaussDbType = OpenGaussDbType.Timestamp },
                    () => new() { Value = dateTime, DbType = DbType.DateTime },
                    () => new() { Value = dateTime, DbType = DbType.DateTime2 },
                    () => new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Unspecified) },
                    () => new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Local) },
                    () => new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Utc) },
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(TimestampParametersRows))]
        public async Task Timestamp_resolution(Func<OpenGaussParameter> parameterFunc)
        {
            var parameter = parameterFunc();
            await using var conn = await OpenConnectionAsync();
            conn.TypeMapper.Reset();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            Assert.Equal(OpenGaussDbType.Timestamp, parameter.OpenGaussDbType);
            Assert.True(Equals(parameter.DbType, DbType.DateTime) || Equals(parameter.DbType, DbType.DateTime2));

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("timestamp without time zone", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("1998-04-12 13:26:38", reader[1]);
        }

        static OpenGaussParameter[] TimestampInvalidParameters
            => new OpenGaussParameter[]
            {
                new() { Value = new DateTimeOffset(), OpenGaussDbType = OpenGaussDbType.Timestamp }
            };

        [SkippableTheory]
        [MemberData(nameof(TimestampInvalidParametersRows))]
        public async Task Timestamp_resolution_failure(OpenGaussParameter parameter)
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters = { parameter }
            };

            {
                var __ex = Assert.ThrowsAsync<InvalidCastException>(() => cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableTheory]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamptz_read(DateTime dateTime, string s)
        {
            Assert.Equal(DateTimeKind.Utc, dateTime.Kind);

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand($"SELECT '{s}+00'::timestamp with time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("timestamp with time zone", reader.GetDataTypeName(0));
            Assert.Equal(typeof(DateTime), reader.GetFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateTime.ToLocalTime(), reader[0]);
            Assert.Equal(dateTime.ToLocalTime(), reader.GetDateTime(0));
            Assert.Equal(dateTime.ToLocalTime(), reader.GetFieldValue<DateTime>(0));
            Assert.Equal(DateTimeKind.Local, reader.GetDateTime(0).Kind);

            // DateTimeOffset
            Assert.Equal(new DateTimeOffset(dateTime.ToLocalTime()), reader.GetFieldValue<DateTimeOffset>(0));

            // Provider-specific type (OpenGaussTimeStamp)
            var opengaussDateTime = new OpenGaussDateTime(dateTime.Ticks);
            Assert.Equal(typeof(OpenGaussDateTime), reader.GetProviderSpecificFieldType(0));
            Assert.Equal(opengaussDateTime.ToLocalTime(), reader.GetTimeStamp(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(opengaussDateTime.ToLocalTime(), reader.GetProviderSpecificValue(0));
            Assert.Equal(opengaussDateTime.ToLocalTime(), reader.GetFieldValue<OpenGaussDateTime>(0));
            Assert.Equal(DateTimeKind.Local, reader.GetTimeStamp(0).Kind);
        }

        public static readonly object[][] TimestampTzValues =
        {
            new object[] { new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc), "1998-04-12 15:26:38+02" },
            new object[] { new DateTime(2015, 1, 27, 8, 45, 12, 345, DateTimeKind.Utc), "2015-01-27 09:45:12.345+01" },
            new object[] { new DateTime(2013, 7, 25, 0, 0, 0, DateTimeKind.Utc), "2013-07-25 02:00:00+02" },
        };

        [SkippableTheory]
        [MemberData(nameof(TimestampTzValues))]
        public async Task Timestamptz_write_values(DateTime dateTime, string expected)
        {
            Assert.Equal(DateTimeKind.Utc, dateTime.Kind);

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters = { new() { Value = dateTime, OpenGaussDbType = OpenGaussDbType.TimestampTz } }
            };

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, await cmd.ExecuteScalarAsync());
        }

        static OpenGaussParameter[] TimestamptzParameters
        {
            get
            {
                var dateTime = new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc);

                return new OpenGaussParameter[]
                {
                    new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = dateTime.ToLocalTime(), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Utc), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Unspecified), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Utc).ToLocalTime(), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Utc), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = new DateTimeOffset(dateTime.ToLocalTime()) }
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(TimestamptzParametersRows))]
        public async Task Timestamptz_resolution(OpenGaussParameter parameter)
        {
            await using var conn = await OpenConnectionAsync();
            conn.TypeMapper.Reset();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            Assert.Equal(OpenGaussDbType.TimestampTz, parameter.OpenGaussDbType);
            Assert.Equal(DbType.DateTimeOffset, parameter.DbType);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("timestamp with time zone", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("1998-04-12 15:26:38+02", reader[1]);
        }

        protected override async ValueTask<OpenGaussConnection> OpenConnectionAsync(string? connectionString = null)
        {
            var conn = await base.OpenConnectionAsync(connectionString);
            await conn.ExecuteNonQueryAsync("SET TimeZone='Europe/Berlin'");
            return conn;
        }

        protected override OpenGaussConnection OpenConnection(string? connectionString = null)
            => throw new NotSupportedException();

        public void Setup()
        {
#if DEBUG
            LegacyTimestampBehavior = true;
            BuiltInTypeHandlerResolver.ResetMappings();
#else
            Skip.If(true,
                "Legacy DateTime tests rely on the OpenGaussConnector.EnableLegacyTimestampBehavior AppContext switch and can only be run in DEBUG builds");
#endif
        }

        public void Teardown()
        {
#if DEBUG
            LegacyTimestampBehavior = false;
            BuiltInTypeHandlerResolver.ResetMappings();
#endif
        }

        public Task InitializeAsync()
        {
            Setup();
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            Teardown();
            return Task.CompletedTask;
        }
        public static IEnumerable<object[]> TimestampParametersRows => TimestampParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> TimestampInvalidParametersRows => TimestampInvalidParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> TimestamptzParametersRows => TimestamptzParameters.Select(p => new object[] { p });

    }
}