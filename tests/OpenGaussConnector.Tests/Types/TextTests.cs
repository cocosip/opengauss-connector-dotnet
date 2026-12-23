using System;
using System.Data;
using System.Text;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    /// <summary>
    /// Tests on PostgreSQL text
    /// </summary>
    /// <remarks>
    /// https://www.postgresql.org/docs/current/static/datatype-character.html
    /// </remarks>
    public abstract class TextTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Roundtrip()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4, @p5, @p6, @p7", conn);
            const string expected = "Something";
            var expectedBytes = Encoding.UTF8.GetBytes(expected);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Text);
            var p2 = new OpenGaussParameter("p2", OpenGaussDbType.Varchar);
            var p3 = new OpenGaussParameter("p3", DbType.String);
            var p4 = new OpenGaussParameter { ParameterName = "p4", Value = expected };
            var p5 = new OpenGaussParameter("p5", OpenGaussDbType.Text);
            var p6 = new OpenGaussParameter("p6", OpenGaussDbType.Text);
            var p7 = new OpenGaussParameter("p7", OpenGaussDbType.Text);
            Assert.Equal(DbType.String, p2.DbType);
            Assert.Equal(OpenGaussDbType.Text, p3.OpenGaussDbType);
            Assert.Equal(DbType.String, p3.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            cmd.Parameters.Add(p4);
            cmd.Parameters.Add(p5);
            cmd.Parameters.Add(p6);
            cmd.Parameters.Add(p7);
            p1.Value = p2.Value = p3.Value = expected;
            p5.Value = expected.ToCharArray();
            p6.Value = new ArraySegment<char>(("X" + expected).ToCharArray(), 1, expected.Length);
            p7.Value = expectedBytes;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(string), reader.GetFieldType(i));
                Assert.Equal(expected, reader.GetString(i));
                Assert.Equal(expected, reader.GetFieldValue<string>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
                Assert.Equal(expected.ToCharArray(), reader.GetFieldValue<char[]>(i));
                Assert.Equal(expectedBytes, reader.GetFieldValue<byte[]>(i));
            }
        }

        [SkippableTheory]
        [InlineData(CommandBehavior.Default)]
        [InlineData(CommandBehavior.SequentialAccess)]
        public async Task Long(CommandBehavior behavior)
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "name TEXT", out var table);
            var builder = new StringBuilder("ABCDEééé", conn.Settings.WriteBufferSize);
            builder.Append('X', conn.Settings.WriteBufferSize);
            var expected = builder.ToString();
            using (var cmd = new OpenGaussCommand($"INSERT INTO {table} (name) VALUES (@p)", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter("p", expected));
                await cmd.ExecuteNonQueryAsync();
            }

            using (var cmd = new OpenGaussCommand($"SELECT name, 'foo', name, name, name, name FROM {table}", conn))
            {
                var reader = await cmd.ExecuteReaderAsync(behavior);
                reader.Read();

                var actual = reader[0];
                Assert.Equal(expected, actual);

                if (behavior.IsSequential())
                {
                    var __ex = Assert.Throws<InvalidOperationException>(() => reader[0]);
                }

                else
                    OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader[0]);

                Assert.Equal("foo", reader.GetString(1));
                Assert.Equal(expected, reader.GetFieldValue<string>(2));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(3));
                Assert.Equal(expected, reader.GetFieldValue<string>(4));
                //Assert.That(reader.GetFieldValue<char[]>(5), Is.EqualTo(expected.ToCharArray()));
            }
        }

        [SkippableFact]
        public async Task Truncate()
        {
            const string data = "SomeText";
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p::TEXT", conn);
            var p = new OpenGaussParameter("p", data) { Size = 4 };
            cmd.Parameters.Add(p);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data.Substring(0, 4), await cmd.ExecuteScalarAsync());

            // OpenGaussParameter.Size needs to persist when value is changed
            const string data2 = "AnotherValue";
            p.Value = data2;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data2.Substring(0, 4), await cmd.ExecuteScalarAsync());

            // OpenGaussParameter.Size larger than the value size should mean the value size, as well as 0 and -1
            p.Size = data2.Length + 10;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data2, await cmd.ExecuteScalarAsync());
            p.Size = 0;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data2, await cmd.ExecuteScalarAsync());
            p.Size = -1;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data2, await cmd.ExecuteScalarAsync());

            {
                var __ex = Assert.Throws<ArgumentException>(() => p.Size = -2);
            }

        }

        //[Test, IssueLink("https://github.com/opengauss/opengauss/issues/488")]
        public async Task Null_character()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", "string with \0\0\0 null \0bytes"));
            {
                var __ex = Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
                Assert.Equal("22021", __ex.SqlState);
            }

        }

        [SkippableTheory]
        [InlineData("Varchar")]
        [InlineData("Name")]
        public async Task Aliased_postgres_types(string typename)
        {
            const string expected = "some_text";
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT '{expected}'::{typename}", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(expected, reader.GetString(0));
            Assert.Equal(expected.ToCharArray(), reader.GetFieldValue<char[]>(0));
        }


        [SkippableTheory]
        [InlineData(DbType.AnsiString)]
        [InlineData(DbType.AnsiStringFixedLength)]
        public async Task Aliased_DbTypes(DbType dbType)
        {
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("SELECT @p", conn);
            command.Parameters.Add(new OpenGaussParameter("p", dbType) { Value = "SomeString" });
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("SomeString", await command.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Fixed_length_DbTypes_bind_as_character()
        {
            using var conn = await OpenConnectionAsync();
            foreach (var dbType in new[] { DbType.StringFixedLength, DbType.AnsiStringFixedLength })
            {
                using var cmd = new OpenGaussCommand("SELECT @p, pg_typeof(@p)::text", conn);
                cmd.Parameters.Add(new OpenGaussParameter("p", dbType) { Value = "abc", Size = 5 });
                using var reader = await cmd.ExecuteReaderAsync();
                reader.Read();
                Assert.Equal("abc", reader.GetString(0));
                Assert.Equal("character", reader.GetDataTypeName(0));
                Assert.Equal("character", reader.GetString(1));
            }
        }

        [SkippableFact]
        public async Task DataTypeName_modifiers_resolve_to_the_base_handler()
        {
            using var conn = await OpenConnectionAsync();
            var cases = new (string TypeName, string Expected, object Value)[]
            {
                ("character varying(100)", "character varying", "abc"),
                ("varchar(100)", "character varying", "abc"),
                ("character(5)", "character", "ab"),
                ("char(5)", "character", "ab"),
                ("numeric(10,2)", "numeric", 12.34m),
                ("timestamp(3) with time zone", "timestamp with time zone", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero)),
                ("timestamp(3) without time zone", "timestamp without time zone", new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified)),
                ("interval(2)", "interval", TimeSpan.FromSeconds(2)),
                ("varchar(10)[]", "character varying[]", new[] { "a", "b" }),
                ("character varying(20)[]", "character varying[]", new[] { "a", "b" }),
                ("integer[]", "integer[]", new[] { 1, 2 }),
            };

            foreach (var c in cases)
            {
                using var cmd = new OpenGaussCommand("SELECT @p, pg_typeof(@p)::text", conn);
                cmd.Parameters.Add(new OpenGaussParameter("p", c.Value) { DataTypeName = c.TypeName });
                using var reader = await cmd.ExecuteReaderAsync();
                reader.Read();
                Assert.Equal(c.Expected, reader.GetDataTypeName(0));
                var serverType = reader.GetString(1);
                if (conn.CompatibilityMode == OpenGaussCompatibilityMode.B && c.Expected == "numeric")
                    Assert.Equal("number", serverType);
                else
                    Assert.Equal(c.Expected, serverType);
            }
        }

        [SkippableFact]
        public async Task Invalid_DataTypeName_throws_NotSupportedException()
        {
            using var conn = await OpenConnectionAsync();
            foreach (var typeName in new[] { "no_such_type", "integer(5)", "character varying(abc)" })
            {
                using var cmd = new OpenGaussCommand("SELECT @p", conn);
                cmd.Parameters.Add(new OpenGaussParameter("p", 1) { DataTypeName = typeName });
                {
                    var __ex = Assert.ThrowsAnyAsync<NotSupportedException>(async () => await cmd.ExecuteScalarAsync()).GetAwaiter().GetResult();
                }

            }
        }

        [SkippableFact]
        public async Task Internal_char()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = conn.CreateCommand();
            var testArr = new byte[] { (byte)'}', (byte)'"', 3 };
            var testArr2 = new char[] { '}', '"', (char)3 };

            cmd.CommandText = "Select 'a'::\"char\", (-3)::\"char\", :p1, :p2, :p3, :p4, :p5";
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.InternalChar) { Value = 'b' });
            cmd.Parameters.Add(new OpenGaussParameter("p2", OpenGaussDbType.InternalChar) { Value = (byte)66 });
            cmd.Parameters.Add(new OpenGaussParameter("p3", OpenGaussDbType.InternalChar) { Value = (byte)230 });
            cmd.Parameters.Add(new OpenGaussParameter("p4", OpenGaussDbType.InternalChar | OpenGaussDbType.Array) { Value = testArr });
            cmd.Parameters.Add(new OpenGaussParameter("p5", OpenGaussDbType.InternalChar | OpenGaussDbType.Array) { Value = testArr2 });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            var expected = new char[] { 'a', (char)(256 - 3), 'b', (char)66, (char)230 };
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], reader.GetChar(i));
            }
            var arr = (char[])reader.GetValue(5);
            var arr2 = (char[])reader.GetValue(6);
            Assert.Equal(testArr.Length, arr.Length);
            for (var i = 0; i < arr.Length; i++)
            {
                Assert.Equal((char)(char)testArr[i], arr[i]);
                Assert.Equal(testArr2[i], arr2[i]);
            }
        }

        [SkippableFact]
        public async Task Char()
        {
            var expected = 'f';
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.AddWithValue("p", expected);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(expected, reader.GetChar(0));
            Assert.Equal(expected.ToString(), reader.GetString(0));
        }

        //[Test, Description("Checks support for the citext contrib type")]
        //[IssueLink("https://github.com/opengauss/opengauss/issues/695")]
        public async Task Citext()
        {
            using var conn = await OpenConnectionAsync();
            await EnsureExtensionAsync(conn, "citext");

            var value = "Foo";
            using (var cmd = new OpenGaussCommand("SELECT @p::CITEXT", conn))
            {
                cmd.Parameters.AddWithValue("p", value);
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal(value, reader.GetString(0));
                }
            }
            using (var cmd = new OpenGaussCommand("SELECT @p1::CITEXT = @p2::CITEXT", conn))
            {
                cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Citext, "abc");
                cmd.Parameters.AddWithValue("p2", OpenGaussDbType.Citext, "ABC");
                Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
            }
        }

        [SkippableFact]
        public async Task Xml()
        {
            await using var conn = await OpenConnectionAsync();
            await IgnoreIfFeatureNotSupportedAsync(conn, "SELECT '<x>t</x>'::xml::text");

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            const string expected = "<root>foo</root>";
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Xml);
            var p2 = new OpenGaussParameter("p2", DbType.Xml);
            Assert.Equal(OpenGaussDbType.Xml, p1.OpenGaussDbType);
            Assert.Equal(DbType.Xml, p2.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            p1.Value = p2.Value = expected;
            await using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(string), reader.GetFieldType(i));
                Assert.Equal("xml", reader.GetDataTypeName(i));
                Assert.Equal(expected, reader.GetString(i));
                Assert.Equal(expected, reader.GetFieldValue<string>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
            }
        }

        public TextTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class TextTests_Case0 : TextTests
    {
        public TextTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class TextTests_Case1 : TextTests
    {
        public TextTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
