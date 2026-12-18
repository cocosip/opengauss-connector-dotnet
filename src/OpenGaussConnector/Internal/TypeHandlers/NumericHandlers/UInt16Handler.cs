using OpenGaussConnector.BackendMessages;
using OpenGaussConnector.Internal.TypeHandling;
using OpenGaussConnector.PostgresTypes;

namespace OpenGaussConnector.Internal.TypeHandlers.NumericHandlers
{
    /// <summary>
    /// A type handler for the openGauss B-mode uint2 and year data types.
    /// </summary>
    public partial class UInt16Handler : OpenGaussSimpleTypeHandler<ushort>
    {
        public UInt16Handler(PostgresType pgType) : base(pgType) {}

        /// <inheritdoc />
        public override ushort Read(OpenGaussReadBuffer buf, int len, FieldDescription? fieldDescription = null)
            => buf.ReadUInt16();

        /// <inheritdoc />
        public override int ValidateAndGetLength(ushort value, OpenGaussParameter? parameter) => 2;

        /// <inheritdoc />
        public override void Write(ushort value, OpenGaussWriteBuffer buf, OpenGaussParameter? parameter)
            => buf.WriteUInt16(value);
    }
}
