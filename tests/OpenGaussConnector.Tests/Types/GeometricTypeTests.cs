using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    /// <summary>
    /// Tests on PostgreSQL geometric types
    /// </summary>
    /// <remarks>
    /// https://www.postgresql.org/docs/current/static/datatype-geometric.html
    /// </remarks>
    abstract public class GeometricTypeTests : MultiplexingTestBase
    {
        [SkippableFact]
        public async Task Point()
        {
            using var conn = await OpenConnectionAsync();
            var expected = new OpenGaussPoint(1.2, 3.4);
            var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Point) { Value = expected };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            Assert.Equal(OpenGaussDbType.Point, p2.OpenGaussDbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(OpenGaussPoint), reader.GetFieldType(i));
                var actual = reader.GetFieldValue<OpenGaussPoint>(i);
                AssertPointsEqual(actual, expected);
            }
        }

        [SkippableFact]
        public async Task LineSegment()
        {
            using var conn = await OpenConnectionAsync();
            var expected = new OpenGaussLSeg(1, 2, 3, 4);
            var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.LSeg) { Value = expected };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            Assert.Equal(OpenGaussDbType.LSeg, p2.OpenGaussDbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(OpenGaussLSeg), reader.GetFieldType(i));
                var actual = reader.GetFieldValue<OpenGaussLSeg>(i);
                AssertPointsEqual(actual.Start, expected.Start);
                AssertPointsEqual(actual.End, expected.End);
            }
        }

        [SkippableFact]
        public async Task Box()
        {
            using var conn = await OpenConnectionAsync();
            var expected = new OpenGaussBox(2, 4, 1, 3);
            var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Box) { Value = expected };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            Assert.Equal(OpenGaussDbType.Box, p2.OpenGaussDbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(OpenGaussBox), reader.GetFieldType(i));
                var actual = reader.GetFieldValue<OpenGaussBox>(i);
                AssertPointsEqual(actual.UpperRight, expected.UpperRight);
            }
        }

        [SkippableFact]
        public async Task Path()
        {
            using var conn = await OpenConnectionAsync();
            var expectedOpen = new OpenGaussPath(new[] { new OpenGaussPoint(1, 2), new OpenGaussPoint(3, 4) }, true);
            var expectedClosed = new OpenGaussPath(new[] { new OpenGaussPoint(1, 2), new OpenGaussPoint(3, 4) }, false);
            var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Path) { Value = expectedOpen };
            var p2 = new OpenGaussParameter("p2", OpenGaussDbType.Path) { Value = expectedClosed };
            var p3 = new OpenGaussParameter { ParameterName = "p3", Value = expectedClosed };
            Assert.Equal(OpenGaussDbType.Path, p3.OpenGaussDbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                var expected = i == 0 ? expectedOpen : expectedClosed;
                Assert.Equal(typeof(OpenGaussPath), reader.GetFieldType(i));
                var actual = reader.GetFieldValue<OpenGaussPath>(i);
                Assert.Equal(expected.Open, actual.Open);
                Assert.Equal(expected.Count, actual.Count);
                for (var j = 0; j < actual.Count; j++)
                    AssertPointsEqual(actual[j], expected[j]);
            }
        }

        [SkippableFact]
        public async Task Polygon()
        {
            using var conn = await OpenConnectionAsync();
            var expected = new OpenGaussPolygon(new OpenGaussPoint(1, 2), new OpenGaussPoint(3, 4));
            var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Polygon) { Value = expected };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            Assert.Equal(OpenGaussDbType.Polygon, p2.OpenGaussDbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(OpenGaussPolygon), reader.GetFieldType(i));
                var actual = reader.GetFieldValue<OpenGaussPolygon>(i);
                Assert.Equal(expected.Count, actual.Count);
                for (var j = 0; j < actual.Count; j++)
                    AssertPointsEqual(actual[j], expected[j]);
            }
        }

        [SkippableFact]
        public async Task Circle()
        {
            using var conn = await OpenConnectionAsync();
            var expected = new OpenGaussCircle(1, 2, 0.5);
            var cmd = new OpenGaussCommand("SELECT @p1, @p2", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Circle) { Value = expected };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = expected };
            Assert.Equal(OpenGaussDbType.Circle, p2.OpenGaussDbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            for (var i = 0; i < cmd.Parameters.Count; i++)
            {
                Assert.Equal(typeof(OpenGaussCircle), reader.GetFieldType(i));
                var actual = reader.GetFieldValue<OpenGaussCircle>(i);
                TestUtil.AssertUlpsEqual(expected.X, actual.X, 1);
                TestUtil.AssertUlpsEqual(expected.Y, actual.Y, 1);
                TestUtil.AssertUlpsEqual(expected.Radius, actual.Radius, 1);
            }
        }

        void AssertPointsEqual(OpenGaussPoint actual, OpenGaussPoint expected)
        {
            TestUtil.AssertUlpsEqual(expected.X, actual.X, 1);
            TestUtil.AssertUlpsEqual(expected.Y, actual.Y, 1);
        }

        public GeometricTypeTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class GeometricTypeTests_Case0 : GeometricTypeTests
    {
        public GeometricTypeTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class GeometricTypeTests_Case1 : GeometricTypeTests
    {
        public GeometricTypeTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
