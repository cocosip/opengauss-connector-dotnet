using OpenGaussConnector.BackendMessages;
using OpenGaussConnector.Internal.TypeHandling;
using OpenGaussConnector.PostgresTypes;

namespace OpenGaussConnector.Internal.TypeHandlers.NumericHandlers
{
    /// <summary>
    /// A type handler for the openGauss B-mode uint1 data type.
    /// </summary>
    public partial class UInt8Handler : OpenGaussSimpleTypeHandler<byte>
    {
        public UInt8Handler(PostgresType pgType) : base(pgType) {}

        /// <inheritdoc />
        public override byte Read(OpenGaussReadBuffer buf, int len, FieldDescription? fieldDescription = null)
            => buf.ReadByte();

        /// <inheritdoc />
        public override int ValidateAndGetLength(byte value, OpenGaussParameter? parameter) => 1;

        /// <inheritdoc />
        public override void Write(byte value, OpenGaussWriteBuffer buf, OpenGaussParameter? parameter)
            => buf.WriteByte(value);
    }
}
