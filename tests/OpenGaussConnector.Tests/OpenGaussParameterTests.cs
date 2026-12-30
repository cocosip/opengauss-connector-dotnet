
using OpenGaussConnector;
using OpenGaussConnector.Types;
using Xunit;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;

namespace OpenGaussConnector.Tests
{
    public class OpenGaussParameterTest : TestBase
    {
        [Fact]
        public void Implicit_setting_of_DbType()
        {
            var p = new OpenGaussParameter("p", DbType.Int32);
            Assert.Equal(OpenGaussDbType.Integer, p.OpenGaussDbType);

            // As long as OpenGaussDbType/DbType aren't set explicitly, infer them from Value
            p = new OpenGaussParameter("p", 8);
            Assert.Equal(OpenGaussDbType.Integer, p.OpenGaussDbType);
            Assert.Equal(DbType.Int32, p.DbType);

            p.Value = 3.0;
            Assert.Equal(OpenGaussDbType.Double, p.OpenGaussDbType);
            Assert.Equal(DbType.Double, p.DbType);

            p.OpenGaussDbType = OpenGaussDbType.Bytea;
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
            Assert.Equal(DbType.Binary, p.DbType);

            p.Value = "dont_change";
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
            Assert.Equal(DbType.Binary, p.DbType);

            p = new OpenGaussParameter("p", new int[0]);
            Assert.Equal(OpenGaussDbType.Array | OpenGaussDbType.Integer, p.OpenGaussDbType);
            Assert.Equal(DbType.Object, p.DbType);
        }

        [Fact]
        public void Fixed_length_DbTypes_map_to_char()
        {
            foreach (var dbType in new[] { DbType.StringFixedLength, DbType.AnsiStringFixedLength })
            {
                var p = new OpenGaussParameter("p", dbType);
                Assert.Equal(DbType.StringFixedLength, p.DbType);
                Assert.Equal(OpenGaussDbType.Char, p.OpenGaussDbType);
                Assert.Equal("character", p.DataTypeName);
            }
        }

        [Fact]
        public void DataTypeName_is_authoritative_and_reflected_in_type_properties()
        {
            var p = new OpenGaussParameter("p", 42) { DbType = DbType.Int32, DataTypeName = "character varying(100)" };
            Assert.Equal("character varying(100)", p.DataTypeName);
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Varchar, p.OpenGaussDbType);

            p.DbType = DbType.Int32;
            Assert.Equal("integer", p.DataTypeName);
            Assert.Equal(OpenGaussDbType.Integer, p.OpenGaussDbType);

            p.OpenGaussDbType = OpenGaussDbType.Numeric;
            p.DataTypeName = "numeric(10,2)";
            Assert.Equal(DbType.Decimal, p.DbType);
            Assert.Equal(OpenGaussDbType.Numeric, p.OpenGaussDbType);
            Assert.Equal("numeric(10,2)", p.DataTypeName);
        }

        [Fact]
        public void DataTypeName_only_overrides_value_inference()
        {
            var p = new OpenGaussParameter("p", 42) { DataTypeName = "text" };
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            Assert.Equal("text", p.DataTypeName);
        }

        [Fact]
        public void Unknown_DataTypeName_reports_object_and_unknown_metadata()
        {
            var p = new OpenGaussParameter("p", 42) { DataTypeName = "no_such_type" };
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);
            Assert.Equal("no_such_type", p.DataTypeName);
        }

        [Fact]
        public void Unsigned_CLR_values_are_inferred()
        {
            var p = new OpenGaussParameter("p", (sbyte)-1);
            Assert.Equal(DbType.Int16, p.DbType);
            Assert.Equal(OpenGaussDbType.Smallint, p.OpenGaussDbType);

            p = new OpenGaussParameter("p", (ushort)1);
            Assert.Equal(DbType.Int32, p.DbType);
            Assert.Equal(OpenGaussDbType.Integer, p.OpenGaussDbType);

            p = new OpenGaussParameter("p", 1u);
            Assert.Equal(DbType.Int64, p.DbType);
            Assert.Equal(OpenGaussDbType.Bigint, p.OpenGaussDbType);

            p = new OpenGaussParameter("p", 1ul);
            Assert.Equal(DbType.Decimal, p.DbType);
            Assert.Equal(OpenGaussDbType.Numeric, p.OpenGaussDbType);
        }

        [Fact]
        public void B_mode_types_have_public_enum_mappings()
        {
            var cases = new (OpenGaussDbType Type, string Name, DbType DbType)[]
            {
                (OpenGaussDbType.UInt1, "uint1", DbType.Byte),
                (OpenGaussDbType.UInt2, "uint2", DbType.UInt16),
                (OpenGaussDbType.UInt4, "uint4", DbType.UInt32),
                (OpenGaussDbType.UInt8, "uint8", DbType.UInt64),
                (OpenGaussDbType.Year, "year", DbType.UInt32),
                (OpenGaussDbType.Varbinary, "varbinary", DbType.Binary),
                (OpenGaussDbType.Binary, "binary", DbType.Binary),
                (OpenGaussDbType.TinyBlob, "tinyblob", DbType.Binary),
                (OpenGaussDbType.MediumBlob, "mediumblob", DbType.Binary),
                (OpenGaussDbType.LongBlob, "longblob", DbType.Binary),
            };

            foreach (var c in cases)
            {
                var p = new OpenGaussParameter("p", c.Type);
                Assert.Equal(c.Name, p.DataTypeName);
                Assert.Equal(c.DbType, p.DbType);
                Assert.Equal(c.Type, p.OpenGaussDbType);
            }
        }

        [Fact]
        public void DataTypeName()
        {
            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var p1 = new OpenGaussParameter { ParameterName = "p", Value = 8, DataTypeName = "integer" };
            cmd.Parameters.Add(p1);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, cmd.ExecuteScalar());
            // Purposefully try to send int as string, which should fail. This makes sure
            // the above doesn't work simply because of type inference from the CLR type.
            p1.DataTypeName = "text";
            {
                var __ex = Assert.Throws<InvalidCastException>(() => cmd.ExecuteScalar());
            }


            cmd.Parameters.Clear();

            var p2 = new OpenGaussParameter<int> { ParameterName = "p", TypedValue = 8, DataTypeName = "integer" };
            cmd.Parameters.Add(p2);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(8, cmd.ExecuteScalar());
            // Purposefully try to send int as string, which should fail. This makes sure
            // the above doesn't work simply because of type inference from the CLR type.
            p2.DataTypeName = "text";
            {
                var __ex = Assert.Throws<InvalidCastException>(() => cmd.ExecuteScalar());
            }

        }

        [Fact]
        public void Positional_parameter_is_positional()
        {
            var p = new OpenGaussParameter(OpenGaussParameter.PositionalName, 1);
            Assert.True(p.IsPositional);

            var p2 = new OpenGaussParameter(null, 1);
            Assert.True(p2.IsPositional);
        }

        [Fact]
        public void Infer_data_type_name_from_OpenGaussDbType()
        {
            var p = new OpenGaussParameter("par_field1", OpenGaussDbType.Varchar, 50);
            Assert.Equal("character varying", p.DataTypeName);
        }

        [Fact]
        public void Infer_data_type_name_from_DbType()
        {
            var p = new OpenGaussParameter("par_field1", DbType.String, 50);
            Assert.Equal("text", p.DataTypeName);
        }

        [Fact]
        public void Infer_data_type_name_from_OpenGaussDbType_for_array()
        {
            var p = new OpenGaussParameter("int_array", OpenGaussDbType.Array | OpenGaussDbType.Integer);
            Assert.Equal("integer[]", p.DataTypeName);
        }

        [Fact]
        public void Infer_data_type_name_from_OpenGaussDbType_for_built_in_range()
        {
            var p = new OpenGaussParameter("numeric_range", OpenGaussDbType.Range | OpenGaussDbType.Numeric);
            Assert.Equal("numrange", p.DataTypeName);
        }

        [Fact]
        public void Cannot_infer_data_type_name_from_OpenGaussDbType_for_unknown_range()
        {
            var p = new OpenGaussParameter("text_range", OpenGaussDbType.Range | OpenGaussDbType.Text);
            Assert.Null(p.DataTypeName);
        }

        [Fact]
        public void Infer_data_type_name_from_ClrType()
        {
            var p = new OpenGaussParameter("p1", new Dictionary<string, string>());
            Assert.Equal("hstore", p.DataTypeName);
        }

        [Fact]
        public void Setting_DbType_sets_OpenGaussDbType()
        {
            var p = new OpenGaussParameter();
            p.DbType = DbType.Binary;
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
        }

        [Fact]
        public void Setting_OpenGaussDbType_sets_DbType()
        {
            var p = new OpenGaussParameter();
            p.OpenGaussDbType = OpenGaussDbType.Bytea;
            Assert.Equal(DbType.Binary, p.DbType);
        }

        [Fact]
        public void Setting_value_does_not_change_DbType()
        {
            var p = new OpenGaussParameter { DbType = DbType.String, OpenGaussDbType = OpenGaussDbType.Bytea };
            p.Value = 8;
            Assert.Equal(DbType.Binary, p.DbType);
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
        }

        // Older tests

        #region Constructors

        [Fact]
        public void Constructor1()
        {
            var p = new OpenGaussParameter();
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(ParameterDirection.Input, p.Direction);
            Assert.False(p.IsNullable);
            Assert.Equal(string.Empty, p.ParameterName);
            Assert.Equal(0, p.Precision);
            Assert.Equal(0, p.Scale);
            Assert.Equal(0, p.Size);
            Assert.Equal(string.Empty, p.SourceColumn);
            Assert.Equal(DataRowVersion.Current, p.SourceVersion);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);
            Assert.Null(p.Value);
        }

        [Fact]
        public void Constructor2_Value_DateTime()
        {
            var value = new DateTime(2004, 8, 24);

            var p = new OpenGaussParameter("address", value);
            Assert.Equal(DbType.DateTime2, p.DbType);
            Assert.Equal(ParameterDirection.Input, p.Direction);
            Assert.False(p.IsNullable);
            Assert.Equal("address", p.ParameterName);
            Assert.Equal(0, p.Precision);
            Assert.Equal(0, p.Scale);
            //Assert.AreEqual (0, p.Size, "B:Size");
            Assert.Equal(string.Empty, p.SourceColumn);
            Assert.Equal(DataRowVersion.Current, p.SourceVersion);
            Assert.Equal(OpenGaussDbType.Timestamp, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
        }

        [Fact]
        public void Constructor2_Value_DBNull()
        {
            var p = new OpenGaussParameter("address", DBNull.Value);
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(ParameterDirection.Input, p.Direction);
            Assert.False(p.IsNullable);
            Assert.Equal("address", p.ParameterName);
            Assert.Equal(0, p.Precision);
            Assert.Equal(0, p.Scale);
            Assert.Equal(0, p.Size);
            Assert.Equal(string.Empty, p.SourceColumn);
            Assert.Equal(DataRowVersion.Current, p.SourceVersion);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, p.Value);
        }

        [Fact]
        public void Constructor2_Value_null()
        {
            var p = new OpenGaussParameter("address", null);
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(ParameterDirection.Input, p.Direction);
            Assert.False(p.IsNullable);
            Assert.Equal("address", p.ParameterName);
            Assert.Equal(0, p.Precision);
            Assert.Equal(0, p.Scale);
            Assert.Equal(0, p.Size);
            Assert.Equal(string.Empty, p.SourceColumn);
            Assert.Equal(DataRowVersion.Current, p.SourceVersion);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);
            Assert.Null(p.Value);
        }

        [Fact]
        //.ctor (String, OpenGaussDbType, Int32, String, ParameterDirection, bool, byte, byte, DataRowVersion, object)
        public void Constructor7()
        {
            var p1 = new OpenGaussParameter("p1Name", OpenGaussDbType.Varchar, 20,
                "srcCol", ParameterDirection.InputOutput, false, 0, 0,
                DataRowVersion.Original, "foo");
            Assert.Equal(DbType.String, p1.DbType);
            Assert.Equal(ParameterDirection.InputOutput, p1.Direction);
            Assert.False(p1.IsNullable);
            //Assert.AreEqual (999, p1.LocaleId, "#");
            Assert.Equal("p1Name", p1.ParameterName);
            Assert.Equal(0, p1.Precision);
            Assert.Equal(0, p1.Scale);
            Assert.Equal(20, p1.Size);
            Assert.Equal("srcCol", p1.SourceColumn);
            Assert.False(p1.SourceColumnNullMapping);
            Assert.Equal(DataRowVersion.Original, p1.SourceVersion);
            Assert.Equal(OpenGaussDbType.Varchar, p1.OpenGaussDbType);
            //Assert.AreEqual (3210, p1.OpenGaussValue, "#");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", p1.Value);
            //Assert.AreEqual ("database", p1.XmlSchemaCollectionDatabase, "XmlSchemaCollectionDatabase");
            //Assert.AreEqual ("name", p1.XmlSchemaCollectionName, "XmlSchemaCollectionName");
            //Assert.AreEqual ("schema", p1.XmlSchemaCollectionOwningSchema, "XmlSchemaCollectionOwningSchema");
        }

        [Fact]
        public void Clone()
        {
            var expected = new OpenGaussParameter
            {
                Value = 42,
                ParameterName = "TheAnswer",

                DbType = DbType.Int32,
                OpenGaussDbType = OpenGaussDbType.Integer,
                DataTypeName = "integer",

                Direction = ParameterDirection.InputOutput,
                IsNullable = true,
                Precision = 1,
                Scale = 2,
                Size = 4,

                SourceVersion = DataRowVersion.Proposed,
                SourceColumn = "source",
                SourceColumnNullMapping = true,
            };
            var actual = expected.Clone();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected.Value, actual.Value);
            Assert.Equal(expected.ParameterName, actual.ParameterName);

            Assert.Equal(expected.DbType, actual.DbType);
            Assert.Equal(expected.OpenGaussDbType, actual.OpenGaussDbType);
            Assert.Equal(expected.DataTypeName, actual.DataTypeName);

            Assert.Equal(expected.Direction, actual.Direction);
            Assert.Equal(expected.IsNullable, actual.IsNullable);
            Assert.Equal(expected.Precision, actual.Precision);
            Assert.Equal(expected.Scale, actual.Scale);
            Assert.Equal(expected.Size, actual.Size);

            Assert.Equal(expected.SourceVersion, actual.SourceVersion);
            Assert.Equal(expected.SourceColumn, actual.SourceColumn);
            Assert.Equal(expected.SourceColumnNullMapping, actual.SourceColumnNullMapping);
        }

        [Fact]
        public void Clone_generic()
        {
            var expected = new OpenGaussParameter<int>
            {
                TypedValue = 42,
                ParameterName = "TheAnswer",

                DbType = DbType.Int32,
                OpenGaussDbType = OpenGaussDbType.Integer,
                DataTypeName = "integer",

                Direction = ParameterDirection.InputOutput,
                IsNullable = true,
                Precision = 1,
                Scale = 2,
                Size = 4,

                SourceVersion = DataRowVersion.Proposed,
                SourceColumn = "source",
                SourceColumnNullMapping = true,
            };
            var actual = (OpenGaussParameter<int>)expected.Clone();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected.Value, actual.Value);
            Assert.Equal(expected.TypedValue, actual.TypedValue);
            Assert.Equal(expected.ParameterName, actual.ParameterName);

            Assert.Equal(expected.DbType, actual.DbType);
            Assert.Equal(expected.OpenGaussDbType, actual.OpenGaussDbType);
            Assert.Equal(expected.DataTypeName, actual.DataTypeName);

            Assert.Equal(expected.Direction, actual.Direction);
            Assert.Equal(expected.IsNullable, actual.IsNullable);
            Assert.Equal(expected.Precision, actual.Precision);
            Assert.Equal(expected.Scale, actual.Scale);
            Assert.Equal(expected.Size, actual.Size);

            Assert.Equal(expected.SourceVersion, actual.SourceVersion);
            Assert.Equal(expected.SourceColumn, actual.SourceColumn);
            Assert.Equal(expected.SourceColumnNullMapping, actual.SourceColumnNullMapping);
        }

        #endregion

        [Fact(Skip = "Ignored")]
        public void InferType_invalid_throws()
        {
            var notsupported = new object[]
            {
                new OpenGaussParameter()
            };

            var param = new OpenGaussParameter();

            for (var i = 0; i < notsupported.Length; i++)
            {
                try
                {
                    param.Value = notsupported[i];
                    Assert.Fail("#A1:" + i);
                }
                catch (FormatException)
                {
                    // appears to be bug in .NET 1.1 while
                    // constructing exception message
                }
                catch (ArgumentException ex)
                {
                    // The parameter data type of ... is invalid
                    Assert.Equal(typeof(ArgumentException), ex.GetType());
                    Assert.Null(ex.InnerException);
                    Assert.NotNull(ex.Message);
                    Assert.Null(ex.ParamName);
                }
            }
        }

        [Fact] // bug #320196
        public void Parameter_null()
        {
            var param = new OpenGaussParameter("param", OpenGaussDbType.Numeric);
            Assert.Equal(0, param.Scale);
            param.Value = DBNull.Value;
            Assert.Equal(0, param.Scale);

            param = new OpenGaussParameter("param", OpenGaussDbType.Integer);
            Assert.Equal(0, param.Scale);
            param.Value = DBNull.Value;
            Assert.Equal(0, param.Scale);
        }

        [Fact(Skip = "Ignored")]
        public void Parameter_type()
        {
            OpenGaussParameter p;

            // If Type is not set, then type is inferred from the value
            // assigned. The Type should be inferred everytime Value is assigned
            // If value is null or DBNull, then the current Type should be reset to Text.
            p = new OpenGaussParameter();
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            p.Value = DBNull.Value;
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            p.Value = 1;
            Assert.Equal(DbType.Int32, p.DbType);
            Assert.Equal(OpenGaussDbType.Integer, p.OpenGaussDbType);
            p.Value = DBNull.Value;
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            p.Value = new byte[] { 0x0a };
            Assert.Equal(DbType.Binary, p.DbType);
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
            p.Value = null;
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            p.Value = DateTime.Now;
            Assert.Equal(DbType.DateTime, p.DbType);
            Assert.Equal(OpenGaussDbType.Timestamp, p.OpenGaussDbType);
            p.Value = null;
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);

            // If DbType is set, then the OpenGaussDbType should not be
            // inferred from the value assigned.
            p = new OpenGaussParameter();
            p.DbType = DbType.DateTime;
            Assert.Equal(OpenGaussDbType.Timestamp, p.OpenGaussDbType);
            p.Value = 1;
            Assert.Equal(OpenGaussDbType.Timestamp, p.OpenGaussDbType);
            p.Value = null;
            Assert.Equal(OpenGaussDbType.Timestamp, p.OpenGaussDbType);
            p.Value = DBNull.Value;
            Assert.Equal(OpenGaussDbType.Timestamp, p.OpenGaussDbType);

            // If OpenGaussDbType is set, then the DbType should not be
            // inferred from the value assigned.
            p = new OpenGaussParameter();
            p.OpenGaussDbType = OpenGaussDbType.Bytea;
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
            p.Value = 1;
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
            p.Value = null;
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
            p.Value = DBNull.Value;
            Assert.Equal(OpenGaussDbType.Bytea, p.OpenGaussDbType);
        }

        [Fact(Skip = "Ignored")]
        public void ParameterName()
        {
            var p = new OpenGaussParameter();
            p.ParameterName = "name";
            Assert.Equal("name", p.ParameterName);
            Assert.Equal(string.Empty, p.SourceColumn);

            p.ParameterName = null;
            Assert.Equal(string.Empty, p.ParameterName);
            Assert.Equal(string.Empty, p.SourceColumn);

            p.ParameterName = " ";
            Assert.Equal(" ", p.ParameterName);
            Assert.Equal(string.Empty, p.SourceColumn);

            p.ParameterName = " name ";
            Assert.Equal(" name ", p.ParameterName);
            Assert.Equal(string.Empty, p.SourceColumn);

            p.ParameterName = string.Empty;
            Assert.Equal(string.Empty, p.ParameterName);
            Assert.Equal(string.Empty, p.SourceColumn);
        }

        [Fact]
        public void ResetDbType()
        {
            OpenGaussParameter p;

            //Parameter with an assigned value but no DbType specified
            p = new OpenGaussParameter("foo", 42);
            p.ResetDbType();
            Assert.Equal(DbType.Int32, p.DbType);
            Assert.Equal(OpenGaussDbType.Integer, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(42, p.Value);

            p.DbType = DbType.DateTime; //assigning a DbType
            Assert.Equal(DbType.DateTime, p.DbType);
            Assert.Equal(OpenGaussDbType.TimestampTz, p.OpenGaussDbType);
            p.ResetDbType();
            Assert.Equal(DbType.Int32, p.DbType);
            Assert.Equal(OpenGaussDbType.Integer, p.OpenGaussDbType);

            //Parameter with an assigned OpenGaussDbType but no specified value
            p = new OpenGaussParameter("foo", OpenGaussDbType.Integer);
            p.ResetDbType();
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);

            p.OpenGaussDbType = OpenGaussDbType.TimestampTz; //assigning a OpenGaussDbType
            Assert.Equal(DbType.DateTime, p.DbType);
            Assert.Equal(OpenGaussDbType.TimestampTz, p.OpenGaussDbType);
            p.ResetDbType();
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);

            p = new OpenGaussParameter();
            p.Value = DateTime.MaxValue;
            Assert.Equal(DbType.DateTime2, p.DbType);
            Assert.Equal(OpenGaussDbType.Timestamp, p.OpenGaussDbType);
            p.Value = null;
            p.ResetDbType();
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);

            p = new OpenGaussParameter("foo", OpenGaussDbType.Varchar);
            p.Value = DateTime.MaxValue;
            p.ResetDbType();
            Assert.Equal(DbType.DateTime2, p.DbType);
            Assert.Equal(OpenGaussDbType.Timestamp, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DateTime.MaxValue, p.Value);

            p = new OpenGaussParameter("foo", OpenGaussDbType.Varchar);
            p.Value = DBNull.Value;
            p.ResetDbType();
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(DBNull.Value, p.Value);

            p = new OpenGaussParameter("foo", OpenGaussDbType.Varchar);
            p.Value = null;
            p.ResetDbType();
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);
            Assert.Null(p.Value);
        }

        [Fact]
        public void ParameterName_retains_prefix()
    => Assert.Equal("@p", new OpenGaussParameter("@p", DbType.String).ParameterName);

        [Fact(Skip = "Ignored")]
        public void SourceColumn()
        {
            var p = new OpenGaussParameter();
            p.SourceColumn = "name";
            Assert.Equal(string.Empty, p.ParameterName);
            Assert.Equal("name", p.SourceColumn);

            p.SourceColumn = null;
            Assert.Equal(string.Empty, p.ParameterName);
            Assert.Equal(string.Empty, p.SourceColumn);

            p.SourceColumn = " ";
            Assert.Equal(string.Empty, p.ParameterName);
            Assert.Equal(" ", p.SourceColumn);

            p.SourceColumn = " name ";
            Assert.Equal(string.Empty, p.ParameterName);
            Assert.Equal(" name ", p.SourceColumn);

            p.SourceColumn = string.Empty;
            Assert.Equal(string.Empty, p.ParameterName);
            Assert.Equal(string.Empty, p.SourceColumn);
        }

        [Fact]
        public void Bug1011100_OpenGaussDbType()
        {
            var p = new OpenGaussParameter();
            p.Value = DBNull.Value;
            Assert.Equal(DbType.Object, p.DbType);
            Assert.Equal(OpenGaussDbType.Unknown, p.OpenGaussDbType);

            // Now change parameter value.
            // Note that as we didn't explicitly specified a dbtype, the dbtype property should change when
            // the value changes...

            p.Value = 8;

            Assert.Equal(DbType.Int32, p.DbType);
            Assert.Equal(OpenGaussDbType.Integer, p.OpenGaussDbType);

            //Assert.AreEqual(3510, p.Value, "#A:Value");
            //p.OpenGaussDbType = OpenGaussDbType.Varchar;
            //Assert.AreEqual(DbType.String, p.DbType, "#B:DbType");
            //Assert.AreEqual(OpenGaussDbType.Varchar, p.OpenGaussDbType, "#B:OpenGaussDbType");
            //Assert.AreEqual(3510, p.Value, "#B:Value");
        }

        [Fact]
        public void OpenGaussParameter_Clone()
        {
            var param = new OpenGaussParameter();

            param.Value = 5;
            param.Precision = 1;
            param.Scale = 1;
            param.Size = 1;
            param.Direction = ParameterDirection.Input;
            param.IsNullable = true;
            param.ParameterName = "parameterName";
            param.SourceColumn = "source_column";
            param.SourceVersion = DataRowVersion.Current;
            param.OpenGaussValue = 5;
            param.SourceColumnNullMapping = false;

            var newParam = param.Clone();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(param.Value, newParam.Value);
            Assert.Equal(param.Precision, newParam.Precision);
            Assert.Equal(param.Scale, newParam.Scale);
            Assert.Equal(param.Size, newParam.Size);
            Assert.Equal(param.Direction, newParam.Direction);
            Assert.Equal(param.IsNullable, newParam.IsNullable);
            Assert.Equal(param.ParameterName, newParam.ParameterName);
            Assert.Equal(param.TrimmedName, newParam.TrimmedName);
            Assert.Equal(param.SourceColumn, newParam.SourceColumn);
            Assert.Equal(param.SourceVersion, newParam.SourceVersion);
            Assert.Equal(param.OpenGaussValue, newParam.OpenGaussValue);
            Assert.Equal(param.SourceColumnNullMapping, newParam.SourceColumnNullMapping);
            Assert.Equal(param.OpenGaussValue, newParam.OpenGaussValue);

        }

        [Fact]
        public void Precision_via_interface()
        {
            var parameter = new OpenGaussParameter();
            var paramIface = (IDbDataParameter)parameter;

            paramIface.Precision = 42;

            Assert.Equal((byte)42, paramIface.Precision);
        }

        [Fact]
        public void Precision_via_base_class()
        {
            var parameter = new OpenGaussParameter();
            var paramBase = (DbParameter)parameter;

            paramBase.Precision = 42;

            Assert.Equal((byte)42, paramBase.Precision);
        }

        [Fact]
        public void Scale_via_interface()
        {
            var parameter = new OpenGaussParameter();
            var paramIface = (IDbDataParameter)parameter;

            paramIface.Scale = 42;

            Assert.Equal((byte)42, paramIface.Scale);
        }

        [Fact]
        public void Scale_via_base_class()
        {
            var parameter = new OpenGaussParameter();
            var paramBase = (DbParameter)parameter;

            paramBase.Scale = 42;

            Assert.Equal((byte)42, paramBase.Scale);
        }

        [Fact]
        public void Null_value_throws()
        {
            using var connection = OpenConnection();
            using var command = new OpenGaussCommand("SELECT @p", connection)
            {
                Parameters = { new OpenGaussParameter("p", null) }
            };

            {
                var __ex = Assert.Throws<InvalidOperationException>(() => command.ExecuteReader());
            }

        }

        [Fact]
        public void Null_value_with_nullable_type()
        {
            using var connection = OpenConnection();
            using var command = new OpenGaussCommand("SELECT @p", connection)
            {
                Parameters = { new OpenGaussParameter<int?>("p", null) }
            };
            using var reader = command.ExecuteReader();

            Assert.True(reader.Read());
            Assert.Null(reader.GetFieldValue<int?>(0));
        }

#if NET6_0_OR_GREATER
        [Fact]
        public void TimeOnly_parameter_has_canonical_type_and_roundtrips()
        {
            var parameter = new OpenGaussParameter("p", new TimeOnly(12, 34, 56));
            Assert.Equal("time without time zone", parameter.DataTypeName);
            Assert.Equal(OpenGaussDbType.Time, parameter.OpenGaussDbType);
            Assert.Equal(DbType.Time, parameter.DbType);

            using var conn = OpenConnection();
            using var command = new OpenGaussCommand("SELECT @p", conn);
            command.Parameters.Add(new OpenGaussParameter("p", new TimeOnly(12, 34, 56)));
            Assert.Equal(new TimeSpan(12, 34, 56), command.ExecuteScalar());
        }
#endif

#if NeedsPorting
                [Fact]
        [Category ("NotWorking")]
        public void InferType_Char()
        {
            Char value = 'X';

            String string_value = "X";

            OpenGaussParameter p = new OpenGaussParameter ();
            p.Value = value;
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            Assert.Equal(DbType.String, p.DbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ();
            p.Value = value;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ();
            p.Value = value;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(DbType.String, p.DbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ("name", value);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ("name", 5);
            p.Value = value;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ("name", OpenGaussDbType.Text);
            p.Value = value;
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
        }

                [Fact]
        [Category ("NotWorking")]
        public void InferType_CharArray()
        {
            Char[] value = new Char[] { 'A', 'X' };

            String string_value = "AX";

            OpenGaussParameter p = new OpenGaussParameter ();
            p.Value = value;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            Assert.Equal(DbType.String, p.DbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ();
            p.Value = value;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ();
            p.Value = value;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(DbType.String, p.DbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ("name", value);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ("name", 5);
            p.Value = value;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
            Assert.Equal(DbType.String, p.DbType);
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(string_value, p.Value);

            p = new OpenGaussParameter ("name", OpenGaussDbType.Text);
            p.Value = value;
            Assert.Equal(OpenGaussDbType.Text, p.OpenGaussDbType);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, p.Value);
        }

                [Fact]
        public void InferType_Object()
        {
            Object value = new Object();

            OpenGaussParameter param = new OpenGaussParameter();
            param.Value = value;
            Assert.Equal(OpenGaussDbType.Variant, param.OpenGaussDbType);
            Assert.Equal(DbType.Object, param.DbType);
        }

                [Fact]
        public void LocaleId ()
        {
            OpenGaussParameter parameter = new OpenGaussParameter ();
            Assert.Equal(0, parameter.LocaleId);
            parameter.LocaleId = 15;
            Assert.Equal(15, parameter.LocaleId);
        }
#endif
    }
}
