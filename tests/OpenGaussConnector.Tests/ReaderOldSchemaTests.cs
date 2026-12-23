using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// This tests the .NET Framework DbDataReader schema/metadata API, which returns DataTable.
    /// For the new CoreCLR API, see <see cref="ReaderNewSchemaTests"/>.
    /// </summary>
    public abstract class ReaderOldSchemaTests : SyncOrAsyncTestBase
    {
        [SkippableFact]
        public async Task Primary_key_composite()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);

            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (
    field_pk1 INT2 NOT NULL,
    field_pk2 INT2 NOT NULL,
    field_serial SERIAL,
    CONSTRAINT data2_pkey PRIMARY KEY (field_pk1, field_pk2)
)");

            using var command = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            using var dr = command.ExecuteReader(CommandBehavior.KeyInfo);
            dr.Read();
            var dataTable = await GetSchemaTable(dr);
#pragma warning disable 8602 // Warning should be removable after rc2 (https://github.com/dotnet/runtime/pull/42215)
            DataRow[] keyColumns =
                dataTable!.Rows.Cast<DataRow>().Where(r => (bool)r["IsKey"]).ToArray()!;
#pragma warning restore 8602
            Assert.Equal(2, keyColumns.Length);
            Assert.Equal(1, keyColumns.Count(c => (string)c["ColumnName"] == "field_pk1"));
            Assert.Equal(1, keyColumns.Count(c => (string)c["ColumnName"] == "field_pk2"));
        }

        [SkippableFact]
        public async Task Primary_key()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id SERIAL PRIMARY KEY, serial SERIAL", out var table);

            using var command = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            using var dr = command.ExecuteReader(CommandBehavior.KeyInfo);
            dr.Read();
            var metadata = await GetSchemaTable(dr);
#pragma warning disable 8602 // Warning should be removable after rc2 (https://github.com/dotnet/runtime/pull/42215)
            var key = metadata!.Rows.Cast<DataRow>().Single(r => (bool)r["IsKey"])!;
#pragma warning restore 8602
            Assert.Equal("id", key["ColumnName"]);
        }

        [SkippableFact]
        public async Task IsAutoIncrement()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id SERIAL PRIMARY KEY", out var table);

            var command = new OpenGaussCommand($"SELECT * FROM {table}", conn);

            using var dr = command.ExecuteReader(CommandBehavior.KeyInfo);
            var metadata = await GetSchemaTable(dr);
#pragma warning disable 8602 // Warning should be removable after rc2 (https://github.com/dotnet/runtime/pull/42215)
            Assert.True(metadata!.Rows.Cast<DataRow>()
                .Where(r => ((string)r["ColumnName"]).Contains("serial"))
                .All(r => (bool)r["IsAutoIncrement"]));
#pragma warning restore 8602
        }

        [SkippableFact]
        public async Task IsIdentity()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(
                conn, "id SERIAL, identity_id INTEGER GENERATED ALWAYS AS IDENTITY", out var table);

            using var command = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            using var dr = command.ExecuteReader(CommandBehavior.KeyInfo);
            var metadata = await GetSchemaTable(dr);
            var rows = metadata!.Rows.Cast<DataRow>().ToDictionary(r => (string)r["ColumnName"]);

            Assert.True((bool)rows["id"]["IsAutoIncrement"]);
            Assert.False((bool)rows["id"]["IsIdentity"]);
            Assert.True((bool)rows["identity_id"]["IsAutoIncrement"]);
            Assert.True((bool)rows["identity_id"]["IsIdentity"]);
        }

        [SkippableFact]
        public async Task IsReadOnly()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await using var __ = await GetTempViewName(conn, out var view);

            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (id SERIAL PRIMARY KEY, int2 SMALLINT);
CREATE OR REPLACE VIEW {view} (id, int2) AS SELECT id, int2 + int2 AS int2 FROM {table}");

            var command = new OpenGaussCommand($"SELECT * FROM {view}", conn);

            using var dr = command.ExecuteReader();
            var metadata = await GetSchemaTable(dr);

            foreach (var r in metadata!.Rows.OfType<DataRow>())
            {
                switch ((string)r["ColumnName"])
                {
                    case "field_pk":
                        if (conn.PostgreSqlVersion < new Version("9.4"))
                        {
                            // 9.3 and earlier: IsUpdatable = False
                            Assert.True((bool)r["IsReadonly"]);
                        }
                        else
                        {
                            // 9.4: IsUpdatable = True
                            Assert.False((bool)r["IsReadonly"]);
                        }
                        break;
                    case "field_int2":
                        Assert.True((bool)r["IsReadonly"]);
                        break;
                }
            }
        }

        // ReSharper disable once InconsistentNaming
        [SkippableFact]
        public async Task AllowDBNull()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "nullable INTEGER, non_nullable INTEGER NOT NULL", out var table);

            using var cmd = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            using var metadata = await GetSchemaTable(reader);
            foreach (var row in metadata!.Rows.OfType<DataRow>())
            {
                var isNullable = (bool)row["AllowDBNull"];
                switch ((string)row["ColumnName"])
                {
                    case "nullable":
                        Assert.True(isNullable);
                        continue;
                    case "non_nullable":
                        Assert.False(isNullable);
                        continue;
                }
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1027")]
        public async Task Without_result()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.NextResult();
            // We're no longer on a result
            var table = await GetSchemaTable(reader);
            Assert.Null(table);
        }

        [SkippableFact]
        public async Task Precision_and_scale()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 1::NUMERIC AS result", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            var schemaTable = await GetSchemaTable(reader);
            foreach (var myField in schemaTable!.Rows.OfType<DataRow>())
            {
                Assert.Equal(0, myField["NumericScale"]);
                Assert.Equal(0, myField["NumericPrecision"]);
            }
        }

        [SkippableTheory]
        [InlineData(PrepareOrNot.NotPrepared)]
        [InlineData(PrepareOrNot.Prepared)]
        public async Task SchemaOnly(PrepareOrNot prepare)
        {
            // if (prepare == PrepareOrNot.Prepared && IsMultiplexing)
            //     return;

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);

            var query = $@"
SELECT 1 AS some_column;
UPDATE {table} SET name='yo' WHERE 1=0;
SELECT 1 AS some_other_column, 2";

            using var cmd = new OpenGaussCommand(query, conn);
            if (prepare == PrepareOrNot.Prepared)
                cmd.Prepare();
            using (var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly))
            {
                Assert.False(reader.Read());
                var t = await GetSchemaTable(reader);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("some_column", t!.Rows[0]["ColumnName"]);
                Assert.True(reader.NextResult());
                Assert.False(reader.Read());
                t = await GetSchemaTable(reader);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("some_other_column", t!.Rows[0]["ColumnName"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("?column?", t.Rows[1]["ColumnName"]);
                Assert.False(reader.NextResult());
            }

            // Close reader in the middle
            using (var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly))
                reader.Read();
        }

        [SkippableFact]
        public async Task BaseColumnName()
        {
            using var conn = OpenConnection();

            conn.ExecuteNonQuery(@"
                CREATE TEMP TABLE bcn_data (
                    Cod varchar(5) NOT NULL,
                    Descr varchar(40),
                    Date date,
                    CONSTRAINT PK_test_Cod PRIMARY KEY (Cod)
                );
            ");

            var cmd = new OpenGaussCommand("SELECT Cod as CodAlias, Descr as DescrAlias, Date FROM bcn_data", conn);

            using var dr = cmd.ExecuteReader(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var dt = await GetSchemaTable(dr);

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("cod", dt!.Rows[0]["BaseColumnName"].ToString());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("codalias", dt.Rows[0]["ColumnName"].ToString());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("descr", dt.Rows[1]["BaseColumnName"].ToString());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("descralias", dt.Rows[1]["ColumnName"].ToString());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("date", dt.Rows[2]["BaseColumnName"].ToString());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("date", dt.Rows[2]["ColumnName"].ToString());
        }

        public ReaderOldSchemaTests(SyncOrAsync syncOrAsync) : base(syncOrAsync) { }

        async Task<DataTable?> GetSchemaTable(OpenGaussDataReader dr) => IsAsync ? await dr.GetSchemaTableAsync() : dr.GetSchemaTable();
    }
    public class ReaderOldSchemaTests_Case0 : ReaderOldSchemaTests
    {
        public ReaderOldSchemaTests_Case0() : base(SyncOrAsync.Sync) { }
    }

    public class ReaderOldSchemaTests_Case1 : ReaderOldSchemaTests
    {
        public ReaderOldSchemaTests_Case1() : base(SyncOrAsync.Async) { }
    }

}
