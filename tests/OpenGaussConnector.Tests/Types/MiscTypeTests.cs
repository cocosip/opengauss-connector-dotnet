using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    /// <summary>
    /// Tests on PostgreSQL types which don't fit elsewhere
    /// </summary>
    abstract public class MiscTypeTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Base_type_resolution()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Base_type_resolution),  // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = await OpenConnectionAsync(csb);

            // Resolve type by OpenGaussDbType
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.AddWithValue("p", OpenGaussDbType.Integer, DBNull.Value);
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("integer", reader.GetDataTypeName(0));
                }
            }

            // Resolve type by DbType
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter("p", DbType.Int32) { Value = DBNull.Value });
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("integer", reader.GetDataTypeName(0));
                }
            }

            // Resolve type by ClrType (type inference)
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", Value = 8 });
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("integer", reader.GetDataTypeName(0));
                    Assert.Equal(8, reader.GetInt32(0));
                }
            }

            // Resolve type by DataTypeName
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", DataTypeName = "integer", Value = DBNull.Value });
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("integer", reader.GetDataTypeName(0));
                }
            }

            // Resolve type by OID (read)
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT 8", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                Assert.Equal("integer", reader.GetDataTypeName(0));
                Assert.Equal(8, reader.GetInt32(0));
            }
        }

        /// <summary>
        /// https://www.postgresql.org/docs/current/static/datatype-boolean.html
        /// </summary>
        [SkippableFact]
        public async Task Bool()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Boolean);
            var p2 = new OpenGaussParameter("p2", OpenGaussDbType.Boolean);
            var p3 = new OpenGaussParameter("p3", DbType.Boolean);
            var p4 = new OpenGaussParameter { ParameterName = "p4", Value = true };
            Assert.Equal(OpenGaussDbType.Boolean, p4.OpenGaussDbType);
            Assert.Equal(DbType.Boolean, p4.DbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            cmd.Parameters.Add(p4);
            p1.Value = false;
            p2.Value = p3.Value = true;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            Assert.False(reader.GetBoolean(0));

            for (var i = 1; i < cmd.Parameters.Count; i++)
            {
                Assert.True(reader.GetBoolean(i));
                Assert.True((bool)reader.GetValue(i));
                Assert.True((bool)reader.GetProviderSpecificValue(i));
                Assert.Equal(typeof(bool), reader.GetFieldType(i));
                Assert.Equal("boolean", reader.GetDataTypeName(i));
            }
        }

        /// <summary>
        /// https://www.postgresql.org/docs/current/static/datatype-uuid.html
        /// </summary>
        [SkippableFact]
        public async Task Uuid()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            var expected = new Guid("a0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11");
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Uuid);
            var p2 = new OpenGaussParameter("p2", DbType.Guid);
            var p3 = new OpenGaussParameter { ParameterName = "p3", Value = expected };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            p1.Value = p2.Value = expected;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(expected, reader.GetGuid(i));
                Assert.Equal(expected, reader.GetFieldValue<Guid>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
                Assert.Equal(typeof(Guid), reader.GetFieldType(i));
            }
        }

        [SkippableFact]
        public async Task Read_unknown()
        {
            const string expected = "some_text";
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT '{expected}'", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(expected, reader.GetString(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
            Assert.Equal(expected.ToCharArray(), reader.GetFieldValue<char[]>(0));
            Assert.Equal(typeof(string), reader.GetFieldType(0));
        }

        [SkippableFact]
        public async Task Null()
        {
            using var conn = await OpenConnectionAsync();
            using (var cmd = new OpenGaussCommand("SELECT @p1::TEXT, @p2::TEXT, @p3::TEXT", conn))
            {
                cmd.Parameters.AddWithValue("p1", DBNull.Value);
                cmd.Parameters.Add(new OpenGaussParameter<string?>("p2", null));
                cmd.Parameters.Add(new OpenGaussParameter<DBNull>("p3", DBNull.Value));
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    for (var i = 0; i < cmd.Parameters.Count; i++)
                    {
                        Assert.True(reader.IsDBNull(i));
                        Assert.Equal(typeof(string), reader.GetFieldType(i));
                    }
                }
            }

            // Setting non-generic OpenGaussParameter.Value is not allowed, only DBNull.Value
            using (var cmd = new OpenGaussCommand("SELECT @p::TEXT", conn))
            {
                cmd.Parameters.AddWithValue("p4", OpenGaussDbType.Text, null!);
                {
                    var __ex = Assert.ThrowsAsync<InvalidCastException>(async () => await cmd.ExecuteReaderAsync()).GetAwaiter().GetResult();
                }

            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/724")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1980")]
        public async Task Record()
        {
            var recordLiteral = "(1,'foo'::text)::record";
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT {recordLiteral}, ARRAY[{recordLiteral}, {recordLiteral}]", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            var record = (object[])reader[0];
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, record[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", record[1]);

            var arr = (object[][])reader[1];
            Assert.Equal(2, arr.Length);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, arr[0][0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, arr[1][0]);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/694")]
        public async Task DbType_causes_inference()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", DbType = DbType.Object, Value = 3 });
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3, await cmd.ExecuteScalarAsync());
        }

        #region Unrecognized types

        [SkippableFact]
        public async Task AllResultTypesAreUnknown()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT TRUE", conn);
            cmd.AllResultTypesAreUnknown = true;
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(typeof(string), reader.GetFieldType(0));
            Assert.Equal("t", reader.GetString(0));
        }

        [SkippableFact]
        public async Task UnknownResultTypeList()
        {
            if (IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT TRUE, 8", conn);
            cmd.UnknownResultTypeList = new[] { true, false };
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(typeof(string), reader.GetFieldType(0));
            Assert.Equal("t", reader.GetString(0));
            Assert.Equal(8, reader.GetInt32(1));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/711")]
        public async Task Known_type_as_unknown()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT 8", conn);
            cmd.AllResultTypesAreUnknown = true;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("8", await cmd.ExecuteScalarAsync());
        }

        [SkippableFact]
        public async Task Unrecognized_null()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p::TEXT", conn);
            var p = new OpenGaussParameter("p", DBNull.Value);
            cmd.Parameters.Add(p);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.True(reader.IsDBNull(0));
            Assert.Equal(typeof(string), reader.GetFieldType(0));
        }

        [SkippableFact]
        public async Task Send_unknown()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p::INT4", conn);
            var p = new OpenGaussParameter("p", "8");
            cmd.Parameters.Add(p);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(typeof(int), reader.GetFieldType(0));
            Assert.Equal(8, reader.GetInt32(0));
        }

        #endregion

        [SkippableFact]
        public async Task Int2Vector()
        {
            var expected = new short[] { 4, 5, 6 };
            using var conn = await OpenConnectionAsync();
            using var cmd = conn.CreateCommand();
            TestUtil.MinimumPgVersion(conn, "9.1.0");
            cmd.CommandText = "SELECT @p::int2vector";
            cmd.Parameters.AddWithValue("p", OpenGaussDbType.Int2Vector, expected);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(expected, reader.GetFieldValue<short[]>(0));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1138")]
        public async Task Void()
        {
            using var conn = await OpenConnectionAsync();
            Assert.Same(DBNull.Value, await conn.ExecuteScalarAsync("SELECT pg_sleep(0)"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1364")]
        public async Task Unsigned_DbTypes()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @s, @u16, @u32, @u64", conn);
            var pS = new OpenGaussParameter("s", DbType.SByte) { Value = sbyte.MinValue };
            var pU16 = new OpenGaussParameter("u16", DbType.UInt16) { Value = ushort.MaxValue };
            var pU32 = new OpenGaussParameter("u32", DbType.UInt32) { Value = uint.MaxValue };
            var pU64 = new OpenGaussParameter("u64", DbType.UInt64) { Value = ulong.MaxValue };
            cmd.Parameters.Add(pS);
            cmd.Parameters.Add(pU16);
            cmd.Parameters.Add(pU32);
            cmd.Parameters.Add(pU64);

            Assert.Equal(OpenGaussDbType.Smallint, pS.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Integer, pU16.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Bigint, pU32.OpenGaussDbType);
            Assert.Equal(OpenGaussDbType.Numeric, pU64.OpenGaussDbType);

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            Assert.Equal(sbyte.MinValue, reader.GetInt16(0));
            Assert.Equal(ushort.MaxValue, reader.GetInt32(1));
            Assert.Equal(uint.MaxValue, reader.GetInt64(2));
            Assert.Equal((decimal)ulong.MaxValue, reader.GetDecimal(3));
            Assert.Equal(ulong.MaxValue, reader.GetFieldValue<ulong>(3));
        }

        // Older tests

        [SkippableFact]
        public async Task Bug1011085()
        {
            // Money format is not set in accordance with the system locale format
            using var conn = await OpenConnectionAsync();
            using var command = new OpenGaussCommand("select :moneyvalue", conn);
            var expectedValue = 8.99m;
            command.Parameters.Add("moneyvalue", OpenGaussDbType.Money).Value = expectedValue;
            var result = (decimal?)await command.ExecuteScalarAsync();
            Assert.Equal(expectedValue, result);

            expectedValue = 100m;
            command.Parameters[0].Value = expectedValue;
            result = (decimal?)await command.ExecuteScalarAsync();
            Assert.Equal(expectedValue, result);

            expectedValue = 72.25m;
            command.Parameters[0].Value = expectedValue;
            result = (decimal?)await command.ExecuteScalarAsync();
            Assert.Equal(expectedValue, result);
        }

        [SkippableFact]
        public async Task UUIDDataType()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            var createTable = $@"
CREATE TABLE {table} (
    person_id serial PRIMARY KEY NOT NULL,
    person_uuid uuid NOT NULL
) WITH(OIDS=FALSE);";
            var command = new OpenGaussCommand(createTable, conn);
            await command.ExecuteNonQueryAsync();

            var uuidDbParam = new OpenGaussParameter(":param1", OpenGaussDbType.Uuid);
            uuidDbParam.Value = Guid.NewGuid();

            command = new OpenGaussCommand($"INSERT INTO {table} (person_uuid) VALUES (:param1);", conn);
            command.Parameters.Add(uuidDbParam);
            await command.ExecuteNonQueryAsync();

            command = new OpenGaussCommand($"SELECT person_uuid::uuid FROM {table} LIMIT 1", conn);
            var result = await command.ExecuteScalarAsync();
            Assert.Equal(typeof(Guid), result!.GetType());
        }

        [SkippableFact]
        public async Task OidVector()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "Select '1 2 3'::oidvector, :p1";
            cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Oidvector, new uint[] { 4, 5, 6 });
            using var rdr = await cmd.ExecuteReaderAsync();
            rdr.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(typeof(uint[]), rdr.GetValue(0).GetType());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(typeof(uint[]), rdr.GetValue(1).GetType());
            Assert.True(rdr.GetFieldValue<uint[]>(0).SequenceEqual(new uint[] { 1, 2, 3 }));
            Assert.True(rdr.GetFieldValue<uint[]>(1).SequenceEqual(new uint[] { 4, 5, 6 }));
        }

        public MiscTypeTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class MiscTypeTests_Case0 : MiscTypeTests
    {
        public MiscTypeTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class MiscTypeTests_Case1 : MiscTypeTests
    {
        public MiscTypeTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
