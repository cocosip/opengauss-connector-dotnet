using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    public abstract class TypeHandlerTestBase<T> : MultiplexingTestBase
    {
        readonly OpenGaussDbType? _opengaussDbType;
        readonly string? _typeName;

        protected TypeHandlerTestBase(MultiplexingMode multiplexingMode, OpenGaussDbType? opengaussDbType, string? typeName)
            : base(multiplexingMode)
            => (_opengaussDbType, _typeName) = (opengaussDbType, typeName);

        protected async Task ReadCore(string query, T expected)
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT {query}", conn);

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(expected, await cmd.ExecuteScalarAsync());
        }

        protected async Task WriteCore(string query, T expected)
        {
            var parameter = new OpenGaussParameter<T>("p", expected);

            if (_opengaussDbType != null)
                parameter.OpenGaussDbType = _opengaussDbType.Value;

            if (_typeName != null)
                parameter.DataTypeName = _typeName;

            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand($"SELECT {query}::text = @p::text", conn)
            {
                Parameters = { parameter }
            };

            Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
        }
    }
}
