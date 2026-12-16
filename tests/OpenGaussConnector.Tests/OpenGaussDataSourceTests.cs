using System.Data;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class OpenGaussDataSourceTests : TestBase
    {
        [Test]
        public async Task DataSource_opens_connection_and_executes_query()
        {
            using var dataSource = new OpenGaussDataSourceBuilder(ConnectionString).Build();

            await using var connection = dataSource.CreateConnection();
            Assert.That(connection, Is.TypeOf<OpenGaussConnection>());
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));

            await connection.OpenAsync();
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));

            using var command = new OpenGaussCommand("SELECT 42", (OpenGaussConnection)connection);
            Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(42));

            await connection.CloseAsync();
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
        }
    }
}
