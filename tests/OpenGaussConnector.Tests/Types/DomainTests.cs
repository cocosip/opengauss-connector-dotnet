using System;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class DomainTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Domain_resolution()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Domain_resolution),  // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = await OpenConnectionAsync(csb);
            await using var _ = await GetTempTypeName(conn, out var type);
            await conn.ExecuteNonQueryAsync($"CREATE DOMAIN {type} AS text");

            // Resolve type by DataTypeName
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", DataTypeName = type, Value = DBNull.Value });
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("text", reader.GetDataTypeName(0));
                }
            }

            // When sending back domain types, PG sends back the type OID of their base type. So we never need to resolve domains from
            // a type OID.
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand($"SELECT 'foo'::{type}", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                Assert.Equal("text", reader.GetDataTypeName(0));
                Assert.Equal("foo", reader.GetString(0));
            }
        }

        [SkippableFact]
        public async Task Domain()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTypeName(conn, out var type);
            await conn.ExecuteNonQueryAsync($"CREATE DOMAIN {type} AS text");
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", await conn.ExecuteScalarAsync($"SELECT 'foo'::{type}"));
        }

        [SkippableFact]
        public async Task Domain_in_composite()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            using var conn = await OpenConnectionAsync();
            await using var t1 = await GetTempTypeName(conn, out var domainType);
            await using var t2 = await GetTempTypeName(conn, out var compositeType);
            await conn.ExecuteNonQueryAsync($@"
CREATE DOMAIN {domainType} AS text;
CREATE TYPE {compositeType} AS (value {domainType});");

            conn.ReloadTypes();
            conn.TypeMapper.MapComposite<SomeComposite>(compositeType);

            var result = (SomeComposite)(await conn.ExecuteScalarAsync($"SELECT ROW('foo')::{compositeType}"))!;
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("foo", result.Value);
        }

        class SomeComposite
        {
            public string? Value { get; set; }
        }

        public DomainTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class DomainTests_Case0 : DomainTests
    {
        public DomainTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class DomainTests_Case1 : DomainTests
    {
        public DomainTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
