using System;
using System.Data;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using static OpenGaussConnector.Util.Statics;
using OpenGaussConnector.PostgresTypes;

namespace OpenGaussConnector.Tests
{
    public class CommandBuilderTests : TestBase
    {
        // TODO: REMOVE ME
        bool IsMultiplexing = false;

        [Fact]
        public async Task DeriveParameters_function_various()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            // This function returns record because of the two Out (InOut & Out) parameters
            await conn.ExecuteNonQueryAsync($@"
                    CREATE OR REPLACE FUNCTION {function}(IN param1 INT, OUT param2 text, INOUT param3 INT) RETURNS record AS
                    '
                    BEGIN
                            param2 = ''sometext'';
                            param3 = param1 + param3;
                    END;
                    ' LANGUAGE 'plpgsql';
                ");

            var cmd = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(3, cmd.Parameters.Count);
            Assert.Equal(ParameterDirection.Input, cmd.Parameters[0].Direction);
            Assert.Equal(OpenGaussDbType.Integer, cmd.Parameters[0].OpenGaussDbType);
            Assert.IsType<PostgresBaseType>(cmd.Parameters[0].PostgresType);
            Assert.Equal("integer", cmd.Parameters[0].DataTypeName);
            Assert.Equal("param1", cmd.Parameters[0].ParameterName);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[1].Direction);
            Assert.Equal(OpenGaussDbType.Text, cmd.Parameters[1].OpenGaussDbType);
            Assert.IsType<PostgresBaseType>(cmd.Parameters[1].PostgresType);
            Assert.Equal("text", cmd.Parameters[1].DataTypeName);
            Assert.Equal("param2", cmd.Parameters[1].ParameterName);
            Assert.Equal(ParameterDirection.InputOutput, cmd.Parameters[2].Direction);
            Assert.Equal(OpenGaussDbType.Integer, cmd.Parameters[2].OpenGaussDbType);
            Assert.IsType<PostgresBaseType>(cmd.Parameters[2].PostgresType);
            Assert.Equal("integer", cmd.Parameters[2].DataTypeName);
            Assert.Equal("param3", cmd.Parameters[2].ParameterName);
            cmd.Parameters[0].Value = 5;
            cmd.Parameters[2].Value = 4;
            cmd.ExecuteNonQuery();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5, cmd.Parameters[0].Value);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("sometext", cmd.Parameters[1].Value);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(9, cmd.Parameters[2].Value);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}(IN param1 INT, OUT param2 text, INOUT param3 INT)");
        }

        [Fact]
        public async Task DeriveParameters_function_in_only()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);

            // This function returns record because of the two Out (InOut & Out) parameters
            await conn.ExecuteNonQueryAsync($@"
                    CREATE OR REPLACE FUNCTION {function}(IN param1 INT, IN param2 INT) RETURNS int AS
                    '
                    BEGIN
                    RETURN param1 + param2;
                    END;
                    ' LANGUAGE 'plpgsql';
                ");

            var cmd = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(2, cmd.Parameters.Count);
            Assert.Equal(ParameterDirection.Input, cmd.Parameters[0].Direction);
            Assert.Equal(ParameterDirection.Input, cmd.Parameters[1].Direction);
            cmd.Parameters[0].Value = 5;
            cmd.Parameters[1].Value = 4;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(9, await cmd.ExecuteScalarAsync());

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}(IN param1 INT, IN param2 INT)");
        }

        [Fact]
        public async Task DeriveParameters_function_no_params()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);


            // This function returns record because of the two Out (InOut & Out) parameters
            await conn.ExecuteNonQueryAsync($@"
                    CREATE OR REPLACE FUNCTION {function}() RETURNS int AS
                    '
                    BEGIN
                    RETURN 4;
                    END;
                    ' LANGUAGE 'plpgsql';
                ");

            var cmd = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Empty(cmd.Parameters);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}()");
        }

        [Fact]
        public async Task DeriveParameters_function_with_case_sensitive_name()
        {
            using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync(
                @"CREATE OR REPLACE FUNCTION ""FunctionCaseSensitive""(int4, text) returns int4 as
                              $BODY$
                              begin
                                return 0;
                              end
                              $BODY$
                              language 'plpgsql';");
            await using var _ = DeferAsync(() => conn.ExecuteNonQueryAsync(@"DROP FUNCTION ""FunctionCaseSensitive"""));

            var command = new OpenGaussCommand(@"""FunctionCaseSensitive""", conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(command);
            Assert.Equal(OpenGaussDbType.Integer, command.Parameters[0].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Text, command.Parameters[1].OpenGaussDbType);
        }

        [Fact]
        public async Task DeriveParameters_function_parameter_name_from_function()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = GetTempFunctionName(conn, out var function);


            await conn.ExecuteNonQueryAsync($@"CREATE OR REPLACE FUNCTION {function}(x int, y int, out sum int, out product int) as 'select $1 + $2, $1 * $2' language 'sql';");
            var command = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(command);
            Assert.Equal("x", command.Parameters[0].ParameterName);
            Assert.Equal("y", command.Parameters[1].ParameterName);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}(x int, y int, out sum int, out product int)");
        }

        [Fact]
        public async Task DeriveParameters_non_existing_function()
        {
            using var conn = await OpenConnectionAsync();
            var invalidCommandName = new OpenGaussCommand("invalidfunctionname", conn) { CommandType = CommandType.StoredProcedure };
            {
                var __ex = Assert.Throws<PostgresException>(() => OpenGaussCommandBuilder.DeriveParameters(invalidCommandName));
                Assert.Equal("42883", __ex.SqlState);
            }

        }

        [Fact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1212")]
        public async Task DeriveParameters_function_with_table_parameters()
        {
            using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "9.2.0");
            await using var _ = GetTempFunctionName(conn, out var function);

            // This function returns record because of the two Out (InOut & Out) parameters
            await conn.ExecuteNonQueryAsync($@"
                    CREATE FUNCTION {function}(IN in1 INT) RETURNS TABLE(t1 INT, t2 INT) AS
                      'SELECT in1,in1+1' LANGUAGE 'sql';
                ");

            var cmd = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(3, cmd.Parameters.Count);
            Assert.Equal(ParameterDirection.Input, cmd.Parameters[0].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[1].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[2].Direction);
            cmd.Parameters[0].Value = 5;
            cmd.ExecuteNonQuery();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5, cmd.Parameters[1].Value);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(6, cmd.Parameters[2].Value);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}(t1 INT, t2 INT)");
        }

        [Fact]
        public async Task DeriveParameters_quote_characters_in_function_name()
        {
            using var conn = await OpenConnectionAsync();
            var function = @"""""""FunctionQuote""""CharactersInName""""""";
            await conn.ExecuteNonQueryAsync(
                $@"CREATE OR REPLACE FUNCTION {function}(int4, text) returns int4 as
                              $BODY$
                              begin
                                return 0;
                              end
                              $BODY$
                              language 'plpgsql';");
            await using var _ = DeferAsync(() => conn.ExecuteNonQueryAsync("DROP FUNCTION " + function));

            var command = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(command);
            Assert.Equal(OpenGaussDbType.Integer, command.Parameters[0].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Text, command.Parameters[1].OpenGaussDbType);
        }

        [Fact]
        public async Task DeriveParameters_dot_character_in_function_name()
        {
            using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync(
                @"CREATE OR REPLACE FUNCTION ""My.Dotted.Function""(int4, text) returns int4 as
                              $BODY$
                              begin
                                return 0;
                              end
                              $BODY$
                              language 'plpgsql';");
            await using var _ = DeferAsync(() => conn.ExecuteNonQueryAsync(@"DROP FUNCTION ""My.Dotted.Function"""));

            var command = new OpenGaussCommand(@"""My.Dotted.Function""", conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(command);
            Assert.Equal(OpenGaussDbType.Integer, command.Parameters[0].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Text, command.Parameters[1].OpenGaussDbType);
        }

        [Fact]
        public async Task DeriveParameters_function_correct_schema_resolution()
        {
            if (IsMultiplexing)
                return;  // Uses search_path

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempSchema(conn, out var schema1);
            await using var __ = await CreateTempSchema(conn, out var schema2);

            await conn.ExecuteNonQueryAsync(
                $@"
CREATE FUNCTION {schema1}.redundantfunc() RETURNS int AS
$BODY$
BEGIN
    RETURN 1;
END;
$BODY$
LANGUAGE 'plpgsql';

CREATE FUNCTION {schema2}.redundantfunc(IN param1 INT, IN param2 INT) RETURNS int AS
$BODY$
BEGIN
RETURN param1 + param2;
END;
$BODY$
LANGUAGE 'plpgsql';

SET search_path TO {schema2};
");
            var command = new OpenGaussCommand("redundantfunc", conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(command);
            Assert.Equal(2, command.Parameters.Count);
            Assert.Equal(ParameterDirection.Input, command.Parameters[0].Direction);
            Assert.Equal(ParameterDirection.Input, command.Parameters[1].Direction);
            command.Parameters[0].Value = 5;
            command.Parameters[1].Value = 4;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(9, command.ExecuteScalar());
        }

        [Fact]
        public async Task DeriveParameters_throws_for_existing_function_that_is_not_in_search_path()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempSchema(conn, out var schema);

            await conn.ExecuteNonQueryAsync($@"
CREATE OR REPLACE FUNCTION {schema}.schema1func() RETURNS int AS
$BODY$
BEGIN
    RETURN 1;
END;
$BODY$
LANGUAGE 'plpgsql';

RESET search_path;
");
            var command = new OpenGaussCommand("schema1func", conn) { CommandType = CommandType.StoredProcedure };
            {
                var __ex = Assert.Throws<PostgresException>(() => OpenGaussCommandBuilder.DeriveParameters(command));
                Assert.Equal("42883", __ex.SqlState);
            }

        }

        [Fact]
        public async Task DeriveParameters_throws_for_multiple_function_name_hits_in_search_path()
        {
            if (IsMultiplexing)
                return;  // Uses search_path

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempSchema(conn, out var schema1);
            await using var __ = await CreateTempSchema(conn, out var schema2);

            await conn.ExecuteNonQueryAsync(
                $@"
CREATE FUNCTION {schema1}.redundantfunc() RETURNS int AS
$BODY$
BEGIN
    RETURN 1;
END;
$BODY$
LANGUAGE 'plpgsql';

CREATE OR REPLACE FUNCTION {schema1}.redundantfunc(IN param1 INT, IN param2 INT) RETURNS int AS
$BODY$
BEGIN
RETURN param1 + param2;
END;
$BODY$
LANGUAGE 'plpgsql';

SET search_path TO {schema1}, {schema2};
");
            var command = new OpenGaussCommand("redundantfunc", conn) { CommandType = CommandType.StoredProcedure };
            {
                var __ex = Assert.Throws<PostgresException>(() => OpenGaussCommandBuilder.DeriveParameters(command));
                Assert.Equal("42725", __ex.SqlState);
            }

        }

        #region Set returning functions

        [Fact]
        public async Task DeriveParameters_function_returning_setof_type()
        {
            using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "9.2.0");

            await using var _ = await GetTempTableName(conn, out var table);
            await using var __ = GetTempFunctionName(conn, out var function);

            // This function returns record because of the two Out (InOut & Out) parameters
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (fooid int, foosubid int, fooname text);

INSERT INTO {table} VALUES
(1, 1, 'Joe'),
(1, 2, 'Ed'),
(2, 1, 'Mary');

CREATE FUNCTION {function}(int) RETURNS SETOF {table} AS $$
    SELECT * FROM {table} WHERE {table}.fooid = $1 ORDER BY {table}.foosubid;
$$ LANGUAGE SQL;
                ");

            var cmd = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(4, cmd.Parameters.Count);
            Assert.Equal(ParameterDirection.Input, cmd.Parameters[0].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[1].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[2].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[3].Direction);
            cmd.Parameters[0].Value = 1;
            cmd.ExecuteNonQuery();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.Parameters[0].Value);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}(int)");
        }

        [Fact]
        public async Task DeriveParameters_function_returning_table()
        {
            using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "9.2.0");

            await using var _ = await GetTempTableName(conn, out var table);
            await using var __ = GetTempFunctionName(conn, out var function);

            // This function returns record because of the two Out (InOut & Out) parameters
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (fooid int, foosubid int, fooname text);

INSERT INTO {table} VALUES
(1, 1, 'Joe'),
(1, 2, 'Ed'),
(2, 1, 'Mary');

CREATE OR REPLACE FUNCTION {function}(int) RETURNS TABLE(fooid int, foosubid int, fooname text) AS $$
    SELECT * FROM {table} WHERE {table}.fooid = $1 ORDER BY {table}.foosubid;
$$ LANGUAGE SQL;
                ");


            var cmd = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(4, cmd.Parameters.Count);
            Assert.Equal(ParameterDirection.Input, cmd.Parameters[0].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[1].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[2].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[3].Direction);
            cmd.Parameters[0].Value = 1;
            cmd.ExecuteNonQuery();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.Parameters[0].Value);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}(int)");
        }

        [Fact]
        public async Task DeriveParameters_function_returning_setof_record()
        {
            using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "9.2.0");

            await using var _ = await GetTempTableName(conn, out var table);
            await using var __ = GetTempFunctionName(conn, out var function);

            // This function returns record because of the two Out (InOut & Out) parameters
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (fooid int, foosubid int, fooname text);

INSERT INTO {table} VALUES
(1, 1, 'Joe'),
(1, 2, 'Ed'),
(2, 1, 'Mary');

CREATE FUNCTION {function}(int, OUT fooid int, OUT foosubid int, OUT fooname text) RETURNS SETOF record AS $$
    SELECT * FROM {table} WHERE {table}.fooid = $1 ORDER BY {table}.foosubid;
$$ LANGUAGE SQL;
                ");

            var cmd = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(4, cmd.Parameters.Count);
            Assert.Equal(ParameterDirection.Input, cmd.Parameters[0].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[1].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[2].Direction);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[3].Direction);
            cmd.Parameters[0].Value = 1;
            cmd.ExecuteNonQuery();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, cmd.Parameters[0].Value);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}(int, OUT fooid int, OUT foosubid int, OUT fooname text)");
        }

        [Fact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2022")]
        public async Task DeriveParameters_function_returning_setof_type_with_dropped_column()
        {
            using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "9.2.0");

            await using var _ = await GetTempTableName(conn, out var table);
            await using var __ = GetTempFunctionName(conn, out var function);


            await conn.ExecuteNonQueryAsync($@"
                    CREATE TABLE {table} (id serial PRIMARY KEY, t1 text, t2 text);
                    CREATE OR REPLACE FUNCTION {function}() RETURNS SETOF {table} AS $$
                        SELECT * FROM {table}
                    $$LANGUAGE SQL;
                    ALTER TABLE {table} DROP t2;
                ");

            var cmd = new OpenGaussCommand(function, conn) { CommandType = CommandType.StoredProcedure };
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(2, cmd.Parameters.Count);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[0].Direction);
            Assert.Equal(OpenGaussDbType.Integer, cmd.Parameters[0].OpenGaussDbType);
            Assert.Equal(ParameterDirection.Output, cmd.Parameters[1].Direction);
            Assert.Equal(OpenGaussDbType.Text, cmd.Parameters[1].OpenGaussDbType);

            await conn.ExecuteNonQueryAsync($"DROP FUNCTION IF EXISTS {function}()");
        }

        #endregion

        #region CommandType.Text

        [Fact]
        public async Task DeriveParameters_text_one_parameter_with_same_type()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id int, val text", out var table);

            var cmd = new OpenGaussCommand(
                $@"INSERT INTO {table} VALUES(:x, 'some value');
                    UPDATE {table} SET val = 'changed value' WHERE id = :x;
                    SELECT val FROM {table} WHERE id = :x;",
                conn);
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Single(cmd.Parameters);
            Assert.Equal(ParameterDirection.Input, cmd.Parameters[0].Direction);
            Assert.Equal("x", cmd.Parameters[0].ParameterName);
            Assert.Equal(OpenGaussDbType.Integer, cmd.Parameters[0].OpenGaussDbType);
            cmd.Parameters[0].Value = 42;
            var retVal = await cmd.ExecuteScalarAsync();
            Assert.Equal("changed value", retVal);
        }

        [Fact]
        public async Task DeriveParameters_text_one_parameter_with_different_types()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id int, val text", out var table);

            var cmd = new OpenGaussCommand(
                $@"INSERT INTO {table} VALUES(:x, 'some value');
                    UPDATE {table} SET val = 'changed value' WHERE id = :x::double precision;
                    SELECT val FROM {table} WHERE id = :x::numeric;",
                conn);
            var ex = Assert.Throws<OpenGaussException>(() => OpenGaussCommandBuilder.DeriveParameters(cmd))!;
            Assert.Equal("The backend parser inferred different types for parameters with the same name. Please try explicit casting within your SQL statement or batch or use different placeholder names.", ex.Message);
        }

        [Fact]
        public async Task DeriveParameters_multiple_parameters()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id int, val text", out var table);

            var cmd = new OpenGaussCommand(
                $@"INSERT INTO {table} VALUES(:x, 'some value');
                    UPDATE {table} SET val = 'changed value' WHERE id = @y::double precision;
                    SELECT val FROM {table} WHERE id = :z::numeric;",
                conn);
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(3, cmd.Parameters.Count);
            Assert.Equal("x", cmd.Parameters[0].ParameterName);
            Assert.Equal("y", cmd.Parameters[1].ParameterName);
            Assert.Equal("z", cmd.Parameters[2].ParameterName);
            Assert.Equal(OpenGaussDbType.Integer, cmd.Parameters[0].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Double, cmd.Parameters[1].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Numeric, cmd.Parameters[2].OpenGaussDbType);

            cmd.Parameters[0].Value = 42;
            cmd.Parameters[1].Value = 42d;
            cmd.Parameters[2].Value = 42;
            var retVal = await cmd.ExecuteScalarAsync();
            Assert.Equal("changed value", retVal);
        }

        [Fact]
        public async Task DeriveParameters_text_prepared_statement()
        {
            const string query = "SELECT @p::integer";
            const int answer = 42;
            using var conn = await OpenConnectionAsync();
            conn.UnprepareAll();
            using var cmd = new OpenGaussCommand(query, conn);
            cmd.Parameters.AddWithValue("@p", OpenGaussDbType.Integer, answer);
            cmd.Prepare();
            Assert.Equal(1, conn.Connector!.PreparedStatementManager.NumPrepared);

            var ex = Assert.Throws<OpenGaussException>(() =>
            {
                // Derive parameters for the already prepared statement
                OpenGaussCommandBuilder.DeriveParameters(cmd);

            })!;

            Assert.Equal("Deriving parameters isn't supported for commands that are already prepared.", ex.Message);

            // We leave the command intact when throwing so it should still be useable
            Assert.Single(cmd.Parameters);
            Assert.Equal("@p", cmd.Parameters[0].ParameterName);
            Assert.Equal(1, conn.Connector.PreparedStatementManager.NumPrepared);
            cmd.Parameters["@p"].Value = answer;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(answer, await cmd.ExecuteScalarAsync());

            conn.UnprepareAll();
        }

        [Fact]
        public async Task DeriveParameters_text_array()
        {
            using var conn = await OpenConnectionAsync();
            var cmd = new OpenGaussCommand("SELECT :a::integer[]", conn);
            var val = new[] { 7, 42 };

            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Single(cmd.Parameters);
            Assert.Equal("a", cmd.Parameters[0].ParameterName);
            Assert.Equal(OpenGaussDbType.Integer | OpenGaussDbType.Array, cmd.Parameters[0].OpenGaussDbType);
            cmd.Parameters[0].Value = val;
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleResult | CommandBehavior.SingleRow);
            Assert.True(reader.Read());
            Assert.Equal(val, reader.GetFieldValue<int[]>(0));
        }

        [Fact]
        public async Task DeriveParameters_text_domain()
        {
            using var conn = await OpenConnectionAsync();
            MinimumPgVersion(conn, "11.0", "Arrays of domains and domains over arrays were introduced in PostgreSQL 11");
            await using var _ = await GetTempTypeName(conn, out var domainType);
            await using var __ = await GetTempTypeName(conn, out var domainArrayType);
            await conn.ExecuteNonQueryAsync($@"
CREATE DOMAIN {domainType} AS integer CHECK (VALUE > 0);
CREATE DOMAIN {domainArrayType} AS int[] CHECK(array_length(VALUE, 1) = 2);");
            conn.ReloadTypes();

            var cmd = new OpenGaussCommand($"SELECT :a::{domainType}, :b::{domainType}[], :c::{domainArrayType}", conn);
            var val = 23;
            var arrayVal = new[] { 7, 42 };

            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(3, cmd.Parameters.Count);
            Assert.Equal("a", cmd.Parameters[0].ParameterName);
            Assert.Equal(OpenGaussDbType.Integer, cmd.Parameters[0].OpenGaussDbType);
            Assert.EndsWith(domainType, cmd.Parameters[0].DataTypeName);
            Assert.Equal("b", cmd.Parameters[1].ParameterName);
            Assert.Equal(OpenGaussDbType.Integer | OpenGaussDbType.Array, cmd.Parameters[1].OpenGaussDbType);
            Assert.EndsWith(domainType + "[]", cmd.Parameters[1].DataTypeName);
            Assert.Equal("c", cmd.Parameters[2].ParameterName);
            Assert.Equal(OpenGaussDbType.Integer | OpenGaussDbType.Array, cmd.Parameters[2].OpenGaussDbType);
            Assert.EndsWith(domainArrayType, cmd.Parameters[2].DataTypeName);
            cmd.Parameters[0].Value = val;
            cmd.Parameters[1].Value = arrayVal;
            cmd.Parameters[2].Value = arrayVal;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(val, reader.GetFieldValue<int>(0));
            Assert.Equal(arrayVal, reader.GetFieldValue<int[]>(1));
            Assert.Equal(arrayVal, reader.GetFieldValue<int[]>(2));
        }

        [Fact]
        public async Task DeriveParameters_text_unmapped_enum()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTypeName(conn, out var type);
            await conn.ExecuteNonQueryAsync($@"CREATE TYPE {type} AS ENUM ('Apple', 'Cherry', 'Plum')");
            conn.ReloadTypes();

            var cmd = new OpenGaussCommand($"SELECT :x::{type}", conn);
            const string val1 = "Apple";
            var val2 = new string[] { "Cherry", "Plum" };

            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Single(cmd.Parameters);
            Assert.Equal("x", cmd.Parameters[0].ParameterName);
            Assert.Equal(OpenGaussDbType.Unknown, cmd.Parameters[0].OpenGaussDbType);
            Assert.IsAssignableFrom<PostgresEnumType>(cmd.Parameters[0].PostgresType);
            Assert.Equal(type, cmd.Parameters[0].PostgresType!.Name);
            Assert.EndsWith(type, cmd.Parameters[0].DataTypeName);
            cmd.Parameters[0].Value = val1;
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleResult | CommandBehavior.SingleRow);
            Assert.True(reader.Read());
            Assert.Equal(val1, reader.GetString(0));
        }

        enum Fruit { Apple, Cherry, Plum }

        [Fact]
        public async Task DeriveParameters_text_mapped_enum()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTypeName(conn, out var type);
            await conn.ExecuteNonQueryAsync($@"CREATE TYPE {type} AS ENUM ('apple', 'cherry', 'plum')");
            conn.ReloadTypes();
            conn.TypeMapper.MapEnum<Fruit>(type);

            var cmd = new OpenGaussCommand($"SELECT :x::{type}, :y::{type}[]", conn);
            const Fruit val1 = Fruit.Apple;
            var val2 = new Fruit[] { Fruit.Cherry, Fruit.Plum };

            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(2, cmd.Parameters.Count);
            Assert.Equal("x", cmd.Parameters[0].ParameterName);
            Assert.Equal(OpenGaussDbType.Unknown, cmd.Parameters[0].OpenGaussDbType);
            Assert.IsAssignableFrom<PostgresEnumType>(cmd.Parameters[0].PostgresType);
            Assert.EndsWith(type, cmd.Parameters[0].DataTypeName);
            Assert.Equal("y", cmd.Parameters[1].ParameterName);
            Assert.Equal(OpenGaussDbType.Unknown, cmd.Parameters[1].OpenGaussDbType);
            Assert.IsAssignableFrom<PostgresArrayType>(cmd.Parameters[1].PostgresType);
            Assert.EndsWith(type + "[]", cmd.Parameters[1].DataTypeName);
            cmd.Parameters[0].Value = val1;
            cmd.Parameters[1].Value = val2;
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleResult | CommandBehavior.SingleRow);
            Assert.True(reader.Read());
            Assert.Equal(val1, reader.GetFieldValue<Fruit>(0));
            Assert.Equal(val2, reader.GetFieldValue<Fruit[]>(1));
        }

        class SomeComposite
        {
            public int X { get; set; }

            [PgName("some_text")]
            public string SomeText { get; set; } = "";
        }

        [Fact]
        public async Task DeriveParameters_text_mapped_composite()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTypeName(conn, out var type);
            await conn.ExecuteNonQueryAsync($"CREATE TYPE {type} AS (x int, some_text text)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<SomeComposite>(type);

            var expected1 = new SomeComposite { X = 8, SomeText = "foo" };
            var expected2 = new[] {
                expected1,
                new SomeComposite {X = 9, SomeText = "bar"}
            };

            using var cmd = new OpenGaussCommand($"SELECT @p1::{type}, @p2::{type}[]", conn);
            OpenGaussCommandBuilder.DeriveParameters(cmd);
            Assert.Equal(2, cmd.Parameters.Count);
            Assert.Equal("p1", cmd.Parameters[0].ParameterName);
            Assert.Equal(OpenGaussDbType.Unknown, cmd.Parameters[0].OpenGaussDbType);
            Assert.IsAssignableFrom<PostgresCompositeType>(cmd.Parameters[0].PostgresType);
            Assert.EndsWith(type, cmd.Parameters[0].DataTypeName);
            var p1Fields = ((PostgresCompositeType)cmd.Parameters[0].PostgresType!).Fields;
            Assert.Equal("x", p1Fields[0].Name);
            Assert.Equal("some_text", p1Fields[1].Name);

            Assert.Equal("p2", cmd.Parameters[1].ParameterName);
            Assert.Equal(OpenGaussDbType.Unknown, cmd.Parameters[1].OpenGaussDbType);
            Assert.IsAssignableFrom<PostgresArrayType>(cmd.Parameters[1].PostgresType);
            Assert.EndsWith(type + "[]", cmd.Parameters[1].DataTypeName);
            var p2Element = ((PostgresArrayType)cmd.Parameters[1].PostgresType!).Element;
            Assert.IsAssignableFrom<PostgresCompositeType>(p2Element);
            Assert.Equal(type, p2Element.Name);
            var p2Fields = ((PostgresCompositeType)p2Element).Fields;
            Assert.Equal("x", p2Fields[0].Name);
            Assert.Equal("some_text", p2Fields[1].Name);

            cmd.Parameters[0].Value = expected1;
            cmd.Parameters[1].Value = expected2;
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SingleResult | CommandBehavior.SingleRow);
            Assert.True(reader.Read());
            Assert.Equal(expected1.SomeText, reader.GetFieldValue<SomeComposite>(0).SomeText);
            Assert.Equal(expected1.X, reader.GetFieldValue<SomeComposite>(0).X);
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(expected2[i].SomeText, reader.GetFieldValue<SomeComposite[]>(1)[i].SomeText);
                Assert.Equal(expected2[i].X, reader.GetFieldValue<SomeComposite[]>(1)[i].X);
            }
        }

        #endregion

        [Fact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1591")]
        public async Task Get_update_command_infers_parameters_with_NpgsqDbType()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (
    Cod varchar(5) NOT NULL,
    Descr varchar(40),
    Data date,
    DataOra timestamp,
    Intero smallInt NOT NULL,
    Decimale money,
    Singolo float,
    Booleano bit,
    Nota varchar(255),
    BigIntArr bigint[],
    VarCharArr character varying(20)[],
    PRIMARY KEY (Cod)
);
INSERT INTO {table} VALUES('key1', 'description', '2018-07-03', '2018-07-03 07:02:00', 123, 123.4, 1234.5, B'1', 'note')");

            var daDataAdapter =
                new OpenGaussDataAdapter(
                    $"SELECT Cod, Descr, Data, DataOra, Intero, Decimale, Singolo, Booleano, Nota, BigIntArr, VarCharArr FROM {table}", conn);

            var cbCommandBuilder = new OpenGaussCommandBuilder(daDataAdapter);
            var dtTable = new DataTable();

            daDataAdapter.InsertCommand = cbCommandBuilder.GetInsertCommand();
            daDataAdapter.UpdateCommand = cbCommandBuilder.GetUpdateCommand();
            daDataAdapter.DeleteCommand = cbCommandBuilder.GetDeleteCommand();

            Assert.Equal(OpenGaussDbType.Varchar, daDataAdapter.UpdateCommand.Parameters[0].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Varchar, daDataAdapter.UpdateCommand.Parameters[1].OpenGaussDbType);
            var dateDbType = conn.CompatibilityMode == OpenGaussCompatibilityMode.A ? OpenGaussDbType.Timestamp : OpenGaussDbType.Date;
            Assert.Equal(dateDbType, daDataAdapter.UpdateCommand.Parameters[2].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Timestamp, daDataAdapter.UpdateCommand.Parameters[3].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Smallint, daDataAdapter.UpdateCommand.Parameters[4].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Money, daDataAdapter.UpdateCommand.Parameters[5].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Double, daDataAdapter.UpdateCommand.Parameters[6].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Bit, daDataAdapter.UpdateCommand.Parameters[7].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Varchar, daDataAdapter.UpdateCommand.Parameters[8].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Array | OpenGaussDbType.Bigint, daDataAdapter.UpdateCommand.Parameters[9].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Array | OpenGaussDbType.Varchar, daDataAdapter.UpdateCommand.Parameters[10].OpenGaussDbType);

            Assert.Equal(OpenGaussDbType.Varchar, daDataAdapter.UpdateCommand.Parameters[11].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Varchar, daDataAdapter.UpdateCommand.Parameters[13].OpenGaussDbType);
            Assert.Equal(dateDbType, daDataAdapter.UpdateCommand.Parameters[15].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Timestamp, daDataAdapter.UpdateCommand.Parameters[17].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Smallint, daDataAdapter.UpdateCommand.Parameters[18].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Money, daDataAdapter.UpdateCommand.Parameters[20].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Double, daDataAdapter.UpdateCommand.Parameters[22].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Bit, daDataAdapter.UpdateCommand.Parameters[24].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Varchar, daDataAdapter.UpdateCommand.Parameters[26].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Array | OpenGaussDbType.Bigint, daDataAdapter.UpdateCommand.Parameters[28].OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Array | OpenGaussDbType.Varchar, daDataAdapter.UpdateCommand.Parameters[30].OpenGaussDbType);

            daDataAdapter.Fill(dtTable);

            var row = dtTable.Rows[0];

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("key1", row[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("description", row[1]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new DateTime(2018, 7, 3), row[2]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new DateTime(2018, 7, 3, 7, 2, 0), row[3]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(123, row[4]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(123.4, row[5]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1234.5, row[6]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(true, row[7]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("note", row[8]);

            dtTable.Rows[0]["Singolo"] = 1.1D;

            Assert.Equal(1, daDataAdapter.Update(dtTable));
        }

        [Fact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2560")]
        public async Task Get_update_command_with_column_aliases()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);

            await conn.ExecuteNonQueryAsync($@"
CREATE TEMP TABLE {table} (
    Cod varchar(5) NOT NULL,
    Descr varchar(40),
    Data date,
    CONSTRAINT PK_test_Cod PRIMARY KEY (Cod)
)");

            using var cmd = new OpenGaussCommand($"SELECT Cod as CodAlias, Descr as DescrAlias, Data as DataAlias FROM {table}", conn);
            using var daDataAdapter = new OpenGaussDataAdapter(cmd);
            using var cbCommandBuilder = new OpenGaussCommandBuilder(daDataAdapter);

            daDataAdapter.UpdateCommand = cbCommandBuilder.GetUpdateCommand();
            Assert.Contains("SET \"cod\" = @p1, \"descr\" = @p2, \"data\" = @p3 WHERE ((\"cod\" = @p4) AND ((@p5 = 1 AND \"descr\" IS NULL) OR (\"descr\" = @p6)) AND ((@p7 = 1 AND \"data\" IS NULL) OR (\"data\" = @p8)))", daDataAdapter.UpdateCommand.CommandText);
        }

        [Fact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2846")]
        public async Task Get_update_command_with_array_column_type()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (
Cod varchar(5) NOT NULL,
Vettore character varying(20)[],
CONSTRAINT PK_test_Cod PRIMARY KEY (Cod)
)");
            using var daDataAdapter = new OpenGaussDataAdapter($"SELECT cod, vettore FROM {table} ORDER By cod", conn);
            using var cbCommandBuilder = new OpenGaussCommandBuilder(daDataAdapter);
            var dtTable = new DataTable();

            cbCommandBuilder.SetAllValues = true;

            daDataAdapter.UpdateCommand = cbCommandBuilder.GetUpdateCommand();

            daDataAdapter.Fill(dtTable);
            dtTable.Rows.Add();
            dtTable.Rows[0]["cod"] = '0';
            dtTable.Rows[0]["vettore"] = new[] { "aaa", "bbb" };

            daDataAdapter.Update(dtTable);
        }

        [Fact]
        public async Task Get_update_command_uses_backticks_in_B_mode()
        {
            using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Skip("This test requires openGauss B compatibility mode.");

            var table = "cb_b_" + Guid.NewGuid().ToString("N");
            try
            {
                await conn.ExecuteNonQueryAsync($"CREATE TABLE `{table}` (cod INT PRIMARY KEY, `select` TEXT)");
                using var cmd = new OpenGaussCommand($"SELECT cod, `select` FROM `{table}`", conn);
                using var adapter = new OpenGaussDataAdapter(cmd);
                using var builder = new OpenGaussCommandBuilder(adapter);

                adapter.UpdateCommand = builder.GetUpdateCommand();
                Assert.Contains($"`{table}` SET ", adapter.UpdateCommand.CommandText);
                Assert.Contains("`select` = @p", adapter.UpdateCommand.CommandText);
                Assert.DoesNotContain("\"", adapter.UpdateCommand.CommandText);
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS `{table}`");
            }
        }
    }
}
