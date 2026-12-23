using System;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using OpenGaussConnector.PostgresTypes;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// This tests the new CoreCLR schema/metadata API, which returns ReadOnlyCollection&lt;DbColumn&gt;.
    /// Note that this API is also available on .NET Framework.
    /// For the old DataTable-based API, see <see cref="ReaderOldSchemaTests"/>.
    /// </summary>
    public abstract class ReaderNewSchemaTests : SyncOrAsyncTestBase
    {
        // ReSharper disable once InconsistentNaming
        [SkippableFact]
        public async Task Allow_DBNull()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "nullable INTEGER, non_nullable INTEGER NOT NULL", out var table);

            using var cmd = new OpenGaussCommand($"SELECT nullable,non_nullable,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns[0].AllowDBNull);
            Assert.False(columns[1].AllowDBNull);
            Assert.Null(columns[2].AllowDBNull);
        }

        [SkippableFact]
        public async Task BaseCatalogName()
        {
            var dbName = new OpenGaussConnectionStringBuilder(ConnectionString).Database;
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dbName, columns[0].BaseCatalogName);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(dbName, columns[1].BaseCatalogName);
        }

        [SkippableFact]
        public async Task BaseColumnName()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo, foo AS foobar, 8 AS bar, 8, '8'::VARCHAR(10) FROM {table}", conn);
            await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);

            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", columns[0].BaseColumnName);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", columns[1].BaseColumnName);
            Assert.Null(columns[2].BaseColumnName);
            Assert.Null(columns[3].BaseColumnName);
            Assert.Null(columns[4].BaseColumnName);
        }

        [SkippableFact]
        public async Task BaseColumnName_with_column_aliases()
        {
            using var conn = OpenConnection();

            conn.ExecuteNonQuery(@"
                CREATE TEMP TABLE data (
                    Cod varchar(5) NOT NULL,
                    Descr varchar(40),
                    Date date,
                    CONSTRAINT PK_test_Cod PRIMARY KEY (Cod)
                );
            ");

            var cmd = new OpenGaussCommand("SELECT Cod as CodAlias, Descr as DescrAlias, Date, NULL AS Generated FROM data", conn);

            using var dr = cmd.ExecuteReader(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var cols = await GetColumnSchema(dr);

            Assert.Equal("cod", cols[0].BaseColumnName);
            Assert.Equal("codalias", cols[0].ColumnName);
            Assert.True(cols[0].IsAliased);

            Assert.Equal("descr", cols[1].BaseColumnName);
            Assert.Equal("descralias", cols[1].ColumnName);
            Assert.True(cols[1].IsAliased);

            Assert.Equal("date", cols[2].BaseColumnName);
            Assert.Equal("date", cols[2].ColumnName);
            Assert.False(cols[2].IsAliased);

            Assert.Null(cols[3].BaseColumnName);
            Assert.Equal("generated", cols[3].ColumnName);
            Assert.Null(cols[3].IsAliased);
        }

        [SkippableFact]
        public async Task BaseSchemaName()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("gaussdb", columns[0].BaseSchemaName);
            Assert.Null(columns[1].BaseSchemaName);
        }

        [SkippableFact]
        public async Task BaseServerName()
        {
            var host = new OpenGaussConnectionStringBuilder(ConnectionString).Host;
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(host, columns[0].BaseServerName);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(host, columns[1].BaseServerName);
        }

        [SkippableFact]
        public async Task BaseTableName()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            Assert.StartsWith("temp_table", columns[0].BaseTableName);
            Assert.Null(columns[1].BaseTableName);
        }

        [SkippableFact]
        public async Task ColumnName()
        {
            await using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

                using var cmd = new OpenGaussCommand($"SELECT foo, foo AS foobar, 8 AS bar, 8, '8'::VARCHAR(10) FROM {table}", conn);
                using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);

                var columns = await GetColumnSchema(reader);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", columns[0].ColumnName);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foobar", columns[1].ColumnName);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("bar", columns[2].ColumnName);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("?column?", columns[3].ColumnName);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("varchar", columns[4].ColumnName);
            }

            // See https://github.com/opengauss/opengauss/issues/1676
            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "col TEXT", out var table);

                var behavior = CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo;
                //var behavior = CommandBehavior.SchemaOnly;
                using var command = new OpenGaussCommand($"SELECT col AS col_alias FROM {table}", conn);
                using var reader = command.ExecuteReader(behavior);
                var columns = await GetColumnSchema(reader);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("col_alias", columns[0].ColumnName);
            }
        }

        [SkippableFact]
        public async Task ColumnOrdinal()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "first INTEGER, second INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT second,first FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("second", columns[0].ColumnName);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, columns[0].ColumnOrdinal);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("first", columns[1].ColumnName);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, columns[1].ColumnOrdinal);
        }

        [SkippableFact]
        public async Task ColumnAttributeNumber()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "first INTEGER, second INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT second,first FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("second", columns[0].ColumnName);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((short?)(short?)2, columns[0].ColumnAttributeNumber);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("first", columns[1].ColumnName);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((short?)(short?)1, columns[1].ColumnAttributeNumber);
        }

        [SkippableFact]
        public async Task ColumnSize()
        {
            if (IsRedshift)
                Skip.If(true, "Column size is never unlimited on Redshift");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "bounded VARCHAR(30), unbounded VARCHAR", out var table);

            using var cmd = new OpenGaussCommand($"SELECT bounded,unbounded,'a'::VARCHAR(10),'b'::VARCHAR FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(30, columns[0].ColumnSize);
            Assert.Null(columns[1].ColumnSize);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(10, columns[2].ColumnSize);
            Assert.Null(columns[3].ColumnSize);
        }

        [SkippableFact]
        public async Task IsAutoIncrement()
        {
            if (IsRedshift)
                Skip.If(true, "Serial columns not support on Redshift");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "inc SERIAL, non_inc INT", out var table);

            using var cmd = new OpenGaussCommand($"SELECT inc,non_inc,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns[0].IsAutoIncrement);
            Assert.False(columns[1].IsAutoIncrement);
            Assert.Null(columns[2].IsAutoIncrement);
        }

        [SkippableFact]
        public async Task IsAutoIncrement_identity()
        {
            using var conn = await OpenConnectionAsync();
            if (conn.OpenGaussVersion is null && conn.PostgreSqlVersion < new Version(10, 0))
                Skip.If(true, "IDENTITY introduced in PostgreSQL 10");

            await using var _ = await CreateTempTable(
                conn,
                "inc SERIAL, identity INT GENERATED BY DEFAULT AS IDENTITY, non_inc INT",
                out var table);

            using var cmd = new OpenGaussCommand($"SELECT inc,identity,non_inc,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns[0].IsAutoIncrement);
            Assert.True(columns[1].IsAutoIncrement);
            Assert.True(columns[1].IsIdentity);
            Assert.False(columns[0].IsIdentity);
            Assert.False(columns[2].IsAutoIncrement);
            Assert.Null(columns[3].IsAutoIncrement);
        }

        [SkippableFact]
        public async Task IsKey()
        {
            if (IsRedshift)
                Skip.If(true, "Key not supported in reader schema on Redshift");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id INT PRIMARY KEY, non_id INT, uniq INT UNIQUE", out var table);

            using var cmd = new OpenGaussCommand($"SELECT id,non_id,uniq,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns[0].IsKey);
            Assert.False(columns[1].IsKey);

            // Note: according to the old API docs any unique column is considered key.
            // https://msdn.microsoft.com/en-us/library/system.data.sqlclient.sqldatareader.getschematable(v=vs.110).aspx
            // But in the new API we have a separate IsUnique so IsKey should be false
            Assert.False(columns[2].IsKey);

            Assert.Null(columns[3].IsKey);
        }

        [SkippableFact]
        public async Task IsKey_composite()
        {
            if (IsRedshift)
                Skip.If(true, "Key not supported in reader schema on Redshift");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id1 INT, id2 INT, PRIMARY KEY (id1, id2)", out var table);

            using var cmd = new OpenGaussCommand($"SELECT id1,id2 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns[0].IsKey);
            Assert.True(columns[1].IsKey);
        }

        [SkippableFact]
        public async Task IsLong()
        {
            if (IsRedshift)
                Skip.If(true, "bytea not supported on Redshift");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "long BYTEA, non_long INT", out var table);

            using var cmd = new OpenGaussCommand($"SELECT long, non_long, 8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns[0].IsLong);
            Assert.False(columns[1].IsLong);
            Assert.False(columns[2].IsLong);
        }

        [SkippableFact]
        public async Task IsReadOnly_on_view()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempViewName(conn, out var view);
            await using var __ = await GetTempTableName(conn, out var table);

            await conn.ExecuteNonQueryAsync($@"
CREATE VIEW {view} AS SELECT 8 AS foo;
CREATE TABLE {table} (bar INTEGER)");

            using var cmd = new OpenGaussCommand($"SELECT foo,bar FROM {view},{table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns[0].IsReadOnly);
            Assert.False(columns[1].IsReadOnly);
        }

        [SkippableFact]
        public async Task IsReadOnly_on_non_column()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 8", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns.Single().IsReadOnly);
        }

        [SkippableFact]
        public async Task IsUnique()
        {
            if (IsRedshift)
                Skip.If(true, "Unique not supported in reader schema on Redshift");
            using var conn = await OpenConnectionAsync();
            await using var __ = await GetTempTableName(conn, out var table);

            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (id INT PRIMARY KEY, non_id INT, uniq INT UNIQUE, non_id_second INT, non_id_third INT);
CREATE UNIQUE INDEX idx_{table} ON {table} (non_id_second, non_id_third)");

            using var cmd = new OpenGaussCommand($"SELECT id,non_id,uniq,8,non_id_second,non_id_third FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            Assert.True(columns[0].IsUnique);
            Assert.False(columns[1].IsUnique);
            Assert.True(columns[2].IsUnique);
            Assert.Null(columns[3].IsUnique);
            Assert.False(columns[4].IsUnique);
            Assert.False(columns[5].IsUnique);
        }

        [SkippableFact]
        public async Task NumericPrecision()
        {
            if (IsRedshift)
                Skip.If(true, "Precision is never unlimited on Redshift");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "a NUMERIC(8), b NUMERIC, c INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT a,b,c,8.3::NUMERIC(8) FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, columns[0].NumericPrecision);
            Assert.Null(columns[1].NumericPrecision);
            Assert.Null(columns[2].NumericPrecision);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, columns[3].NumericPrecision);
        }

        [SkippableFact]
        public async Task NumericScale()
        {
            if (IsRedshift)
                Skip.If(true, "Scale is never unlimited on Redshift");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "a NUMERIC(8,5), b NUMERIC, c INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT a,b,c,8.3::NUMERIC(8,5) FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5, columns[0].NumericScale);
            Assert.Null(columns[1].NumericScale);
            Assert.Null(columns[2].NumericScale);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5, columns[3].NumericScale);
        }

        [SkippableFact]
        public async Task DataType()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,8::INTEGER FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            Assert.Same(typeof(int), columns[0].DataType);
            Assert.Same(typeof(int), columns[1].DataType);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1305")]
        public async Task DataType_unknown_type()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo::INTEGER FROM {table}", conn);
            cmd.AllResultTypesAreUnknown = true;
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            Assert.Same(typeof(int), columns[0].DataType);
        }

        [SkippableFact]
        public async Task DataType_with_composite()
        {
            if (IsRedshift)
                Skip.If(true, "Composite types not support on Redshift");
            // if (IsMultiplexing)
            //     Assert.Ignore("Multiplexing: ReloadTypes");

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(DataType_with_composite),  // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = await OpenConnectionAsync(csb);
            await conn.ExecuteNonQueryAsync("CREATE TYPE pg_temp.some_composite AS (foo int)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<SomeComposite>();
            await conn.ExecuteNonQueryAsync("CREATE TEMP TABLE data (comp pg_temp.some_composite)");

            using var cmd = new OpenGaussCommand("SELECT comp,'(4)'::some_composite FROM data", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            Assert.Same(typeof(SomeComposite), columns[0].DataType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(typeof(SomeComposite).AssemblyQualifiedName, columns[0].UdtAssemblyQualifiedName);
            Assert.Same(typeof(SomeComposite), columns[1].DataType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(typeof(SomeComposite).AssemblyQualifiedName, columns[1].UdtAssemblyQualifiedName);
        }

        [SkippableFact]
        public async Task UdtAssemblyQualifiedName()
        {
            // Also see DataTypeWithComposite
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            Assert.Null(columns[0].UdtAssemblyQualifiedName);
            Assert.Null(columns[1].UdtAssemblyQualifiedName);
        }

        [SkippableFact]
        public async Task PostgresType()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            var intType = columns[0].PostgresType;
            Assert.Same(intType, columns[1].PostgresType);
            Assert.Equal("integer", intType.Name);
            Assert.Equal("int4", intType.InternalName);
        }

        [SkippableFact]
        public async Task ColumnSchema_with_and_without_KeyInfo()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo, foo AS foobar, 8 AS bar, 8, '8'::VARCHAR(10) FROM {table}", conn);
            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                var columns = await GetColumnSchema(reader);

                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", columns[0].ColumnName);
                Assert.Null(columns[0].BaseColumnName);
                Assert.Null(columns[0].BaseTableName);
                Assert.Null(columns[0].BaseSchemaName);
                Assert.Null(columns[0].IsAliased);
                Assert.Null(columns[0].IsKey);
                Assert.Null(columns[0].IsUnique);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foobar", columns[1].ColumnName);
                Assert.Null(columns[1].BaseColumnName);
                Assert.Null(columns[1].BaseTableName);
                Assert.Null(columns[1].BaseSchemaName);
                Assert.Null(columns[1].IsAliased);
                Assert.Null(columns[1].IsKey);
                Assert.Null(columns[1].IsUnique);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("bar", columns[2].ColumnName);
                Assert.Null(columns[2].BaseColumnName);
                Assert.Null(columns[2].BaseTableName);
                Assert.Null(columns[2].BaseSchemaName);
                Assert.Null(columns[2].IsAliased);
                Assert.Null(columns[2].IsKey);
                Assert.Null(columns[2].IsUnique);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("?column?", columns[3].ColumnName);
                Assert.Null(columns[3].BaseColumnName);
                Assert.Null(columns[3].BaseTableName);
                Assert.Null(columns[3].BaseSchemaName);
                Assert.Null(columns[3].IsAliased);
                Assert.Null(columns[3].IsKey);
                Assert.Null(columns[3].IsUnique);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("varchar", columns[4].ColumnName);
                Assert.Null(columns[4].BaseColumnName);
                Assert.Null(columns[4].BaseTableName);
                Assert.Null(columns[4].BaseSchemaName);
                Assert.Null(columns[4].IsAliased);
                Assert.Null(columns[4].IsKey);
                Assert.Null(columns[4].IsUnique);

            }

            await using (var readerInfo = await cmd.ExecuteReaderAsync(CommandBehavior.KeyInfo))
            {
                var columnsInfo = await GetColumnSchema(readerInfo);

                Assert.Equal("foo", columnsInfo[0].ColumnName);
                Assert.Equal("foo", columnsInfo[0].BaseColumnName);
                Assert.Equal("gaussdb", columnsInfo[0].BaseSchemaName);
                Assert.Equal(false, columnsInfo[0].IsAliased);
                Assert.Equal(false, columnsInfo[0].IsKey);
                Assert.Equal(false, columnsInfo[0].IsUnique);
                Assert.Equal("foobar", columnsInfo[1].ColumnName);
                Assert.Equal("foo", columnsInfo[1].BaseColumnName);
                Assert.Equal("gaussdb", columnsInfo[1].BaseSchemaName);
                Assert.Equal(true, columnsInfo[1].IsAliased);
                Assert.Equal(false, columnsInfo[1].IsKey);
                Assert.Equal(false, columnsInfo[1].IsUnique);
                Assert.Equal("bar", columnsInfo[2].ColumnName);
                Assert.Null(columnsInfo[2].BaseColumnName);
                Assert.Null(columnsInfo[2].BaseSchemaName);
                Assert.Null(columnsInfo[2].IsAliased);
                Assert.Null(columnsInfo[2].IsKey);
                Assert.Null(columnsInfo[2].IsUnique);
                Assert.Equal("?column?", columnsInfo[3].ColumnName);
                Assert.Null(columnsInfo[3].BaseColumnName);
                Assert.Null(columnsInfo[3].BaseSchemaName);
                Assert.Null(columnsInfo[3].IsAliased);
                Assert.Null(columnsInfo[3].IsKey);
                Assert.Null(columnsInfo[3].IsUnique);
                Assert.Equal("varchar", columnsInfo[4].ColumnName);
                Assert.Null(columnsInfo[4].BaseColumnName);
                Assert.Null(columnsInfo[4].BaseSchemaName);
                Assert.Null(columnsInfo[4].IsAliased);
                Assert.Null(columnsInfo[4].IsKey);
                Assert.Null(columnsInfo[4].IsUnique);
            }
        }

        /// <seealso cref="ReaderTests.GetDataTypeName"/>
        [SkippableTheory]
        [InlineData("integer")]
        [InlineData("real")]
        [InlineData("integer[]")]
        [InlineData("character varying(10)", 10)]
        [InlineData("character varying")]
        [InlineData("character varying(10)[]", 10)]
        [InlineData("character(10)", 10)]
        [InlineData("character", 1)]
        [InlineData("numeric(1000, 2)", null, 1000, 2)]
        [InlineData("numeric(1000)", null, 1000, null)]
        [InlineData("numeric")]
        [InlineData("timestamp without time zone")]
        [InlineData("timestamp(2) without time zone", null, 2)]
        [InlineData("timestamp(2) with time zone", null, 2)]
        [InlineData("time without time zone")]
        [InlineData("time(2) without time zone", null, 2)]
        [InlineData("time(2) with time zone", null, 2)]
        [InlineData("interval")]
        [InlineData("interval(2)", null, 2)]
        [InlineData("bit", 1)]
        [InlineData("bit(3)", 3)]
        [InlineData("bit varying")]
        [InlineData("bit varying(3)", 3)]
        public async Task DataTypeName(string typeName, int? size = null, int? precision = null, int? scale = null)
        {
            var openingParen = typeName.IndexOf('(');
            var typeNameWithoutFacets = openingParen == -1
                ? typeName
                : typeName.Substring(0, openingParen) + typeName.Substring(typeName.IndexOf(')') + 1);

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, $"foo {typeName}", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,NULL::{typeName} FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            var tableColumn = columns[0];
            var nonTableColumn = columns[1];
            Assert.Equal(typeNameWithoutFacets, tableColumn.DataTypeName);
            Assert.Equal(size, tableColumn.ColumnSize);
            Assert.Equal(precision, tableColumn.NumericPrecision);
            Assert.Equal(scale, tableColumn.NumericScale);
            Assert.Equal(typeNameWithoutFacets, nonTableColumn.DataTypeName);
            Assert.Equal(size, nonTableColumn.ColumnSize);
            Assert.Equal(precision, nonTableColumn.NumericPrecision);
            Assert.Equal(scale, nonTableColumn.NumericScale);
        }

        [SkippableFact]
        public async Task DefaultValue()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(
                conn, "with_default INTEGER DEFAULT(8), without_default INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT with_default,without_default,8 FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("8", columns[0].DefaultValue);
            Assert.Null(columns[1].DefaultValue);
            Assert.Null(columns[2].DefaultValue);
        }

        [SkippableFact]
        public async Task Same_column_name()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table1);
            await using var __ = await GetTempTableName(conn, out var table2);

            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table1} (foo INTEGER);
CREATE TABLE {table2} (foo INTEGER)");

            using var cmd = new OpenGaussCommand($"SELECT {table1}.foo,{table2}.foo FROM {table1},{table2}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", columns[0].ColumnName);
            Assert.StartsWith("temp_table", columns[0].BaseTableName);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", columns[1].ColumnName);
            Assert.StartsWith("temp_table", columns[1].BaseTableName);
            OpenGaussConnector.Tests.TestUtil.AssertValueNotEqual(columns[1].BaseTableName, columns[0].BaseTableName);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1553")]
        public async Task Domain_type()
        {
            if (IsRedshift)
                Skip.If(true, "Domain types not support on Redshift");
            // if (IsMultiplexing)
            //     Assert.Ignore("Multiplexing: ReloadTypes");
            using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync("CREATE DOMAIN pg_temp.mydomain AS varchar(2)");
            conn.ReloadTypes();
            await conn.ExecuteNonQueryAsync("CREATE TEMP TABLE data (domain mydomain)");
            using var cmd = new OpenGaussCommand("SELECT domain FROM data", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = await GetColumnSchema(reader);
            var domainSchema = columns.Single(c => c.ColumnName == "domain");
            Assert.Equal(2, domainSchema.ColumnSize);
            var pgType = domainSchema.PostgresType;
            Assert.IsAssignableFrom<PostgresDomainType>(pgType);
            Assert.Equal("character varying", ((PostgresDomainType)pgType).BaseType.Name);
        }

        [SkippableFact]
        public async Task OpenGaussDbType()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo,8::INTEGER FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(OpenGaussConnector.Types.OpenGaussDbType.Integer, columns[0].OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(OpenGaussConnector.Types.OpenGaussDbType.Integer, columns[1].OpenGaussDbType);
        }

        [SkippableFact]
        public async Task OpenGaussDbType_extension()
        {
            using var conn = await OpenConnectionAsync();
            await EnsureExtensionAsync(conn, "hstore", "9.1");

            using var cmd = new OpenGaussCommand("SELECT NULL::HSTORE", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            var columns = await GetColumnSchema(reader);
            // The full datatype name for PostGIS is public.geometry (unlike int4 which is in pg_catalog).
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(OpenGaussConnector.Types.OpenGaussDbType.Hstore, columns[0].OpenGaussDbType);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1950")]
        public async Task No_resultset()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("COMMIT", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            await GetColumnSchema(reader);
        }

        [SkippableFact]
        public async Task IsAliased()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT foo, foo AS bar, NULL AS foobar FROM {table}", conn);
            await using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);

            var columns = await GetColumnSchema(reader);
            Assert.False(columns[0].IsAliased);
            Assert.True(columns[1].IsAliased);
            Assert.Null(columns[2].IsAliased);
        }

        #region Not supported

        [SkippableFact]
        public async Task IsExpression()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            Assert.False(reader.GetColumnSchema().Single().IsExpression);
        }

        [SkippableFact]
        public async Task IsHidden()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER", out var table);

            using var cmd = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly);
            Assert.False(reader.GetColumnSchema().Single().IsHidden);
        }

        [SkippableFact]
        public async Task IsIdentity()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INTEGER, id INTEGER GENERATED ALWAYS AS IDENTITY", out var table);

            using var cmd = new OpenGaussCommand($"SELECT * FROM {table}", conn);
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
            var columns = reader.GetColumnSchema();
            Assert.False(columns[0].IsIdentity);
            Assert.True(columns[1].IsIdentity);
        }

        #endregion

        class SomeComposite
        {
            public int Foo { get; set; }
        }

        public ReaderNewSchemaTests(SyncOrAsync syncOrAsync) : base(syncOrAsync) { }

        async Task<ReadOnlyCollection<OpenGaussConnector.Schema.OpenGaussDbColumn>> GetColumnSchema(OpenGaussDataReader reader)
            => IsAsync ? await reader.GetColumnSchemaAsync() : reader.GetColumnSchema();
    }
    public class ReaderNewSchemaTests_Case0 : ReaderNewSchemaTests
    {
        public ReaderNewSchemaTests_Case0() : base(SyncOrAsync.Sync) { }
    }

    public class ReaderNewSchemaTests_Case1 : ReaderNewSchemaTests
    {
        public ReaderNewSchemaTests_Case1() : base(SyncOrAsync.Async) { }
    }

}
