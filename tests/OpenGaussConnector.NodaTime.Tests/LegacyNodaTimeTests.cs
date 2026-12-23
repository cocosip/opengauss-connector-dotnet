using System.Linq;
using System.Collections.Generic;
using System;
using System.Data;
using System.Threading.Tasks;
using NodaTime;
using OpenGaussConnector.Tests;
using OpenGaussConnector.Types;
using Xunit;

namespace OpenGaussConnector.NodaTime.Tests
{
    // Since this test suite manipulates TimeZone, it is incompatible with multiplexing

    public class LegacyNodaTimeTests : TestBase
    , IAsyncLifetime
    {
        public static readonly object[][] TimestampValues =
        {
            //new TestCaseData(new LocalDateTime(1998, 4, 12, 13, 26, 38, 789), "1998-04-12 13:26:38.789")
            //    .SetName("TimestampPre2000"),
            //new TestCaseData(new LocalDateTime(2015, 1, 27, 8, 45, 12, 345), "2015-01-27 08:45:12.345")
            //    .SetName("TimestampPost2000"),
            //new TestCaseData(new LocalDateTime(1999, 12, 31, 23, 59, 59, 999).PlusNanoseconds(456000), "1999-12-31 23:59:59.999456")
            //    .SetName("TimestampMicroseconds"),
        };

        [SkippableTheory(Skip = "Timestamp data cases are disabled upstream")]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamp_read(LocalDateTime localDateTime, string s)
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand($"SELECT '{s}'::timestamp without time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("timestamp without time zone", reader.GetDataTypeName(0));
            Assert.Equal(typeof(Instant), reader.GetFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(localDateTime.InUtc().ToInstant(), reader[0]);
            Assert.Equal(localDateTime.InUtc().ToInstant(), reader.GetFieldValue<Instant>(0));
            Assert.Equal(localDateTime, reader.GetFieldValue<LocalDateTime>(0));
            Assert.Equal(localDateTime.ToDateTimeUnspecified(), reader.GetDateTime(0));
            Assert.Equal(localDateTime.ToDateTimeUnspecified(), reader.GetFieldValue<DateTime>(0));

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<ZonedDateTime>(0));
            }

#if NET6_0_OR_GREATER
            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<DateOnly>(0));
            }

#endif

            // Internal PostgreSQL representation, for out-of-range values.
            Assert.Null(Record.Exception(() => reader.GetInt64(0)));
        }

        [SkippableTheory(Skip = "Timestamp data cases are disabled upstream")]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamp_write_values(LocalDateTime localDateTime, string expected)
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters =
                {
                    new() { Value = localDateTime, OpenGaussDbType = OpenGaussDbType.Timestamp }
                }
            };

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, await cmd.ExecuteScalarAsync());
        }

        static Func<OpenGaussParameter>[] TimestampParameters
        {
            get
            {
                var localDateTime = new LocalDateTime(1998, 4, 12, 13, 26, 38);

                return new Func<OpenGaussParameter>[]
                {
                    () => new() { Value = localDateTime },
                    () => new() { Value = localDateTime.InUtc().ToInstant() },
                    () => new() { Value = localDateTime, OpenGaussDbType = OpenGaussDbType.Timestamp },
                    () => new() { Value = localDateTime, DbType = DbType.DateTime },
                    () => new() { Value = localDateTime, DbType = DbType.DateTime2 },
                    () => new() { Value = localDateTime.ToDateTimeUnspecified() },
                    () => new() { Value = -54297202000000L, OpenGaussDbType = OpenGaussDbType.Timestamp }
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
            conn.TypeMapper.UseNodaTime();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("timestamp without time zone", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("1998-04-12 13:26:38", reader[1]);
        }

        [SkippableFact]
        public async Task Timestamp_read_infinity()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd =
                new OpenGaussCommand("SELECT 'infinity'::timestamp without time zone, '-infinity'::timestamp without time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal(Instant.MaxValue, reader.GetFieldValue<Instant>(0));
            Assert.Equal(DateTime.MaxValue, reader.GetFieldValue<DateTime>(0));
            Assert.Equal(Instant.MinValue, reader.GetFieldValue<Instant>(1));
            Assert.Equal(DateTime.MinValue, reader.GetFieldValue<DateTime>(1));
        }

        [SkippableFact]
        public async Task Timestamp_write_infinity()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text, $2::text, $3::text, $4::text", conn)
            {
                Parameters =
                {
                    new() { Value = Instant.MaxValue },
                    new() { Value = DateTime.MaxValue },
                    new() { Value = Instant.MinValue },
                    new() { Value = DateTime.MinValue }
                }
            };
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("infinity", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("infinity", reader[1]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", reader[2]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", reader[3]);
        }

        [SkippableTheory(Skip = "Timestamp data cases are disabled upstream")]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamptz_read(LocalDateTime expectedLocalDateTime, string s)
        {
            var expectedInstance = expectedLocalDateTime.InUtc().ToInstant();

            await using var conn = await OpenConnectionAsync();
            var timezone = "America/New_York";
            await conn.ExecuteNonQueryAsync($"SET TIMEZONE TO '{timezone}'");

            await using var cmd = new OpenGaussCommand($"SELECT '{s}+00'::timestamp with time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("timestamp with time zone", reader.GetDataTypeName(0));
            Assert.Equal(typeof(Instant), reader.GetFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedInstance, reader[0]);
            Assert.Equal(expectedInstance, reader.GetFieldValue<Instant>(0));
            Assert.Equal(expectedInstance.InZone(DateTimeZoneProviders.Tzdb[timezone]), reader.GetFieldValue<ZonedDateTime>(0));
            Assert.Equal(expectedInstance.InZone(DateTimeZoneProviders.Tzdb[timezone]).ToOffsetDateTime(), reader.GetFieldValue<OffsetDateTime>(0));
            Assert.Equal(expectedInstance.ToDateTimeUtc().ToLocalTime(), reader.GetFieldValue<DateTime>(0));
            Assert.Equal(expectedInstance.ToDateTimeOffset().ToLocalTime(), reader.GetFieldValue<DateTimeOffset>(0));

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<LocalDateTime>(0));
            }

#if NET6_0_OR_GREATER
            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<DateOnly>(0));
            }

#endif
            // Internal PostgreSQL representation, for out-of-range values.
            Assert.Null(Record.Exception(() => reader.GetInt64(0)));
        }

        [SkippableTheory(Skip = "Timestamp data cases are disabled upstream")]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamptz_write_values(LocalDateTime localDateTime, string expected)
        {
            await using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync("SET TimeZone='UTC'");
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters = { new() { Value = localDateTime.InUtc().ToInstant(), OpenGaussDbType = OpenGaussDbType.TimestampTz } }
            };

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected + "+00", await cmd.ExecuteScalarAsync());
        }

        static OpenGaussParameter[] TimestamptzParameters
        {
            get
            {
                var localDateTime = new LocalDateTime(1998, 4, 12, 13, 26, 38);
                var instance = localDateTime.InUtc().ToInstant();

                return new OpenGaussParameter[]
                {
                    new() { Value = instance, OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = instance, DbType = DbType.DateTimeOffset },
                    new() { Value = instance.InUtc() },
                    new() { Value = instance.WithOffset(Offset.Zero) },
                    new() { Value = instance.ToDateTimeOffset() },
                    new() { Value = -54297202000000L, OpenGaussDbType = OpenGaussDbType.TimestampTz },

                    // In legacy mode we support non-UTC ZonedDateTime and OffsetDateTime
                    new() { Value = instance.InZone(DateTimeZoneProviders.Tzdb["America/New_York"]), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = instance.WithOffset(Offset.FromHours(1)), OpenGaussDbType = OpenGaussDbType.TimestampTz }
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(TimestamptzParametersRows))]
        public async Task Timestamptz_resolution(OpenGaussParameter parameter)
        {
            await using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync("SET TimeZone='UTC'");
            conn.TypeMapper.Reset();
            conn.TypeMapper.UseNodaTime();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("timestamp with time zone", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("1998-04-12 13:26:38+00", reader[1]);
        }

        [SkippableFact]
        public async Task Timestamptz_read_infinity()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd =
                new OpenGaussCommand("SELECT 'infinity'::timestamp with time zone, '-infinity'::timestamp with time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal(Instant.MaxValue, reader.GetFieldValue<Instant>(0));
            Assert.Equal(DateTime.MaxValue, reader.GetFieldValue<DateTime>(0));
            Assert.Equal(Instant.MinValue, reader.GetFieldValue<Instant>(1));
            Assert.Equal(DateTime.MinValue, reader.GetFieldValue<DateTime>(1));
        }

        [SkippableFact]
        public async Task Timestamptz_write_infinity()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text, $2::text, $3::text, $4::text", conn)
            {
                Parameters =
                {
                    new() { Value = Instant.MaxValue },
                    new() { Value = DateTime.MaxValue },
                    new() { Value = Instant.MinValue },
                    new() { Value = DateTime.MinValue }
                }
            };
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("infinity", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("infinity", reader[1]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", reader[2]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", reader[3]);
        }

        [SkippableFact]
        public async Task TimeTz()
        {
            await using var conn = await OpenConnectionAsync();
            var time = new LocalTime(1, 2, 3, 4).PlusNanoseconds(5000);
            var offset = Offset.FromHoursAndMinutes(3, 30) + Offset.FromSeconds(5);
            var expected = new OffsetTime(time, offset);
            var dateTimeOffset = new DateTimeOffset(0001, 01, 02, 03, 43, 20, TimeSpan.FromHours(3));
            var dateTime = dateTimeOffset.DateTime;

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.TimeTz) { Value = expected });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p2", Value = expected });
            cmd.Parameters.Add(new OpenGaussParameter("p3", OpenGaussDbType.TimeTz) { Value = dateTimeOffset });
            cmd.Parameters.Add(new OpenGaussParameter("p4", dateTimeOffset));

            using var reader = cmd.ExecuteReader();
            reader.Read();

            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(typeof(OffsetTime), reader.GetFieldType(i));
                Assert.Equal(expected, reader.GetFieldValue<OffsetTime>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
            }
            for (var i = 2; i < 4; i++)
            {
                Assert.Equal(dateTimeOffset, reader.GetFieldValue<DateTimeOffset>(i));
            }
        }

        #region Support

        protected override async ValueTask<OpenGaussConnection> OpenConnectionAsync(string? connectionString = null)
        {
            var conn = new OpenGaussConnection(connectionString ?? ConnectionString);
            await conn.OpenAsync();
            conn.TypeMapper.UseNodaTime();
            return conn;
        }

        protected override OpenGaussConnection OpenConnection(string? connectionString = null)
            => throw new NotSupportedException();

        public void Setup()
        {
#if DEBUG
            Internal.NodaTimeUtils.LegacyTimestampBehavior = true;
            Util.Statics.LegacyTimestampBehavior = true;
#else
            Skip.If(true,
                "Legacy NodaTime tests rely on the OpenGaussConnector.EnableLegacyTimestampBehavior AppContext switch and can only be run in DEBUG builds");
#endif

        }

        public void Teardown()
        {
#if DEBUG
            Internal.NodaTimeUtils.LegacyTimestampBehavior = false;
            Util.Statics.LegacyTimestampBehavior = false;
#endif
        }

        #endregion Support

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

        public static IEnumerable<object[]> TimestamptzParametersRows => TimestamptzParameters.Select(p => new object[] { p });

    }
}
