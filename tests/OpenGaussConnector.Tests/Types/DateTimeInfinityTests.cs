using System;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Util.Statics;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class DateTimeInfinityTests : TestBase, IDisposable
    {
        [SkippableFact]
        public async Task TimestampTz_write()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand("SELECT ($1 AT TIME ZONE 'UTC')::text", conn)
            {
                Parameters =
                {
                    new() { Value = DateTime.MinValue, OpenGaussDbType = OpenGaussDbType.TimestampTz },
                }
            };

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "0001-01-01 00:00:00" : "-infinity", await cmd.ExecuteScalarAsync());

            cmd.Parameters[0].Value = DateTime.MaxValue;

            if (DisableDateTimeInfinityConversions)
            {
                var __ex = Assert.ThrowsAsync<InvalidCastException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
            }

            else
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("infinity", await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task TimestampTz_read()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand(
                "SELECT '-infinity'::timestamp with time zone, 'infinity'::timestamp with time zone",
                conn);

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
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DateTime.MinValue, reader[0]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DateTime.MaxValue, reader[1]);
            }
        }

        [SkippableFact]
        public async Task Timestamp_write()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand("SELECT $1::text, $2::text", conn)
            {
                Parameters =
                {
                    new() { Value = DateTime.MinValue, OpenGaussDbType = OpenGaussDbType.Timestamp },
                    new() { Value = DateTime.MaxValue, OpenGaussDbType = OpenGaussDbType.Timestamp },
                }
            };
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                await reader.ReadAsync();

                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "0001-01-01 00:00:00" : "-infinity", reader[0]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "9999-12-31 23:59:59.999999" : "infinity", reader[1]);
            }
        }

        [SkippableFact]
        public async Task Timestamp_read()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand(
                "SELECT '-infinity'::timestamp without time zone, 'infinity'::timestamp without time zone",
                conn);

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
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DateTime.MinValue, reader[0]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DateTime.MaxValue, reader[1]);
            }
        }

        [SkippableFact]
        public async Task Date_DateTime_write()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand("SELECT $1::text, $2::text", conn)
            {
                Parameters =
                {
                    new() { Value = DateTime.MinValue, OpenGaussDbType = OpenGaussDbType.Date },
                    new() { Value = DateTime.MaxValue, OpenGaussDbType = OpenGaussDbType.Date }
                }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "0001-01-01" : "-infinity", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "9999-12-31" : "infinity", reader[1]);
        }

        [SkippableFact]
        public async Task Date_DateTime_read()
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
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DateTime.MinValue, reader[0]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DateTime.MaxValue, reader[1]);
            }
        }

#if NET6_0_OR_GREATER
        [SkippableFact]
        public async Task Date_DateOnly_write()
        {
            await using var conn = await OpenConnectionAsync();

            await using var cmd = new OpenGaussCommand("SELECT $1::text, $2::text", conn)
            {
                Parameters =
                {
                    new() { Value = DateOnly.MinValue, OpenGaussDbType = OpenGaussDbType.Date },
                    new() { Value = DateOnly.MaxValue, OpenGaussDbType = OpenGaussDbType.Date }
                }
            };

            await using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "0001-01-01" : "-infinity", reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DisableDateTimeInfinityConversions ? "9999-12-31" : "infinity", reader[1]);
        }

        [SkippableFact]
        public async Task Date_DateOnly_read()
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
                Assert.Equal(DateOnly.MinValue, reader.GetFieldValue<DateOnly>(0));
                Assert.Equal(DateOnly.MaxValue, reader.GetFieldValue<DateOnly>(1));
            }
        }
#endif

        public DateTimeInfinityTests(bool disableDateTimeInfinityConversions)
        {
#if DEBUG
            DisableDateTimeInfinityConversions = disableDateTimeInfinityConversions;
#else
            if (disableDateTimeInfinityConversions)
            {
                Skip.If(true,
                    "DateTimeInfinityTests rely on the OpenGaussConnector.DisableDateTimeInfinityConversions AppContext switch and can only be run in DEBUG builds");
            }
#endif
        }

        public void Dispose()
        {
#if DEBUG
            DisableDateTimeInfinityConversions = false;
#endif
        }
    }

    public class DateTimeInfinityTests_DisabledConversions : DateTimeInfinityTests
    {
        public DateTimeInfinityTests_DisabledConversions() : base(true) { }
    }

#if DEBUG
    public class DateTimeInfinityTests_EnabledConversions : DateTimeInfinityTests
    {
        public DateTimeInfinityTests_EnabledConversions() : base(false) { }
    }
#endif
}
