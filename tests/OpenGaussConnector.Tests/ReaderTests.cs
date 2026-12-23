using System.Collections.Generic;
using System;
using System.Buffers.Binary;
using System.Collections;
using System.Data;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.Internal;
using OpenGaussConnector.Internal.TypeHandling;
using OpenGaussConnector.PostgresTypes;
using OpenGaussConnector.Tests.Support;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector.BackendMessages;
using OpenGaussConnector.TypeMapping;

namespace OpenGaussConnector.Tests
{

    public abstract class ReaderTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Seek_columns()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1,2,3", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            Assert.True(reader.Read());
            Assert.Equal(1, reader.GetInt32(0));
            if (IsSequential)
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetInt32(0));
            }

            else
                Assert.Equal(1, reader.GetInt32(0));
            Assert.Equal(2, reader.GetInt32(1));
            if (IsSequential)
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetInt32(0));
            }

            else
                Assert.Equal(1, reader.GetInt32(0));
        }

        [SkippableFact]
        public async Task No_resultset()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id INT", out var table);

            using (var cmd = new OpenGaussCommand($"INSERT INTO {table} VALUES (8)", conn))
            using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                {
                    var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetOrdinal("foo"));
                }

                Assert.False(reader.Read());
                {
                    var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetOrdinal("foo"));
                }

                Assert.Equal(0, reader.FieldCount);
                Assert.False(reader.NextResult());
                {
                    var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetOrdinal("foo"));
                }

            }

            using (var cmd = new OpenGaussCommand($"SELECT 1; INSERT INTO {table} VALUES (8)", conn))
            using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                await reader.NextResultAsync();
                {
                    var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetOrdinal("foo"));
                }

                Assert.False(reader.Read());
                {
                    var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetOrdinal("foo"));
                }

                Assert.Equal(0, reader.FieldCount);
            }
        }

        [SkippableFact]
        public async Task Empty_resultset()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1 AS foo WHERE FALSE", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            Assert.False(reader.Read());
            Assert.Equal(1, reader.FieldCount);
            Assert.Equal(0, reader.GetOrdinal("foo"));
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader[0]);
            }

        }

        [SkippableFact]
        public async Task FieldCount()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "int INT", out var table);

            using var cmd = new OpenGaussCommand("SELECT 1; SELECT 2,3", conn);
            using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                Assert.Equal(1, reader.FieldCount);
                Assert.True(reader.Read());
                Assert.Equal(1, reader.FieldCount);
                Assert.False(reader.Read());
                Assert.Equal(1, reader.FieldCount);
                Assert.True(reader.NextResult());
                Assert.Equal(2, reader.FieldCount);
                Assert.False(reader.NextResult());
                Assert.Equal(0, reader.FieldCount);
            }

            cmd.CommandText = $"INSERT INTO {table} (int) VALUES (1)";
            using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                // Note MSDN docs that seem to say we should case -1 in this case: https://msdn.microsoft.com/en-us/library/system.data.idatarecord.fieldcount(v=vs.110).aspx
                // But SqlClient returns 0
                Assert.Equal(0, reader.FieldCount);

            }
        }

        [SkippableFact]
        public async Task RecordsAffected()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "int INT", out var table);

            var sb = new StringBuilder();
            for (var i = 0; i < 10; i++)
                sb.Append($"INSERT INTO {table} (int) VALUES ({i});");
            sb.Append("SELECT 1;"); // Testing, that on close reader consumes all rows (as insert doesn't have a result set, but select does)
            for (var i = 10; i < 15; i++)
                sb.Append($"INSERT INTO {table} (int) VALUES ({i});");
            var cmd = new OpenGaussCommand(sb.ToString(), conn);
            var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Close();
            Assert.Equal(15, reader.RecordsAffected);

            cmd = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Close();
            Assert.Equal(-1, reader.RecordsAffected);

            cmd = new OpenGaussCommand($"UPDATE {table} SET int=int+1 WHERE int > 10", conn);
            reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Close();
            Assert.Equal(4, reader.RecordsAffected);

            cmd = new OpenGaussCommand($"UPDATE {table} SET int=8 WHERE int=666", conn);
            reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Close();
            Assert.Equal(0, reader.RecordsAffected);

            cmd = new OpenGaussCommand($"DELETE FROM {table} WHERE int > 10", conn);
            reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Close();
            Assert.Equal(4, reader.RecordsAffected);
        }

#pragma warning disable CS0618
        //[Test]
        public async Task StatementOID_legacy_batching()
        {
            using var conn = await OpenConnectionAsync();

            MaximumPgVersionExclusive(conn, "12.0",
"Support for 'CREATE TABLE ... WITH OIDS' has been removed in 12.0. See https://www.postgresql.org/docs/12/release-12.html#id-1.11.6.5.4");

            await using var _ = await GetTempTableName(conn, out var table);

            var query = $@"
CREATE TABLE {table} (name TEXT) WITH OIDS;
INSERT INTO {table} (name) VALUES ('a');
UPDATE {table} SET name='b' WHERE name='doesnt_exist';";

            using (var cmd = new OpenGaussCommand(query, conn))
            {
                using var reader = await cmd.ExecuteReaderAsync(Behavior);

                Assert.Equal((uint)0, reader.Statements[0].OID);
                Assert.NotEqual(0u, reader.Statements[1].OID);
                Assert.Equal((uint)0, reader.Statements[0].OID);
            }

            using (var cmd = new OpenGaussCommand($"SELECT name FROM {table}; DELETE FROM {table}", conn))
            {
                using var reader = await cmd.ExecuteReaderAsync(Behavior);

                await reader.NextResultAsync(); // Consume SELECT result set
                Assert.Equal((uint)0, reader.Statements[0].OID);
                Assert.Equal((uint)0, reader.Statements[1].OID);
            }
        }
#pragma warning restore CS0618

        [SkippableFact]
        public async Task Get_string_with_parameter()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            const string text = "Random text";
            await conn.ExecuteNonQueryAsync($@"INSERT INTO {table} (name) VALUES ('{text}')");

            var command = new OpenGaussCommand($"SELECT name FROM {table} WHERE name = :value;", conn);
            var param = new OpenGaussParameter
            {
                ParameterName = "value",
                DbType = DbType.String,
                Size = text.Length,
                Value = text
            };
            //param.OpenGaussDbType = OpenGaussDbType.Text;
            command.Parameters.Add(param);

            using var dr = await command.ExecuteReaderAsync(Behavior);
            dr.Read();
            var result = dr.GetString(0);
            Assert.Equal(text, result);
        }

        [SkippableFact]
        public async Task Get_string_with_quote_with_parameter()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (name TEXT);
INSERT INTO {table} (name) VALUES ('Text with '' single quote');");

            const string test = "Text with ' single quote";
            var command = new OpenGaussCommand($"SELECT name FROM {table} WHERE name = :value;", conn);

            var param = new OpenGaussParameter();
            param.ParameterName = "value";
            param.DbType = DbType.String;
            //param.OpenGaussDbType = OpenGaussDbType.Text;
            param.Size = test.Length;
            param.Value = test;
            command.Parameters.Add(param);

            using var dr = await command.ExecuteReaderAsync(Behavior);
            dr.Read();
            var result = dr.GetString(0);
            Assert.Equal(test, result);
        }

        [SkippableFact]
        public async Task Get_value_by_name()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand(@"SELECT 'Random text' AS real_column", conn);
            using var dr = await command.ExecuteReaderAsync(Behavior);
            dr.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("Random text", dr["real_column"]);
            {
                var __ex = Assert.Throws<IndexOutOfRangeException>(() => dr["non_existing"]);
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/794")]
        public async Task GetFieldType()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand(@"SELECT 1::INT4 AS some_column", conn))
            using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                reader.Read();
                Assert.Same(typeof(int), reader.GetFieldType(0));
            }
            using (var cmd = new OpenGaussCommand(@"SELECT 1::INT4 AS some_column", conn))
            {
                cmd.AllResultTypesAreUnknown = true;
                using (var reader = await cmd.ExecuteReaderAsync(Behavior))
                {
                    reader.Read();
                    Assert.Same(typeof(string), reader.GetFieldType(0));
                }
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1096")]
        public async Task GetFieldType_SchemaOnly()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(@"SELECT 1::INT4 AS some_column", conn);
            await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            reader.Read();
            Assert.Same(typeof(int), reader.GetFieldType(0));
        }

        [SkippableFact]
        public async Task GetPostgresType()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: Fails");

            using var conn = await OpenConnectionAsync();
            PostgresType intType;
            using (var cmd = new OpenGaussCommand(@"SELECT 1::INTEGER AS some_column", conn))
            using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                reader.Read();
                intType = (PostgresBaseType)reader.GetPostgresType(0);
                Assert.Equal("pg_catalog", intType.Namespace);
                Assert.Equal("integer", intType.Name);
                Assert.Equal("pg_catalog.integer", intType.FullName);
                Assert.Equal("integer", intType.DisplayName);
                Assert.Equal("int4", intType.InternalName);
            }

            using (var cmd = new OpenGaussCommand(@"SELECT '{1}'::INTEGER[] AS some_column", conn))
            using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                reader.Read();
                var intArrayType = (PostgresArrayType)reader.GetPostgresType(0);
                Assert.Equal("integer[]", intArrayType.Name);
                Assert.Same(intType, intArrayType.Element);
                Assert.Equal("integer[]", intArrayType.DisplayName);
                Assert.Equal("_int4", intArrayType.InternalName);
                Assert.Same(intArrayType, intType.Array);
            }
        }

        /// <seealso cref="ReaderNewSchemaTests.DataTypeName"/>
        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/787")]
        [InlineData("integer")]
        [InlineData("real")]
        [InlineData("integer[]")]
        [InlineData("character varying(10)")]
        [InlineData("character varying")]
        [InlineData("character varying(10)[]")]
        [InlineData("character(10)")]
        [InlineData("character", "character(1)")]
        [InlineData("numeric(1000, 2)")]
        [InlineData("numeric(1000)")]
        [InlineData("numeric")]
        [InlineData("timestamp without time zone")]
        [InlineData("timestamp(2) without time zone")]
        [InlineData("timestamp(2) with time zone")]
        [InlineData("time without time zone")]
        [InlineData("time(2) without time zone")]
        [InlineData("time(2) with time zone")]
        [InlineData("interval")]
        [InlineData("interval(2)")]
        [InlineData("bit", "bit(1)")]
        [InlineData("bit(3)")]
        [InlineData("bit varying")]
        [InlineData("bit varying(3)")]
        public async Task GetDataTypeName(string typeName, string? normalizedName = null)
        {
            if (normalizedName == null)
                normalizedName = typeName;
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT NULL::{typeName} AS some_column", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            Assert.Equal(normalizedName, reader.GetDataTypeName(0));
        }

        [SkippableFact]
        public async Task GetDataTypeName_enum()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: ReloadTypes");

            using var conn = await OpenConnectionAsync();
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.my_enum AS ENUM ('one')");
            conn.ReloadTypes();
            using var cmd = new OpenGaussCommand("SELECT 'one'::my_enum", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            Assert.StartsWith("pg_temp", reader.GetDataTypeName(0));
            Assert.EndsWith(".my_enum", reader.GetDataTypeName(0));
        }

        [SkippableFact]
        public async Task GetDataTypeName_domain()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: ReloadTypes");

            using var conn = await OpenConnectionAsync();
            conn.ExecuteNonQuery("CREATE DOMAIN pg_temp.my_domain AS VARCHAR(10)");
            conn.ReloadTypes();
            using var cmd = new OpenGaussCommand("SELECT 'one'::my_domain", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            // In the RowDescription, PostgreSQL sends the type OID of the underlying type and not of the domain.
            Assert.Equal("character varying(10)", reader.GetDataTypeName(0));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/794")]
        public async Task GetDataTypeNameTypes_unknown()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand(@"SELECT 1::INTEGER AS some_column", conn);
            cmd.AllResultTypesAreUnknown = true;
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            Assert.Equal("integer", reader.GetDataTypeName(0));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/791")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/794")]
        public async Task GetDataTypeOID()
        {
            using var conn = await OpenConnectionAsync();
            var int4OID = await conn.ExecuteScalarAsync("SELECT oid FROM pg_type WHERE typname = 'int4'");
            using (var cmd = new OpenGaussCommand(@"SELECT 1::INT4 AS some_column", conn))
            using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                reader.Read();
                Assert.Equal(int4OID, reader.GetDataTypeOID(0));
            }
            using (var cmd = new OpenGaussCommand(@"SELECT 1::INT4 AS some_column", conn))
            {
                cmd.AllResultTypesAreUnknown = true;
                using (var reader = await cmd.ExecuteReaderAsync(Behavior))
                {
                    reader.Read();
                    Assert.Equal(int4OID, reader.GetDataTypeOID(0));
                }
            }
        }

        [SkippableFact]
        public async Task GetName()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand(@"SELECT 1 AS some_column", conn);
            using var dr = await command.ExecuteReaderAsync(Behavior);
            dr.Read();
            Assert.Equal("some_column", dr.GetName(0));
        }

        [SkippableFact]
        public async Task GetFieldValue_as_object()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 'foo'::TEXT", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", reader.GetFieldValue<object>(0));
        }

        [SkippableFact]
        public async Task GetValues()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand(@"SELECT 'hello', 1, '2014-01-01'::DATE", conn);
            using (var dr = await command.ExecuteReaderAsync(Behavior))
            {
                dr.Read();
                var values = new object[4];
                Assert.Equal(3, dr.GetValues(values));
                Assert.Equal(new object?[] { "hello", 1, new DateTime(2014, 1, 1), null }, values);
            }
            using (var dr = await command.ExecuteReaderAsync(Behavior))
            {
                dr.Read();
                var values = new object[2];
                Assert.Equal(2, dr.GetValues(values));
                Assert.Equal(new object[] { "hello", 1 }, values);
            }
        }

#pragma warning disable 618 // OpenGaussDate is obsolete, remove in 7.0
        [SkippableFact]
        public async Task GetProviderSpecificValues()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand(@"SELECT 'hello', 1, '2014-01-01'::DATE", conn);
            using (var dr = await command.ExecuteReaderAsync(Behavior))
            {
                dr.Read();
                var values = new object[4];
                Assert.Equal(3, dr.GetProviderSpecificValues(values));
                var expectedDate = conn.CompatibilityMode == OpenGaussCompatibilityMode.A
                    ? (object)new OpenGaussDateTime(2014, 1, 1, 0, 0, 0)
                    : new OpenGaussDate(2014, 1, 1);
                Assert.Equal(new object?[] { "hello", 1, expectedDate, null }, values);
            }
            using (var dr = await command.ExecuteReaderAsync(Behavior))
            {
                dr.Read();
                var values = new object[2];
                Assert.Equal(2, dr.GetProviderSpecificValues(values));
                Assert.Equal(new object[] { "hello", 1 }, values);
            }
        }
#pragma warning restore 618

        [SkippableFact]
        public async Task ExecuteReader_getting_empty_resultset_with_output_parameter()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            var command = new OpenGaussCommand($"SELECT * FROM {table} WHERE name = NULL;", conn);
            var param = new OpenGaussParameter("some_param", OpenGaussDbType.Varchar);
            param.Direction = ParameterDirection.Output;
            command.Parameters.Add(param);
            using var dr = await command.ExecuteReaderAsync(Behavior);
            Assert.False(dr.NextResult());
        }

        [SkippableFact]
        public async Task Get_value_from_empty_resultset()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            using var command = new OpenGaussCommand($"SELECT * FROM {table} WHERE name = :value;", conn);
            const string test = "Text single quote";
            var param = new OpenGaussParameter();
            param.ParameterName = "value";
            param.DbType = DbType.String;
            //param.OpenGaussDbType = OpenGaussDbType.Text;
            param.Size = test.Length;
            param.Value = test;
            command.Parameters.Add(param);

            using var dr = await command.ExecuteReaderAsync(Behavior);
            dr.Read();
            // This line should throw the invalid operation exception as the datareader will
            // have an empty resultset.
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => Console.WriteLine(dr.IsDBNull(1)));
            }

        }

        [SkippableFact]
        public async Task Read_past_reader_end()
        {
            using var conn = await OpenConnectionAsync();
            var command = new OpenGaussCommand("SELECT 1", conn);
            using var dr = await command.ExecuteReaderAsync(Behavior);
            while (dr.Read()) { }
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => dr[0]);
            }

        }

        [SkippableFact]
        public async Task Reader_dispose_state_does_not_leak()
        {
            if (IsMultiplexing || Behavior != CommandBehavior.Default)
                return;

            var startReaderClosedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var continueReaderClosedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            using var _ = CreateTempPool(ConnectionString, out var connectionString);
            await using var conn1 = await OpenConnectionAsync(connectionString);
            var connID = conn1.Connector!.Id;
            var readerCloseTask = Task.Run(async () =>
            {
                using var cmd = conn1.CreateCommand();
                cmd.CommandText = "SELECT 1";
                await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.CloseConnection);
                reader.ReaderClosed += (s, e) =>
                {
                    startReaderClosedTcs.SetResult();
                    continueReaderClosedTcs.Task.GetAwaiter().GetResult();
                };
            });

            await startReaderClosedTcs.Task;
            await using var conn2 = await OpenConnectionAsync(connectionString);
            Assert.Equal(connID, conn2.Connector!.Id);
            using var cmd = conn2.CreateCommand();
            cmd.CommandText = "SELECT 1";
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.Equal(ReaderState.BeforeResult, reader.State);
            continueReaderClosedTcs.SetResult();
            await readerCloseTask;
            Assert.Equal(ReaderState.BeforeResult, reader.State);
        }

        [SkippableFact]
        public async Task SingleResult()
        {
            await using var conn = await OpenConnectionAsync();
            await using var command = new OpenGaussCommand(@"SELECT 1; SELECT 2", conn);
            var reader = await command.ExecuteReaderAsync(CommandBehavior.SingleResult | Behavior);
            Assert.True(reader.Read());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.False(reader.NextResult());
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/400")]
        [InlineData(PrepareOrNot.Prepared)]
        [InlineData(PrepareOrNot.NotPrepared)]
        public async Task Exception_thrown_from_ExecuteReaderAsync(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {function}() RETURNS VOID AS
   'BEGIN RAISE EXCEPTION ''testexception'' USING ERRCODE = ''12345''; END;'
LANGUAGE 'plpgsql';
                ");

            using var cmd = new OpenGaussCommand($"SELECT {function}()", conn);
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteReaderAsync(Behavior)).GetAwaiter().GetResult();
            }

        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1032")]
        [InlineData(PrepareOrNot.Prepared)]
        [InlineData(PrepareOrNot.NotPrepared)]
        public async Task Exception_thrown_from_NextResult(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {function}() RETURNS VOID AS
   'BEGIN RAISE EXCEPTION ''testexception'' USING ERRCODE = ''12345''; END;'
LANGUAGE 'plpgsql';
                ");

            using var cmd = new OpenGaussCommand($"SELECT 1; SELECT {function}()", conn);
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            {
                var __ex = Assert.Throws<PostgresException>(() => reader.NextResult());
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/967")]
        public async Task OpenGaussException_references_BatchCommand_with_single_command()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {function}() RETURNS VOID AS
   'BEGIN RAISE EXCEPTION ''testexception'' USING ERRCODE = ''12345''; END;'
LANGUAGE 'plpgsql'");

            // We use OpenGaussConnection.CreateCommand to test that the command isn't recycled when referenced in an exception
            var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {function}()";

            try
            {
                await cmd.ExecuteReaderAsync(Behavior);
                Assert.Fail();
            }
            catch (PostgresException e)
            {
                Assert.Same(cmd.InternalBatchCommands[0], e.BatchCommand);
            }

            // Make sure the command isn't recycled by the connection when it's disposed - this is important since internal command
            // resources are referenced by the exception above, which is very likely to escape the using statement of the command.
            cmd.Dispose();
            var cmd2 = conn.CreateCommand();
            Assert.NotSame(cmd2, cmd);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/967")]
        public async Task OpenGaussException_references_BatchCommand_with_multiple_commands()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {function}() RETURNS VOID AS
   'BEGIN RAISE EXCEPTION ''testexception'' USING ERRCODE = ''12345''; END;'
LANGUAGE 'plpgsql'");

            // We use OpenGaussConnection.CreateCommand to test that the command isn't recycled when referenced in an exception
            var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT 1; {function}()";

            await using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                try
                {
                    await reader.NextResultAsync();
                    Assert.Fail();
                }
                catch (PostgresException e)
                {
                    Assert.Same(cmd.InternalBatchCommands[1], e.BatchCommand);
                }
            }

            // Make sure the command isn't recycled by the connection when it's disposed - this is important since internal command
            // resources are referenced by the exception above, which is very likely to escape the using statement of the command.
            cmd.Dispose();
            var cmd2 = conn.CreateCommand();
            Assert.NotSame(cmd2, cmd);
        }

        #region SchemaOnly

        [SkippableFact]
        public async Task SchemaOnly_returns_no_data()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT 1", conn);
            await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            Assert.False(reader.Read());
        }

        [SkippableFact]
        public async Task SchemaOnly_support_function_call()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            await conn.ExecuteNonQueryAsync($"CREATE OR REPLACE FUNCTION {function}() RETURNS SETOF integer as 'SELECT 1;' LANGUAGE 'sql';");
            var command = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            using var dr = await command.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var i = 0;
            while (dr.Read())
                i++;
            Assert.Equal(0, i);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2827")]
        public async Task SchemaOnly_next_result_beyond_end()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id INT", out var table);

            using var cmd = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            Assert.False(reader.NextResult());
            Assert.False(reader.NextResult());
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/4124")]
        public async Task SchemaOnly_GetDataTypeName_with_unsupported_type()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand(@"select aggfnoid from pg_aggregate", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);

            Assert.Equal("regproc", reader.GetDataTypeName(0));
        }

        #endregion SchemaOnly

        #region GetOrdinal

        [SkippableFact]
        public async Task GetOrdinal()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand(@"SELECT 0, 1 AS some_column WHERE 1=0", conn);
            using var reader = await command.ExecuteReaderAsync(Behavior);
            Assert.Equal(1, reader.GetOrdinal("some_column"));
            {
                var __ex = Assert.Throws<IndexOutOfRangeException>(() => reader.GetOrdinal("doesn't_exist"));
            }

        }

        [SkippableFact]
        public async Task GetOrdinal_case_insensitive()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("select 123 as FIELD1", conn);
            using var reader = await command.ExecuteReaderAsync(Behavior);
            reader.Read();
            Assert.Equal(0, reader.GetOrdinal("fieLd1"));
        }

        [SkippableFact]
        public async Task GetOrdinal_kana_insensitive()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("select 123 as ｦｧｨｩｪｫｬ", conn);
            using var reader = await command.ExecuteReaderAsync(Behavior);
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(123, reader["ヲァィゥェォャ"]);
        }

        #endregion GetOrdinal

        [SkippableFact]
        public async Task Field_index_does_not_exist()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("SELECT 1", conn);
            using var dr = await command.ExecuteReaderAsync(Behavior);
            dr.Read();
            {
                var __ex = Assert.Throws<IndexOutOfRangeException>(() => dr[5]);
            }

        }

        [SkippableFact]
        public async Task Reader_is_still_open()
        {
            await using var conn = await OpenConnectionAsync();
            // We might get the connection, on which the second command was already prepared, so prepare wouldn't start the UserAction
            if (!IsMultiplexing)
                conn.UnprepareAll();
            using var cmd1 = new OpenGaussCommand("SELECT 1", conn);
            await using var reader1 = await cmd1.ExecuteReaderAsync(Behavior);
            {
                var __ex = Assert.Throws<OpenGaussOperationInProgressException>(() => conn.ExecuteNonQuery("SELECT 1"));
            }

            {
                var __ex = Assert.ThrowsAsync<OpenGaussOperationInProgressException>(async () => await conn.ExecuteScalarAsync("SELECT 1")).GetAwaiter().GetResult();
            }


            using var cmd2 = new OpenGaussCommand("SELECT 2", conn);
            {
                var __ex = Assert.Throws<OpenGaussOperationInProgressException>(() => cmd2.ExecuteReader(Behavior));
            }

            if (!IsMultiplexing)
            {
                var __ex = Assert.Throws<OpenGaussOperationInProgressException>(() => cmd2.Prepare());
            }

        }

        [SkippableTheory]
        [InlineData(PrepareOrNot.Prepared)]
        [InlineData(PrepareOrNot.NotPrepared)]
        public async Task Cleans_up_ok_with_dispose_calls(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("SELECT 1", conn);
            using var dr = await command.ExecuteReaderAsync(Behavior);
            dr.Read();
            dr.Close();

            using var upd = conn.CreateCommand();
            upd.CommandText = "SELECT 1";
            if (prepare == PrepareOrNot.Prepared)
                upd.Prepare();
        }

        [SkippableFact]
        public async Task Null()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2::TEXT", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", DbType.String) { Value = DBNull.Value });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p2", Value = DBNull.Value });

            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.True(reader.IsDBNull(i));
                Assert.True(reader.IsDBNullAsync(i).Result);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, reader.GetValue(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, reader.GetFieldValue<object>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, reader.GetProviderSpecificValue(i));
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader.GetString(i));
                }

            }
        }

        [SkippableTheory]
        [IssueLink("https://github.com/opengauss/opengauss/issues/742")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/800")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1234")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1898")]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task HasRows(PrepareOrNot prepare)
        {
            if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            var command = new OpenGaussCommand($"SELECT 1; SELECT * FROM {table} WHERE name='does_not_exist'", conn);
            if (prepare == PrepareOrNot.Prepared)
                command.Prepare();
            using (var reader = await command.ExecuteReaderAsync(Behavior))
            {
                Assert.True(reader.HasRows);
                Assert.True(reader.HasRows);
                Assert.True(reader.Read());
                Assert.True(reader.HasRows);
                Assert.False(reader.Read());
                Assert.True(reader.HasRows);
                await reader.NextResultAsync();
                Assert.False(reader.HasRows);
            }

            command.CommandText = $"SELECT * FROM {table}";
            if (prepare == PrepareOrNot.Prepared)
                command.Prepare();
            using (var reader = await command.ExecuteReaderAsync(Behavior))
            {
                reader.Read();
                Assert.False(reader.HasRows);
            }

            command.CommandText = "SELECT 1";
            if (prepare == PrepareOrNot.Prepared)
                command.Prepare();
            using (var reader = await command.ExecuteReaderAsync(Behavior))
            {
                reader.Read();
                reader.Close();
                {
                    var __ex = Assert.Throws<InvalidOperationException>(() => reader.HasRows);
                }

            }

            command.CommandText = $"INSERT INTO {table} (name) VALUES ('foo'); SELECT * FROM {table}";
            if (prepare == PrepareOrNot.Prepared)
                command.Prepare();
            using (var reader = await command.ExecuteReaderAsync())
            {
                Assert.True(reader.HasRows);
                reader.Read();
                Assert.Equal("foo", reader.GetString(0));
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task HasRows_without_resultset()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            using var command = new OpenGaussCommand($"DELETE FROM {table} WHERE name = 'unknown'", conn);
            using var reader = await command.ExecuteReaderAsync(Behavior);
            Assert.False(reader.HasRows);
        }

        [SkippableFact]
        public async Task Interval_as_TimeSpan()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("SELECT CAST('1 hour' AS interval) AS dauer", conn);
            using var dr = await command.ExecuteReaderAsync(Behavior);
            Assert.True(dr.HasRows);
            Assert.True(dr.Read());
            Assert.True(dr.HasRows);
            var ts = dr.GetTimeSpan(0);
        }

        [SkippableFact]
        public async Task Close_connection_in_middle_of_row()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1, 2", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/pull/1266")]
        public async Task Reader_next_result_exception_handling()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table1);
            await using var __ = await GetTempTableName(conn, out var table2);
            await using var ___ = GetTempFunctionName(conn, out var function);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}");

            var initializeTablesSql = $@"
CREATE TABLE {table1} (value int NOT NULL);
CREATE TABLE {table2} (value int UNIQUE);
ALTER TABLE ONLY {table1} ADD CONSTRAINT fkey FOREIGN KEY (value) REFERENCES {table2}(value) DEFERRABLE INITIALLY DEFERRED;
CREATE FUNCTION {function}(_value int) RETURNS int AS $BODY$
BEGIN
    INSERT INTO {table1}(value) VALUES(_value);
    RETURN _value;
END;
$BODY$
LANGUAGE plpgsql VOLATILE";

            await conn.ExecuteNonQueryAsync(initializeTablesSql);
            using var cmd = new OpenGaussCommand($"SELECT {function}(1)", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);


            {
                var __ex = Assert.Throws<PostgresException>(() => reader.NextResult());
                Assert.Equal("23503", __ex.SqlState);
            }

        }

#pragma warning disable 618 // OpenGaussDate is obsolete, remove in 7.0
        [SkippableFact]
        public async Task Invalid_cast()
        {
            using var conn = await OpenConnectionAsync();
            // Chunking type handler
            using (var cmd = new OpenGaussCommand("SELECT 'foo'", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader.GetInt32(0));
                }

            }
            // Simple type handler
            using (var cmd = new OpenGaussCommand("SELECT 1", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                {
                    var __ex = Assert.Throws<InvalidCastException>(() => reader.GetDate(0));
                }

            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }
#pragma warning restore 618

        [SkippableFact]
        public async Task Many_reads()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT generate_series(1, {conn.Settings.ReadBufferSize})", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            for (var i = 1; i <= conn.Settings.ReadBufferSize; i++)
            {
                Assert.True(reader.Read());
                Assert.Equal(i, reader.GetInt32(0));
            }
            Assert.False(reader.Read());
        }

        [SkippableFact]
        public async Task Nullable_scalar()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var p1 = new OpenGaussParameter { ParameterName = "p1", Value = DBNull.Value, OpenGaussDbType = OpenGaussDbType.Smallint };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = (short)8 };
            Assert.Equal(OpenGaussDbType.Smallint, p2.OpenGaussDbType);
            Assert.Equal(DbType.Int16, p2.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(short), reader.GetFieldType(i));
                Assert.Equal("smallint", reader.GetDataTypeName(i));
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, reader.GetFieldValue<object>(0));
            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetFieldValue<int>(0));
            }

            Assert.Null(Record.Exception(() => reader.GetFieldValue<int?>(0)));
            Assert.Null(reader.GetFieldValue<int?>(0));

            Assert.Null(Record.Exception(() => reader.GetFieldValue<object>(1)));
            Assert.Null(Record.Exception(() => reader.GetFieldValue<int>(1)));
            Assert.Null(Record.Exception(() => reader.GetFieldValue<int?>(1)));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, reader.GetFieldValue<object>(1));
            Assert.Equal(8, reader.GetFieldValue<int>(1));
            Assert.Equal(8, reader.GetFieldValue<int?>(1));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2913")]
        public async Task Bug2913_reading_previous_query_messages()
        {
            // No point in testing for multiplexing, as every query may use another connection
            if (IsMultiplexing)
                return;

            var firstMrs = new ManualResetEventSlim(false);
            var secondMrs = new ManualResetEventSlim(false);

            var secondQuery = Task.Run(async () =>
            {
                firstMrs.Wait();
                await using var secondConn = await OpenConnectionAsync();
                using var secondCmd = new OpenGaussCommand(@"SELECT 1; SELECT 2;", secondConn);
                await using var secondReader = await secondCmd.ExecuteReaderAsync(Behavior | CommandBehavior.CloseConnection);

                // Check, that StatementIndex is equals to default value
                Assert.Equal(0, secondReader.StatementIndex);
                secondMrs.Wait();
                // Check, that the first query didn't change StatementIndex
                Assert.Equal(0, secondReader.StatementIndex);
            });

            await using (var firstConn = await OpenConnectionAsync())
            {
                // Executing a query, which fails with OpenGaussException on reader disposing, as NotExistingTable doesn't exist
                using var firstCmd = new OpenGaussCommand(@"SELECT 1; SELECT * FROM NotExistingTable;", firstConn);
                await using var firstReader = await firstCmd.ExecuteReaderAsync(Behavior | CommandBehavior.CloseConnection);

                Assert.Equal(0, firstReader.StatementIndex);

                firstReader.ReaderClosed += (s, e) =>
                {
                    // Starting a second query, which in case of a bug uses firstConn
                    firstMrs.Set();
                    // Waiting for the second query to start executing
                    Thread.Sleep(100);
                    // After waiting, reader is free to reset prepared statements, which also increments StatementIndex
                };

                Assert.ThrowsAsync<PostgresException>(firstReader.NextResultAsync).GetAwaiter().GetResult();

                secondMrs.Set();
            }

            await secondQuery;

            // If we're here and a bug is still not fixed, we fail while executing reader, as we're reading skipped messages for the second query
            await using var thirdConn = OpenConnection();
            using var thirdCmd = new OpenGaussCommand(@"SELECT 1; SELECT 2;", thirdConn);
            await using var thirdReader = await thirdCmd.ExecuteReaderAsync(Behavior | CommandBehavior.CloseConnection);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2913")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3289")]
        public async Task Reader_close_and_dispose()
        {
            await using var conn = await OpenConnectionAsync();
            using var cmd1 = conn.CreateCommand();
            cmd1.CommandText = "SELECT 1";

            var reader1 = await cmd1.ExecuteReaderAsync(Behavior | CommandBehavior.CloseConnection);
            await reader1.CloseAsync();

            await conn.OpenAsync();
            cmd1.Connection = conn;
            var reader2 = await cmd1.ExecuteReaderAsync(Behavior | CommandBehavior.CloseConnection);
            Assert.NotSame(reader2, reader1);
            Assert.Equal(ReaderState.BeforeResult, reader2.State);

            await reader1.DisposeAsync();

            Assert.Equal(ReaderState.BeforeResult, reader2.State);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2964")]
        public async Task Bug2964_connection_close_and_reader_dispose()
        {
            await using var conn = await OpenConnectionAsync();
            using var cmd1 = conn.CreateCommand();
            cmd1.CommandText = "SELECT 1";

            var reader1 = await cmd1.ExecuteReaderAsync(Behavior);
            await conn.CloseAsync();
            await conn.OpenAsync();

            var reader2 = await cmd1.ExecuteReaderAsync(Behavior);
            Assert.NotSame(reader2, reader1);
            Assert.Equal(ReaderState.BeforeResult, reader2.State);

            await reader1.DisposeAsync();

            Assert.Equal(ReaderState.BeforeResult, reader2.State);
        }

        [SkippableFact]
        public async Task Reader_reuse_on_dispose()
        {
            await using var conn = await OpenConnectionAsync();
            await using var tx = await conn.BeginTransactionAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1";

            var reader1 = await cmd.ExecuteReaderAsync(Behavior);
            await reader1.ReadAsync();
            await reader1.DisposeAsync();

            var reader2 = await cmd.ExecuteReaderAsync(Behavior);
            Assert.Same(reader2, reader1);
            await reader2.DisposeAsync();
        }

        [SkippableFact]
        public async Task Unbound_reader_reuse()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                MinPoolSize = 1,
                MaxPoolSize = 1,
            };
            using var _ = CreateTempPool(csb.ToString(), out var connectionString);

            await using var conn1 = await OpenConnectionAsync(connectionString);
            using var cmd1 = conn1.CreateCommand();
            cmd1.CommandText = "SELECT 1";
            var reader1 = await cmd1.ExecuteReaderAsync(Behavior);
            await using (var __ = reader1)
            {
                Assert.True(reader1.ReadAsync().GetAwaiter().GetResult());
                Assert.Equal(1, reader1.GetInt32(0));

                await reader1.CloseAsync();
                await conn1.CloseAsync();
            }

            await using var conn2 = await OpenConnectionAsync(connectionString);
            using var cmd2 = conn2.CreateCommand();
            cmd2.CommandText = "SELECT 2";
            var reader2 = await cmd2.ExecuteReaderAsync(Behavior);
            await using (var __ = reader2)
            {
                Assert.True(reader2.ReadAsync().GetAwaiter().GetResult());
                Assert.Equal(2, reader2.GetInt32(0));
                Assert.NotSame(reader2, reader1);

                await reader2.CloseAsync();
                await conn2.CloseAsync();
            }

            await using var conn3 = await OpenConnectionAsync(connectionString);
            using var cmd3 = conn3.CreateCommand();
            cmd3.CommandText = "SELECT 3";
            var reader3 = await cmd3.ExecuteReaderAsync(Behavior);
            await using (var __ = reader3)
            {
                Assert.True(reader3.ReadAsync().GetAwaiter().GetResult());
                Assert.Equal(3, reader3.GetInt32(0));
                Assert.Same(reader3, reader1);

                await reader3.CloseAsync();
                await conn3.CloseAsync();
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3772")]
        public async Task Bug3772()
        {
            if (!IsSequential)
                return;

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            var pgMock = await postmasterMock.WaitForServerConnection();
            pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4), new FieldDescription(PostgresTypeOIDs.Bytea));

            var intValue = new byte[] { 0, 0, 0, 1 };
            var byteValue = new byte[] { 1, 2, 3, 4 };

            var writeBuffer = pgMock.WriteBuffer;
            writeBuffer.WriteByte((byte)BackendMessageCode.DataRow);
            writeBuffer.WriteInt32(4 + 2 + intValue.Length + byteValue.Length + 8);
            writeBuffer.WriteInt16(2);
            writeBuffer.WriteInt32(intValue.Length);
            writeBuffer.WriteBytes(intValue);
            await pgMock.FlushAsync();

            using var cmd = new OpenGaussCommand("SELECT some_int, some_byte FROM some_table", conn);
            await using var reader = await cmd.ExecuteReaderAsync(Behavior);

            await reader.ReadAsync();

            reader.GetInt32(0);

            Assert.Equal(0, reader.Connector.ReadBuffer.ReadBytesLeft);
            Assert.NotEqual(0, reader.Connector.ReadBuffer.ReadPosition);

            writeBuffer.WriteInt32(byteValue.Length);
            writeBuffer.WriteBytes(byteValue);
            await pgMock
                .WriteDataRow(intValue, Enumerable.Range(1, 100).Select(x => (byte)x).ToArray())
                .WriteCommandComplete()
                .WriteReadyForQuery()
                .FlushAsync();

            await reader.GetFieldValueAsync<byte[]>(1);

            Assert.Null(Record.ExceptionAsync(reader.ReadAsync).GetAwaiter().GetResult());
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Dispose_swallows_exceptions(bool async)
        {
            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);
            var pgMock = await postmasterMock.WaitForServerConnection();

            // Write responses for the query, but break the connection before sending CommandComplete/ReadyForQuery
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRow(BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(1)))
                .FlushAsync();

            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            await reader.ReadAsync();

            pgMock.Close();

            if (async)
                Assert.Null(Record.Exception(() => reader.Dispose()));
            else
                Assert.Null(Record.ExceptionAsync(async () => await reader.DisposeAsync()).GetAwaiter().GetResult());
        }

        #region GetBytes / GetStream

        [SkippableFact]
        public async Task GetBytes()
        {
            using var conn = await OpenConnectionAsync();
            await using var __ = await CreateTempTable(conn, "bytes BYTEA", out var table);

            // TODO: This is too small to actually test any interesting sequential behavior
            byte[] expected = { 1, 2, 3, 4, 5 };
            var actual = new byte[expected.Length];
            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (bytes) VALUES ({EncodeByteaHex(expected)})");

            var query = $"SELECT bytes, 'foo', bytes, 'bar', bytes, bytes FROM {table}";
            using var cmd = new OpenGaussCommand(query, conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();

            Assert.Equal(2, reader.GetBytes(0, 0, actual, 0, 2));
            Assert.Equal(expected[0], actual[0]);
            Assert.Equal(expected[1], actual[1]);
            Assert.Equal(expected.Length, reader.GetBytes(0, 0, null, 0, 0));
            if (IsSequential)
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetBytes(0, 0, actual, 4, 1));
            }

            else
            {
                Assert.Equal(1, reader.GetBytes(0, 0, actual, 4, 1));
                Assert.Equal(expected[0], actual[4]);
            }
            Assert.Equal(3, reader.GetBytes(0, 2, actual, 2, 3));
            Assert.Equal(expected, actual);
            Assert.Equal(expected.Length, reader.GetBytes(0, 0, null, 0, 0));

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetBytes(1, 0, null, 0, 0));
            }

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetBytes(1, 0, actual, 0, 1));
            }

            Assert.Equal("foo", reader.GetString(1));
            reader.GetBytes(2, 0, actual, 0, 2);
            // Jump to another column from the middle of the column
            reader.GetBytes(4, 0, actual, 0, 2);
            Assert.Equal(1, reader.GetBytes(4, expected.Length - 1, actual, 0, 2));
            Assert.Equal(expected[expected.Length - 1], actual[0]);
            {
                var __ex = Assert.Throws<IndexOutOfRangeException>(() => reader.GetBytes(4, 0, actual, 0, actual.Length + 1));
            }

            // Close in the middle of a column
            reader.GetBytes(5, 0, actual, 0, 2);

            //var result = (byte[]) cmd.ExecuteScalar();
            //Assert.AreEqual(2, result.Length);
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task GetStream_second_time_throws(bool isAsync)
        {
            var expected = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            var streamGetter = BuildStreamGetter(isAsync);

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT {EncodeByteaHex(expected)}::bytea", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);

            await reader.ReadAsync();

            using var stream = await streamGetter(reader, 0);

            {
                var __ex = Assert.ThrowsAsync<InvalidOperationException>(async () => await streamGetter(reader, 0)).GetAwaiter().GetResult();
            }

        }

        public static IEnumerable<object[]> GetStreamCases()
        {
            var binary = MemoryMarshal
                .AsBytes<int>(Enumerable.Range(0, 1024).ToArray())
                .ToArray();
            yield return new object[] { binary, binary, true };
            yield return new object[] { binary, binary, false };

            var bigBinary = MemoryMarshal
                .AsBytes<int>(Enumerable.Range(0, 8193).ToArray())
                .ToArray();
            yield return new object[] { bigBinary, bigBinary, true };
            yield return new object[] { bigBinary, bigBinary, false };

            var bigint = 0xDEADBEEFL;
            var bigintBinary = BitConverter.GetBytes(
                BitConverter.IsLittleEndian
                ? BinaryPrimitives.ReverseEndianness(bigint)
                : bigint);
            yield return new object[] { bigint, bigintBinary, true };
            yield return new object[] { bigint, bigintBinary, false };
        }

        [SkippableTheory]
        [MemberData(nameof(GetStreamCases))]
        public async Task GetStream(object generic, byte[] binary, bool isAsync)
        {
            var streamGetter = BuildStreamGetter(isAsync);
            var expected = binary;
            var actual = new byte[expected.Length];

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p, @p", conn) { Parameters = { new OpenGaussParameter("p", generic) } };
            using var reader = await cmd.ExecuteReaderAsync(Behavior);

            await reader.ReadAsync();

            using var stream = await streamGetter(reader, 0);
            Assert.Equal(Behavior == CommandBehavior.Default, stream.CanSeek);
            Assert.Equal(expected.Length, stream.Length);

            var position = 0;
            while (position < actual.Length)
            {
                if (isAsync)
                    position += await stream.ReadAsync(actual, position, actual.Length - position);
                else
                    position += stream.Read(actual, position, actual.Length - position);
            }

            Assert.Equal(expected, actual);
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Open_stream_when_changing_columns(bool isAsync)
        {
            var streamGetter = BuildStreamGetter(isAsync);

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand(@"SELECT @p, @p", conn);
            var data = new byte[] { 1, 2, 3 };
            cmd.Parameters.Add(new OpenGaussParameter("p", data));
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            var stream = await streamGetter(reader, 0);
            // ReSharper disable once UnusedVariable
            var v = reader.GetValue(1);
            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => stream.ReadByte());
            }

        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Open_stream_when_changing_rows(bool isAsync)
        {
            var streamGetter = BuildStreamGetter(isAsync);

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand(@"SELECT @p", conn);
            var data = new byte[] { 1, 2, 3 };
            cmd.Parameters.Add(new OpenGaussParameter("p", data));
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            var s1 = await streamGetter(reader, 0);
            reader.Read();
            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => s1.ReadByte());
            }

        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task GetBytes_with_null(bool isAsync)
        {
            var streamGetter = BuildStreamGetter(isAsync);

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "bytes BYTEA", out var table);

            var buf = new byte[8];
            await conn.ExecuteNonQueryAsync($"INSERT INTO {table} (bytes) VALUES (NULL)");
            using var cmd = new OpenGaussCommand($"SELECT bytes FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            Assert.True(reader.IsDBNull(0));
            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetBytes(0, 0, buf, 0, 1));
            }

            {
                var __ex = Assert.ThrowsAsync<InvalidCastException>(async () => await streamGetter(reader, 0)).GetAwaiter().GetResult();
            }

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetBytes(0, 0, null, 0, 0));
            }

        }

        static Func<OpenGaussDataReader, int, Task<Stream>> BuildStreamGetter(bool isAsync)
            => isAsync
                ? (Func<OpenGaussDataReader, int, Task<Stream>>)((r, index) => r.GetStreamAsync(index))
                : (r, index) => Task.FromResult(r.GetStream(index));

        #endregion GetBytes / GetStream

        #region GetChars / GetTextReader

        [SkippableFact]
        public async Task GetChars()
        {
            using var conn = await OpenConnectionAsync();
            // TODO: This is too small to actually test any interesting sequential behavior
            const string str = "ABCDE";
            var expected = str.ToCharArray();
            var actual = new char[expected.Length];

            var queryText = $@"SELECT '{str}', 3, '{str}', 4, '{str}', '{str}', '{str}'";
            using var cmd = new OpenGaussCommand(queryText, conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();

            Assert.Equal(2, reader.GetChars(0, 0, actual, 0, 2));
            Assert.Equal(expected[0], actual[0]);
            Assert.Equal(expected[1], actual[1]);
            Assert.Equal(expected.Length, reader.GetChars(0, 0, null, 0, 0));
            // Note: Unlike with bytea, finding out the length of the column consumes it (variable-width
            // UTF8 encoding)
            Assert.Equal(2, reader.GetChars(2, 0, actual, 0, 2));
            if (IsSequential)
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetChars(2, 0, actual, 4, 1));
            }

            else
            {
                Assert.Equal(1, reader.GetChars(2, 0, actual, 4, 1));
                Assert.Equal(expected[0], actual[4]);
            }
            Assert.Equal(3, reader.GetChars(2, 2, actual, 2, 3));
            Assert.Equal(expected, actual);
            //Assert.That(reader.GetChars(2, 0, null, 0, 0), Is.EqualTo(expected.Length), "Bad column length");

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetChars(3, 0, null, 0, 0));
            }

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetChars(3, 0, actual, 0, 1));
            }

            Assert.Equal(4, reader.GetInt32(3));
            reader.GetChars(4, 0, actual, 0, 2);
            // Jump to another column from the middle of the column
            reader.GetChars(5, 0, actual, 0, 2);
            Assert.Equal(1, reader.GetChars(5, expected.Length - 1, actual, 0, 2));
            Assert.Equal(expected[expected.Length - 1], actual[0]);
            {
                var __ex = Assert.Throws<IndexOutOfRangeException>(() => reader.GetChars(5, 0, actual, 0, actual.Length + 1));
            }

            // Close in the middle of a column
            reader.GetChars(6, 0, actual, 0, 2);
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task GetTextReader(bool isAsync)
        {
            Func<OpenGaussDataReader, int, Task<TextReader>> textReaderGetter;
            if (isAsync)
                textReaderGetter = (r, index) => r.GetTextReaderAsync(index);
            else
                textReaderGetter = (r, index) => Task.FromResult(r.GetTextReader(index));

            using var conn = await OpenConnectionAsync();
            // TODO: This is too small to actually test any interesting sequential behavior
            const string str = "ABCDE";
            var expected = str.ToCharArray();
            var actual = new char[expected.Length];
            //ExecuteNonQuery(String.Format(@"INSERT INTO data (field_text) VALUES ('{0}')", str));

            var queryText = $@"SELECT '{str}', 'foo'";
            using var cmd = new OpenGaussCommand(queryText, conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();

            var textReader = await textReaderGetter(reader, 0);
            textReader.Read(actual, 0, 2);
            Assert.Equal(expected[0], actual[0]);
            Assert.Equal(expected[1], actual[1]);
            {
                var __ex = Assert.ThrowsAsync<InvalidOperationException>(async () => await textReaderGetter(reader, 0)).GetAwaiter().GetResult();
            }

            textReader.Read(actual, 2, 1);
            Assert.Equal(expected[2], actual[2]);
            textReader.Dispose();

            if (IsSequential)
            {
                var __ex = Assert.Throws<InvalidOperationException>(() => reader.GetChars(0, 0, actual, 4, 1));
            }

            else
            {
                Assert.Equal(1, reader.GetChars(0, 0, actual, 4, 1));
                Assert.Equal(expected[0], actual[4]);
            }
            Assert.Equal("foo", reader.GetString(1));
        }

        [SkippableFact]
        public async Task Open_TextReader_when_changing_columns()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand(@"SELECT 'some_text', 'some_text'", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            var textReader = reader.GetTextReader(0);
            // ReSharper disable once UnusedVariable
            var v = reader.GetValue(1);
            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => textReader.Peek());
            }

        }

        [SkippableFact]
        public async Task Open_TextReader_when_changing_rows()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand(@"SELECT 'some_text', 'some_text'", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            var tr1 = reader.GetTextReader(0);
            reader.Read();
            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => tr1.Peek());
            }

        }

        [SkippableFact]
        public async Task GetChars_when_null()
        {
            var buf = new char[8];
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT NULL::TEXT", conn);
            using var reader = await cmd.ExecuteReaderAsync(Behavior);
            reader.Read();
            Assert.True(reader.IsDBNull(0));
            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetChars(0, 0, buf, 0, 1));
            }

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetTextReader(0));
            }

            {
                var __ex = Assert.Throws<InvalidCastException>(() => reader.GetChars(0, 0, null, 0, 0));
            }

        }

        [SkippableFact]
        public async Task Reader_is_reused()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: Fails");

            using var conn = await OpenConnectionAsync();
            OpenGaussDataReader reader1;

            using (var cmd = new OpenGaussCommand("SELECT 8", conn))
            using (reader1 = await cmd.ExecuteReaderAsync(Behavior))
            {
                reader1.Read();
                Assert.Equal(8, reader1.GetInt32(0));
            }

            using (var cmd = new OpenGaussCommand("SELECT 9", conn))
            using (var reader2 = await cmd.ExecuteReaderAsync(Behavior))
            {
                Assert.Same(reader1, reader2);
                reader2.Read();
                Assert.Equal(9, reader2.GetInt32(0));
            }
        }

        #endregion GetChars / GetTextReader

#if DEBUG
        [SkippableFact(Timeout = 5000)]
        public async Task SafeReadException()
        {
            if (IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            // Temporarily reroute integer to go to a type handler which generates SafeReadExceptions
            conn.TypeMapper.AddTypeResolverFactory(new ExplodingTypeHandlerResolverFactory(safe: true));
            using var cmd = new OpenGaussCommand(@"SELECT 1, 'hello'", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            reader.Read();
            {
                var __ex = Assert.ThrowsAny<Exception>(() => reader.GetInt32(0));
                Assert.Equal("Safe read exception as requested", __ex.Message);
            }

            Assert.Equal("hello", reader.GetString(1));
        }

        [SkippableFact(Timeout = 5000)]
        public async Task Non_SafeReadException()
        {
            if (IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            // Temporarily reroute integer to go to a type handler which generates some exception
            conn.TypeMapper.AddTypeResolverFactory(new ExplodingTypeHandlerResolverFactory(safe: false));
            using var cmd = new OpenGaussCommand(@"SELECT 1, 'hello'", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            reader.Read();
            {
                var __ex = Assert.ThrowsAny<Exception>(() => reader.GetInt32(0));
                Assert.Equal("Non-safe read exception as requested", __ex.Message);
            }

            Assert.Equal(ConnectionState.Broken, conn.FullState);
            Assert.Equal(ConnectionState.Closed, conn.State);
        }
#endif

        #region Cancellation

        [SkippableFact]
        public async Task ReadAsync_cancel_command_soft()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, with a single data row (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRow(BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(1)))
                .FlushAsync();

            using var cmd = new OpenGaussCommand("SELECT some_int FROM some_table", conn);
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                // Successfully read the first row
                Assert.True(await reader.ReadAsync());
                Assert.Equal(1, reader.GetInt32(0));

                // Attempt to read the second row - simulate blocking and cancellation
                var task = reader.ReadAsync();
                cmd.Cancel();

                var processId = (await postmasterMock.WaitForCancellationRequest()).ProcessId;
                Assert.Equal(conn.ProcessID, processId);

                await pgMock
                    .WriteErrorResponse(PostgresErrorCodes.QueryCanceled)
                    .WriteReadyForQuery()
                    .FlushAsync();

                var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await task).GetAwaiter().GetResult()!;
                {
                    var __ex = Assert.IsType<PostgresException>(exception.InnerException);
                    Assert.Equal(PostgresErrorCodes.QueryCanceled, __ex.SqlState);
                }


                Assert.Equal(ConnectionState.Open | ConnectionState.Fetching, conn.FullState);
            }

            await pgMock.WriteScalarResponseAndFlush(1);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task ReadAsync_cancel_soft()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, with a single data row (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRow(BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(1)))
                .FlushAsync();

            using var cmd = new OpenGaussCommand("SELECT some_int FROM some_table", conn);
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                // Successfully read the first row
                Assert.True(await reader.ReadAsync());
                Assert.Equal(1, reader.GetInt32(0));

                // Attempt to read the second row - simulate blocking and cancellation
                var cancellationSource = new CancellationTokenSource();
                var task = reader.ReadAsync(cancellationSource.Token);
                cancellationSource.Cancel();

                var processId = (await postmasterMock.WaitForCancellationRequest()).ProcessId;
                Assert.Equal(conn.ProcessID, processId);

                await pgMock
                    .WriteErrorResponse(PostgresErrorCodes.QueryCanceled)
                    .WriteReadyForQuery()
                    .FlushAsync();

                var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await task).GetAwaiter().GetResult()!;
                {
                    var __ex = Assert.IsType<PostgresException>(exception.InnerException);
                    Assert.Equal(PostgresErrorCodes.QueryCanceled, __ex.SqlState);
                }

                Assert.Equal(cancellationSource.Token, exception.CancellationToken);

                Assert.Equal(ConnectionState.Open | ConnectionState.Fetching, conn.FullState);
            }

            await pgMock.WriteScalarResponseAndFlush(1);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task NextResult_cancel_soft()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, only for the first resultset (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRow(BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(1)))
                .WriteCommandComplete()
                .FlushAsync();

            using var cmd = new OpenGaussCommand("SELECT 1; SELECT 2", conn);
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                // Successfully read the first resultset
                Assert.True(await reader.ReadAsync());
                Assert.Equal(1, reader.GetInt32(0));

                // Attempt to advance to the second resultset - simulate blocking and cancellation
                var cancellationSource = new CancellationTokenSource();
                var task = reader.NextResultAsync(cancellationSource.Token);
                cancellationSource.Cancel();

                var processId = (await postmasterMock.WaitForCancellationRequest()).ProcessId;
                Assert.Equal(conn.ProcessID, processId);

                await pgMock
                    .WriteErrorResponse(PostgresErrorCodes.QueryCanceled)
                    .WriteReadyForQuery()
                    .FlushAsync();

                var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await task).GetAwaiter().GetResult()!;
                {
                    var __ex = Assert.IsType<PostgresException>(exception.InnerException);
                    Assert.Equal(PostgresErrorCodes.QueryCanceled, __ex.SqlState);
                }

                Assert.Equal(cancellationSource.Token, exception.CancellationToken);

                Assert.Equal(ConnectionState.Open | ConnectionState.Fetching, conn.FullState);
            }

            await pgMock.WriteScalarResponseAndFlush(1);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ReadAsync_cancel_hard(bool passCancelledToken)
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, with a single data row (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRow(BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(1)))
                .FlushAsync();

            using var cmd = new OpenGaussCommand("SELECT some_int FROM some_table", conn);
            await using var reader = await cmd.ExecuteReaderAsync(Behavior);

            // Successfully read the first row
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt32(0));

            // Attempt to read the second row - simulate blocking and cancellation
            var cancellationSource = new CancellationTokenSource();
            if (passCancelledToken)
                cancellationSource.Cancel();
            var task = reader.ReadAsync(cancellationSource.Token);
            cancellationSource.Cancel();

            var processId = (await postmasterMock.WaitForCancellationRequest()).ProcessId;
            Assert.Equal(conn.ProcessID, processId);

            // Send no response from server, wait for the cancellation attempt to time out
            var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await task).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(exception.InnerException);
            Assert.Equal(cancellationSource.Token, exception.CancellationToken);

            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task NextResultAsync_cancel_hard(bool passCancelledToken)
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, with a single data row (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRow(BitConverter.GetBytes(BinaryPrimitives.ReverseEndianness(1)))
                .WriteCommandComplete()
                .FlushAsync();

            using var cmd = new OpenGaussCommand("SELECT some_int FROM some_table", conn);
            await using var reader = await cmd.ExecuteReaderAsync(Behavior);

            // Successfully read the first resultset
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt32(0));

            // Attempt to read the second row - simulate blocking and cancellation
            var cancellationSource = new CancellationTokenSource();
            if (passCancelledToken)
                cancellationSource.Cancel();
            var task = reader.NextResultAsync(cancellationSource.Token);
            cancellationSource.Cancel();

            var processId = (await postmasterMock.WaitForCancellationRequest()).ProcessId;
            Assert.Equal(conn.ProcessID, processId);

            // Send no response from server, wait for the cancellation attempt to time out
            var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await task).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(exception.InnerException);
            Assert.Equal(cancellationSource.Token, exception.CancellationToken);

            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task GetFieldValueAsync_sequential_cancel(bool passCancelledToken)
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            if (!IsSequential)
                return;

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, with a single data row (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Bytea))
                .WriteDataRowWithFlush(new byte[10000]);

            using var cmd = new OpenGaussCommand("SELECT some_bytea FROM some_table", conn);
            await using var reader = await cmd.ExecuteReaderAsync(Behavior);

            await reader.ReadAsync();

            using var cts = new CancellationTokenSource();
            if (passCancelledToken)
                cts.Cancel();
            var task = reader.GetFieldValueAsync<byte[]>(0, cts.Token);
            cts.Cancel();

            var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await task).GetAwaiter().GetResult()!;
            Assert.Null(exception.InnerException);

            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableTheory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task IsDBNullAsync_sequential_cancel(bool passCancelledToken)
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            if (!IsSequential)
                return;

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, with a single data row (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Bytea), new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRowWithFlush(new byte[10000], new byte[4]);

            using var cmd = new OpenGaussCommand("SELECT some_bytea, some_int FROM some_table", conn);
            await using var reader = await cmd.ExecuteReaderAsync(Behavior);

            await reader.ReadAsync();

            using var cts = new CancellationTokenSource();
            if (passCancelledToken)
                cts.Cancel();
            var task = reader.IsDBNullAsync(1, cts.Token);
            cts.Cancel();

            var exception = Assert.ThrowsAsync<OperationCanceledException>(async () => await task).GetAwaiter().GetResult()!;
            Assert.Null(exception.InnerException);

            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableFact]
        public async Task Cancel_multiplexing_disabled()
        {
            if (!IsMultiplexing)
                return;

            using var _ = CreateTempPool(ConnectionString, out var connString);
            await using var conn = await OpenConnectionAsync(connString);
            await using var cmd = new OpenGaussCommand("SELECT generate_series(1, 100); SELECT generate_series(1, 100)", conn);
            using var cts = new CancellationTokenSource();
            await using var reader = await cmd.ExecuteReaderAsync(Behavior);
            Assert.True(await reader.ReadAsync());
            cts.Cancel();
            while (await reader.ReadAsync(cts.Token)) { }
            Assert.True(await reader.NextResultAsync(cts.Token));
            while (await reader.ReadAsync(cts.Token)) { }
            Assert.False(conn.Connector!.UserCancellationRequested);
        }

        #endregion Cancellation

        #region Timeout

        [SkippableFact(Timeout = 10000)]
        public async Task GetFieldValueAsync_sequential_timeout()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            if (!IsSequential)
                return;

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString);
            csb.CommandTimeout = 3;
            csb.CancellationTimeout = 15000;

            await using var postmasterMock = PgPostmasterMock.Start(csb.ToString());
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, with a single data row (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Bytea))
                .WriteDataRowWithFlush(new byte[10000]);

            using var cmd = new OpenGaussCommand("SELECT some_bytea FROM some_table", conn);
            await using var reader = await cmd.ExecuteReaderAsync(Behavior);

            await reader.ReadAsync();

            var task = reader.GetFieldValueAsync<byte[]>(0);

            var exception = Assert.ThrowsAsync<OpenGaussException>(async () => await task).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(exception.InnerException);

            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableFact(Timeout = 10000)]
        public async Task IsDBNullAsync_sequential_timeout()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            if (!IsSequential)
                return;

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString);
            csb.CommandTimeout = 3;
            csb.CancellationTimeout = 15000;

            await using var postmasterMock = PgPostmasterMock.Start(csb.ToString());
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            // Write responses to the query we're about to send, with a single data row (we'll attempt to read two)
            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Bytea), new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRowWithFlush(new byte[10000], new byte[4]);

            using var cmd = new OpenGaussCommand("SELECT some_bytea, some_int FROM some_table", conn);
            await using var reader = await cmd.ExecuteReaderAsync(Behavior);

            await reader.ReadAsync();

            var task = reader.GetFieldValueAsync<byte[]>(0);

            var exception = Assert.ThrowsAsync<OpenGaussException>(async () => await task).GetAwaiter().GetResult()!;
            Assert.IsType<TimeoutException>(exception.InnerException);

            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3446")]
        public async Task Bug3446()
        {
            if (IsMultiplexing)
                return; // Multiplexing, cancellation

            await using var postmasterMock = PgPostmasterMock.Start(ConnectionString);
            using var _ = CreateTempPool(postmasterMock.ConnectionString, out var connectionString);
            await using var conn = await OpenConnectionAsync(connectionString);

            var pgMock = await postmasterMock.WaitForServerConnection();
            await pgMock
                .WriteParseComplete()
                .WriteBindComplete()
                .WriteRowDescription(new FieldDescription(PostgresTypeOIDs.Int4))
                .WriteDataRow(new byte[4])
                .FlushAsync();

            using var cmd = new OpenGaussCommand("SELECT some_int FROM some_table", conn);
            await using (var reader = await cmd.ExecuteReaderAsync(Behavior))
            {
                await reader.ReadAsync();
                cmd.Cancel();
                await postmasterMock.WaitForCancellationRequest();
                await pgMock
                        .WriteErrorResponse(PostgresErrorCodes.QueryCanceled)
                        .WriteReadyForQuery()
                        .FlushAsync();
            }

            Assert.Equal(ConnectorState.Ready, conn.Connector!.State);
        }

        #endregion

        #region Initialization / setup / teardown

        // ReSharper disable InconsistentNaming
        readonly bool IsSequential;
        readonly CommandBehavior Behavior;
        // ReSharper restore InconsistentNaming

        public ReaderTests(MultiplexingMode multiplexingMode, CommandBehavior behavior) : base(multiplexingMode)
        {
            Behavior = behavior;
            IsSequential = (Behavior & CommandBehavior.SequentialAccess) != 0;
        }

        #endregion
    }

    #region Mock Type Handlers

    class ExplodingTypeHandlerResolverFactory : TypeHandlerResolverFactory
    {
        readonly bool _safe;
        public ExplodingTypeHandlerResolverFactory(bool safe) => _safe = safe;
        public override TypeHandlerResolver Create(PhysicalConnector connector) => new ExplodingTypeHandlerResolver(_safe);

        public override TypeMappingInfo GetMappingByDataTypeName(string dataTypeName) => throw new NotSupportedException();
        public override string? GetDataTypeNameByClrType(Type clrType) => throw new NotSupportedException();
        public override string? GetDataTypeNameByValueDependentValue(object value) => throw new NotSupportedException();

        class ExplodingTypeHandlerResolver : TypeHandlerResolver
        {
            readonly bool _safe;

            public ExplodingTypeHandlerResolver(bool safe) => _safe = safe;

            public override OpenGaussTypeHandler? ResolveByDataTypeName(string typeName) =>
                typeName == "integer" ? new ExplodingTypeHandler(null!, _safe) : null;
            public override OpenGaussTypeHandler? ResolveByClrType(Type type) => null;
            public override TypeMappingInfo GetMappingByDataTypeName(string dataTypeName) => throw new NotImplementedException();
        }
    }

    class ExplodingTypeHandler : OpenGaussSimpleTypeHandler<int>
    {
        readonly bool _safe;

        internal ExplodingTypeHandler(PostgresType postgresType, bool safe) : base(postgresType) => _safe = safe;

        public override int Read(OpenGaussReadBuffer buf, int len, FieldDescription? fieldDescription = null)
        {
            buf.ReadInt32();

            throw _safe
                ? new Exception("Safe read exception as requested")
                : buf.Connector.Break(new Exception("Non-safe read exception as requested"));
        }

        public override int ValidateAndGetLength(int value, OpenGaussParameter? parameter) => throw new NotSupportedException();
        public override int ValidateObjectAndGetLength(object? value, ref OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter)
            => throw new NotSupportedException();
        public override void Write(int value, OpenGaussWriteBuffer buf, OpenGaussParameter? parameter) => throw new NotSupportedException();

        public override Task WriteObjectWithLength(
            object? value,
            OpenGaussWriteBuffer buf,
            OpenGaussLengthCache? lengthCache,
            OpenGaussParameter? parameter,
            bool async,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    #endregion
    public class ReaderTests_Case0 : ReaderTests
    {
        public ReaderTests_Case0() : base(MultiplexingMode.NonMultiplexing, CommandBehavior.Default) { }
    }

    public class ReaderTests_Case1 : ReaderTests
    {
        public ReaderTests_Case1() : base(MultiplexingMode.Multiplexing, CommandBehavior.Default) { }
    }

    public class ReaderTests_Case2 : ReaderTests
    {
        public ReaderTests_Case2() : base(MultiplexingMode.NonMultiplexing, CommandBehavior.SequentialAccess) { }
    }

    public class ReaderTests_Case3 : ReaderTests
    {
        public ReaderTests_Case3() : base(MultiplexingMode.Multiplexing, CommandBehavior.SequentialAccess) { }
    }

}
