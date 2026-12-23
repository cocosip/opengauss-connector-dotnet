using System.Linq;
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using NodaTime;
using OpenGaussConnector.Tests;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;

// ReSharper disable AccessToModifiedClosure
// ReSharper disable AccessToDisposedClosure

namespace OpenGaussConnector.NodaTime.Tests
{
    // Since this test suite manipulates TimeZone, it is incompatible with multiplexing
    public class NodaTimeTests : TestBase
    {
        #region Timestamp without time zone

        public static readonly object[][] TimestampValues =
        {
            new object[] { new LocalDateTime(1998, 4, 12, 13, 26, 38, 789), "1998-04-12 13:26:38.789" },
            new object[] { new LocalDateTime(2015, 1, 27, 8, 45, 12, 345), "2015-01-27 08:45:12.345" },
            new object[] { new LocalDateTime(1999, 12, 31, 23, 59, 59, 999).PlusNanoseconds(456000), "1999-12-31 23:59:59.999456" }};

        [SkippableTheory]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamp_read(LocalDateTime localDateTime, string s)
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand($"SELECT '{s}'::timestamp without time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("timestamp without time zone", reader.GetDataTypeName(0));
            Assert.Equal(typeof(LocalDateTime), reader.GetFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(localDateTime, reader[0]);
            Assert.Equal(localDateTime, reader.GetFieldValue<LocalDateTime>(0));
            Assert.Equal(localDateTime.ToDateTimeUnspecified(), reader.GetDateTime(0));
            Assert.Equal(localDateTime.ToDateTimeUnspecified(), reader.GetFieldValue<DateTime>(0));

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<Instant>(0));
            }

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<ZonedDateTime>(0));
            }


            // Internal PostgreSQL representation, for out-of-range values.
            Assert.Null(Record.Exception(() => reader.GetInt64(0)));
        }

        [SkippableTheory]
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

        static OpenGaussParameter[] TimestampParameters
        {
            get
            {
                var localDateTime = new LocalDateTime(1998, 4, 12, 13, 26, 38);

                return new OpenGaussParameter[]
                {
                    new() { Value = localDateTime },
                    new() { Value = localDateTime, OpenGaussDbType = OpenGaussDbType.Timestamp },
                    new() { Value = localDateTime, DbType = DbType.DateTime2 },
                    new() { Value = localDateTime.ToDateTimeUnspecified() },
                    new() { Value = DateTime.SpecifyKind(localDateTime.ToDateTimeUnspecified(), DateTimeKind.Local) },
                    new() { Value = -54297202000000L, OpenGaussDbType = OpenGaussDbType.Timestamp }
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(TimestampParametersRows))]
        public async Task Timestamp_resolution(OpenGaussParameter parameter)
        {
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

        static OpenGaussParameter[] TimestampInvalidParameters
            => new OpenGaussParameter[]
            {
                new() { Value = new LocalDateTime().InUtc().ToInstant(), OpenGaussDbType = OpenGaussDbType.Timestamp },
                new() { Value = new DateTimeOffset(), OpenGaussDbType = OpenGaussDbType.Timestamp },
                new() { Value = DateTime.UtcNow, OpenGaussDbType = OpenGaussDbType.Timestamp }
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

        #endregion Timestamp without time zone

        #region Timestamp with time zone

        [SkippableTheory]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamptz_read(LocalDateTime expectedLocalDateTime, string s)
        {
            var expectedInstance = expectedLocalDateTime.InUtc().ToInstant();

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand($"SELECT '{s}+00'::timestamp with time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("timestamp with time zone", reader.GetDataTypeName(0));
            Assert.Equal(typeof(Instant), reader.GetFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedInstance, reader[0]);
            Assert.Equal(expectedInstance, reader.GetFieldValue<Instant>(0));
            Assert.Equal(expectedInstance.InUtc(), reader.GetFieldValue<ZonedDateTime>(0));
            Assert.Equal(expectedInstance.WithOffset(Offset.Zero), reader.GetFieldValue<OffsetDateTime>(0));
            Assert.Equal(expectedInstance.ToDateTimeUtc(), reader.GetFieldValue<DateTime>(0));
            Assert.Equal(expectedInstance.ToDateTimeOffset(), reader.GetFieldValue<DateTimeOffset>(0));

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

        public static readonly object[][] TimestampTzValues =
        {
            new object[] { new LocalDateTime(1998, 4, 12, 13, 26, 38, 789), "1998-04-12 15:26:38.789+02" },
            new object[] { new LocalDateTime(2015, 1, 27, 8, 45, 12, 345), "2015-01-27 09:45:12.345+01" },
            new object[] { new LocalDateTime(1999, 12, 31, 23, 59, 59, 999).PlusNanoseconds(456000), "2000-01-01 00:59:59.999456+01" },
        };

        [SkippableTheory]
        [MemberData(nameof(TimestampTzValues))]
        public async Task Timestamptz_write_values(LocalDateTime localDateTime, string expected)
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters = { new() { Value = localDateTime.InUtc().ToInstant(), OpenGaussDbType = OpenGaussDbType.TimestampTz } }
            };

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, await cmd.ExecuteScalarAsync());
        }

        static OpenGaussParameter[] TimestamptzParameters
        {
            get
            {
                var localDateTime = new LocalDateTime(1998, 4, 12, 13, 26, 38);
                var instance = localDateTime.InUtc().ToInstant();

                return new OpenGaussParameter[]
                {
                    new() { Value = instance },
                    new() { Value = instance, OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = instance, DbType = DbType.DateTimeOffset },
                    new() { Value = instance.InUtc() },
                    new() { Value = instance.WithOffset(Offset.Zero) },
                    new() { Value = instance.InUtc().ToDateTimeUtc() },
                    new() { Value = instance.ToDateTimeOffset() },
                    new() { Value = -54297202000000L, OpenGaussDbType = OpenGaussDbType.TimestampTz }
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(TimestamptzParametersRows))]
        public async Task Timestamptz_resolution(OpenGaussParameter parameter)
        {
            await using var conn = await OpenConnectionAsync();
            conn.TypeMapper.Reset();
            conn.TypeMapper.UseNodaTime();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("timestamp with time zone", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("1998-04-12 15:26:38+02", reader[1]); // We set TimeZone to Europe/Berlin below
        }

        public static readonly object[][] TimestamptzInvalidParameters =
        {
            new object[] { new LocalDateTime() },
            new object[] { new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Local) },
            new object[] { new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Unspecified) },
            new object[] { new DateTimeOffset(new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Unspecified), TimeSpan.FromHours(2)) },

            // We only support ZonedDateTime and OffsetDateTime in UTC
            new object[] { new LocalDateTime().InUtc().ToInstant().InZone(DateTimeZoneProviders.Tzdb["America/New_York"]) },
            new object[] { new LocalDateTime().WithOffset(Offset.FromHours(1)) }};

        [SkippableTheory]
        [MemberData(nameof(TimestamptzInvalidParameters))]
        public async Task Timestamptz_resolution_failure(object value)
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters = { new() { OpenGaussDbType = OpenGaussDbType.TimestampTz, Value = value } }
            };

            {
                var __ex = Assert.ThrowsAsync<InvalidCastException>(() => cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

        }

        public static object[][] Timestamptz_range_read_values
        {
            get
            {
                var (start, end) = (
                    new LocalDateTime(2020, 1, 1, 12, 0, 0).InUtc().ToInstant(),
                    new LocalDateTime(2020, 1, 5, 12, 0, 0).InUtc().ToInstant());

                return new[]
                {
                    new object[] { "[2020-01-01 12:00:00Z,2020-01-05 12:00:00Z)",
                            new Interval(start, end),
                            new OpenGaussRange<Instant>(start, true, end, false) },

                    new object[] { "(2020-01-01 12:00:00Z,2020-01-05 12:00:00Z]",
                            new Interval(start + Duration.Epsilon, end + Duration.Epsilon),
                            new OpenGaussRange<Instant>(start, false, end, true) },

                    new object[] { "(,]",
                            new Interval(null, null),
                            new OpenGaussRange<Instant>(default, false, true, default, false, true) }};
            }
        }

        [SkippableTheory]
        [MemberData(nameof(Timestamptz_range_read_values))]
        public async Task Timestamptz_range_read(string sql, Interval interval, OpenGaussRange<Instant> range)
        {
            // NodaTime Interval is exclusive at the end, and PostgreSQL tstzrange is a non-discrete range.
            // This means that we need to manually patch up incoming ranges by adding/removing an epsilon.
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand($"SELECT '{sql}'::tstzrange", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("tstzrange", reader.GetDataTypeName(0));
            Assert.Equal(typeof(Interval), reader.GetFieldType(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(interval, reader.GetValue(0));
            Assert.Equal(interval, reader.GetFieldValue<Interval>(0));
            Assert.Equal(range, reader.GetFieldValue<OpenGaussRange<Instant>>(0));
            Assert.Equal(new OpenGaussRange<ZonedDateTime>(
                range.LowerBound.InUtc(), range.LowerBoundIsInclusive, range.LowerBoundInfinite,
                range.UpperBound.InUtc(), range.UpperBoundIsInclusive, range.UpperBoundInfinite), reader.GetFieldValue<OpenGaussRange<ZonedDateTime>>(0));
            Assert.Equal(new OpenGaussRange<OffsetDateTime>(
                    range.LowerBound.WithOffset(Offset.Zero), range.LowerBoundIsInclusive, range.LowerBoundInfinite,
                    range.UpperBound.WithOffset(Offset.Zero), range.UpperBoundIsInclusive, range.UpperBoundInfinite), reader.GetFieldValue<OpenGaussRange<OffsetDateTime>>(0));
            Assert.Equal(new OpenGaussRange<DateTime>(
                    range.LowerBound.ToDateTimeUtc(), range.LowerBoundIsInclusive, range.LowerBoundInfinite,
                    range.UpperBound.ToDateTimeUtc(), range.UpperBoundIsInclusive, range.UpperBoundInfinite), reader.GetFieldValue<OpenGaussRange<DateTime>>(0));
            Assert.Equal(new OpenGaussRange<DateTimeOffset>(
                    range.LowerBound.ToDateTimeOffset(), range.LowerBoundIsInclusive, range.LowerBoundInfinite,
                    range.UpperBound.ToDateTimeOffset(), range.UpperBoundIsInclusive, range.UpperBoundInfinite), reader.GetFieldValue<OpenGaussRange<DateTimeOffset>>(0));
        }

        static OpenGaussParameter[] Timestamptz_range_resolution_values
        {
            get
            {
                var (start, end) = (
                    new LocalDateTime(2020, 1, 1, 12, 0, 0).InUtc().ToInstant(),
                    new LocalDateTime(2020, 1, 5, 12, 0, 0).InUtc().ToInstant());

                return new OpenGaussParameter[]
                {
                    new() { Value = new Interval(start, end) },
                    new() { Value = new Interval(start, end), OpenGaussDbType = OpenGaussDbType.TimestampTzRange},
                    new() { Value = new OpenGaussRange<Instant>(start, true, end, false) },
                    new() { Value = new OpenGaussRange<ZonedDateTime>(start.InUtc(), true, end.InUtc(), false) },
                    new() { Value = new OpenGaussRange<OffsetDateTime>(start.WithOffset(Offset.Zero), true, end.WithOffset(Offset.Zero), false) }
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(Timestamptz_range_resolution_valuesRows))]
        public async Task Timestamptz_range_resolution(OpenGaussParameter parameter)
        {
            await using var conn = await OpenConnectionAsync();
            conn.TypeMapper.Reset();
            conn.TypeMapper.UseNodaTime();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("tstzrange", reader[0]);
            // We set TimeZone to Europe/Berlin below
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(@"[""2020-01-01 13:00:00+01"",""2020-01-05 13:00:00+01"")", reader[1]);
        }

        [SkippableFact]
        public async Task Timestamptz_multirange_read()
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");

            var start1 = new LocalDateTime(2020, 1, 1, 12, 0, 0).InUtc().ToInstant();
            var end1 = new LocalDateTime(2020, 1, 5, 12, 0, 0).InUtc().ToInstant();

            var start2 = new LocalDateTime(2020, 1, 7, 12, 0, 0).InUtc().ToInstant();
            var end2 = new LocalDateTime(2020, 1, 10, 12, 0, 0).InUtc().ToInstant();

            await using var cmd = new OpenGaussCommand(@"
SELECT '{[""2020-01-01 12:00:00Z"",""2020-01-05 12:00:00Z""), (""2020-01-07 12:00:00Z"",""2020-01-10 12:00:00Z""]}'::tstzmultirange", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("tstzmultirange", reader.GetDataTypeName(0));
            Assert.Equal(typeof(Interval[]), reader.GetFieldType(0));

            var intervalMultirange = new Interval[]
            {
                new(start1, end1),
                new(start2 + Duration.Epsilon, end2 + Duration.Epsilon)
            };
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(intervalMultirange, reader.GetValue(0));
            Assert.Equal(intervalMultirange, reader.GetFieldValue<Interval[]>(0));
            Assert.Equal(intervalMultirange, reader.GetFieldValue<List<Interval>>(0));

            var instantMultirange = new OpenGaussRange<Instant>[]
            {
                new(start1, true, end1, false),
                new(start2, false, end2, true)
            };
            Assert.Equal(instantMultirange, reader.GetFieldValue<OpenGaussRange<Instant>[]>(0));
            Assert.Equal(instantMultirange, reader.GetFieldValue<List<OpenGaussRange<Instant>>>(0));

            var zonedDateTimeMultirange = new OpenGaussRange<ZonedDateTime>[]
            {
                new(start1.InUtc(), true, end1.InUtc(), false),
                new(start2.InUtc(), false, end2.InUtc(), true)
            };
            Assert.Equal(zonedDateTimeMultirange, reader.GetFieldValue<OpenGaussRange<ZonedDateTime>[]>(0));
            Assert.Equal(zonedDateTimeMultirange, reader.GetFieldValue<List<OpenGaussRange<ZonedDateTime>>>(0));

            var offsetDateTimeMultirange = new OpenGaussRange<OffsetDateTime>[]
            {
                new(start1.WithOffset(Offset.Zero), true, end1.WithOffset(Offset.Zero), false),
                new(start2.WithOffset(Offset.Zero), false, end2.WithOffset(Offset.Zero), true)
            };
            Assert.Equal(offsetDateTimeMultirange, reader.GetFieldValue<OpenGaussRange<OffsetDateTime>[]>(0));
            Assert.Equal(offsetDateTimeMultirange, reader.GetFieldValue<List<OpenGaussRange<OffsetDateTime>>>(0));
        }

        static OpenGaussParameter[] Timestamptz_multirange_resolution_parameters
        {
            get
            {
                var start1 = new LocalDateTime(2020, 1, 1, 12, 0, 0).InUtc().ToInstant();
                var end1 = new LocalDateTime(2020, 1, 5, 12, 0, 0).InUtc().ToInstant();

                var start2 = new LocalDateTime(2020, 1, 7, 12, 0, 0).InUtc().ToInstant();
                var end2 = new LocalDateTime(2020, 1, 10, 12, 0, 0).InUtc().ToInstant();

                var intervalMultirange = new Interval[]
                {
                    new(start1, end1),
                    new(start2, end2)
                };

                return new OpenGaussParameter[]
                {
                    new() { Value = intervalMultirange },
                    new() { Value = intervalMultirange, OpenGaussDbType = OpenGaussDbType.TimestampTzMultirange },
                    new() { Value = new OpenGaussRange<Instant>[]
                    {
                        new(start1, true, end1, false),
                        new(start2, true, end2, false)
                    }},
                    new() { Value = new OpenGaussRange<ZonedDateTime>[]
                    {
                        new(start1.InUtc(), true, end1.InUtc(), false),
                        new(start2.InUtc(), true, end2.InUtc(), false)
                    }},
                    new() { Value = new OpenGaussRange<OffsetDateTime>[]
                    {
                        new(start1.WithOffset(Offset.Zero), true, end1.WithOffset(Offset.Zero), false),
                        new(start2.WithOffset(Offset.Zero), true, end2.WithOffset(Offset.Zero), false)
                    }}
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(Timestamptz_multirange_resolution_parametersRows))]
        public async Task Timestamptz_multirange_resolution(OpenGaussParameter parameter)
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");
            conn.TypeMapper.Reset();
            conn.TypeMapper.UseNodaTime();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("tstzmultirange", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(@"{[""2020-01-01 13:00:00+01"",""2020-01-05 13:00:00+01""),[""2020-01-07 13:00:00+01"",""2020-01-10 13:00:00+01"")}", reader[1]);
        }

        #endregion Timestamp with time zone

        #region Date

#pragma warning disable 618 // OpenGaussDate is obsolete, remove in 7.0

        [SkippableFact]
        public async Task Date()
        {
            await using var conn = await OpenConnectionAsync();
            var localDate = new LocalDate(2002, 3, 4);
            var dateTime = new DateTime(localDate.Year, localDate.Month, localDate.Day);

            using (var cmd = new OpenGaussCommand("CREATE TEMP TABLE data (d1 DATE, d2 DATE, d3 DATE, d4 DATE, d5 DATE)", conn))
                cmd.ExecuteNonQuery();

            using (var cmd = new OpenGaussCommand("INSERT INTO data VALUES (@p1, @p2, @p3, @p4, @p5)", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Date) { Value = localDate });
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p2", Value = localDate });
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p3", Value = new LocalDate(-5, 3, 3) });
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p4", Value = dateTime });
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p5", Value = dateTime, OpenGaussDbType = OpenGaussDbType.Date });
                cmd.ExecuteNonQuery();
            }

            using (var cmd = new OpenGaussCommand("SELECT d1::TEXT, d2::TEXT, d3::TEXT, d4::TEXT, d5::TEXT FROM data", conn))
            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("2002-03-04", reader.GetValue(0));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("2002-03-04", reader.GetValue(1));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("0006-03-03 BC", reader.GetValue(2));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("2002-03-04", reader.GetValue(3));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("2002-03-04", reader.GetValue(4));
            }

            using (var cmd = new OpenGaussCommand("SELECT * FROM data", conn))
            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();

                Assert.Equal(typeof(LocalDate), reader.GetFieldType(0));
                Assert.Equal(localDate, reader.GetFieldValue<LocalDate>(0));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(localDate, reader.GetValue(0));
                Assert.Equal(dateTime, reader.GetDateTime(0));
                Assert.Equal(new OpenGaussDate(localDate.Year, localDate.Month, localDate.Day), reader.GetDate(0));
                Assert.Equal(new LocalDate(-5, 3, 3), reader.GetFieldValue<LocalDate>(2));
                Assert.Equal(dateTime, reader.GetFieldValue<DateTime>(3));
                Assert.Equal(dateTime, reader.GetDateTime(4));

                // Internal PostgreSQL representation, for out-of-range values.
                Assert.Null(Record.Exception(() => reader.GetInt32(0)));
            }
        }

#pragma warning restore 618 // OpenGaussDate is obsolete, remove in 7.0

#if NET6_0_OR_GREATER
        [SkippableFact]
        public async Task Date_DateOnly()
        {
            await using var conn = await OpenConnectionAsync();
            var localDate = new LocalDate(2002, 3, 4);
            var dateOnly = new DateOnly(2002, 3, 4);

            using (var cmd = new OpenGaussCommand("CREATE TEMP TABLE data (d1 DATE)", conn))
                cmd.ExecuteNonQuery();

            using (var cmd = new OpenGaussCommand("INSERT INTO data VALUES (@p1)", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p1", Value = dateOnly });
                cmd.ExecuteNonQuery();
            }

            using (var cmd = new OpenGaussCommand("SELECT d1::TEXT FROM data", conn))
            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("2002-03-04", reader.GetValue(0));
            }

            using (var cmd = new OpenGaussCommand("SELECT * FROM data", conn))
            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();

                Assert.Equal(typeof(LocalDate), reader.GetFieldType(0));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(localDate, reader.GetValue(0));
                Assert.Equal(dateOnly, reader.GetFieldValue<DateOnly>(0));
            }
        }
#endif

        #endregion Date

        #region Time

        [SkippableFact]
        public async Task Time()
        {
            await using var conn = await OpenConnectionAsync();
            var expected = new LocalTime(1, 2, 3, 4).PlusNanoseconds(5000);
            var timeSpan = new TimeSpan(0, 1, 2, 3, 4).Add(TimeSpan.FromTicks(50));

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Time) { Value = expected });
            cmd.Parameters.Add(new OpenGaussParameter("p2", DbType.Time) { Value = expected });
            cmd.Parameters.Add(new OpenGaussParameter("p3", DbType.Time) { Value = timeSpan });
            using var reader = cmd.ExecuteReader();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(LocalTime), reader.GetFieldType(i));
                Assert.Equal(expected, reader.GetFieldValue<LocalTime>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
                Assert.Equal(timeSpan, reader.GetTimeSpan(i));
            }
        }

#if NET6_0_OR_GREATER
        [SkippableFact]
        public async Task Time_TimeOnly()
        {
            await using var conn = await OpenConnectionAsync();
            var timeOnly = new TimeOnly(1, 2, 3, 500);
            var localTime = new LocalTime(1, 2, 3, 500);

            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p1", Value = timeOnly });

            using var reader = cmd.ExecuteReader();
            reader.Read();

            Assert.Equal(typeof(LocalTime), reader.GetFieldType(0));
            Assert.Equal(timeOnly, reader.GetFieldValue<TimeOnly>(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(localTime, reader.GetValue(0));
        }
#endif

        #endregion Time

        #region Time with time zone

        [SkippableFact]
        public async Task TimeTz()
        {
            await using var conn = await OpenConnectionAsync();
            var time = new LocalTime(1, 2, 3, 4).PlusNanoseconds(5000);
            var offset = Offset.FromHoursAndMinutes(3, 30) + Offset.FromSeconds(5);
            var expected = new OffsetTime(time, offset);
            var dateTimeOffset = new DateTimeOffset(0001, 01, 02, 03, 43, 20, TimeSpan.FromHours(3));

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.TimeTz) { Value = expected });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p2", Value = expected });
            cmd.Parameters.Add(new OpenGaussParameter("p3", OpenGaussDbType.TimeTz) { Value = dateTimeOffset });

            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();

                for (var i = 0; i < 2; i++)
                {
                    Assert.Equal(typeof(OffsetTime), reader.GetFieldType(i));
                    Assert.Equal(expected, reader.GetFieldValue<OffsetTime>(i));
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
                }
            }

            cmd.CommandText = "SELECT @p";
            cmd.Parameters.Clear();
            cmd.Parameters.Add(new("p", OpenGaussDbType.TimeTz) { Value = DateTime.UtcNow });
            {
                var __ex = Assert.Throws<InvalidCastException>(() => cmd.ExecuteReader());
            }


            cmd.Parameters.Clear();
            cmd.Parameters.Add(new("p", OpenGaussDbType.TimeTz) { Value = TimeSpan.Zero });
            {
                var __ex = Assert.Throws<InvalidCastException>(() => cmd.ExecuteReader());
            }

        }

        #endregion Time with time zone

        #region Interval

        [SkippableFact]
        public async Task Interval_as_Period()
        {
            // PG has microsecond precision, so sub-microsecond values are stripped
            var expectedPeriod = new PeriodBuilder
            {
                Years = 1,
                Months = 2,
                Weeks = 3,
                Days = 4,
                Hours = 5,
                Minutes = 6,
                Seconds = 7,
                Milliseconds = 8,
                Nanoseconds = 9000
            }.Build().Normalize();

            await using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Interval) { Value = expectedPeriod });
            cmd.Parameters.AddWithValue("p2", expectedPeriod);
            using var reader = cmd.ExecuteReader();
            reader.Read();

            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(typeof(Period), reader.GetFieldType(i));
                Assert.Equal(expectedPeriod, reader.GetFieldValue<Period>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedPeriod, reader.GetValue(i));
            }
        }

        [SkippableFact]
        public async Task Interval_as_Duration()
        {
            await using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);

            // PG has microsecond precision, so sub-microsecond values are stripped
            var expected = Duration.FromDays(5) + Duration.FromMinutes(4) + Duration.FromSeconds(3) + Duration.FromMilliseconds(2) +
                           Duration.FromNanoseconds(1500);

            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Interval) { Value = expected });
            cmd.Parameters.AddWithValue("p2", expected);
            using var reader = cmd.ExecuteReader();
            reader.Read();
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(typeof(Period), reader.GetFieldType(i));
                Assert.Equal(expected - Duration.FromNanoseconds(500), reader.GetFieldValue<Duration>(i));
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3438")]
        public async Task Bug3438()
        {
            await using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);

            var expected = Duration.FromSeconds(2148);

            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Interval) { Value = expected });
            cmd.Parameters.AddWithValue("p2", expected);
            using var reader = cmd.ExecuteReader();
            reader.Read();
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(typeof(Period), reader.GetFieldType(i));
            }
        }

        [SkippableFact]
        public async Task Interval_as_TimeSpan()
        {
            var expected = new TimeSpan(1, 2, 3, 4, 5);
            await using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);

            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Interval) { Value = expected });
            cmd.Parameters.AddWithValue("p2", expected);
            using var reader = cmd.ExecuteReader();
            reader.Read();

            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(expected, reader.GetTimeSpan(i));
                Assert.Equal(expected, reader.GetFieldValue<TimeSpan>(i));
            }
        }

        //[Test]
        public async Task Interval_as_Duration_with_months_fails()
        {
            await using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT make_interval(months => 2)", conn);
            using var reader = cmd.ExecuteReader();
            reader.Read();

            {
                var __ex = Assert.Throws<OpenGaussException>(() => reader.GetFieldValue<Duration>(0));
                Assert.Equal("Cannot read PostgreSQL interval with non-zero months to NodaTime Duration. Try reading as a NodaTime Period instead.", __ex.Message);
            }

        }

        [SkippableFact]
        public async Task Interval_as_OpenGaussInterval()
        {
            var expected = new OpenGaussInterval(0, 1, 7384005000);
            await using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);

            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Interval) { Value = expected });
            cmd.Parameters.AddWithValue("p2", expected);
            using var reader = cmd.ExecuteReader();
            reader.Read();

            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(expected, reader.GetFieldValue<OpenGaussInterval>(i));
            }
        }

        #endregion Interval

        #region DateInterval

        [SkippableFact]
        public async Task Date_range_read()
        {
            var dateInterval = new DateInterval(new(2020, 1, 1), new(2020, 1, 5));

            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT '[2020-01-01,2020-01-05]'::daterange", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("daterange", reader.GetDataTypeName(0));
            Assert.Equal(typeof(DateInterval), reader.GetFieldType(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateInterval, reader.GetValue(0));
            Assert.Equal(dateInterval, reader.GetFieldValue<DateInterval>(0));
            Assert.Equal(new OpenGaussRange<LocalDate>(new(2020, 1, 1), true, new(2020, 1, 6), false), reader.GetFieldValue<OpenGaussRange<LocalDate>>(0));
#if NET6_0_OR_GREATER
            Assert.Equal(new OpenGaussRange<DateOnly>(new(2020, 1, 1), true, new(2020, 1, 6), false), reader.GetFieldValue<OpenGaussRange<DateOnly>>(0));
#endif
        }

        static OpenGaussParameter[] DaterangeParameters
        {
            get
            {
                var dateInterval = new DateInterval(new(2020, 1, 1), new(2020, 1, 5));
                var range = new OpenGaussRange<LocalDate>(new(2020, 1, 1), new(2020, 1, 5));

                return new OpenGaussParameter[]
                {
                    new() { Value = dateInterval },
                    new() { Value = range },
                    new() { Value = dateInterval, OpenGaussDbType = OpenGaussDbType.DateRange },
                    new() { Value = range, OpenGaussDbType = OpenGaussDbType.DateRange },
#if NET6_0_OR_GREATER
                    new() { Value = new OpenGaussRange<DateOnly>(new(2020, 1, 1), new(2020, 1, 5)) },
                    new() { Value = new OpenGaussRange<DateOnly>(new(2020, 1, 1), new(2020, 1, 5)), OpenGaussDbType = OpenGaussDbType.DateRange },
#endif
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(DaterangeParametersRows))]
        public async Task Date_range_resolution(OpenGaussParameter parameter)
        {
            await using var conn = await OpenConnectionAsync();
            conn.TypeMapper.Reset();
            conn.TypeMapper.UseNodaTime();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("daterange", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("[2020-01-01,2020-01-06)", reader[1]);
        }

        [SkippableFact]
        public async Task Date_multirange_read()
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");

            var dateIntervalMultirange = new DateInterval[]
            {
                new(new(2020, 1, 1), new(2020, 1, 5)),
                new(new(2020, 1, 7), new(2020, 1, 10))
            };
            var rangeMultirange = new OpenGaussRange<LocalDate>[]
            {
                new(new(2020, 1, 1), true, new(2020, 1, 6), false),
                new(new(2020, 1, 7), true, new(2020, 1, 11), false)
            };

            await using var cmd = new OpenGaussCommand("SELECT '{[2020-01-01,2020-01-05], [2020-01-07,2020-01-10]}'::datemultirange", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("datemultirange", reader.GetDataTypeName(0));
            Assert.Equal(typeof(DateInterval[]), reader.GetFieldType(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateIntervalMultirange, reader.GetValue(0));
            Assert.Equal(dateIntervalMultirange, reader.GetFieldValue<DateInterval[]>(0));
            Assert.Equal(dateIntervalMultirange, reader.GetFieldValue<List<DateInterval>>(0));
            Assert.Equal(rangeMultirange, reader.GetFieldValue<OpenGaussRange<LocalDate>[]>(0));
            Assert.Equal(rangeMultirange, reader.GetFieldValue<List<OpenGaussRange<LocalDate>>>(0));
        }

        static OpenGaussParameter[] DatemultirangeParameters
        {
            get
            {
                var dateIntervalMultirange = new DateInterval[]
                {
                    new(new(2020, 1, 1), new(2020, 1, 5)),
                    new(new(2020, 1, 7), new(2020, 1, 10))
                };
                var rangeMultirange = new OpenGaussRange<LocalDate>[]
                {
                    new(new(2020, 1, 1), true, new(2020, 1, 6), false),
                    new(new(2020, 1, 7), true, new(2020, 1, 11), false)
                };

                return new OpenGaussParameter[]
                {
                    new() { Value = dateIntervalMultirange },
                    new() { Value = rangeMultirange },
                    new() { Value = dateIntervalMultirange, OpenGaussDbType = OpenGaussDbType.DateMultirange },
                    new() { Value = rangeMultirange, OpenGaussDbType = OpenGaussDbType.DateMultirange }
                };
            }
        }

        [SkippableTheory]
        [MemberData(nameof(DatemultirangeParametersRows))]
        public async Task Date_multirange_resolution(OpenGaussParameter parameter)
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");
            conn.TypeMapper.Reset();
            conn.TypeMapper.UseNodaTime();

            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("datemultirange", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("{[2020-01-01,2020-01-06),[2020-01-07,2020-01-11)}", reader[1]);
        }

        #endregion DateInterval

        #region Support

        protected override async ValueTask<OpenGaussConnection> OpenConnectionAsync(string? connectionString = null)
        {
            var conn = await base.OpenConnectionAsync(connectionString);
            conn.TypeMapper.UseNodaTime();
            await conn.ExecuteNonQueryAsync("SET TimeZone='Europe/Berlin'");
            return conn;
        }

        protected override OpenGaussConnection OpenConnection(string? connectionString = null)
            => throw new NotSupportedException();

        #endregion Support
        public static IEnumerable<object[]> TimestampParametersRows => TimestampParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> TimestampInvalidParametersRows => TimestampInvalidParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> TimestamptzParametersRows => TimestamptzParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> Timestamptz_range_resolution_valuesRows => Timestamptz_range_resolution_values.Select(p => new object[] { p });

        public static IEnumerable<object[]> Timestamptz_multirange_resolution_parametersRows => Timestamptz_multirange_resolution_parameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> DaterangeParametersRows => DaterangeParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> DatemultirangeParametersRows => DatemultirangeParameters.Select(p => new object[] { p });

    }
}