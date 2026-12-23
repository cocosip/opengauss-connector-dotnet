using System;
using System.Data;
using System.Threading.Tasks;
using OpenGaussConnector.Internal;
using OpenGaussConnector;
using OpenGaussConnector.PostgresTypes;
using OpenGaussConnector.TypeMapping;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector.Internal.TypeHandling;
using OpenGaussConnector.Internal.TypeHandlers.NumericHandlers;
using OpenGaussConnector.BackendMessages;
using OpenGaussConnector.Internal.TypeHandlers;

namespace OpenGaussConnector.Tests
{

    public class TypeMapperTests : TestBase
    , IAsyncLifetime
    {
        [SkippableFact]
        public void Global_mapping()
        {
            var myFactory = new MyInt32TypeHandlerResolverFactory();
            OpenGaussConnection.GlobalTypeMapper.AddTypeResolverFactory(myFactory);

            using var pool = CreateTempPool(ConnectionString, out var connectionString);
            using var conn = OpenConnection(connectionString);
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            var range = new OpenGaussRange<int>(8, true, false, 0, false, true);
            var parameters = new[]
            {
                // Base
                new OpenGaussParameter("p", OpenGaussDbType.Integer) { Value = 8 },
                new OpenGaussParameter("p", DbType.Int32) { Value = 8 },
                new OpenGaussParameter { ParameterName = "p", Value = 8 },
                // Array
                new OpenGaussParameter { ParameterName = "p", Value = new[] { 8 } },
                new OpenGaussParameter("p", OpenGaussDbType.Array | OpenGaussDbType.Integer) { Value = new[] { 8 } },
                // Range
                new OpenGaussParameter { ParameterName = "p", Value = range },
                new OpenGaussParameter("p", OpenGaussDbType.Range | OpenGaussDbType.Integer) { Value = range },
            };

            for (var i = 0; i < parameters.Length; i++)
            {
                cmd.Parameters.Add(parameters[i]);
                cmd.ExecuteScalar();
                Assert.Equal(i + 1, myFactory.Reads);
                Assert.Equal(i + 1, myFactory.Writes);
                cmd.Parameters.Clear();
            }
        }

        [SkippableFact]
        public void Local_mapping()
        {
            var myFactory = new MyInt32TypeHandlerResolverFactory();
            using var _ = CreateTempPool(ConnectionString, out var connectionString);

            using (var conn = OpenConnection(connectionString))
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                conn.TypeMapper.AddTypeResolverFactory(myFactory);
                cmd.Parameters.AddWithValue("p", 8);
                cmd.ExecuteScalar();
                Assert.Equal(1, myFactory.Reads);
                Assert.Equal(1, myFactory.Writes);
            }

            // Make sure reopening (same physical connection) reverts the mapping
            using (var conn = OpenConnection(connectionString))
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.AddWithValue("p", 8);
                cmd.ExecuteScalar();
                Assert.Equal(1, myFactory.Reads);
                Assert.Equal(1, myFactory.Writes);
            }
        }

        [SkippableFact]
        public void Global_reset()
        {
            var myFactory = new MyInt32TypeHandlerResolverFactory();
            OpenGaussConnection.GlobalTypeMapper.AddTypeResolverFactory(myFactory);
            using var _ = CreateTempPool(ConnectionString, out var connectionString);

            using (OpenConnection(connectionString))
            {
            }
            // We now have a connector in the pool with our custom mapping

            OpenGaussConnection.GlobalTypeMapper.Reset();
            using (var conn = OpenConnection(connectionString))
            {
                // Should be the pooled connector from before, but it should have picked up the reset
                conn.ExecuteScalar("SELECT 1");
                Assert.Equal(0, myFactory.Reads);

                // Now create a second *physical* connection to make sure it picks up the new mapping as well
                using (var conn2 = OpenConnection(connectionString))
                {
                    conn2.ExecuteScalar("SELECT 1");
                    Assert.Equal(0, myFactory.Reads);
                }

                OpenGaussConnection.ClearPool(conn);
            }
        }

        //[Test]
        public async Task String_to_citext()
        {
            using (CreateTempPool(ConnectionString, out var connectionString))
            using (var conn = OpenConnection(connectionString))
            {
                await EnsureExtensionAsync(conn, "citext");

                conn.TypeMapper.AddTypeResolverFactory(new CitextToStringTypeHandlerResolverFactory());

                using (var cmd = new OpenGaussCommand("SELECT @p = 'hello'::citext", conn))
                {
                    cmd.Parameters.AddWithValue("p", "HeLLo");
                    Assert.True((bool)cmd.ExecuteScalar()!);
                }
            }
        }

        #region Support

        class MyInt32TypeHandlerResolverFactory : TypeHandlerResolverFactory
        {
            internal int Reads, Writes;

            public override TypeHandlerResolver Create(PhysicalConnector connector)
                => new MyInt32TypeHandlerResolver(connector, this);

            public override TypeMappingInfo? GetMappingByDataTypeName(string dataTypeName) => throw new NotSupportedException();
            public override string? GetDataTypeNameByClrType(Type clrType) => throw new NotSupportedException();
            public override string? GetDataTypeNameByValueDependentValue(object value) => throw new NotSupportedException();
        }

        class MyInt32TypeHandlerResolver : TypeHandlerResolver
        {
            readonly OpenGaussTypeHandler _handler;

            public MyInt32TypeHandlerResolver(PhysicalConnector connector, MyInt32TypeHandlerResolverFactory factory)
                => _handler = new MyInt32Handler(connector.DatabaseInfo.GetPostgresTypeByName("integer"), factory);

            public override OpenGaussTypeHandler? ResolveByClrType(Type type)
                => type == typeof(int) ? _handler : null;
            public override OpenGaussTypeHandler? ResolveByDataTypeName(string typeName)
                => typeName == "integer" ? _handler : null;

            public override TypeMappingInfo? GetMappingByDataTypeName(string dataTypeName) => throw new NotSupportedException();

        }

        class MyInt32Handler : Int32Handler
        {
            readonly MyInt32TypeHandlerResolverFactory _factory;

            public MyInt32Handler(PostgresType postgresType, MyInt32TypeHandlerResolverFactory factory)
                : base(postgresType)
                => _factory = factory;

            public override int Read(OpenGaussReadBuffer buf, int len, FieldDescription? fieldDescription = null)
            {
                _factory.Reads++;
                return base.Read(buf, len, fieldDescription);
            }

            public override void Write(int value, OpenGaussWriteBuffer buf, OpenGaussParameter? parameter)
            {
                _factory.Writes++;
                base.Write(value, buf, parameter);
            }
        }

        class CitextToStringTypeHandlerResolverFactory : TypeHandlerResolverFactory
        {
            public override TypeHandlerResolver Create(PhysicalConnector connector)
                => new CitextToStringTypeHandlerResolver(connector);

            public override TypeMappingInfo? GetMappingByDataTypeName(string dataTypeName) => throw new NotSupportedException();
            public override string? GetDataTypeNameByClrType(Type clrType) => throw new NotSupportedException();
            public override string? GetDataTypeNameByValueDependentValue(object value) => throw new NotSupportedException();

            class CitextToStringTypeHandlerResolver : TypeHandlerResolver
            {
                readonly PhysicalConnector _connector;
                readonly PostgresType _pgCitextType;

                public CitextToStringTypeHandlerResolver(PhysicalConnector connector)
                {
                    _connector = connector;
                    _pgCitextType = connector.DatabaseInfo.GetPostgresTypeByName("citext");
                }

                public override OpenGaussTypeHandler? ResolveByClrType(Type type)
                    => type == typeof(string) ? new TextHandler(_pgCitextType, _connector.TextEncoding) : null;
                public override OpenGaussTypeHandler? ResolveByDataTypeName(string typeName) => null;

                public override TypeMappingInfo? GetMappingByDataTypeName(string dataTypeName) => throw new NotSupportedException();
            }
        }

        #endregion Support

        public void TearDown() => OpenGaussConnection.GlobalTypeMapper.Reset();

        public Task InitializeAsync()
        {
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            TearDown();
            return Task.CompletedTask;
        }
    }
}
