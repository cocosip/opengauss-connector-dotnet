using System.Collections.Generic;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

#pragma warning disable 618 // OpenGaussDateTime, OpenGaussDate and OpenGaussTimespan are obsolete, remove in 7.0

namespace OpenGaussConnector.Tests.Types
{
    // Since this test suite manipulates TimeZone, it is incompatible with multiplexing
    public class DateTimeTests : TestBase
    {
        #region Date

        [SkippableFact]
        public async Task Date()
        {
            using var conn = await OpenConnectionAsync();
            var dateTime = new DateTime(2002, 3, 4, 0, 0, 0, 0, DateTimeKind.Unspecified);
            var opengaussDate = new OpenGaussDate(dateTime);

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Date) { Value = opengaussDate };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = opengaussDate };
            Assert.Equal(OpenGaussDbType.Date, p2.OpenGaussDbType);
            Assert.Equal(DbType.Date, p2.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                // Regular type (DateTime)
                Assert.Equal(typeof(DateTime), reader.GetFieldType(i));
                Assert.Equal(dateTime, reader.GetDateTime(i));
                Assert.Equal(dateTime, reader.GetFieldValue<DateTime>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateTime, reader[i]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateTime, reader.GetValue(i));

                // Provider-specific type (OpenGaussDate)
                Assert.Equal(opengaussDate, reader.GetDate(i));
                Assert.Equal(typeof(OpenGaussDate), reader.GetProviderSpecificFieldType(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(opengaussDate, reader.GetProviderSpecificValue(i));
                Assert.Equal(opengaussDate, reader.GetFieldValue<OpenGaussDate>(i));

                // Internal PostgreSQL representation, for out-of-range values.
                Assert.Null(Record.Exception(() => reader.GetInt32(0)));
            }
        }

#if NET6_0_OR_GREATER
        [SkippableFact]
        public async Task Date_DateOnly()
        {
            using var conn = await OpenConnectionAsync();
            var dateOnly = new DateOnly(2002, 3, 4);
            var dateTime = dateOnly.ToDateTime(default);

            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            var p1 = new OpenGaussParameter { ParameterName = "p1", Value = dateOnly };
            Assert.Equal(OpenGaussDbType.Date, p1.OpenGaussDbType);
            Assert.Equal(DbType.Date, p1.DbType);
            cmd.Parameters.Add(p1);

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            Assert.Equal(dateOnly, reader.GetFieldValue<DateOnly>(0));
            Assert.Equal(typeof(DateTime), reader.GetFieldType(0));
            Assert.Equal(dateTime, reader.GetDateTime(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateTime, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateTime, reader.GetValue(0));
        }

        [SkippableFact]
        public async Task Date_DateOnly_range()
        {
            using var conn = await OpenConnectionAsync();
            var range = new OpenGaussRange<DateOnly>(new(2002, 3, 4), true, new(2002, 3, 6), false);

            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            var p1 = new OpenGaussParameter { ParameterName = "p1", Value = range };
            Assert.Equal(OpenGaussDbType.DateRange, p1.OpenGaussDbType);
            Assert.Equal(DbType.Object, p1.DbType);
            cmd.Parameters.Add(p1);

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            Assert.Equal(range, reader.GetFieldValue<OpenGaussRange<DateOnly>>(0));
        }
#endif

        #endregion

        #region Time

        [SkippableFact]
        public async Task Time()
        {
            using var conn = await OpenConnectionAsync();
            var expected = new TimeSpan(0, 10, 45, 34, 500);

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Time) { Value = expected });
            cmd.Parameters.Add(new OpenGaussParameter("p2", DbType.Time) { Value = expected });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(TimeSpan), reader.GetFieldType(i));
                Assert.Equal(expected, reader.GetTimeSpan(i));
                Assert.Equal(expected, reader.GetFieldValue<TimeSpan>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader[i]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
            }
        }

#if NET6_0_OR_GREATER
        [SkippableFact]
        public async Task Time_TimeOnly()
        {
            using var conn = await OpenConnectionAsync();
            var timeOnly = new TimeOnly(10, 45, 34, 500);
            var timeSpan = timeOnly.ToTimeSpan();

            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p1", Value = timeOnly });

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            Assert.Equal(timeOnly, reader.GetFieldValue<TimeOnly>(0));
            Assert.Equal(typeof(TimeSpan), reader.GetFieldType(0));
            Assert.Equal(timeSpan, reader.GetTimeSpan(0));
            Assert.Equal(timeSpan, reader.GetFieldValue<TimeSpan>(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(timeSpan, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(timeSpan, reader.GetValue(0));
        }
#endif

        #endregion

        #region Time with timezone

        [SkippableFact]
        public async Task TimeTz()
        {
            using var conn = await OpenConnectionAsync();
            var tzOffset = TimeZoneInfo.Local.BaseUtcOffset;
            if (tzOffset == TimeSpan.Zero)
                Skip.If(true, "Test cannot run when machine timezone is UTC");

            // Note that the date component of the below is ignored
            var dto = new DateTimeOffset(5, 5, 5, 13, 3, 45, 510, tzOffset);

            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.TimeTz, dto);
            Assert.True(cmd.Parameters.All(p => p.DbType == DbType.Object));

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(DateTimeOffset), reader.GetFieldType(i));
                Assert.Equal(new DateTimeOffset(1, 1, 2, dto.Hour, dto.Minute, dto.Second, dto.Millisecond, dto.Offset), reader.GetFieldValue<DateTimeOffset>(i));
                Assert.Equal(typeof(DateTimeOffset), reader.GetFieldType(i));
            }
        }

        [SkippableFact]
        public async Task TimeTz_before_utc_zero()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT TIME WITH TIME ZONE '01:00:00+02'", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(new DateTimeOffset(1, 1, 2, 1, 0, 0, new TimeSpan(0, 2, 0, 0)), reader.GetFieldValue<DateTimeOffset>(0));
        }

        #endregion

        #region Timestamp

        public static readonly object[][] TimestampValues =
        {
            new object[] { new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Unspecified), "1998-04-12 13:26:38" },
            new object[] { new DateTime(2015, 1, 27, 8, 45, 12, 345, DateTimeKind.Unspecified), "2015-01-27 08:45:12.345" },
            new object[] { new DateTime(2013, 7, 25, 0, 0, 0, DateTimeKind.Unspecified), "2013-07-25 00:00:00" }};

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
            var opengaussDateTime = new OpenGaussDateTime(dateTime);
            Assert.Equal(typeof(OpenGaussDateTime), reader.GetProviderSpecificFieldType(0));
            Assert.Equal(opengaussDateTime, reader.GetTimeStamp(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(opengaussDateTime, reader.GetProviderSpecificValue(0));
            Assert.Equal(opengaussDateTime, reader.GetFieldValue<OpenGaussDateTime>(0));

            // DateTimeOffset
            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<DateTimeOffset>(0));
            }


            // Internal PostgreSQL representation, for out-of-range values.
            Assert.Null(Record.Exception(() => reader.GetInt64(0)));
        }

        [SkippableTheory]
        [MemberData(nameof(TimestampValues))]
        public async Task Timestamp_write_values(DateTime dateTime, string expected)
        {
            Assert.Equal(DateTimeKind.Unspecified, dateTime.Kind);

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

        static OpenGaussParameter[] TimestampParameters
        {
            get
            {
                var dateTime = new DateTime(1998, 4, 12, 13, 26, 38);

                return new OpenGaussParameter[]
                {
                    new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Unspecified) },
                    new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Local) },
                    new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Local), OpenGaussDbType = OpenGaussDbType.Timestamp },
                    new() { Value = DateTime.SpecifyKind(dateTime, DateTimeKind.Local), DbType = DbType.DateTime2 },
                    new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Unspecified) },
                    new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Local) },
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
                new() { Value = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc), OpenGaussDbType = OpenGaussDbType.Timestamp },
                new() { Value = new OpenGaussDateTime(0, DateTimeKind.Utc), OpenGaussDbType = OpenGaussDbType.Timestamp },
                new() { Value = new DateTimeOffset(DateTime.UtcNow, TimeSpan.Zero), OpenGaussDbType = OpenGaussDbType.Timestamp }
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

        [SkippableFact]
        public async Task Timestamp_array_resolution()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { new() { Value = new[] { new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Local) } } }
            };

            Assert.Equal("timestamp without time zone[]", cmd.Parameters[0].DataTypeName);
            Assert.Equal(OpenGaussDbType.Array | OpenGaussDbType.Timestamp, cmd.Parameters[0].OpenGaussDbType);
            Assert.Equal(DbType.Object, cmd.Parameters[0].DbType);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("timestamp without time zone[]", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(@"{""1998-04-12 13:26:38""}", reader[1]);
        }

        [SkippableFact]
        public async Task Timestamp_range_resolution()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters =
                {
                    new()
                    {
                        Value = new OpenGaussRange<DateTime>(
                            new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Local),
                            new DateTime(1998, 4, 12, 15, 26, 38, DateTimeKind.Local))
                    }
                }
            };

            Assert.Equal("tsrange", cmd.Parameters[0].DataTypeName);
            Assert.Equal(OpenGaussDbType.Range | OpenGaussDbType.Timestamp, cmd.Parameters[0].OpenGaussDbType);
            Assert.Equal(DbType.Object, cmd.Parameters[0].DbType);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("tsrange", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(@"[""1998-04-12 13:26:38"",""1998-04-12 15:26:38""]", reader[1]);
        }

        [SkippableFact]
        public async Task Timestamp_multirange_resolution()
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");
            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters =
                {
                    new()
                    {
                        Value = new[]
                        {
                            new OpenGaussRange<DateTime>(
                                new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Local),
                                new DateTime(1998, 4, 12, 15, 26, 38, DateTimeKind.Local)),
                            new OpenGaussRange<DateTime>(
                                new DateTime(1998, 4, 13, 13, 26, 38, DateTimeKind.Local),
                                new DateTime(1998, 4, 13, 15, 26, 38, DateTimeKind.Local)),
                        }
                    }
                }
            };

            Assert.Equal("tsmultirange", cmd.Parameters[0].DataTypeName);
            Assert.Equal(OpenGaussDbType.Multirange | OpenGaussDbType.Timestamp, cmd.Parameters[0].OpenGaussDbType);
            Assert.Equal(DbType.Object, cmd.Parameters[0].DbType);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("tsmultirange", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(@"{[""1998-04-12 13:26:38"",""1998-04-12 15:26:38""],[""1998-04-13 13:26:38"",""1998-04-13 15:26:38""]}", reader[1]);
        }

        #endregion

        #region Timestamp with timezone

        public static readonly object[][] TimestampTzReadValues =
        {
            new object[] { new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc), "1998-04-12 13:26:38+00" },
            new object[] { new DateTime(2015, 1, 27, 8, 45, 12, 345, DateTimeKind.Utc), "2015-01-27 08:45:12.345+00" },
            new object[] { new DateTime(2013, 7, 25, 0, 0, 0, DateTimeKind.Utc), "2013-07-25 00:00:00+00" }};

        [SkippableTheory]
        [MemberData(nameof(TimestampTzReadValues))]
        public async Task Timestamptz_read(DateTime dateTime, string s)
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand($"SELECT '{s}'::timestamp with time zone", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            Assert.Equal("timestamp with time zone", reader.GetDataTypeName(0));
            Assert.Equal(typeof(DateTime), reader.GetFieldType(0));

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dateTime, reader[0]);
            Assert.Equal(dateTime, reader.GetDateTime(0));
            Assert.Equal(dateTime, reader.GetFieldValue<DateTime>(0));
            Assert.Equal(DateTimeKind.Utc, reader.GetDateTime(0).Kind);

            // DateTimeOffset
            Assert.Equal(new DateTimeOffset(dateTime, TimeSpan.Zero), reader.GetFieldValue<DateTimeOffset>(0));
            Assert.Equal(TimeSpan.Zero, reader.GetFieldValue<DateTimeOffset>(0).Offset);

            // Provider-specific type (OpenGaussTimeStamp)
            var opengaussDateTime = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Utc);
            Assert.Equal(typeof(OpenGaussDateTime), reader.GetProviderSpecificFieldType(0));
            Assert.Equal(opengaussDateTime, reader.GetTimeStamp(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(opengaussDateTime, reader.GetProviderSpecificValue(0));
            Assert.Equal(opengaussDateTime, reader.GetFieldValue<OpenGaussDateTime>(0));
            Assert.Equal(DateTimeKind.Utc, reader.GetTimeStamp(0).Kind);

            // Internal PostgreSQL representation, for out-of-range values.
            Assert.Null(Record.Exception(() => reader.GetInt64(0)));
        }

        public static readonly object[][] TimestampTzWriteValues =
        {
            new object[] { new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc), "1998-04-12 13:26:38" },
            new object[] { new DateTime(2015, 1, 27, 8, 45, 12, 345, DateTimeKind.Utc), "2015-01-27 08:45:12.345" },
            new object[] { new DateTime(2013, 7, 25, 0, 0, 0, DateTimeKind.Utc), "2013-07-25 00:00:00" },
            new object[] { OpenGaussDateTime.Infinity, "infinity" },
            new object[] { OpenGaussDateTime.NegativeInfinity, "-infinity" },
            new object[] { new OpenGaussDateTime(-5, 3, 3, 1, 0, 0, DateTimeKind.Utc), "0005-03-03 01:00:00 BC" },
            new object[] { DateTime.MinValue, "-infinity" },
            new object[] { DateTime.MaxValue, "infinity" }};

        [SkippableTheory]
        [MemberData(nameof(TimestampTzWriteValues))]
        public async Task Timestamptz_write_values(object dateTime, string expected)
        {
            await using var conn = await OpenConnectionAsync();

            // PG sends local timestamptz *text* representations (according to TimeZone). Convert to a timestamp without time zone at UTC
            // for sensible assertions.
            await using var cmd = new OpenGaussCommand("SELECT ($1 AT TIME ZONE 'UTC')::text", conn)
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
                    new() { Value = dateTime },
                    new() { Value = dateTime, OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = new OpenGaussDateTime(dateTime.Ticks, DateTimeKind.Utc), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                    new() { Value = new DateTimeOffset(dateTime) },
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
            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { parameter }
            };

            Assert.Equal("timestamp with time zone", parameter.DataTypeName);
            Assert.Equal(OpenGaussDbType.TimestampTz, parameter.OpenGaussDbType);
            Assert.True(Equals(parameter.DbType, DbType.DateTime) || Equals(parameter.DbType, DbType.DateTimeOffset));

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("timestamp with time zone", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("1998-04-12 15:26:38+02", reader[1]);
        }

        static OpenGaussParameter[] TimestamptzInvalidParameters
            => new OpenGaussParameter[]
            {
                new() { Value = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                new() { Value = DateTime.Now, OpenGaussDbType = OpenGaussDbType.TimestampTz },
                new() { Value = new OpenGaussDateTime(0, DateTimeKind.Unspecified), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                new() { Value = new OpenGaussDateTime(0, DateTimeKind.Local), OpenGaussDbType = OpenGaussDbType.TimestampTz },
                new() { Value = new DateTimeOffset(DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified), TimeSpan.FromHours(2)) }
            };

        [SkippableTheory]
        [MemberData(nameof(TimestamptzInvalidParametersRows))]
        public async Task Timestamptz_resolution_failure(OpenGaussParameter parameter)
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

        [SkippableFact]
        public async Task Timestamptz_array_resolution()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters = { new() { Value = new[] { new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc) } } }
            };

            Assert.Equal("timestamp with time zone[]", cmd.Parameters[0].DataTypeName);
            Assert.Equal(OpenGaussDbType.Array | OpenGaussDbType.TimestampTz, cmd.Parameters[0].OpenGaussDbType);
            Assert.Equal(DbType.Object, cmd.Parameters[0].DbType);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("timestamp with time zone[]", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(@"{""1998-04-12 15:26:38+02""}", reader[1]);
        }

        [SkippableFact]
        public async Task Timestamptz_range_resolution()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters =
                {
                    new()
                    {
                        Value = new OpenGaussRange<DateTime>(
                            new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc),
                            new DateTime(1998, 4, 12, 15, 26, 38, DateTimeKind.Utc))
                    }
                }
            };

            Assert.Equal("tstzrange", cmd.Parameters[0].DataTypeName);
            Assert.Equal(OpenGaussDbType.Range | OpenGaussDbType.TimestampTz, cmd.Parameters[0].OpenGaussDbType);
            Assert.Equal(DbType.Object, cmd.Parameters[0].DbType);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("tstzrange", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(@"[""1998-04-12 15:26:38+02"",""1998-04-12 17:26:38+02""]", reader[1]);
        }

        [SkippableFact]
        public async Task Timestamptz_multirange_resolution()
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");
            await using var cmd = new OpenGaussCommand("SELECT pg_typeof($1)::text, $1::text", conn)
            {
                Parameters =
                {
                    new()
                    {
                        Value = new[]
                        {
                            new OpenGaussRange<DateTime>(
                                new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc),
                                new DateTime(1998, 4, 12, 15, 26, 38, DateTimeKind.Utc)),
                            new OpenGaussRange<DateTime>(
                                new DateTime(1998, 4, 13, 13, 26, 38, DateTimeKind.Utc),
                                new DateTime(1998, 4, 13, 15, 26, 38, DateTimeKind.Utc)),
                        }
                    }
                }
            };

            Assert.Equal("tstzmultirange", cmd.Parameters[0].DataTypeName);
            Assert.Equal(OpenGaussDbType.Multirange | OpenGaussDbType.TimestampTz, cmd.Parameters[0].OpenGaussDbType);
            Assert.Equal(DbType.Object, cmd.Parameters[0].DbType);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("tstzmultirange", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(@"{[""1998-04-12 15:26:38+02"",""1998-04-12 17:26:38+02""],[""1998-04-13 15:26:38+02"",""1998-04-13 17:26:38+02""]}", reader[1]);
        }

        [SkippableFact]
        public async Task Cannot_mix_DateTime_Kinds_in_array()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1", conn)
            {
                Parameters =
                {
                    new()
                    {
                        Value = new[]
                        {
                            new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc),
                            new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Local),
                        }
                    }
                }
            };

            {
                var __ex = Assert.ThrowsAsync<Exception>(() => cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public async Task Cannot_mix_DateTime_Kinds_in_range()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT $1", conn)
            {
                Parameters =
                {
                    new()
                    {
                        Value = new OpenGaussRange<DateTime>(
                            new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc),
                            new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Local))
                    }
                }
            };

            {
                var __ex = Assert.ThrowsAsync<InvalidCastException>(() => cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public async Task Cannot_mix_DateTime_Kinds_in_multirange()
        {
            await using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "14.0", "Multirange types were introduced in PostgreSQL 14");
            await using var cmd = new OpenGaussCommand("SELECT $1", conn)
            {
                Parameters =
                {
                    new()
                    {
                        Value = new[]
                        {
                            new OpenGaussRange<DateTime>(
                                new DateTime(1998, 4, 12, 13, 26, 38, DateTimeKind.Utc),
                                new DateTime(1998, 4, 12, 15, 26, 38, DateTimeKind.Utc)),
                            new OpenGaussRange<DateTime>(
                                new DateTime(1998, 4, 13, 13, 26, 38, DateTimeKind.Local),
                                new DateTime(1998, 4, 13, 15, 26, 38, DateTimeKind.Local)),
                        }
                    }
                }
            };

            {
                var __ex = Assert.ThrowsAsync<InvalidCastException>(() => cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
            }

        }

        [SkippableFact]
        public void OpenGaussParameterDbType_is_value_dependent_datetime_or_datetime2()
        {
            var localtimestamp = new OpenGaussParameter { Value = DateTime.Now };
            var unspecifiedtimestamp = new OpenGaussParameter { Value = new DateTime() };
            Assert.Equal(DbType.DateTime2, localtimestamp.DbType);
            Assert.Equal(DbType.DateTime2, unspecifiedtimestamp.DbType);

            // We don't support any DateTimeOffset other than offset 0 which maps to timestamptz,
            // we might add an exception for offset == DateTimeOffset.Now.Offset (local offset) mapping to timestamp at some point.
            // var dtotimestamp = new OpenGaussParameter { Value = DateTimeOffset.Now };
            // Assert.AreEqual(DbType.DateTime2, dtotimestamp.DbType);

            var timestamptz = new OpenGaussParameter { Value = DateTime.UtcNow };
            var dtotimestamptz = new OpenGaussParameter { Value = DateTimeOffset.UtcNow };
            Assert.Equal(DbType.DateTime, timestamptz.DbType);
            Assert.Equal(DbType.DateTime, dtotimestamptz.DbType);
        }

        [SkippableFact]
        public void OpenGaussParameterOpenGaussDbType_is_value_dependent_timestamp_or_timestamptz()
        {
            var localtimestamp = new OpenGaussParameter { Value = DateTime.Now };
            var unspecifiedtimestamp = new OpenGaussParameter { Value = new DateTime() };
            Assert.Equal(OpenGaussDbType.Timestamp, localtimestamp.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Timestamp, unspecifiedtimestamp.OpenGaussDbType);

            var timestamptz = new OpenGaussParameter { Value = DateTime.UtcNow };
            var dtotimestamptz = new OpenGaussParameter { Value = DateTimeOffset.UtcNow };
            Assert.Equal(OpenGaussDbType.TimestampTz, timestamptz.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.TimestampTz, dtotimestamptz.OpenGaussDbType);
        }

        #endregion

        #region Interval

        [SkippableFact]
        public async Task Interval()
        {
            using var conn = await OpenConnectionAsync();
            var expectedOpenGaussTimeSpan = new OpenGaussTimeSpan(1, 2, 3, 4, 5);
            var expectedTimeSpan = new TimeSpan(1, 2, 3, 4, 5);
            var expectedOpenGaussInterval = new OpenGaussInterval(0, 1, 7384005000);

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Interval);
            var p2 = new OpenGaussParameter("p2", expectedTimeSpan);
            var p3 = new OpenGaussParameter("p3", expectedOpenGaussTimeSpan);
            var p4 = new OpenGaussParameter("p4", expectedOpenGaussInterval);
            Assert.Equal(OpenGaussDbType.Interval, p2.OpenGaussDbType);
            Assert.Equal(DbType.Object, p2.DbType);
            Assert.Equal(OpenGaussDbType.Interval, p3.OpenGaussDbType);
            Assert.Equal(DbType.Object, p3.DbType);
            Assert.Equal(OpenGaussDbType.Interval, p4.OpenGaussDbType);
            Assert.Equal(DbType.Object, p4.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            cmd.Parameters.Add(p4);
            p1.Value = expectedOpenGaussTimeSpan;

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                // Regular type (TimeSpan)
                Assert.Equal(typeof(TimeSpan), reader.GetFieldType(i));
                Assert.Equal(expectedTimeSpan, reader.GetTimeSpan(i));
                Assert.Equal(expectedTimeSpan, reader.GetFieldValue<TimeSpan>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedTimeSpan, reader[i]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedTimeSpan, reader.GetValue(i));

                // Provider-specific type (OpenGaussInterval)
                Assert.Equal(expectedOpenGaussTimeSpan, reader.GetInterval(i));
                Assert.Equal(typeof(OpenGaussTimeSpan), reader.GetProviderSpecificFieldType(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedOpenGaussTimeSpan, reader.GetProviderSpecificValue(i));
                Assert.Equal(expectedOpenGaussTimeSpan, reader.GetFieldValue<OpenGaussTimeSpan>(i));

                // Internal PostgreSQL representation, for out-of-range values.
                Assert.Equal(expectedOpenGaussInterval, reader.GetFieldValue<OpenGaussInterval>(i));
            }
        }

        [SkippableFact]
        public async Task Interval_with_months_cannot_read_as_TimeSpan()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT '1 month 2 days'::interval", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetTimeSpan(0));
            }

        }

        #endregion

        protected override async ValueTask<OpenGaussConnection> OpenConnectionAsync(string? connectionString = null)
        {
            var conn = await base.OpenConnectionAsync(connectionString);
            await conn.ExecuteNonQueryAsync("SET TimeZone='Europe/Berlin'");
            return conn;
        }

        protected override OpenGaussConnection OpenConnection(string? connectionString = null)
            => throw new NotSupportedException();
        public static IEnumerable<object[]> TimestampParametersRows => TimestampParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> TimestampInvalidParametersRows => TimestampInvalidParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> TimestamptzParametersRows => TimestamptzParameters.Select(p => new object[] { p });

        public static IEnumerable<object[]> TimestamptzInvalidParametersRows => TimestamptzInvalidParameters.Select(p => new object[] { p });

    }
}