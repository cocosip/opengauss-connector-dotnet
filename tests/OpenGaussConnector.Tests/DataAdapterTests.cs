using System;
using System.Data;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class DataAdapterTests : TestBase
    {
        [Fact]
        public async Task DataAdapter_SelectCommand()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("SELECT 1", conn);
            var da = new OpenGaussDataAdapter();
            da.SelectCommand = command;
            var ds = new DataSet();
            da.Fill(ds);
            //ds.WriteXml("TestUseDataAdapter.xml");
        }

        [Fact]
        public async Task DataAdapter_OpenGaussCommand_in_constructor()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("SELECT 1", conn);
            command.Connection = conn;
            var da = new OpenGaussDataAdapter(command);
            var ds = new DataSet();
            da.Fill(ds);
            //ds.WriteXml("TestUseDataAdapterOpenGaussConnectionConstructor.xml");
        }

        [Fact]
        public async Task DataAdapter_string_command_in_constructor()
        {
            using var conn = await OpenConnectionAsync();
            var da = new OpenGaussDataAdapter("SELECT 1", conn);
            var ds = new DataSet();
            da.Fill(ds);
            //ds.WriteXml("TestUseDataAdapterStringOpenGaussConnectionConstructor.xml");
        }

        [Fact]
        public void DataAdapter_connection_string_in_constructor()
        {
            var da = new OpenGaussDataAdapter("SELECT 1", ConnectionString);
            var ds = new DataSet();
            da.Fill(ds);
            //ds.WriteXml("TestUseDataAdapterStringStringConstructor.xml");
        }

        [Fact]
        public async Task Insert_with_DataSet()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);
            var ds = new DataSet();
            var da = new OpenGaussDataAdapter($"SELECT * FROM {table}", conn);

            da.InsertCommand = new OpenGaussCommand($"INSERT INTO {table} (field_int2, field_timestamp, field_numeric) VALUES (:a, :b, :c)", conn);

            da.InsertCommand.Parameters.Add(new OpenGaussParameter("a", DbType.Int16));
            da.InsertCommand.Parameters.Add(new OpenGaussParameter("b", DbType.DateTime2));
            da.InsertCommand.Parameters.Add(new OpenGaussParameter("c", DbType.Decimal));

            da.InsertCommand.Parameters[0].Direction = ParameterDirection.Input;
            da.InsertCommand.Parameters[1].Direction = ParameterDirection.Input;
            da.InsertCommand.Parameters[2].Direction = ParameterDirection.Input;

            da.InsertCommand.Parameters[0].SourceColumn = "field_int2";
            da.InsertCommand.Parameters[1].SourceColumn = "field_timestamp";
            da.InsertCommand.Parameters[2].SourceColumn = "field_numeric";

            da.Fill(ds);

            var dt = ds.Tables[0];
            var dr = dt.NewRow();
            dr["field_int2"] = 4;
            dr["field_timestamp"] = new DateTime(2003, 01, 30, 14, 0, 0);
            dr["field_numeric"] = 7.3M;
            dt.Rows.Add(dr);

            var ds2 = ds.GetChanges()!;
            da.Update(ds2);

            ds.Merge(ds2);
            ds.AcceptChanges();

            var dr2 = new OpenGaussCommand($"SELECT field_int2, field_numeric, field_timestamp FROM {table}", conn).ExecuteReader();
            dr2.Read();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(4, dr2[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(7.3000000M, dr2[1]);
            dr2.Close();
        }

        [Fact]
        public async Task DataAdapter_update_return_value()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);
            var ds = new DataSet();
            var da = new OpenGaussDataAdapter($"SELECT * FROM {table}", conn);

            da.InsertCommand = new OpenGaussCommand($@"INSERT INTO {table} (field_int2, field_timestamp, field_numeric) VALUES (:a, :b, :c)", conn);

            da.InsertCommand.Parameters.Add(new OpenGaussParameter("a", DbType.Int16));
            da.InsertCommand.Parameters.Add(new OpenGaussParameter("b", DbType.DateTime2));
            da.InsertCommand.Parameters.Add(new OpenGaussParameter("c", DbType.Decimal));

            da.InsertCommand.Parameters[0].Direction = ParameterDirection.Input;
            da.InsertCommand.Parameters[1].Direction = ParameterDirection.Input;
            da.InsertCommand.Parameters[2].Direction = ParameterDirection.Input;

            da.InsertCommand.Parameters[0].SourceColumn = "field_int2";
            da.InsertCommand.Parameters[1].SourceColumn = "field_timestamp";
            da.InsertCommand.Parameters[2].SourceColumn = "field_numeric";

            da.Fill(ds);

            var dt = ds.Tables[0];
            var dr = dt.NewRow();
            dr["field_int2"] = 4;
            dr["field_timestamp"] = new DateTime(2003, 01, 30, 14, 0, 0);
            dr["field_numeric"] = 7.3M;
            dt.Rows.Add(dr);

            dr = dt.NewRow();
            dr["field_int2"] = 4;
            dr["field_timestamp"] = new DateTime(2003, 01, 30, 14, 0, 0);
            dr["field_numeric"] = 7.3M;
            dt.Rows.Add(dr);

            var ds2 = ds.GetChanges()!;
            var daupdate = da.Update(ds2);

            Assert.Equal(2, daupdate);
        }

        [Fact]
        public async Task DataAdapter_update_return_value2()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn,
                "field_float4 REAL PRIMARY KEY, field_float8 REAL", out var table);

            var cmd = conn.CreateCommand();
            var da = new OpenGaussDataAdapter($"select * from {table}", conn);
            var cb = new OpenGaussCommandBuilder(da);
            var ds = new DataSet();
            da.Fill(ds);

            //## Insert a new row with id = 1
            ds.Tables[0].Rows.Add(0.4, 0.5);
            da.Update(ds);

            //## change id from 1 to 2
            cmd.CommandText = $"update {table} set field_float4 = 0.8";
            cmd.ExecuteNonQuery();

            //## change value to newvalue
            ds.Tables[0].Rows[0][1] = 0.7;
            //## update should fail, and make a DBConcurrencyException
            Assert.Throws<DBConcurrencyException>(() => da.Update(ds));
        }

        [Fact]
        public async Task Fill_with_empty_resultset()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);

            var ds = new DataSet();
            var da = new OpenGaussDataAdapter($"SELECT field_serial, field_int2, field_timestamp, field_numeric FROM {table} WHERE field_serial = -1", conn);

            da.Fill(ds);

            Assert.Single(ds.Tables);
            Assert.Equal(4, ds.Tables[0].Columns.Count);
            Assert.Equal("field_serial", ds.Tables[0].Columns[0].ColumnName);
            Assert.Equal("field_int2", ds.Tables[0].Columns[1].ColumnName);
            Assert.Equal("field_timestamp", ds.Tables[0].Columns[2].ColumnName);
            Assert.Equal("field_numeric", ds.Tables[0].Columns[3].ColumnName);
        }

        [Fact]
        public async Task Fill_add_with_key()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, @"
field_serial SERIAL UNIQUE,
field_int2 SMALLINT,
field_timestamp TIMESTAMP,
field_numeric NUMERIC", out var table);

            var ds = new DataSet();
            var da = new OpenGaussDataAdapter($"select field_serial, field_int2, field_timestamp, field_numeric from {table}", conn);

            da.MissingSchemaAction = MissingSchemaAction.AddWithKey;
            da.Fill(ds);

            var field_serial = ds.Tables[0].Columns[0];
            var field_int2 = ds.Tables[0].Columns[1];
            var field_timestamp = ds.Tables[0].Columns[2];
            var field_numeric = ds.Tables[0].Columns[3];

            Assert.False(field_serial.AllowDBNull);
            Assert.True(field_serial.AutoIncrement);
            Assert.Equal("field_serial", field_serial.ColumnName);
            Assert.Equal(typeof(int), field_serial.DataType);
            Assert.Equal(0, field_serial.Ordinal);
            Assert.True(field_serial.Unique);

            Assert.True(field_int2.AllowDBNull);
            Assert.False(field_int2.AutoIncrement);
            Assert.Equal("field_int2", field_int2.ColumnName);
            Assert.Equal(typeof(short), field_int2.DataType);
            Assert.Equal(1, field_int2.Ordinal);
            Assert.False(field_int2.Unique);

            Assert.True(field_timestamp.AllowDBNull);
            Assert.False(field_timestamp.AutoIncrement);
            Assert.Equal("field_timestamp", field_timestamp.ColumnName);
            Assert.Equal(typeof(DateTime), field_timestamp.DataType);
            Assert.Equal(2, field_timestamp.Ordinal);
            Assert.False(field_timestamp.Unique);

            Assert.True(field_numeric.AllowDBNull);
            Assert.False(field_numeric.AutoIncrement);
            Assert.Equal("field_numeric", field_numeric.ColumnName);
            Assert.Equal(typeof(decimal), field_numeric.DataType);
            Assert.Equal(3, field_numeric.Ordinal);
            Assert.False(field_numeric.Unique);
        }

        [Fact]
        public async Task Fill_add_columns()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);

            var ds = new DataSet();
            var da = new OpenGaussDataAdapter($"SELECT field_serial, field_int2, field_timestamp, field_numeric FROM {table}", conn);

            da.MissingSchemaAction = MissingSchemaAction.Add;
            da.Fill(ds);

            var field_serial = ds.Tables[0].Columns[0];
            var field_int2 = ds.Tables[0].Columns[1];
            var field_timestamp = ds.Tables[0].Columns[2];
            var field_numeric = ds.Tables[0].Columns[3];

            Assert.Equal("field_serial", field_serial.ColumnName);
            Assert.Equal(typeof(int), field_serial.DataType);
            Assert.Equal(0, field_serial.Ordinal);

            Assert.Equal("field_int2", field_int2.ColumnName);
            Assert.Equal(typeof(short), field_int2.DataType);
            Assert.Equal(1, field_int2.Ordinal);

            Assert.Equal("field_timestamp", field_timestamp.ColumnName);
            Assert.Equal(typeof(DateTime), field_timestamp.DataType);
            Assert.Equal(2, field_timestamp.Ordinal);

            Assert.Equal("field_numeric", field_numeric.ColumnName);
            Assert.Equal(typeof(decimal), field_numeric.DataType);
            Assert.Equal(3, field_numeric.Ordinal);
        }

        [Fact]
        public async Task Update_letting_null_field_falue()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);

            var command = new OpenGaussCommand($"INSERT INTO {table} (field_int2) VALUES (2)", conn);
            command.ExecuteNonQuery();

            var ds = new DataSet();

            var da = new OpenGaussDataAdapter($"SELECT * FROM {table}", conn);
            da.InsertCommand = new OpenGaussCommand(";", conn);
            da.UpdateCommand = new OpenGaussCommand($"UPDATE {table} SET field_int2 = :a, field_timestamp = :b, field_numeric = :c WHERE field_serial = :d", conn);

            da.UpdateCommand.Parameters.Add(new OpenGaussParameter("a", DbType.Int16));
            da.UpdateCommand.Parameters.Add(new OpenGaussParameter("b", DbType.DateTime));
            da.UpdateCommand.Parameters.Add(new OpenGaussParameter("c", DbType.Decimal));
            da.UpdateCommand.Parameters.Add(new OpenGaussParameter("d", OpenGaussDbType.Bigint));

            da.UpdateCommand.Parameters[0].Direction = ParameterDirection.Input;
            da.UpdateCommand.Parameters[1].Direction = ParameterDirection.Input;
            da.UpdateCommand.Parameters[2].Direction = ParameterDirection.Input;
            da.UpdateCommand.Parameters[3].Direction = ParameterDirection.Input;

            da.UpdateCommand.Parameters[0].SourceColumn = "field_int2";
            da.UpdateCommand.Parameters[1].SourceColumn = "field_timestamp";
            da.UpdateCommand.Parameters[2].SourceColumn = "field_numeric";
            da.UpdateCommand.Parameters[3].SourceColumn = "field_serial";

            da.Fill(ds);

            var dt = ds.Tables[0];
            Assert.NotNull(dt);

            var dr = ds.Tables[0].Rows[ds.Tables[0].Rows.Count - 1];
            dr["field_int2"] = 4;

            var ds2 = ds.GetChanges()!;
            da.Update(ds2);
            ds.Merge(ds2);
            ds.AcceptChanges();

            using var dr2 = new OpenGaussCommand($"SELECT field_int2 FROM {table}", conn).ExecuteReader();
            dr2.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(4, dr2["field_int2"]);
        }

        [Fact]
        public async Task Fill_with_duplicate_column_name()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);

            var ds = new DataSet();
            var da = new OpenGaussDataAdapter($"SELECT field_serial, field_serial FROM {table}", conn);
            da.Fill(ds);
        }

        [Fact]
        public Task Update_with_DataSet() => DoUpdateWithDataSet();

        public async Task DoUpdateWithDataSet()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);

            var command = new OpenGaussCommand($"insert into {table} (field_int2) values (2)", conn);
            command.ExecuteNonQuery();

            var ds = new DataSet();
            var da = new OpenGaussDataAdapter($"select * from {table}", conn);
            var cb = new OpenGaussCommandBuilder(da);
            Assert.NotNull(cb);

            da.Fill(ds);

            var dt = ds.Tables[0];
            Assert.NotNull(dt);

            var dr = ds.Tables[0].Rows[ds.Tables[0].Rows.Count - 1];

            dr["field_int2"] = 4;

            var ds2 = ds.GetChanges()!;
            da.Update(ds2);
            ds.Merge(ds2);
            ds.AcceptChanges();

            using var dr2 = new OpenGaussCommand($"select * from {table}", conn).ExecuteReader();
            dr2.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(4, dr2["field_int2"]);
        }

        [Fact]
        public async Task Insert_with_CommandBuilder_case_sensitive()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn,
                "field_pk SERIAL PRIMARY KEY, \"Field_Case_Sensitive\" INTEGER", out var table);

            var ds = new DataSet();
            var da = new OpenGaussDataAdapter($"select * from {table}", conn);
            var builder = new OpenGaussCommandBuilder(da);
            Assert.NotNull(builder);

            da.Fill(ds);

            var dt = ds.Tables[0];
            var dr = dt.NewRow();
            dr["Field_Case_Sensitive"] = 4;
            dt.Rows.Add(dr);

            var ds2 = ds.GetChanges()!;
            da.Update(ds2);
            ds.Merge(ds2);
            ds.AcceptChanges();

            using var dr2 = new OpenGaussCommand($"select * from {table}", conn).ExecuteReader();
            dr2.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(4, dr2[1]);
        }

        [Fact]
        public async Task Interval_as_TimeSpan()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (
    pk SERIAL PRIMARY KEY,
    interval INTERVAL
);
INSERT INTO {table} (interval) VALUES ('1 hour'::INTERVAL);");

            var dt = new DataTable("data");
            var command = new OpenGaussCommand
            {
                CommandType = CommandType.Text,
                CommandText = $"SELECT interval FROM {table}",
                Connection = conn
            };
            var da = new OpenGaussDataAdapter { SelectCommand = command };
            da.Fill(dt);
        }

        [Fact]
        public async Task Interval_as_TimeSpan2()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (
    pk SERIAL PRIMARY KEY,
    interval INTERVAL
);
INSERT INTO {table} (interval) VALUES ('1 hour'::INTERVAL);");

            var dt = new DataTable("data");
            //DataColumn c = dt.Columns.Add("dauer", typeof(TimeSpan));
            // DataColumn c = dt.Columns.Add("dauer", typeof(OpenGaussInterval));
            //c.AllowDBNull = true;
            var command = new OpenGaussCommand();
            command.CommandType = CommandType.Text;
            command.CommandText = $"SELECT interval FROM {table}";
            command.Connection = conn;
            var da = new OpenGaussDataAdapter();
            da.SelectCommand = command;
            da.Fill(dt);
        }

        [Fact]
        public async Task DataAdapter_command_access()
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("SELECT CAST('1 hour' AS interval) AS dauer", conn);
            var da = new OpenGaussDataAdapter();
            da.SelectCommand = command;
            System.Data.Common.DbDataAdapter common = da;
            Assert.NotNull(common.SelectCommand);
        }

        [Fact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/179")]
        public async Task Auto_populate_adapter_commands()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);

            var da = new OpenGaussDataAdapter($"SELECT field_pk,field_int4 FROM {table}", conn);
            var builder = new OpenGaussCommandBuilder(da);
            var ds = new DataSet();
            da.Fill(ds);

            var t = ds.Tables[0];
            var row = t.NewRow();
            row["field_pk"] = 1;
            row["field_int4"] = 8;
            t.Rows.Add(row);
            da.Update(ds);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, await conn.ExecuteScalarAsync($"SELECT field_int4 FROM {table}"));

            row["field_int4"] = 9;
            da.Update(ds);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(9, await conn.ExecuteScalarAsync($"SELECT field_int4 FROM {table}"));

            row.Delete();
            da.Update(ds);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [Fact]
        public void Command_builder_quoting()
        {
            var cb = new OpenGaussCommandBuilder();
            const string orig = "some\"column";
            var quoted = cb.QuoteIdentifier(orig);
            Assert.Equal("\"some\"\"column\"", quoted);
            Assert.Equal(orig, cb.UnquoteIdentifier(quoted));
        }

        [Fact]
        public async Task CommandBuilder_uses_backticks_and_updates_in_B_mode()
        {
            using var conn = await OpenConnectionAsync();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Skip("This test requires openGauss B compatibility mode.");

            var table = "cb_b_" + Guid.NewGuid().ToString("N");
            try
            {
                await conn.ExecuteNonQueryAsync($"CREATE TABLE `{table}` (id INT PRIMARY KEY, `select` TEXT)");
                using var da = new OpenGaussDataAdapter($"SELECT id, `select` FROM `{table}`", conn);
                using var cb = new OpenGaussCommandBuilder(da);
                var ds = new DataSet();
                da.Fill(ds);

                var insert = cb.GetInsertCommand();
                var update = cb.GetUpdateCommand();
                var delete = cb.GetDeleteCommand();
                Assert.Contains("`", insert.CommandText);
                Assert.Contains("`", update.CommandText);
                Assert.Contains("`", delete.CommandText);
                Assert.DoesNotContain("\"", insert.CommandText);
                Assert.DoesNotContain("\"", update.CommandText);
                Assert.DoesNotContain("\"", delete.CommandText);
                Assert.Equal("`select`", cb.QuoteIdentifier("select"));
                Assert.Equal("select", cb.UnquoteIdentifier("`select`"));

                var data = ds.Tables[0];
                var row = data.NewRow();
                row["id"] = 1;
                row["select"] = "a";
                data.Rows.Add(row);
                Assert.Equal(1, da.Update(ds));
                using (var cmd = new OpenGaussCommand($"SELECT `select` FROM `{table}` WHERE id = 1", conn))
                    Assert.Equal("a", await cmd.ExecuteScalarAsync());

                row["select"] = "b";
                Assert.Equal(1, da.Update(ds));
                using (var cmd = new OpenGaussCommand($"SELECT `select` FROM `{table}` WHERE id = 1", conn))
                    Assert.Equal("b", await cmd.ExecuteScalarAsync());

                row.Delete();
                Assert.Equal(1, da.Update(ds));
                using (var cmd = new OpenGaussCommand($"SELECT COUNT(*) FROM `{table}`", conn))
                    Assert.Equal(0L, Convert.ToInt64(await cmd.ExecuteScalarAsync()));
            }
            finally
            {
                await conn.ExecuteNonQueryAsync($"DROP TABLE IF EXISTS `{table}`");
            }
        }

        [Fact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/397")]
        public async Task Get_UpdateCommand()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await SetupTempTable(conn, out var table);

            using var da = new OpenGaussDataAdapter($"SELECT field_pk, field_int4 FROM {table}", conn);
            using var cb = new OpenGaussCommandBuilder(da);
            var updateCommand = cb.GetUpdateCommand(true);
            da.UpdateCommand = updateCommand;

            var ds = new DataSet();
            da.Fill(ds);

            var t = ds.Tables[0];
            var row = t.Rows.Add();
            row["field_pk"] = 1;
            row["field_int4"] = 1;
            da.Update(ds);

            row["field_int4"] = 2;
            da.Update(ds);

            row.Delete();
            da.Update(ds);
        }

        [Fact]
        public async Task Load_DataTable()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "char5 CHAR(5), varchar5 VARCHAR(5)", out var table);
            using var command = new OpenGaussCommand($"SELECT char5, varchar5 FROM {table}", conn);
            using var dr = command.ExecuteReader();
            var dt = new DataTable();
            dt.Load(dr);
            dr.Close();

            Assert.Equal(5, dt.Columns[0].MaxLength);
            Assert.Equal(5, dt.Columns[1].MaxLength);
        }

        public Task<IAsyncDisposable> SetupTempTable(OpenGaussConnection conn, out string table)
            => CreateTempTable(conn, @"
field_pk SERIAL PRIMARY KEY,
field_serial SERIAL,
field_int2 SMALLINT,
field_int4 INTEGER,
field_numeric NUMERIC,
field_timestamp TIMESTAMP", out table);
    }
}
