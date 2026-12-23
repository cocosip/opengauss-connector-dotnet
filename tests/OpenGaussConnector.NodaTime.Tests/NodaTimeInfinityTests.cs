using System;
using System.Threading.Tasks;
using NodaTime;
using OpenGaussConnector.Tests;
using OpenGaussConnector.Util;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.NodaTime.Internal.NodaTimeUtils;

namespace OpenGaussConnector.NodaTime.Tests
{
    public abstract class NodaTimeInfinityTests : TestBase, IDisposable
    {
        [SkippableFact]
        public async Task Timestamptz_read_values()
        {
            if (DisableDateTimeInfinityConversions)
                return;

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
        public async Task Timestamptz_write_values()
        {
            if (DisableDateTimeInfinityConversions)
                return;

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
        public async Task Timestamptz_write()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand("SELECT ($1 AT TIME ZONE 'UTC')::text", conn)
            {
                Parameters = { new() { Value = Instant.MinValue, OpenGaussDbType = OpenGaussDbType.TimestampTz } }
            };

            if (DisableDateTimeInfinityConversions)
            {
                // NodaTime Instant.MinValue is outside the PG timestamp range.
                {
                    var __ex = Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
                    Assert.Equal("22020", __ex.SqlState);
                }

            }
            else
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", await cmd.ExecuteScalarAsync());
            }

            await using var cmd2 = new OpenGaussCommand("SELECT ($1 AT TIME ZONE 'UTC')::text", conn)
            {
                Parameters = { new() { Value = Instant.MaxValue, OpenGaussDbType = OpenGaussDbType.TimestampTz } }
            };

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "9999-12-31 23:59:59.999999" : "infinity", await cmd2.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Timestamptz_read()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(
                "SELECT '-infinity'::timestamp with time zone, 'infinity'::timestamp with time zone", conn);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            if (DisableDateTimeInfinityConversions)
            {
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader[0]);
                }

                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader[1]);
                }

            }
            else
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(Instant.MinValue, reader[0]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(Instant.MaxValue, reader[1]);
            }
        }

        [SkippableFact]
        public async Task Timestamp_write()
        {
            await using var conn = await OpenConnectionAsync();

            // TODO: Switch to use LocalDateTime.MinMaxValue when available (#4061)

            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters = { new() { Value = LocalDate.MinIsoValue + LocalTime.MinValue, OpenGaussDbType = OpenGaussDbType.Timestamp } }
            };

            if (DisableDateTimeInfinityConversions)
            {
                // NodaTime LocalDateTime.MinValue is outside the PG timestamp range.
                {
                    var __ex = Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
                    Assert.Equal("22020", __ex.SqlState);
                }

            }
            else
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", await cmd.ExecuteScalarAsync());
            }

            await using var cmd2 = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters = { new() { Value = LocalDate.MaxIsoValue + LocalTime.MaxValue, OpenGaussDbType = OpenGaussDbType.Timestamp } }
            };

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions
                ? "9999-12-31 23:59:59.999999"
                : "infinity", await cmd2.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Timestamp_read()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(
                "SELECT '-infinity'::timestamp without time zone, 'infinity'::timestamp without time zone", conn);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            if (DisableDateTimeInfinityConversions)
            {
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader[0]);
                }

                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader[1]);
                }

            }
            else
            {
                // TODO: Switch to use LocalDateTime.MinMaxValue when available (#4061)
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(LocalDate.MinIsoValue + LocalTime.MinValue, reader[0]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(LocalDate.MaxIsoValue + LocalTime.MaxValue, reader[1]);
            }
        }

        [SkippableFact]
        public async Task Date_write()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand("SELECT $1::text", conn)
            {
                Parameters = { new() { Value = LocalDate.MinIsoValue, OpenGaussDbType = OpenGaussDbType.Date } }
            };

            // LocalDate.MinIsoValue is outside of the PostgreSQL date range
            if (DisableDateTimeInfinityConversions)
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
                Assert.Equal("22020", __ex.SqlState);
            }

            else
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", await cmd.ExecuteScalarAsync());

            cmd.Parameters[0].Value = LocalDate.MaxIsoValue;

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "9999-12-31" : "infinity", await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Date_read()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand("SELECT '-infinity'::date, 'infinity'::date", conn);

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            if (DisableDateTimeInfinityConversions)
            {
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader[0]);
                }

                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader[1]);
                }

            }
            else
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(LocalDate.MinIsoValue, reader[0]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(LocalDate.MaxIsoValue, reader[1]);
            }
        }

        [SkippableFact]
        public async Task DateConvertInfinity()
        {
            if (DisableDateTimeInfinityConversions)
                return;

            await using var conn = await OpenConnectionAsync();
            conn.ExecuteNonQuery("CREATE TEMP TABLE data (d1 DATE, d2 DATE, d3 DATE, d4 DATE)");

            using (var cmd = new OpenGaussCommand("INSERT INTO data VALUES (@p1, @p2, @p3, @p4)", conn))
            {
                cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Date, LocalDate.MaxIsoValue);
                cmd.Parameters.AddWithValue("p2", OpenGaussDbType.Date, LocalDate.MinIsoValue);
                cmd.Parameters.AddWithValue("p3", OpenGaussDbType.Date, DateTime.MaxValue);
                cmd.Parameters.AddWithValue("p4", OpenGaussDbType.Date, DateTime.MinValue);
                cmd.ExecuteNonQuery();
            }

            using (var cmd = new OpenGaussCommand("SELECT d1::TEXT, d2::TEXT, d3::TEXT, d4::TEXT FROM data", conn))
            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("infinity", reader.GetValue(0));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", reader.GetValue(1));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("infinity", reader.GetValue(2));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("-infinity", reader.GetValue(3));
            }

            using (var cmd = new OpenGaussCommand("SELECT * FROM data", conn))
            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();
                Assert.Equal(LocalDate.MaxIsoValue, reader.GetFieldValue<LocalDate>(0));
                Assert.Equal(LocalDate.MinIsoValue, reader.GetFieldValue<LocalDate>(1));
                Assert.Equal(DateTime.MaxValue, reader.GetFieldValue<DateTime>(2));
                Assert.Equal(DateTime.MinValue, reader.GetFieldValue<DateTime>(3));
            }
        }

        protected override async ValueTask<OpenGaussConnection> OpenConnectionAsync(string? connectionString = null)
        {
            var conn = await base.OpenConnectionAsync(connectionString);
            conn.TypeMapper.UseNodaTime();
            await conn.ExecuteNonQueryAsync("SET TimeZone='Europe/Berlin'");
            return conn;
        }

        protected override OpenGaussConnection OpenConnection(string? connectionString = null)
            => throw new NotSupportedException();

        public NodaTimeInfinityTests(bool disableDateTimeInfinityConversions)
        {
#if DEBUG
            DisableDateTimeInfinityConversions = disableDateTimeInfinityConversions;
            Statics.DisableDateTimeInfinityConversions = disableDateTimeInfinityConversions;
#else
            if (disableDateTimeInfinityConversions)
            {
                Skip.If(true,
                    "NodaTimeInfinityTests rely on the OpenGaussConnector.DisableDateTimeInfinityConversions AppContext switch and can only be run in DEBUG builds");
            }
#endif
        }

        public void Dispose()
        {
#if DEBUG
            DisableDateTimeInfinityConversions = false;
            Statics.DisableDateTimeInfinityConversions = false;
#endif
        }
    }

    public class NodaTimeInfinityTests_DisabledConversions : NodaTimeInfinityTests
    {
        public NodaTimeInfinityTests_DisabledConversions() : base(true) { }
    }

#if DEBUG
    public class NodaTimeInfinityTests_EnabledConversions : NodaTimeInfinityTests
    {
        public NodaTimeInfinityTests_EnabledConversions() : base(false) { }
    }
#endif
}
