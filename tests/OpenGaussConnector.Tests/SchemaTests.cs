using System;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

#pragma warning disable 8602 // Warning should be removable after rc2 (https://github.com/dotnet/runtime/pull/42215)

namespace OpenGaussConnector.Tests
{
    public abstract class SchemaTests : SyncOrAsyncTestBase
    {
        [Fact]
        public async Task MetaDataCollections()
        {
            using var conn = OpenConnection();
            var metaDataCollections = await GetSchema(conn, DbMetaDataCollectionNames.MetaDataCollections);
            var expected = new[]
            {
                "MetaDataCollections", "DataSourceInformation", "Restrictions", "DataTypes", "ReservedWords",
                "Databases", "Schemata", "Tables", "Columns", "Views", "Users", "Indexes", "IndexColumns",
                "Constraints", "PrimaryKey", "UniqueKeys", "ForeignKeys", "ConstraintColumns", "Extensions", "Sequences"
            };
            var actual = metaDataCollections.Rows.Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();
            Assert.Equivalent(expected, actual);

            foreach (var collectionName in actual)
            {
                var collection = await GetSchema(conn, collectionName);
                Assert.NotNull(collection);
            }
        }

        [Fact]
        public async Task No_parameter()
        {
            using var conn = OpenConnection();
            var dataTable1 = await GetSchema(conn);
            var collections1 = dataTable1.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();
            var dataTable2 = await GetSchema(conn, DbMetaDataCollectionNames.MetaDataCollections);
            var collections2 = dataTable2.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();
            Assert.Equivalent(collections2, collections1);
        }

        [Fact]
        public async Task Case_insensitive_collection_name()
        {
            using var conn = OpenConnection();
            var dataTable1 = await GetSchema(conn, DbMetaDataCollectionNames.MetaDataCollections);
            var collections1 = dataTable1.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();

            var dataTable2 = await GetSchema(conn, "METADATACOLLECTIONS");
            var collections2 = dataTable2.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();

            var dataTable3 = await GetSchema(conn, "metadatacollections");
            var collections3 = dataTable3.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();

            var dataTable4 = await GetSchema(conn, "MetaDataCollections");
            var collections4 = dataTable4.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();

            var dataTable5 = await GetSchema(conn, "METADATACOLLECTIONS", null!);
            var collections5 = dataTable5.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();

            var dataTable6 = await GetSchema(conn, "metadatacollections", null!);
            var collections6 = dataTable6.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();

            var dataTable7 = await GetSchema(conn, "MetaDataCollections", null!);
            var collections7 = dataTable7.Rows
                .Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToList();

            Assert.Equivalent(collections2, collections1);
            Assert.Equivalent(collections3, collections1);
            Assert.Equivalent(collections4, collections1);
            Assert.Equivalent(collections5, collections1);
            Assert.Equivalent(collections6, collections1);
            Assert.Equivalent(collections7, collections1);
        }

        [Fact]
        public async Task DataSourceInformation()
        {
            using var conn = OpenConnection();
            var dataTable = await GetSchema(conn, DbMetaDataCollectionNames.MetaDataCollections);
            var metadata = dataTable.Rows
                .Cast<DataRow>()
                .Single(r => r["CollectionName"].Equals("DataSourceInformation"));
            Assert.Equal(0, metadata["NumberOfRestrictions"]);
            Assert.Equal(0, metadata["NumberOfIdentifierParts"]);

            var dataSourceInfo = await GetSchema(conn, DbMetaDataCollectionNames.DataSourceInformation);
            var row = dataSourceInfo.Rows.Cast<DataRow>().Single();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("OpenGauss", row["DataSourceProductName"]);

            var pgVersion = conn.PostgreSqlVersion;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(pgVersion.ToString(), row["DataSourceProductVersion"]);

            var parsedNormalizedVersion = Version.Parse((string)row["DataSourceProductVersionNormalized"]);
            Assert.Equal(conn.PostgreSqlVersion, parsedNormalizedVersion);

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("some_identifier", Regex.Match("\"some_identifier\"", (string)row["QuotedIdentifierPattern"]).Groups[1].Value);
        }

        [Fact]
        public async Task DataTypes()
        {
            using var conn = OpenConnection();
            var suffix = Guid.NewGuid().ToString("N");
            var enumName = "test_enum_" + suffix;
            var compositeName = "test_composite_" + suffix;
            var domainName = "us_postal_code_" + suffix;
            conn.ExecuteNonQuery($"CREATE TYPE pg_temp.{enumName} AS ENUM ('a', 'b')");
            conn.ExecuteNonQuery($"CREATE TYPE pg_temp.{compositeName} AS (a INTEGER)");
            conn.ExecuteNonQuery($"CREATE DOMAIN pg_temp.{domainName} AS TEXT");
            conn.ReloadTypes();
            conn.TypeMapper.MapEnum<TestEnum>(enumName);
            conn.TypeMapper.MapComposite<TestComposite>(compositeName);

            var dataTable = await GetSchema(conn, DbMetaDataCollectionNames.MetaDataCollections);
            var metadata = dataTable.Rows
                .Cast<DataRow>()
                .Single(r => r["CollectionName"].Equals("DataTypes"));
            Assert.Equal(1, metadata["NumberOfRestrictions"]);
            Assert.Equal(0, metadata["NumberOfIdentifierParts"]);

            var dataTypes = await GetSchema(conn, DbMetaDataCollectionNames.DataTypes);

            var intRow = dataTypes.Rows.Cast<DataRow>().Single(r => r["TypeName"].Equals("integer"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("System.Int32", intRow["DataType"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((int)OpenGaussDbType.Integer, intRow["ProviderDbType"]);
            Assert.False((bool)intRow["IsUnsigned"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(23, intRow["OID"]);

            var textRow = dataTypes.Rows.Cast<DataRow>().Single(r => r["TypeName"].Equals("text"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("System.String", textRow["DataType"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((int)OpenGaussDbType.Text, textRow["ProviderDbType"]);
            Assert.Same(DBNull.Value, textRow["IsUnsigned"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(25, textRow["OID"]);

            var numericRow = dataTypes.Rows.Cast<DataRow>().Single(r => r["TypeName"].Equals("numeric"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("System.Decimal", numericRow["DataType"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((int)OpenGaussDbType.Numeric, numericRow["ProviderDbType"]);
            Assert.False((bool)numericRow["IsUnsigned"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1700, numericRow["OID"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("NUMERIC({0},{1})", numericRow["CreateFormat"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("precision, scale", numericRow["CreateParameters"]);

            var intArrayRow = dataTypes.Rows.Cast<DataRow>().Single(r => r["TypeName"].Equals("integer[]"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("System.Int32[]", intArrayRow["DataType"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((int)(OpenGaussDbType.Integer | OpenGaussDbType.Array), intArrayRow["ProviderDbType"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1007, intArrayRow["OID"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("INTEGER[]", intArrayRow["CreateFormat"]);

            var numericArrayRow = dataTypes.Rows.Cast<DataRow>().Single(r => r["TypeName"].Equals("numeric[]"));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("NUMERIC({0},{1})[]", numericArrayRow["CreateFormat"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("precision, scale", numericArrayRow["CreateParameters"]);

            var intRangeRow = dataTypes.Rows.Cast<DataRow>().Single(r => ((string)r["TypeName"]).EndsWith("int4range"));
            Assert.StartsWith("OpenGaussConnector.Types.OpenGaussRange`1[[System.Int32", (string)intRangeRow["DataType"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((int)(OpenGaussDbType.Integer | OpenGaussDbType.Range), intRangeRow["ProviderDbType"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3904, intRangeRow["OID"]);

            var enumRow = dataTypes.Rows.Cast<DataRow>().Single(r => ((string)r["TypeName"]).EndsWith("." + enumName));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("OpenGaussConnector.Tests.SchemaTests+TestEnum", enumRow["DataType"]);
            Assert.Same(DBNull.Value, enumRow["ProviderDbType"]);

            var compositeRow = dataTypes.Rows.Cast<DataRow>().Single(r => ((string)r["TypeName"]).EndsWith("." + compositeName));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("OpenGaussConnector.Tests.SchemaTests+TestComposite", compositeRow["DataType"]);
            Assert.Same(DBNull.Value, compositeRow["ProviderDbType"]);

            var domainRow = dataTypes.Rows.Cast<DataRow>().Single(r => ((string)r["TypeName"]).EndsWith("." + domainName));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("System.String", domainRow["DataType"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((int)OpenGaussDbType.Text, domainRow["ProviderDbType"]);
            Assert.False((bool)domainRow["IsBestMatch"]);

            var restricted = await GetSchema(conn, DbMetaDataCollectionNames.DataTypes, new[] { "INTEGER" });
            Assert.Equal(1, restricted.Rows.Count);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("integer", restricted.Rows[0]["TypeName"]);

            var pattern = await GetSchema(conn, DbMetaDataCollectionNames.DataTypes, new[] { "integer%" });
            Assert.True(pattern.Rows.Cast<DataRow>().All(r => ((string)r["TypeName"]).StartsWith("integer")));
            Assert.Contains(pattern.Rows.Cast<DataRow>(), r => ((string)r["TypeName"]).Contains("[]"));

            var noMatch = await GetSchema(conn, DbMetaDataCollectionNames.DataTypes, new[] { "no_such_type" });
            Assert.Empty(noMatch.Rows);
        }

        enum TestEnum { A, B };

        class TestComposite { public int A { get; set; } }

        [Fact]
        public async Task Columns_identity_generated_and_comment()
        {
            using var conn = OpenConnection();
            var table = "columns_meta_" + Guid.NewGuid().ToString("N");
            try
            {
                conn.ExecuteNonQuery($@"
CREATE TABLE {table} (
    id INT GENERATED ALWAYS AS IDENTITY,
    a INT,
    b INT GENERATED ALWAYS AS (a + 1) STORED
)");
                conn.ExecuteNonQuery($"COMMENT ON COLUMN {table}.a IS 'hello comment'");

                var schema = (string)conn.ExecuteScalar("SELECT current_schema()")!;

                var columns = await GetSchema(conn, "Columns",
                    new[] { conn.Database, schema, table, null! });
                var rows = columns.Rows.Cast<DataRow>().ToList();

                var id = rows.Single(r => (string)r["column_name"] == "id");
                Assert.Equal("YES", id["is_identity"]);
                Assert.Equal("ALWAYS", id["identity_generation"]);

                var a = rows.Single(r => (string)r["column_name"] == "a");
                Assert.Equal("NO", a["is_identity"]);
                Assert.Equal("NEVER", a["is_generated"]);
                Assert.Equal("hello comment", a["column_comment"]);

                var b = rows.Single(r => (string)r["column_name"] == "b");
                Assert.Equal("ALWAYS", b["is_generated"]);
                Assert.Contains("a", (string)b["generation_expression"]);
            }
            finally
            {
                conn.ExecuteNonQuery($"DROP TABLE IF EXISTS {table}");
            }
        }

        [Fact]
        public async Task Columns_without_restrictions_are_returned()
        {
            using var conn = OpenConnection();
            var table = "columns_all_" + Guid.NewGuid().ToString("N");
            try
            {
                conn.ExecuteNonQuery($"CREATE TABLE {table} (id INT, label VARCHAR(20))");
                var schema = (string)conn.ExecuteScalar("SELECT current_schema()")!;

                var columns = await GetSchema(conn, "Columns");
                var rows = columns.Rows.Cast<DataRow>()
                    .Where(r => (string)r["table_schema"] == schema && (string)r["table_name"] == table)
                    .ToList();

                Assert.Equal(2, rows.Count);
                Assert.Equal("integer", rows.Single(r => (string)r["column_name"] == "id")["data_type"]);
                Assert.NotNull(rows.Single(r => (string)r["column_name"] == "label")["data_type"]);
            }
            finally
            {
                conn.ExecuteNonQuery($"DROP TABLE IF EXISTS {table}");
            }
        }

        [Fact]
        public async Task Extensions()
        {
            using var conn = OpenConnection();
            var extensions = await GetSchema(conn, "Extensions");
            Assert.Contains(extensions.Rows.Cast<DataRow>(), r => (string)r["extension_name"] == "plpgsql");

            var restricted = await GetSchema(conn, "Extensions", new[] { "plpgsql" });
            Assert.Equal(1, restricted.Rows.Count);
            Assert.NotNull(restricted.Rows[0]["extension_version"]);
            Assert.NotEmpty((string)restricted.Rows[0]["extension_version"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("pg_catalog", restricted.Rows[0]["extension_schema"]);
        }

        [Fact]
        public async Task Users_and_Databases()
        {
            using var conn = OpenConnection();
            var currentUser = (string)conn.ExecuteScalar("SELECT current_user")!;

            var users = await GetSchema(conn, "Users");
            Assert.Contains(users.Rows.Cast<DataRow>(), r => (string)r["user_name"] == currentUser);

            var databases = await GetSchema(conn, "Databases");
            Assert.Contains(databases.Rows.Cast<DataRow>(), r => (string)r["database_name"] == conn.Database);

            var restricted = await GetSchema(conn, "Databases", new[] { conn.Database });
            Assert.Equal(1, restricted.Rows.Count);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(conn.Database, restricted.Rows[0]["database_name"]);
        }

        [Fact]
        public async Task Sequences()
        {
            using var conn = OpenConnection();
            var name = "seq_meta_" + Guid.NewGuid().ToString("N");
            try
            {
                conn.ExecuteNonQuery(
                    $"CREATE SEQUENCE {name} START 5 INCREMENT 2 MINVALUE 1 MAXVALUE 100 CYCLE CACHE 3");

                var schema = (string)conn.ExecuteScalar("SELECT current_schema()")!;
                var sequences = await GetSchema(conn, "Sequences",
                    new[] { conn.Database, schema, name });
                Assert.Equal(1, sequences.Rows.Count);
                var row = sequences.Rows[0];
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(name, row["sequence_name"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(schema, row["sequence_schema"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5L, row["start_value"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2L, row["increment"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1L, row["minimum_value"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(100L, row["maximum_value"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3L, row["cache_value"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("YES", row["cycle_option"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(5L, row["last_value"]);
                Assert.False((bool)row["is_called"]);
            }
            finally
            {
                conn.ExecuteNonQuery($"DROP SEQUENCE IF EXISTS {name}");
            }
        }

        [Fact]
        public async Task Sequences_without_restrictions_skip_inaccessible_sequences()
        {
            using var conn = OpenConnection();
            var name = "seq_meta_all_" + Guid.NewGuid().ToString("N");
            try
            {
                conn.ExecuteNonQuery($"CREATE SEQUENCE {name}");
                var schema = (string)conn.ExecuteScalar("SELECT current_schema()")!;

                var sequences = await GetSchema(conn, "Sequences");
                var rows = sequences.Rows.Cast<DataRow>()
                    .Where(r => (string)r["sequence_schema"] == schema && (string)r["sequence_name"] == name)
                    .ToList();

                Assert.Single(rows);
            }
            finally
            {
                conn.ExecuteNonQuery($"DROP SEQUENCE IF EXISTS {name}");
            }
        }

        [Fact]
        public async Task Restrictions()
        {
            using var conn = OpenConnection();
            var restrictions = await GetSchema(conn, DbMetaDataCollectionNames.Restrictions);
            Assert.True(restrictions.Rows.Count > 0);
        }

        [Fact]
        public async Task Restrictions_cover_all_supported_collections()
        {
            using var conn = OpenConnection();
            var metaDataCollections = await GetSchema(conn, "MetaDataCollections");
            var collectionNames = metaDataCollections.Rows.Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var restrictions = await GetSchema(conn, "Restrictions");
            var restrictedCollections = restrictions.Rows.Cast<DataRow>()
                .Select(r => (string)r["CollectionName"])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            Assert.Contains("Databases", restrictedCollections);
            Assert.DoesNotContain("Database", restrictedCollections);
            Assert.All(restrictedCollections, name => Assert.Contains(name, collectionNames));

            var expectedRestrictionCounts = new (string Name, int Count)[]
            {
                ("DataTypes", 1), ("Databases", 1), ("Schemata", 3), ("Tables", 4), ("Columns", 4),
                ("Views", 3), ("Users", 1), ("Indexes", 4), ("IndexColumns", 5),
                ("Constraints", 4), ("PrimaryKey", 4), ("UniqueKeys", 4), ("ForeignKeys", 4),
                ("ConstraintColumns", 5), ("Extensions", 1), ("Sequences", 3)
            };
            foreach (var (name, count) in expectedRestrictionCounts)
            {
                var metadata = metaDataCollections.Rows.Cast<DataRow>()
                    .Single(r => (string)r["CollectionName"] == name);
                Assert.Equal(count, (int)metadata["NumberOfRestrictions"]);
                Assert.Equal(count, restrictions.Rows.Cast<DataRow>().Count(r => (string)r["CollectionName"] == name));
            }
        }

        [Fact]
        public async Task ReservedWords()
        {
            using var conn = OpenConnection();
            var reservedWords = await GetSchema(conn, DbMetaDataCollectionNames.ReservedWords);
            Assert.True(reservedWords.Rows.Count > 0);
        }

        [Fact]
        public async Task ForeignKeys()
        {
            using var conn = OpenConnection();
            var dt = await GetSchema(conn, "ForeignKeys");
            Assert.NotNull(dt);
        }

        [Fact]
        public async Task ParameterMarkerFormat()
        {
            using var conn = OpenConnection();
            var dt = await GetSchema(conn, "DataSourceInformation");
            var parameterMarkerFormat = (string)dt.Rows[0]["ParameterMarkerFormat"];

            conn.ExecuteNonQuery("CREATE TEMP TABLE pmf_data (int INTEGER)");
            conn.ExecuteNonQuery("INSERT INTO pmf_data (int) VALUES (4)");
            using var command = conn.CreateCommand();
            const string parameterName = "@p_int";
            command.CommandText = "SELECT * FROM pmf_data WHERE int=" +
                                    string.Format(parameterMarkerFormat, parameterName);
            command.Parameters.Add(new OpenGaussParameter(parameterName, 4));
            using var reader = command.ExecuteReader();
            Assert.True(reader.Read());
            // This is OK, when no exceptions are occurred.
        }

        //[Test]
        public async Task Precision_and_scale()
        {
            using var conn = OpenConnection();
            conn.ExecuteNonQuery(@"CREATE TEMP TABLE data (explicit_both NUMERIC(10,2), explicit_precision NUMERIC(10), implicit_both NUMERIC, integer INTEGER, text TEXT)");
            var dataTable = await GetSchema(conn, "Columns");
            var rows = dataTable.Rows.Cast<DataRow>().ToList();

            var explicitBoth = rows.Single(r => (string)r["column_name"] == "explicit_both");
            Assert.Equal(10, explicitBoth["numeric_precision"]);
            Assert.Equal(2, explicitBoth["numeric_scale"]);

            var explicitPrecision = rows.Single(r => (string)r["column_name"] == "explicit_precision");
            Assert.Equal(10, explicitPrecision["numeric_precision"]);
            Assert.Equal(0, explicitPrecision["numeric_scale"]); // Not good

            // Consider exposing actual precision/scale even for implicit
            var implicitBoth = rows.Single(r => (string)r["column_name"] == "implicit_both");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, implicitBoth["numeric_precision"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, implicitBoth["numeric_scale"]);

            var integer = rows.Single(r => (string)r["column_name"] == "integer");
            Assert.Equal(32, integer["numeric_precision"]);
            Assert.Equal(0, integer["numeric_scale"]);

            var text = rows.Single(r => (string)r["column_name"] == "text");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, text["numeric_precision"]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, text["numeric_scale"]);


        }

        [Fact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1831")]
        public async Task No_system_tables()
        {
            using (var conn = OpenConnection())
            {
                var dataTable = await GetSchema(conn, "Tables");
                var tables = dataTable.Rows
                    .Cast<DataRow>()
                    .Select(r => (string)r["TABLE_NAME"])
                    .ToList();
                Assert.DoesNotContain("pg_type", tables);  // schema pg_catalog
                Assert.DoesNotContain("tables", tables);   // schema information_schema
            }

            using (var conn = OpenConnection())
            {
                var dataTable = await GetSchema(conn, "Views");
                var views = dataTable.Rows
                    .Cast<DataRow>()
                    .Select(r => (string)r["TABLE_NAME"])
                    .ToList();
                Assert.DoesNotContain("pg_user", views);  // schema pg_catalog
                Assert.DoesNotContain("views", views);    // schema information_schema
            }
        }

        [Fact]
        public async Task GetSchema_with_restrictions()
        {
            // We can't use temporary tables because GetSchema filters out that in WHERE clause.
            using (var conn = OpenConnection())
            {
                conn.ExecuteNonQuery("DROP TABLE IF EXISTS data");
                conn.ExecuteNonQuery("CREATE TABLE data (bar INTEGER)");

                try
                {
                    string[] restrictions = { null!, null!, "data" };
                    var dt = await GetSchema(conn, "Tables", restrictions);
                    foreach (var row in dt.Rows.OfType<DataRow>())
                    {
                        OpenGaussConnector.Tests.TestUtil.AssertValueEqual("data", row["table_name"]);
                    }
                }
                finally
                {
                    conn.ExecuteNonQuery("DROP TABLE IF EXISTS data");
                }
            }

            using (var conn = OpenConnection())
            {
                conn.ExecuteNonQuery("DROP VIEW IF EXISTS view");
                conn.ExecuteNonQuery("CREATE VIEW view AS SELECT 8 AS foo");

                try
                {
                    string[] restrictions = { null!, null!, "view" };
                    var dt = await GetSchema(conn, "Views", restrictions);
                    foreach (var row in dt.Rows.OfType<DataRow>())
                    {
                        OpenGaussConnector.Tests.TestUtil.AssertValueEqual("view", row["table_name"]);
                    }
                }
                finally
                {
                    conn.ExecuteNonQuery("DROP VIEW IF EXISTS view");
                }
            }
        }

        [Fact]
        public async Task Primary_key()
        {
            using var conn = OpenConnection();
            try
            {
                conn.ExecuteNonQuery(@"
DROP TABLE IF EXISTS primary_key_data;
CREATE TABLE primary_key_data (id INT, f1 INT);
ALTER TABLE primary_key_data ADD PRIMARY KEY (id);");
                string[] restrictions = { null!, null!, "primary_key_data" };
                var dataTable = await GetSchema(conn, "CONSTRAINTCOLUMNS", restrictions);
                var column = dataTable.Rows.Cast<DataRow>().Single();

                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("gaussdb", column["table_schema"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("primary_key_data", column["table_name"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("id", column["column_name"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("PRIMARY KEY", column["constraint_type"]);
            }
            finally
            {
                conn.ExecuteNonQuery("DROP TABLE IF EXISTS primary_key_data");
            }
        }

        [Fact]
        public async Task Primary_key_composite()
        {
            using var conn = OpenConnection();
            try
            {
                conn.ExecuteNonQuery(@"
DROP TABLE IF EXISTS data;
CREATE TABLE data (id1 INT, id2 INT, f1 INT);
ALTER TABLE data ADD PRIMARY KEY (id1, id2);");
                string[] restrictions = { null!, null!, "data" };
                var dataTable = await GetSchema(conn, "CONSTRAINTCOLUMNS", restrictions);
                var columns = dataTable.Rows.Cast<DataRow>()
                    .OrderBy(r => r["ordinal_number"]).ToList();

                Assert.True(columns.All(r => r["table_schema"].Equals("gaussdb")));
                Assert.True(columns.All(r => r["table_name"].Equals("data")));
                Assert.True(columns.All(r => r["constraint_type"].Equals("PRIMARY KEY")));

                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("id1", columns[0]["column_name"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("id2", columns[1]["column_name"]);
            }
            finally
            {
                conn.ExecuteNonQuery("DROP TABLE IF EXISTS data");
            }
        }

        [Fact]
        public async Task Constraint_collection_names_are_case_insensitive()
        {
            using var conn = OpenConnection();
            var suffix = Guid.NewGuid().ToString("N");
            var parent = "cons_parent_" + suffix;
            var child = "cons_child_" + suffix;
            try
            {
                conn.ExecuteNonQuery($@"
CREATE TABLE {parent} (
    id INT CONSTRAINT pk_{suffix}_parent PRIMARY KEY,
    code INT CONSTRAINT uq_{suffix}_parent UNIQUE
);
CREATE TABLE {child} (
    id INT PRIMARY KEY,
    parent_id INT,
    CONSTRAINT fk_{suffix}_child FOREIGN KEY (parent_id) REFERENCES {parent} (id)
)");
                var schema = (string)conn.ExecuteScalar("SELECT current_schema()")!;
                var db = conn.Database;
                var parentRestrictions = new string?[] { db, schema, parent, null! };
                var childRestrictions = new string?[] { db, schema, child, null! };

                var primaryKey = await GetSchema(conn, "PrimaryKey", parentRestrictions);
                var primaryKeyLower = await GetSchema(conn, "primarykey", parentRestrictions);
                Assert.Equal("PrimaryKey", primaryKey.TableName);
                Assert.Equal("PrimaryKey", primaryKeyLower.TableName);
                Assert.Single(primaryKey.Rows.Cast<DataRow>());
                Assert.Equal(1, primaryKeyLower.Rows.Count);

                var uniqueKeys = await GetSchema(conn, "UniqueKeys", parentRestrictions);
                var uniqueKeysLower = await GetSchema(conn, "uniqueKeys", parentRestrictions);
                Assert.Equal("UniqueKeys", uniqueKeys.TableName);
                Assert.Equal("UniqueKeys", uniqueKeysLower.TableName);
                Assert.Single(uniqueKeys.Rows.Cast<DataRow>());
                Assert.Equal(1, uniqueKeysLower.Rows.Count);

                var foreignKeys = await GetSchema(conn, "ForeignKeys", childRestrictions);
                var foreignKeysLower = await GetSchema(conn, "foreignkeys", childRestrictions);
                Assert.Equal("ForeignKeys", foreignKeys.TableName);
                Assert.Equal("ForeignKeys", foreignKeysLower.TableName);
                Assert.Single(foreignKeys.Rows.Cast<DataRow>());
                Assert.Equal(1, foreignKeysLower.Rows.Count);
            }
            finally
            {
                conn.ExecuteNonQuery($"DROP TABLE IF EXISTS {child}");
                conn.ExecuteNonQuery($"DROP TABLE IF EXISTS {parent}");
            }
        }

        [Fact]
        public async Task Unique_constraint()
        {
            using var conn = OpenConnection();
            try
            {
                conn.ExecuteNonQuery(@"
DROP TABLE IF EXISTS data;
CREATE TABLE data (f1 INT, f2 INT);
ALTER TABLE data ADD UNIQUE (f1, f2);");
                string[] restrictions = { null!, null!, "data" };
                var dataTable = await GetSchema(conn, "CONSTRAINTCOLUMNS", restrictions);
                var rows = dataTable.Rows.Cast<DataRow>().ToList();
            }
            finally
            {
                conn.ExecuteNonQuery("DROP TABLE IF EXISTS data");
            }
        }

        [Fact]
        public async Task Unique_index_composite()
        {
            using var conn = OpenConnection();
            try
            {
                conn.ExecuteNonQuery(@"
DROP TABLE IF EXISTS data;
CREATE TABLE data (f1 INT, f2 INT);
CREATE UNIQUE INDEX idx_unique ON data (f1, f2);
");
                var database = conn.ExecuteScalar("SELECT current_database()");

                string[] restrictions = { null!, null!, "data" };
                var dataTable = await GetSchema(conn, "INDEXES", restrictions);
                var index = dataTable.Rows.Cast<DataRow>().Single();

                Assert.Equal("gaussdb", index["table_schema"]);
                Assert.Equal("data", index["table_name"]);
                Assert.Equal("idx_unique", index["index_name"]);
                Assert.Equal("", index["type_desc"]);

                string[] indexColumnRestrictions = { null!, null!, "data" };
                var dataTable2 = await GetSchema(conn, "INDEXCOLUMNS", indexColumnRestrictions);
                var columns = dataTable2.Rows.Cast<DataRow>().ToList();

                Assert.True(columns.All(r => r["constraint_catalog"].Equals(database)));
                Assert.True(columns.All(r => r["constraint_schema"].Equals("gaussdb")));
                Assert.True(columns.All(r => r["constraint_name"].Equals("idx_unique")));
                Assert.True(columns.All(r => r["table_catalog"].Equals(database)));
                Assert.True(columns.All(r => r["table_schema"].Equals("gaussdb")));
                Assert.True(columns.All(r => r["table_name"].Equals("data")));
                Assert.True(columns.All(r => r["index_name"].Equals("idx_unique")));

                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("f1", columns[0]["column_name"]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual("f2", columns[1]["column_name"]);

                string[] indexColumnRestrictions3 = { (string)database!, "gaussdb", "data", "idx_unique", "f1" };
                var dataTable3 = await GetSchema(conn, "INDEXCOLUMNS", indexColumnRestrictions3);
                var columns3 = dataTable3.Rows.Cast<DataRow>().ToList();
                Assert.Single(columns3);
                Assert.Equal("f1", columns3.Single()["column_name"]);
            }
            finally
            {
                conn.ExecuteNonQuery("DROP TABLE IF EXISTS data");
            }
        }

        //[Test, IssueLink("https://github.com/opengauss/opengauss/issues/1886")]
        public async Task Column_schema_data_types()
        {
            using var conn = OpenConnection();
            try
            {
                conn.ExecuteNonQuery(@"
DROP TABLE IF EXISTS types_table;
CREATE TABLE types_table
(
  p0 integer NOT NULL,
  achar char,
  char character(3),
  vchar character varying(10),
  text text,
  bytea bytea,
  abit bit(1),
  bit bit(3),
  vbit bit varying(5),
  boolean boolean,
  smallint smallint,
  integer integer,
  bigint bigint,
  real real,
  double double precision,
  numeric numeric,
  money money,
  date date,
  timetz time with time zone,
  timestamptz timestamp with time zone,
  time time without time zone,
  timestamp timestamp without time zone,
  point point,
  box box,
  lseg lseg,
  path path,
  polygon polygon,
  circle circle,
  line line,
  inet inet,
  macaddr macaddr,
  uuid uuid,
  interval interval,
  name name,
  refcursor refcursor,
  numrange numrange,
  oidvector oidvector,
  ""bigint[]"" bigint[],
  cidr cidr,
  maccaddr8 macaddr8,
  jsonb jsonb,
  json json,
  xml xml,
  tsvector tsvector,
  tsquery tsquery,
  tid tid,
  xid xid,
  cid cid,
  CONSTRAINT types_table_pkey PRIMARY KEY(p0)
)
");
                var database = conn.ExecuteScalar("SELECT current_database()");

                string[] restrictions = { "opengauss_tests", "public", "types_table", null! };
                var columnsSchema = await GetSchema(conn, "Columns", restrictions);
                var columns = columnsSchema.Rows.Cast<DataRow>().ToList();

                var dataTypes = await GetSchema(conn, DbMetaDataCollectionNames.DataTypes);

                var nonMatching = columns.FirstOrDefault(col => !dataTypes.Rows.Cast<DataRow>().Any(row => row["TypeName"].Equals(col["data_type"])));
                if (nonMatching is not null)
                    Assert.Fail($"Could not find matching data type for column {nonMatching["column_name"]} with type {nonMatching["data_type"]}");
            }
            finally
            {
                conn.ExecuteNonQuery("DROP TABLE IF EXISTS types_table");
            }
        }

        public SchemaTests(SyncOrAsync syncOrAsync) : base(syncOrAsync) { }

        async Task<DataTable> GetSchema(OpenGaussConnection conn)
            => IsAsync ? await conn.GetSchemaAsync() : conn.GetSchema();

        async Task<DataTable> GetSchema(OpenGaussConnection conn, string collectionName)
            => IsAsync ? await conn.GetSchemaAsync(collectionName) : conn.GetSchema(collectionName);

        async Task<DataTable> GetSchema(OpenGaussConnection conn, string collectionName, string?[] restrictions)
            => IsAsync ? await conn.GetSchemaAsync(collectionName, restrictions) : conn.GetSchema(collectionName, restrictions);
    }
    public class SchemaTests_Case0 : SchemaTests
    {
        public SchemaTests_Case0() : base(SyncOrAsync.Sync) { }
    }

    public class SchemaTests_Case1 : SchemaTests
    {
        public SchemaTests_Case1() : base(SyncOrAsync.Async) { }
    }

}
