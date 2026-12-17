using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector.BackendMessages;
using OpenGaussConnector.Internal.TypeHandling;
using OpenGaussConnector.PostgresTypes;
using OpenGaussConnector.Types;

namespace OpenGaussConnector.Internal.TypeHandlers
{
    /// <summary>
    /// Type handler for the openGauss <c>sparsevec</c> type.
    /// </summary>
    public class SparseVectorHandler : OpenGaussTypeHandler<OpenGaussSparseVector>
    {
        readonly TextHandler _textHandler;

        /// <inheritdoc />
        public SparseVectorHandler(PostgresType postgresType, Encoding encoding)
            : base(postgresType)
            => _textHandler = new TextHandler(postgresType, encoding);

        internal override bool PreferTextWrite => true;

        /// <inheritdoc />
        public override async ValueTask<OpenGaussSparseVector> Read(OpenGaussReadBuffer buf, int len, bool async, FieldDescription? fieldDescription = null)
            => ParseBinary(await VectorHandler.ReadBytes(buf, len, async));

        /// <inheritdoc />
        protected internal override async ValueTask<TAny> ReadCustom<TAny>(OpenGaussReadBuffer buf, int len, bool async, FieldDescription? fieldDescription = null)
        {
            var bytes = await VectorHandler.ReadBytes(buf, len, async);
            if (typeof(TAny) == typeof(string))
                return (TAny)(object)ParseBinary(bytes).ToString();

            throw new InvalidCastException($"Can't cast database type '{PostgresType.DisplayName}' to {typeof(TAny).Name}.");
        }

        /// <inheritdoc />
        public override int ValidateAndGetLength(OpenGaussSparseVector value, ref OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            var text = value.ToString();
            if (parameter != null)
                parameter.ConvertedValue = text;
            return _textHandler.ValidateAndGetLength(text, ref lengthCache, parameter);
        }

        /// <inheritdoc />
        public override Task Write(OpenGaussSparseVector value, OpenGaussWriteBuffer buf, OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter, bool async, CancellationToken cancellationToken = default)
            => _textHandler.Write(parameter?.ConvertedValue as string ?? value.ToString(), buf, lengthCache, parameter, async, cancellationToken);

        /// <inheritdoc />
        protected internal override int ValidateAndGetLengthCustom<TAny>(TAny value, ref OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter)
        {
            if (typeof(TAny) == typeof(string))
            {
                var text = (string)(object)value!;
                if (parameter != null)
                    parameter.ConvertedValue = text;
                return _textHandler.ValidateAndGetLength(text, ref lengthCache, parameter);
            }

            return base.ValidateAndGetLengthCustom(value!, ref lengthCache, parameter);
        }

        /// <inheritdoc />
        protected override Task WriteWithLengthCustom<TAny>(TAny value, OpenGaussWriteBuffer buf, OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter, bool async, CancellationToken cancellationToken)
            => typeof(TAny) == typeof(string)
                ? _textHandler.Write((string)(object)value!, buf, lengthCache, parameter, async, cancellationToken)
                : base.WriteWithLengthCustom(value!, buf, lengthCache, parameter, async, cancellationToken);

        /// <inheritdoc />
        public override int ValidateObjectAndGetLength(object value, ref OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter)
            => value switch
            {
                OpenGaussSparseVector vector => ValidateAndGetLength(vector, ref lengthCache, parameter),
                string text => ValidateAndGetLengthCustom(text, ref lengthCache, parameter),
                _ => ValidateAndGetLengthCustom(value!, ref lengthCache, parameter)
            };

        /// <inheritdoc />
        public override Task WriteObjectWithLength(object? value, OpenGaussWriteBuffer buf, OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter, bool async, CancellationToken cancellationToken = default)
            => value switch
            {
                null => WriteWithLength(DBNull.Value, buf, lengthCache, parameter, async, cancellationToken),
                OpenGaussSparseVector vector => WriteWithLength(vector, buf, lengthCache, parameter, async, cancellationToken),
                string text => WriteWithLengthCustom(text, buf, lengthCache, parameter, async, cancellationToken),
                _ => WriteWithLengthCustom(value!, buf, lengthCache, parameter, async, cancellationToken)
            };

        static OpenGaussSparseVector ParseBinary(byte[] bytes)
        {
            if (bytes.Length < 12)
                throw new OpenGaussException("Invalid sparsevec binary representation.");

            var dimensions = (int)ReadUInt32(bytes, 0);
            var count = (int)ReadUInt32(bytes, 4);
            if (count < 0 || bytes.Length != 12 + count * 8)
                throw new OpenGaussException("Invalid sparsevec binary representation.");

            var indices = new int[count];
            var values = new float[count];
            for (var i = 0; i < count; i++)
            {
                indices[i] = (int)ReadUInt32(bytes, 12 + i * 4) + 1;
                values[i] = ReadSingle(bytes, 12 + count * 4 + i * 4);
            }
            return new OpenGaussSparseVector(dimensions, indices, values);
        }

        static uint ReadUInt32(byte[] bytes, int offset)
            => (uint)((bytes[offset] << 24) | (bytes[offset + 1] << 16) |
                      (bytes[offset + 2] << 8) | bytes[offset + 3]);

        static float ReadSingle(byte[] bytes, int offset)
        {
            var littleEndian = new[] { bytes[offset + 3], bytes[offset + 2], bytes[offset + 1], bytes[offset] };
            return BitConverter.ToSingle(littleEndian, 0);
        }
    }
}
