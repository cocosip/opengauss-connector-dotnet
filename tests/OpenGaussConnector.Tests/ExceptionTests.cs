using System;
using System.Collections;
using System.Data;
using System.IO;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{
    public class ExceptionTests : TestBase
    {
        [SkippableFact]
        public void Basic()
        {
            using var conn = OpenConnection(new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                // Make sure messages are in English
                Options = "-c lc_messages=en_US.UTF-8"
            });
            conn.ExecuteNonQuery(@"
                     CREATE OR REPLACE FUNCTION pg_temp.emit_exception() RETURNS VOID AS
                        'BEGIN RAISE EXCEPTION ''testexception'' USING ERRCODE = ''12345'', DETAIL = ''testdetail''; END;'
                     LANGUAGE 'plpgsql';
                ");

            PostgresException ex = null!;
            try
            {
                conn.ExecuteNonQuery("SELECT pg_temp.emit_exception()");
                Assert.Fail("No exception was thrown");
            }
            catch (PostgresException e)
            {
                ex = e;
            }

            Assert.Equal("testexception", ex.MessageText);
            Assert.Equal("ERROR", ex.Severity);
            Assert.Equal("ERROR", ex.InvariantSeverity);
            Assert.Equal("12345", ex.SqlState);
            Assert.Equal(0, ex.Position);
            Assert.StartsWith("12345: testexception", ex.Message);

            var data = ex.Data;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("ERROR", data[nameof(PostgresException.Severity)]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("12345", data[nameof(PostgresException.SqlState)]);
            Assert.False(data.Contains(nameof(PostgresException.Position)));

            var exString = ex.ToString();
            Assert.StartsWith("OpenGaussConnector.PostgresException (0x80004005): 12345: testexception", exString);
            Assert.Contains(nameof(PostgresException.Severity) + ": ERROR", exString);
            Assert.Contains(nameof(PostgresException.SqlState) + ": 12345", exString);

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalar("SELECT 1"));
        }

        [SkippableFact]
        public async Task Error_details_are_redacted()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var raiseExceptionFunc);
            await using var __ = GetTempFunctionName(conn, out var raiseNoticeFunc);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {raiseExceptionFunc}() RETURNS VOID AS $$
BEGIN
    RAISE EXCEPTION 'testexception' USING DETAIL = 'secret';
END;
$$ LANGUAGE 'plpgsql';

CREATE OR REPLACE FUNCTION {raiseNoticeFunc}() RETURNS VOID AS $$
BEGIN
    RAISE NOTICE 'testexception' USING DETAIL = 'secret';
END;
$$ LANGUAGE 'plpgsql';");

            var ex = Assert.ThrowsAsync<PostgresException>(() => conn.ExecuteNonQueryAsync($"SELECT * FROM {raiseExceptionFunc}()")).GetAwaiter().GetResult()!;
            Assert.DoesNotContain("secret", ex.Detail);
            Assert.DoesNotContain("secret", ex.Message);
            Assert.DoesNotContain("secret", (string)ex.Data[nameof(PostgresException.Detail)]!);
            Assert.DoesNotContain("secret", ex.ToString());

            PostgresNotice? notice = null;
            conn.Notice += (___, a) => notice = a.Notice;
            await conn.ExecuteNonQueryAsync($"SELECT * FROM {raiseNoticeFunc}()");
            Assert.DoesNotContain("secret", notice!.Detail);
        }

        [SkippableFact]
        public async Task IncludeErrorDetail()
        {
            var builder = new OpenGaussConnectionStringBuilder(ConnectionString) { IncludeErrorDetail = true };
            using var _ = CreateTempPool(builder, out var connectionStringWithDetails);
            await using var conn = await OpenConnectionAsync(connectionStringWithDetails);
            await using var __ = GetTempFunctionName(conn, out var raiseExceptionFunc);
            await using var ___ = GetTempFunctionName(conn, out var raiseNoticeFunc);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {raiseExceptionFunc}() RETURNS VOID AS $$
BEGIN
    RAISE EXCEPTION 'testexception' USING DETAIL = 'secret';
END;
$$ LANGUAGE 'plpgsql';

CREATE OR REPLACE FUNCTION {raiseNoticeFunc}() RETURNS VOID AS $$
BEGIN
    RAISE NOTICE 'testexception' USING DETAIL = 'secret';
END;
$$ LANGUAGE 'plpgsql';");

            var ex = Assert.ThrowsAsync<PostgresException>(() => conn.ExecuteNonQueryAsync($"SELECT * FROM {raiseExceptionFunc}()")).GetAwaiter().GetResult()!;
            Assert.Contains("secret", ex.Detail);
            Assert.Contains("secret", ex.Message);
            Assert.Contains("secret", (string)ex.Data[nameof(PostgresException.Detail)]!);
            Assert.Contains("secret", ex.ToString());

            PostgresNotice? notice = null;
            conn.Notice += (____, a) => notice = a.Notice;
            await conn.ExecuteNonQueryAsync($"SELECT * FROM {raiseNoticeFunc}()");
            Assert.Contains("secret", notice!.Detail);
        }

        [SkippableFact]
        public async Task Error_position()
        {
            await using var conn = await OpenConnectionAsync();

            var ex = Assert.ThrowsAsync<PostgresException>(() => conn.ExecuteNonQueryAsync("SELECT 1; SELECT * FROM \"NonExistingTable\"")).GetAwaiter().GetResult()!;
            Assert.Contains("POSITION: 15", ex.Message);
        }

        [SkippableFact]
        public void Exception_fields_are_populated()
        {
            using var conn = OpenConnection();
            TestUtil.MinimumPgVersion(conn, "9.3.0", "5 error fields haven't been added yet");
            conn.ExecuteNonQuery("CREATE TEMP TABLE uniqueviolation (id INT NOT NULL, CONSTRAINT uniqueviolation_pkey PRIMARY KEY (id))");
            conn.ExecuteNonQuery("INSERT INTO uniqueviolation (id) VALUES(1)");
            try
            {
                conn.ExecuteNonQuery("INSERT INTO uniqueviolation (id) VALUES(1)");
            }
            catch (PostgresException ex)
            {
                Assert.Null(ex.ColumnName);
                Assert.Equal("uniqueviolation", ex.TableName);
                Assert.StartsWith("pg_temp", ex.SchemaName);
                Assert.Equal("uniqueviolation_pkey", ex.ConstraintName);
                Assert.Null(ex.DataTypeName);
            }
        }

        [SkippableFact]
        public void Column_name_exception_field_is_populated()
        {
            using var conn = OpenConnection();
            TestUtil.MinimumPgVersion(conn, "9.3.0", "5 error fields haven't been added yet");
            conn.ExecuteNonQuery("CREATE TEMP TABLE notnullviolation (id INT NOT NULL)");
            try
            {
                conn.ExecuteNonQuery("INSERT INTO notnullviolation (id) VALUES(NULL)");
            }
            catch (PostgresException ex)
            {
                Assert.StartsWith("pg_temp", ex.SchemaName);
                Assert.Equal("notnullviolation", ex.TableName);
                Assert.Equal("id", ex.ColumnName);
            }
        }

        [SkippableFact]
        public void DataTypeName_is_populated()
        {
            // On reading the source code for PostgreSQL9.3beta1, the only time that the
            // datatypename field is populated is when using domain types. So here we'll
            // create a domain that simply does not allow NULLs then try and cast NULL
            // to it.
            const string dropDomain = @"DROP DOMAIN IF EXISTS public.intnotnull";
            const string createDomain = @"CREATE DOMAIN public.intnotnull AS INT NOT NULL";
            const string castStatement = @"SELECT CAST(NULL AS public.intnotnull)";

            using var conn = OpenConnection();
            TestUtil.MinimumPgVersion(conn, "9.3.0", "5 error fields haven't been added yet");
            try
            {
                var command = new OpenGaussCommand(dropDomain, conn);
                command.ExecuteNonQuery();

                command = new OpenGaussCommand(createDomain, conn);
                command.ExecuteNonQuery();

                command = new OpenGaussCommand(castStatement, conn);
                //Cause the NOT NULL violation
                command.ExecuteNonQuery();

            }
            catch (PostgresException ex)
            {
                Assert.Equal("public", ex.SchemaName);
                Assert.Equal("intnotnull", ex.DataTypeName);
            }
        }

        [SkippableFact]
        public void OpenGaussException_with_async()
        {
            using var conn = OpenConnection();
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await conn.ExecuteNonQueryAsync("MALFORMED")).GetAwaiter().GetResult();
            }

            // Just in case, anything but a PostgresException would trigger the connection breaking, check that
            Assert.Equal(ConnectionState.Open, conn.FullState);
        }

        [SkippableFact]
        public void OpenGaussException_IsTransient()
        {
            Assert.True(new OpenGaussException("", new IOException()).IsTransient);
            Assert.True(new OpenGaussException("", new SocketException()).IsTransient);
            Assert.True(new OpenGaussException("", new TimeoutException()).IsTransient);
            Assert.False(new OpenGaussException().IsTransient);
            Assert.False(new OpenGaussException("", new Exception("Inner Exception")).IsTransient);
        }

        [SkippableFact]
        public void PostgresException_IsTransient()
        {
            Assert.True(CreateWithSqlState("53300").IsTransient);
            Assert.False(CreateWithSqlState("0").IsTransient);

            PostgresException CreateWithSqlState(string sqlState)
            {
                var info = CreateSerializationInfo();
                new Exception().GetObjectData(info, default);

                info.AddValue(nameof(PostgresException.Severity), null);
                info.AddValue(nameof(PostgresException.InvariantSeverity), null);
                info.AddValue(nameof(PostgresException.SqlState), sqlState);
                info.AddValue(nameof(PostgresException.MessageText), null);
                info.AddValue(nameof(PostgresException.Detail), null);
                info.AddValue(nameof(PostgresException.Hint), null);
                info.AddValue(nameof(PostgresException.Position), 0);
                info.AddValue(nameof(PostgresException.InternalPosition), 0);
                info.AddValue(nameof(PostgresException.InternalQuery), null);
                info.AddValue(nameof(PostgresException.Where), null);
                info.AddValue(nameof(PostgresException.SchemaName), null);
                info.AddValue(nameof(PostgresException.TableName), null);
                info.AddValue(nameof(PostgresException.ColumnName), null);
                info.AddValue(nameof(PostgresException.DataTypeName), null);
                info.AddValue(nameof(PostgresException.ConstraintName), null);
                info.AddValue(nameof(PostgresException.File), null);
                info.AddValue(nameof(PostgresException.Line), null);
                info.AddValue(nameof(PostgresException.Routine), null);

                return new PostgresException(info, default);
            }
        }

#pragma warning disable SYSLIB0011
#pragma warning disable 618
        [SkippableFact]
        public void Serialization()
    => Skip.If(true, "BinaryFormatter serialization is disabled on .NET 8 and later by default.");

        SerializationInfo CreateSerializationInfo() => new(typeof(PostgresException), new FormatterConverter());
#pragma warning restore 618
#pragma warning restore SYSLIB0011

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3204")]
        public void Base_exception_property_serialization()
        {
            var ex = new PostgresException("the message", "low", "low2", "XX123");

            var info = CreateSerializationInfo();
            ex.GetObjectData(info, default);

            // Check virtual base properties, which can be incorrectly deserialized if overridden, because the base
            // Exception.GetObjectData() method writes the fields, not the properties (e.g. "_message" instead of "Message").
            Assert.Equivalent((IDictionary?)info.GetValue("Data", typeof(IDictionary)), ex.Data);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(info.GetValue("HelpURL", typeof(string)), ex.HelpLink);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(info.GetValue("Message", typeof(string)), ex.Message);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(info.GetValue("Source", typeof(string)), ex.Source);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(info.GetValue("StackTraceString", typeof(string)), ex.StackTrace);
        }
    }
}
