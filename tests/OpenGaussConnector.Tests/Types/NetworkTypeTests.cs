using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

#pragma warning disable 618  // For OpenGaussInet

namespace OpenGaussConnector.Tests.Types
{
    /// <summary>
    /// Tests on PostgreSQL numeric types
    /// </summary>
    /// <remarks>
    /// https://www.postgresql.org/docs/current/static/datatype-net-types.html
    /// </remarks>
    abstract public class NetworkTypeTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Inet_v4()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4, @p5, @p6", conn);
            var expectedIp = IPAddress.Parse("192.168.1.1");
            var expectedTuple = (Address: expectedIp, Subnet: 24);
            var expectedOpenGaussInet = new OpenGaussInet(expectedIp, 24);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Inet) { Value = expectedIp });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p2", Value = expectedIp });
            cmd.Parameters.Add(new OpenGaussParameter("p3", OpenGaussDbType.Inet) { Value = expectedTuple });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p4", Value = expectedTuple });
            cmd.Parameters.Add(new OpenGaussParameter("p5", OpenGaussDbType.Inet) { Value = expectedOpenGaussInet });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p6", Value = expectedOpenGaussInet });

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            // Address only, no subnet
            for (var i = 0; i < 2; i++)
            {
                // Regular type (IPAddress)
                Assert.Equal(typeof(IPAddress), reader.GetFieldType(i));
                Assert.Equal(expectedIp, reader.GetFieldValue<IPAddress>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedIp, reader[i]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedIp, reader.GetValue(i));
                Assert.Equal(typeof(IPAddress), reader.GetFieldType(i));

                // Provider-specific type (ValueTuple<IPAddress, int>)
                Assert.Equal(typeof((IPAddress, int)), reader.GetProviderSpecificFieldType(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual((expectedIp, 32), reader.GetProviderSpecificValue(i));
                Assert.Equal(new OpenGaussInet(expectedIp), reader.GetFieldValue<OpenGaussInet>(i));
            }

            // Address and subnet
            for (var i = 2; i < 6; i++)
            {
                // Regular type (IPAddress)
                Assert.Equal(typeof(IPAddress), reader.GetFieldType(i));
                Assert.Equal(expectedIp, reader.GetFieldValue<IPAddress>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedIp, reader[i]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedIp, reader.GetValue(i));
                Assert.Equal(typeof(IPAddress), reader.GetFieldType(i));

                // Provider-specific type (OpenGaussInet)
                Assert.Equal(typeof((IPAddress, int)), reader.GetProviderSpecificFieldType(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedTuple, reader.GetProviderSpecificValue(i));
                Assert.Equal(expectedOpenGaussInet, reader.GetFieldValue<OpenGaussInet>(i));
            }
        }

        [SkippableFact]
        public async Task Inet_v6()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4, @p5, @p6", conn);
            const string addr = "2001:1db8:85a3:1142:1000:8a2e:1370:7334";
            var expectedIp = IPAddress.Parse(addr);
            var expectedTuple = (Address: expectedIp, Subnet: 24);
            var expectedOpenGaussInet = new OpenGaussInet(expectedIp, 24);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Inet) { Value = expectedIp });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p2", Value = expectedIp });
            cmd.Parameters.Add(new OpenGaussParameter("p3", OpenGaussDbType.Inet) { Value = expectedTuple });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p4", Value = expectedTuple });
            cmd.Parameters.Add(new OpenGaussParameter("p5", OpenGaussDbType.Inet) { Value = expectedOpenGaussInet });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p6", Value = expectedOpenGaussInet });

            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            // Address only, no subnet
            for (var i = 0; i < 2; i++)
            {
                // Regular type (IPAddress)
                Assert.Equal(typeof(IPAddress), reader.GetFieldType(i));
                Assert.Equal(expectedIp, reader.GetFieldValue<IPAddress>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedIp, reader[i]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedIp, reader.GetValue(i));
                Assert.Equal(typeof(IPAddress), reader.GetFieldType(i));

                // Provider-specific type (ValueTuple<IPAddress, int>)
                Assert.Equal(typeof((IPAddress, int)), reader.GetProviderSpecificFieldType(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual((expectedIp, 128), reader.GetProviderSpecificValue(i));
                Assert.Equal(new OpenGaussInet(expectedIp), reader.GetFieldValue<OpenGaussInet>(i));
            }

            // Address and subnet
            for (var i = 2; i < 6; i++)
            {
                // Regular type (IPAddress)
                Assert.Equal(typeof(IPAddress), reader.GetFieldType(i));
                Assert.Equal(expectedIp, reader.GetFieldValue<IPAddress>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedIp, reader[i]);
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedIp, reader.GetValue(i));
                Assert.Equal(typeof(IPAddress), reader.GetFieldType(i));

                // Provider-specific type (OpenGaussInet)
                Assert.Equal(typeof((IPAddress, int)), reader.GetProviderSpecificFieldType(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expectedTuple, reader.GetProviderSpecificValue(i));
                Assert.Equal(expectedOpenGaussInet, reader.GetFieldValue<OpenGaussInet>(i));
            }
        }

        [SkippableFact]
        public async Task IPAddress_Any()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.Inet) { Value = IPAddress.Any });
            cmd.Parameters.Add(new OpenGaussParameter<IPAddress>("p2", OpenGaussDbType.Inet) { TypedValue = IPAddress.Any });
            cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p3", Value = IPAddress.Any });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();
            for (var i = 0; i < reader.FieldCount; i++)
                Assert.Equal(IPAddress.Any, reader.GetFieldValue<IPAddress>(i));
        }

        [SkippableFact]
        public async Task Cidr()
        {
            var expected = (Address: IPAddress.Parse("192.168.1.0"), Subnet: 24);
            //var expectedInet = new OpenGaussInet("192.168.1.0/24");
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT '192.168.1.0/24'::CIDR", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            // Regular type (IPAddress)
            Assert.Equal(typeof((IPAddress, int)), reader.GetFieldType(0));
            Assert.Equal(expected, reader.GetFieldValue<(IPAddress, int)>(0));
            Assert.Equal(new OpenGaussInet(expected.Address, expected.Subnet), reader.GetFieldValue<OpenGaussInet>(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader[0]);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(0));
        }

        [SkippableFact]
        public async Task Macaddr()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var expected = PhysicalAddress.Parse("08-00-2B-01-02-03");
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.MacAddr) { Value = expected };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(expected, reader.GetFieldValue<PhysicalAddress>(i));
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, reader.GetValue(i));
                Assert.Equal(typeof(PhysicalAddress), reader.GetFieldType(i));
            }
        }

        [SkippableFact]
        public async Task Macaddr8()
        {
            using var conn = await OpenConnectionAsync();
            if (conn.PostgreSqlVersion < new Version(10, 0))
                Skip.If(true, "macaddr8 only supported on PostgreSQL 10 and above");

            using var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var send6 = PhysicalAddress.Parse("08-00-2B-01-02-03");
            var expected6 = PhysicalAddress.Parse("08-00-2B-FF-FE-01-02-03"); // 6-byte macaddr8 gets FF and FE inserted in the middle
            var expected8 = PhysicalAddress.Parse("08-00-2B-01-02-03-04-05");
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.MacAddr8) { Value = send6 });
            cmd.Parameters.Add(new OpenGaussParameter("p2", OpenGaussDbType.MacAddr8) { Value = expected8 });
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            Assert.Equal(expected6, reader.GetFieldValue<PhysicalAddress>(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected6, reader.GetValue(0));
            Assert.Equal(typeof(PhysicalAddress), reader.GetFieldType(0));

            Assert.Equal(expected8, reader.GetFieldValue<PhysicalAddress>(1));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected8, reader.GetValue(1));
            Assert.Equal(typeof(PhysicalAddress), reader.GetFieldType(1));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/835")]
        public async Task Macaddr_multiple()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT unnest(ARRAY['08-00-2B-01-02-03'::MACADDR, '08-00-2B-01-02-04'::MACADDR])", conn);
            using var r = await cmd.ExecuteReaderAsync();
            r.Read();
            var p1 = (PhysicalAddress)r[0];
            r.Read();
            var p2 = (PhysicalAddress)r[0];
            Assert.Equal(PhysicalAddress.Parse("08-00-2B-01-02-03"), p1);
            Assert.Equal(PhysicalAddress.Parse("08-00-2B-01-02-04"), p2);
        }

        [SkippableFact]
        public async Task Macaddr_validation()
        {
            using var conn = await OpenConnectionAsync();
            if (conn.PostgreSqlVersion < new Version(10, 0))
                Skip.If(true, "macaddr8 only supported on PostgreSQL 10 and above");

            using var cmd = new OpenGaussCommand("SELECT @p1", conn);
            // 6-byte macaddr8 gets FF and FE inserted in the middle
            var send8 = PhysicalAddress.Parse("08-00-2B-01-02-03-04-05");
            cmd.Parameters.Add(new OpenGaussParameter("p1", OpenGaussDbType.MacAddr) { Value = send8 });

            var exception = Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteReaderAsync()).GetAwaiter().GetResult()!;
            Assert.StartsWith("22P03:", exception.Message);
            Assert.Contains("1", exception.Message);
        }

        public NetworkTypeTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class NetworkTypeTests_Case0 : NetworkTypeTests
    {
        public NetworkTypeTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class NetworkTypeTests_Case1 : NetworkTypeTests
    {
        public NetworkTypeTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
