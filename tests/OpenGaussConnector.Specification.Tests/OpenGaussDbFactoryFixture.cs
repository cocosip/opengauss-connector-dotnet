using System.Data.Common;
using AdoNet.Specification.Tests;
using OpenGaussConnector.Tests;

namespace OpenGaussConnector.Specification.Tests
{
    public class OpenGaussDbFactoryFixture : IDbFactoryFixture
    {
        public DbProviderFactory Factory => OpenGaussFactory.Instance;

        public string ConnectionString => TestEnvironment.GetConnectionString();
    }
}
