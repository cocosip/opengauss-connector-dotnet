using Xunit;
using OpenGaussConnector;
using OpenGaussConnector.Types;

namespace OpenGaussConnector.Tests
{
    public class VectorTests : TestBase
    {
        [SkippableFact]
        public void Reads_vector_types()
        {
            using var conn = OpenConnection();
            using var cmd = new OpenGaussCommand(
                "SELECT '[1.5,2.5,3.5]'::vector, '[1,2,3]'::halfvec, '{1:1.5,3:2.5}/5'::sparsevec", conn);
            using var reader = cmd.ExecuteReader();

            Assert.True(reader.Read());
            Assert.Equal(new[] { 1.5f, 2.5f, 3.5f }, reader.GetFieldValue<float[]>(0));
            Assert.Equal(new[] { 1f, 2f, 3f }, reader.GetFieldValue<float[]>(1));
            var sparse = reader.GetFieldValue<OpenGaussSparseVector>(2);
            Assert.Equal(5, sparse.Dimensions);
            Assert.Equal(new[] { 1, 3 }, sparse.Indices);
            Assert.Equal(new[] { 1.5f, 2.5f }, sparse.Values);
            Assert.IsAssignableFrom<float[]>(reader.GetValue(0));
        }

        [SkippableFact]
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
            Assert.True(reader.Read());
            Assert.Equal(new[] { 1f, 2.5f }, reader.GetFieldValue<float[]>(0));
            Assert.Equal(new[] { 1.5f, 2.5f }, reader.GetFieldValue<float[]>(1));
            Assert.Equal(new OpenGaussSparseVector(5, new[] { 1, 4 }, new[] { 2f, 3f }), reader.GetFieldValue<OpenGaussSparseVector>(2));
        }

        [SkippableFact]
        public void Sparse_vector_roundtrips_text()
        {
            var vector = new OpenGaussSparseVector(5, new[] { 1, 3 }, new[] { 1.5f, 2.5f });
            Assert.Equal("{1:1.5,3:2.5}/5", vector.ToString());
            Assert.Equal(vector, OpenGaussSparseVector.Parse(vector.ToString()));
            Assert.Equal("{}/3", new OpenGaussSparseVector(3, System.Array.Empty<int>(), System.Array.Empty<float>()).ToString());
        }
    }
}
