using NUnit.Framework;
using OpenGaussConnector;
using OpenGaussConnector.Types;

namespace OpenGaussConnector.Tests
{
    public class VectorTests : TestBase
    {
        [Test]
        public void Reads_vector_types()
        {
            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand(
                "SELECT '[1.5,2.5,3.5]'::vector, '[1,2,3]'::halfvec, '{1:1.5,3:2.5}/5'::sparsevec", conn);
            using var reader = cmd.ExecuteReader();

            Assert.That(reader.Read(), Is.True);
            Assert.That(reader.GetFieldValue<float[]>(0), Is.EqualTo(new[] { 1.5f, 2.5f, 3.5f }));
            Assert.That(reader.GetFieldValue<float[]>(1), Is.EqualTo(new[] { 1f, 2f, 3f }));
            var sparse = reader.GetFieldValue<OpenGaussSparseVector>(2);
            Assert.That(sparse.Dimensions, Is.EqualTo(5));
            Assert.That(sparse.Indices, Is.EqualTo(new[] { 1, 3 }));
            Assert.That(sparse.Values, Is.EqualTo(new[] { 1.5f, 2.5f }));
            Assert.That(reader.GetValue(0), Is.InstanceOf<float[]>());
        }

        [Test]
        public void Writes_vector_parameters()
        {
            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand("SELECT @v::vector, @hv::halfvec, @sv::sparsevec", conn);
            cmd.Parameters.Add(new OpenGaussParameter("v", new[] { 1f, 2.5f })
            {
                OpenGaussDbType = OpenGaussDbType.Vector
            });
            cmd.Parameters.Add(new OpenGaussParameter("hv", new[] { 1.5f, 2.5f })
            {
                OpenGaussDbType = OpenGaussDbType.HalfVector
            });
            cmd.Parameters.Add(new OpenGaussParameter("sv",
                new OpenGaussSparseVector(5, new[] { 1, 4 }, new[] { 2f, 3f }))
            {
                OpenGaussDbType = OpenGaussDbType.SparseVector
            });

            using var reader = cmd.ExecuteReader();
            Assert.That(reader.Read(), Is.True);
            Assert.That(reader.GetFieldValue<float[]>(0), Is.EqualTo(new[] { 1f, 2.5f }));
            Assert.That(reader.GetFieldValue<float[]>(1), Is.EqualTo(new[] { 1.5f, 2.5f }));
            Assert.That(reader.GetFieldValue<OpenGaussSparseVector>(2),
                Is.EqualTo(new OpenGaussSparseVector(5, new[] { 1, 4 }, new[] { 2f, 3f })));
        }

        [Test]
        public void Sparse_vector_roundtrips_text()
        {
            var vector = new OpenGaussSparseVector(5, new[] { 1, 3 }, new[] { 1.5f, 2.5f });
            Assert.That(vector.ToString(), Is.EqualTo("{1:1.5,3:2.5}/5"));
            Assert.That(OpenGaussSparseVector.Parse(vector.ToString()), Is.EqualTo(vector));
            Assert.That(new OpenGaussSparseVector(3, System.Array.Empty<int>(), System.Array.Empty<float>()).ToString(),
                Is.EqualTo("{}/3"));
        }
    }
}
