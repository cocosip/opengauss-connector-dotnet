using System;
using System.Data;
using System.Dynamic;
using System.Linq;
using OpenGaussConnector;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector.PostgresTypes;

namespace OpenGaussConnector.Tests.Types
{

    public class CompositeTests : TestBase
    {
        #region Test Types

#pragma warning disable CS8618
        record SomeComposite
        {
            public int X { get; set; }
            public string SomeText { get; set; }
        }

        class SomeCompositeContainer
        {
            public int A { get; set; }
            public SomeComposite Contained { get; set; }
        }

        struct CompositeStruct
        {
            public int X { get; set; }
            public string SomeText { get; set; }
        }
#pragma warning restore CS8618

        #endregion

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1779")]
        public void Composite()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(PostgresType),
                Pooling = false
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.comp1 AS (x int, some_text text)");
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.comp2 AS (comp comp1, comps comp1[])");
            conn.ReloadTypes();

            using var cmd = new OpenGaussCommand("SELECT ROW(ROW(8, 'foo')::comp1, ARRAY[ROW(9, 'bar')::comp1, ROW(10, 'baz')::comp1])::comp2", conn);
            using var reader = cmd.ExecuteReader();
            reader.Read();
            var comp2Type = (PostgresCompositeType)reader.GetPostgresType(0);
            Assert.Equal("comp2", comp2Type.Name);
            Assert.StartsWith("pg_temp_", comp2Type.FullName);
            Assert.EndsWith(".comp2", comp2Type.FullName);
            Assert.Equal(2, comp2Type.Fields.Count);
            var field1 = comp2Type.Fields[0];
            var field2 = comp2Type.Fields[1];
            Assert.Equal("comp", field1.Name);
            Assert.Equal("comps", field2.Name);
            var comp1Type = (PostgresCompositeType)field1.Type;
            Assert.Equal("comp1", comp1Type.Name);
            var arrType = (PostgresArrayType)field2.Type;
            Assert.Equal("comp1[]", arrType.Name);
            var elemType = arrType.Element;
            Assert.Same(comp1Type, elemType);
        }

        [SkippableFact]
        public void Composite_type_resolution_with_global_mapping()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Composite_type_resolution_with_global_mapping),  // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.composite1 AS (x int, some_text text)");
            OpenGaussConnection.GlobalTypeMapper.MapComposite<SomeComposite>("composite1");
            try
            {
                conn.ReloadTypes();

                // Resolve type by DataTypeName
                using (var cmd = new OpenGaussCommand("SELECT @p", conn))
                {
                    cmd.Parameters.Add(new OpenGaussParameter
                    {
                        ParameterName = "p",
                        DataTypeName = "composite1",
                        Value = DBNull.Value
                    });
                    using (var reader = cmd.ExecuteReader())
                    {
                        reader.Read();
                        Assert.StartsWith("pg_temp", reader.GetDataTypeName(0));
                        Assert.EndsWith(".composite1", reader.GetDataTypeName(0));
                        Assert.True(reader.IsDBNull(0));
                    }
                }

                // Resolve type by ClrType (type inference)
                conn.ReloadTypes();
                using (var cmd = new OpenGaussCommand("SELECT @p", conn))
                {
                    cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", Value = new SomeComposite { X = 8, SomeText = "foo" } });
                    using (var reader = cmd.ExecuteReader())
                    {
                        reader.Read();
                        Assert.StartsWith("pg_temp", reader.GetDataTypeName(0));
                        Assert.EndsWith(".composite1", reader.GetDataTypeName(0));
                    }
                }

                // Resolve type by OID (read)
                conn.ReloadTypes();
                using (var cmd = new OpenGaussCommand("SELECT ROW(1, 'foo')::COMPOSITE1", conn))
                using (var reader = cmd.ExecuteReader())
                {
                    reader.Read();
                    Assert.StartsWith("pg_temp", reader.GetDataTypeName(0));
                    Assert.EndsWith(".composite1", reader.GetDataTypeName(0));
                    Assert.Equal(new SomeComposite { X = 1, SomeText = "foo" }, reader.GetFieldValue<SomeComposite>(0));
                }
            }
            finally
            {
                OpenGaussConnection.GlobalTypeMapper.UnmapComposite<SomeComposite>("composite1");
            }
        }

        [SkippableFact]
        public void Composite_type_resolution_with_late_mapping()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Composite_type_resolution_with_late_mapping),  // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.composite2 AS (x int, some_text text)");
            // Resolve type by OpenGaussDbType
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<SomeComposite>("composite2");
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter
                {
                    ParameterName = "p",
                    DataTypeName = "composite2",
                    Value = DBNull.Value
                });

                using (var reader = cmd.ExecuteReader())
                {
                    reader.Read();
                    Assert.StartsWith("pg_temp", reader.GetDataTypeName(0));
                    Assert.EndsWith(".composite2", reader.GetDataTypeName(0));
                    Assert.True(reader.IsDBNull(0));
                }
            }

            // Resolve type by ClrType (type inference)
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<SomeComposite>("composite2");
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", Value = new SomeComposite { X = 8, SomeText = "foo" } });
                using (var reader = cmd.ExecuteReader())
                {
                    reader.Read();
                    Assert.StartsWith("pg_temp", reader.GetDataTypeName(0));
                    Assert.EndsWith(".composite2", reader.GetDataTypeName(0));
                }
            }

            // Resolve type by OID (read)
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<SomeComposite>("composite2");
            using (var cmd = new OpenGaussCommand("SELECT ROW(1, 'foo')::COMPOSITE2", conn))
            using (var reader = cmd.ExecuteReader())
            {
                reader.Read();
                Assert.StartsWith("pg_temp", reader.GetDataTypeName(0));
                Assert.EndsWith(".composite2", reader.GetDataTypeName(0));
            }
        }

        [SkippableFact]
        public void Late_mapping()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Late_mapping),
                Pooling = false
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.composite3 AS (x int, some_text text)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<SomeComposite>("composite3");

            var expected = new SomeComposite { X = 8, SomeText = "foo" };
            using var cmd = new OpenGaussCommand("SELECT @p1::composite3, @p2::composite3", conn);
            cmd.Parameters.Add(new OpenGaussParameter
            {
                ParameterName = "p1",
                DataTypeName = "composite3",
                Value = expected
            });
            cmd.Parameters.AddWithValue("p2", expected);
            using var reader = cmd.ExecuteReader();
            reader.Read();
            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                var actual = reader.GetFieldValue<SomeComposite>(i);
                Assert.Equal(8, actual.X);
                Assert.Equal("foo", actual.SomeText);
            }
        }

        [SkippableFact]
        public void Global_mapping()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Late_mapping),
                Pooling = false
            };
            try
            {
                using (var conn = OpenConnection(csb))
                {
                    conn.ExecuteNonQuery("DROP TYPE IF EXISTS composite4");
                    conn.ExecuteNonQuery("CREATE TYPE composite4 AS (x int, some_text text)");
                    OpenGaussConnection.GlobalTypeMapper.MapComposite<SomeComposite>("composite4");
                    conn.ReloadTypes();

                    var expected = new SomeComposite { X = 8, SomeText = "foo" };
                    using (var cmd = new OpenGaussCommand($"SELECT @p::composite4", conn))
                    {
                        cmd.Parameters.AddWithValue("p", expected);
                        using (var reader = cmd.ExecuteReader())
                        {
                            reader.Read();
                            var actual = reader.GetFieldValue<SomeComposite>(0);
                            Assert.Equal(8, actual.X);
                            Assert.Equal("foo", actual.SomeText);
                        }
                    }
                }

                // Unmap
                OpenGaussConnection.GlobalTypeMapper.UnmapComposite<SomeComposite>("composite4");

                using (var conn = OpenConnection(csb))
                {
                    {
                        var __ex = Assert.Throws<NotSupportedException>(() => conn.ExecuteScalar("SELECT '(8, \"foo\")'::composite4"));
                    }

                }
            }
            finally
            {
                using var conn = OpenConnection(csb);
                conn.ExecuteNonQuery("DROP TYPE IF EXISTS composite4");
            }
        }

        [SkippableFact]
        public void Recursive()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Recursive),
                Pooling = false
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.composite_contained AS (x int, some_text text)");
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.composite_container AS (a int, contained composite_contained)");
            conn.ReloadTypes();
            // Registration in inverse dependency order should work
            conn.TypeMapper.MapComposite<SomeCompositeContainer>("composite_container");
            conn.TypeMapper.MapComposite<SomeComposite>("composite_contained");

            var expected = new SomeCompositeContainer
            {
                A = 4,
                Contained = new SomeComposite { X = 8, SomeText = "foo" }
            };

            using var cmd = new OpenGaussCommand("SELECT @p::composite_container", conn);
            cmd.Parameters.AddWithValue("p", expected);
            using var reader = cmd.ExecuteReader();
            reader.Read();
            var actual = reader.GetFieldValue<SomeCompositeContainer>(0);
            Assert.Equal(4, actual.A);
            Assert.Equal(8, actual.Contained.X);
            Assert.Equal("foo", actual.Contained.SomeText);
        }

        [SkippableFact]
        public void Struct()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Struct),
                Pooling = false
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.composite_struct AS (x int, some_text text)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<CompositeStruct>("composite_struct");

            var expected = new CompositeStruct { X = 8, SomeText = "foo" };
            using var cmd = new OpenGaussCommand("SELECT @p::composite_struct", conn);
            cmd.Parameters.AddWithValue("p", expected);
            using var reader = cmd.ExecuteReader();
            reader.Read();
            var actual = reader.GetFieldValue<CompositeStruct>(0);
            Assert.Equal(8, actual.X);
            Assert.Equal("foo", actual.SomeText);
        }

        [SkippableFact]
        public void Array()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Array),
                Pooling = false
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.composite5 AS (x int, some_text text)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<SomeComposite>("composite5");

            var expected = new[] {
                new SomeComposite {X = 8, SomeText = "foo"},
                new SomeComposite {X = 9, SomeText = "bar"}
            };

            using var cmd = new OpenGaussCommand("SELECT @p1::composite5[], @p2::composite5[]", conn);
            cmd.Parameters.Add(new OpenGaussParameter
            {
                ParameterName = "p1",
                DataTypeName = "composite5[]",
                Value = expected
            });
            cmd.Parameters.AddWithValue("p2", expected); // Infer
            using var reader = cmd.ExecuteReader();
            reader.Read();
            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                var actual = reader.GetFieldValue<SomeComposite[]>(i);
                Assert.Equal(expected[0].X, actual[0].X);
                Assert.Equal(expected[0].SomeText, actual[0].SomeText);
                Assert.Equal(expected[1].X, actual[1].X);
                Assert.Equal(expected[1].SomeText, actual[1].SomeText);
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/859")]
        public void Name_translation()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Late_mapping),
                Pooling = false
            };
            var expected = new NameTranslationComposite { Simple = 2, TwoWords = 3, SomeClrName = 4 };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.name_translation_composite AS (simple int, two_words int, some_database_name int)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<NameTranslationComposite>();

            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", expected);
            var actual = (NameTranslationComposite)cmd.ExecuteScalar()!;
            Assert.Equal(expected.Simple, actual.Simple);
            Assert.Equal(expected.TwoWords, actual.TwoWords);
            Assert.Equal(expected.SomeClrName, actual.SomeClrName);
        }

        class NameTranslationComposite
        {
            public int Simple { get; set; }
            public int TwoWords { get; set; }
            [PgName("some_database_name")]
            public int SomeClrName { get; set; }
        }

        //[Test, IssueLink("https://github.com/opengauss/opengauss/issues/856")]
        public void Domain()
        {
            var setupSql = @"SET search_path=pg_temp;

CREATE DOMAIN us_postal_code AS TEXT
CHECK
(
    VALUE ~ '^\d{5}$'
    OR VALUE ~ '^\d{5}-\d{4}$'
);

CREATE TYPE address AS
(
    street TEXT,
    postal_code us_postal_code
)";
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Domain),
                Pooling = false
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery(setupSql);
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<Address>();

            var expected = new Address { PostalCode = "12345", Street = "Main St." };
            using var cmd = new OpenGaussCommand(@"SELECT @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", Value = expected });
            using var reader = cmd.ExecuteReader();
            reader.Read();
            var actual = reader.GetFieldValue<Address>(0);
            Assert.Equal(expected.Street, actual.Street);
            Assert.Equal(expected.PostalCode, actual.PostalCode);
        }

        public class Address
        {
            public string Street { get; set; } = default!;
            public string PostalCode { get; set; } = default!;
        }

        class TableAsCompositeType
        {
            public int Foo { get; set; }
        }

        #region Table as Composite

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/990")]
        public void Table_as_composite_not_supported_by_default()
        {
            using var conn = OpenConnection(csb => csb.Pooling = false);
            conn.ExecuteNonQuery("CREATE TEMP TABLE table_as_composite (foo int); INSERT INTO table_as_composite (foo) VALUES (8)");
            conn.ReloadTypes();
            {
                var __ex = Assert.Throws<ArgumentException>(() => conn.TypeMapper.MapComposite<TableAsCompositeType>("table_as_composite"));
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/990")]
        public void Table_as_composite()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false,
                ApplicationName = nameof(Table_as_composite),
                LoadTableComposites = true
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery(
                "CREATE TEMP TABLE table_as_composite (foo int);" +
                "INSERT INTO table_as_composite (foo) VALUES (8)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<TableAsCompositeType>("table_as_composite");
            var value = (TableAsCompositeType)conn.ExecuteScalar(@"SELECT t.*::table_as_composite FROM table_as_composite AS t")!;
            Assert.Equal(8, value.Foo);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1267")]
        public void Table_as_composite_with_delete_columns()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false,
                ApplicationName = nameof(Table_as_composite_with_delete_columns),
                LoadTableComposites = true
            };

            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery(@"
                    CREATE TEMP TABLE table_as_composite2 (foo int, bar int);
                    ALTER TABLE table_as_composite2 DROP COLUMN bar;
                    INSERT INTO table_as_composite2 (foo) VALUES (8)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<TableAsCompositeType>("table_as_composite2");
            var value = (TableAsCompositeType)conn.ExecuteScalar(@"SELECT t.*::table_as_composite2 FROM table_as_composite2 AS t")!;
            Assert.Equal(8, value.Foo);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2668")]
        public void Table_composites_not_loaded_if_not_requested()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false,
                ApplicationName = nameof(Table_composites_not_loaded_if_not_requested)
            };

            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TEMP TABLE table_as_composite3 (foo int, bar int)");
            conn.ReloadTypes();

            Assert.Throws<ArgumentException>(() => conn.TypeMapper.MapComposite<TableAsCompositeType>("table_as_composite3"));
            Assert.Null(conn.Connector!.DatabaseInfo.CompositeTypes.SingleOrDefault(c => c.Name.Contains("table_as_composite3")));
            Assert.Null(conn.Connector!.DatabaseInfo.ArrayTypes.SingleOrDefault(c => c.Name.Contains("table_as_composite3")));
        }

        #endregion Table as Composite

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1125")]
        public void Nullable_property_in_class_composite()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false,
                ApplicationName = nameof(Nullable_property_in_class_composite)
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.nullable_property_type AS (foo INT)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<ClassWithNullableProperty>("nullable_property_type");

            var expected1 = new ClassWithNullableProperty { Foo = 8 };
            var expected2 = new ClassWithNullableProperty { Foo = null };
            using var cmd = new OpenGaussCommand(@"SELECT @p1, @p2", conn);
            cmd.Parameters.AddWithValue("p1", expected1);
            cmd.Parameters.AddWithValue("p2", expected2);

            using var reader = cmd.ExecuteReader();
            reader.Read();
            Assert.Equal(8, reader.GetFieldValue<ClassWithNullableProperty>(0).Foo);
            Assert.Null(reader.GetFieldValue<ClassWithNullableProperty>(1).Foo);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1125")]
        public void Nullable_property_in_struct_composite()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false,
                ApplicationName = nameof(Nullable_property_in_struct_composite)
            };
            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("CREATE TYPE pg_temp.nullable_property_type AS (foo INT)");
            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<StructWithNullableProperty>("nullable_property_type");

            var expected1 = new StructWithNullableProperty { Foo = 8 };
            var expected2 = new StructWithNullableProperty { Foo = null };
            using var cmd = new OpenGaussCommand(@"SELECT @p1, @p2", conn);
            cmd.Parameters.AddWithValue("p1", expected1);
            cmd.Parameters.AddWithValue("p2", expected2);

            using var reader = cmd.ExecuteReader();
            reader.Read();
            Assert.Equal(8, reader.GetFieldValue<StructWithNullableProperty>(0).Foo);
            Assert.Null(reader.GetFieldValue<StructWithNullableProperty>(1).Foo);
        }

        class ClassWithNullableProperty
        {
            public int? Foo { get; set; }
        }

        struct StructWithNullableProperty
        {
            public int? Foo { get; set; }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1168")]
        public void With_schema()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(With_schema),  // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("DROP SCHEMA IF EXISTS composite_schema CASCADE; CREATE SCHEMA composite_schema");
            try
            {
                conn.ExecuteNonQuery("CREATE TYPE composite_schema.composite AS (foo int)");
                conn.ReloadTypes();
                conn.TypeMapper.MapComposite<Composite1>("composite_schema.composite");
                using var cmd = new OpenGaussCommand("SELECT @p", conn);
                cmd.Parameters.AddWithValue("p", new Composite1 { Foo = 8 });
                using var reader = cmd.ExecuteReader();
                reader.Read();
                Assert.Equal("composite_schema.composite", reader.GetDataTypeName(0));
                Assert.Equal(8, reader.GetFieldValue<Composite1>(0).Foo);
            }
            finally
            {
                if (conn.State == ConnectionState.Open)
                    conn.ExecuteNonQuery("DROP SCHEMA IF EXISTS composite_schema CASCADE");
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1168")]
        public void In_different_schemas()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(In_different_schemas),  // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = OpenConnection(csb);
            conn.ExecuteNonQuery("DROP SCHEMA IF EXISTS composite_schema1 CASCADE; CREATE SCHEMA composite_schema1");
            conn.ExecuteNonQuery("DROP SCHEMA IF EXISTS composite_schema2 CASCADE; CREATE SCHEMA composite_schema2");
            try
            {
                conn.ExecuteNonQuery("CREATE TYPE composite_schema1.composite AS (foo int)");
                conn.ExecuteNonQuery("CREATE TYPE composite_schema2.composite AS (bar int)");
                conn.ReloadTypes();
                // Attempting to map without a fully-qualified name should fail
                {
                    var __ex = Assert.Throws<ArgumentException>(() => conn.TypeMapper.MapComposite<Composite1>("composite"));
                }

                conn.TypeMapper
                    .MapComposite<Composite1>("composite_schema1.composite")
                    .MapComposite<Composite2>("composite_schema2.composite");
                using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
                cmd.Parameters.AddWithValue("p1", new Composite1 { Foo = 8 });
                cmd.Parameters.AddWithValue("p2", new Composite2 { Bar = 9 });
                using var reader = cmd.ExecuteReader();
                reader.Read();
                Assert.Equal("composite_schema1.composite", reader.GetDataTypeName(0));
                Assert.Equal(8, reader.GetFieldValue<Composite1>(0).Foo);
                Assert.Equal("composite_schema2.composite", reader.GetDataTypeName(1));
                Assert.Equal(9, reader.GetFieldValue<Composite2>(1).Bar);
            }
            finally
            {
                if (conn.State == ConnectionState.Open)
                {
                    conn.ExecuteNonQuery("DROP SCHEMA IF EXISTS composite_schema1 CASCADE");
                    conn.ExecuteNonQuery("DROP SCHEMA IF EXISTS composite_schema2 CASCADE");
                    conn.ReloadTypes();
                }
            }
        }

        class Composite1 { public int Foo { get; set; } }
        class Composite2 { public int Bar { get; set; } }
        class Composite3 { public int Bar { get; set; } }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1612")]
        public void Local_mapping_do_not_leak()
        {
            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                Pooling = false,
                ApplicationName = nameof(Local_mapping_do_not_leak)
            };
            OpenGaussConnection.GlobalTypeMapper.MapComposite<Composite2>("composite");
            try
            {
                using (var conn = OpenConnection(csb))
                {
                    conn.ExecuteNonQuery("CREATE TYPE composite AS (bar int)");
                    conn.ReloadTypes();
                    Assert.IsType<Composite2>(conn.ExecuteScalar("SELECT '(8)'::composite"));
                    conn.TypeMapper.MapComposite<Composite3>("composite");
                    Assert.IsType<Composite3>(conn.ExecuteScalar("SELECT '(8)'::composite"));
                }
                using (var conn = OpenConnection(csb))
                    Assert.IsType<Composite2>(conn.ExecuteScalar("SELECT '(8)'::composite"));
            }
            finally
            {
                OpenGaussConnection.GlobalTypeMapper.UnmapComposite<Composite2>("composite");
                using var conn = OpenConnection(csb);
                conn.ExecuteNonQuery("DROP TYPE IF EXISTS composite");
                OpenGaussConnection.ClearPool(conn);
            }
        }
    }
}
