using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector.BackendMessages;
using OpenGaussConnector.Internal.TypeHandling;
using OpenGaussConnector.PostgresTypes;

namespace OpenGaussConnector.Internal.TypeHandlers
{
    /// <summary>
    /// Type handler for the openGauss <c>vector</c> and <c>halfvec</c> types.
    /// </summary>
    public class VectorHandler : OpenGaussTypeHandler<float[]>
    {
        readonly TextHandler _textHandler;
        readonly bool _isHalfVector;

        /// <inheritdoc />
        public VectorHandler(PostgresType postgresType, Encoding encoding, bool isHalfVector = false)
            : base(postgresType)
        {
            _textHandler = new TextHandler(postgresType, encoding);
            _isHalfVector = isHalfVector;
        }

        internal override bool PreferTextWrite => true;

        /// <inheritdoc />
        public override async ValueTask<float[]> Read(OpenGaussReadBuffer buf, int len, bool async, FieldDescription? fieldDescription = null)
            => ParseBinary(await ReadBytes(buf, len, async), _isHalfVector);

        /// <inheritdoc />
        protected internal override async ValueTask<TAny> ReadCustom<TAny>(OpenGaussReadBuffer buf, int len, bool async, FieldDescription? fieldDescription = null)
        {
            var bytes = await ReadBytes(buf, len, async);
            var vector = ParseBinary(bytes, _isHalfVector);
            if (typeof(TAny) == typeof(string))
                return (TAny)(object)FormatVector(vector);
            if (typeof(TAny) == typeof(double[]))
                return (TAny)(object)vector.Select(v => (double)v).ToArray();

            throw new InvalidCastException($"Can't cast database type '{PostgresType.DisplayName}' to {typeof(TAny).Name}.");
        }

        /// <inheritdoc />
        public override int ValidateAndGetLength(float[] value, ref OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            var text = FormatVector(value);
            if (parameter != null)
                parameter.ConvertedValue = text;
            return _textHandler.ValidateAndGetLength(text, ref lengthCache, parameter);
        }

        /// <inheritdoc />
        public override Task Write(float[] value, OpenGaussWriteBuffer buf, OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter, bool async, CancellationToken cancellationToken = default)
            => _textHandler.Write(parameter?.ConvertedValue as string ?? FormatVector(value), buf, lengthCache, parameter, async, cancellationToken);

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
                float[] vector => ValidateAndGetLength(vector, ref lengthCache, parameter),
                string text => ValidateAndGetLengthCustom(text, ref lengthCache, parameter),
                _ => ValidateAndGetLengthCustom(value!, ref lengthCache, parameter)
            };

        /// <inheritdoc />
        public override Task WriteObjectWithLength(object? value, OpenGaussWriteBuffer buf, OpenGaussLengthCache? lengthCache, OpenGaussParameter? parameter, bool async, CancellationToken cancellationToken = default)
            => value switch
            {
                null => WriteWithLength(DBNull.Value, buf, lengthCache, parameter, async, cancellationToken),
                float[] vector => WriteWithLength(vector, buf, lengthCache, parameter, async, cancellationToken),
                string text => WriteWithLengthCustom(text, buf, lengthCache, parameter, async, cancellationToken),
                _ => WriteWithLengthCustom(value!, buf, lengthCache, parameter, async, cancellationToken)
            };

        internal static float[] ParseVector(string text)
        {
            var value = text.Trim();
            if (value.Length < 2 || value[0] != '[' || value[value.Length - 1] != ']')
                throw new FormatException($"Invalid vector text: '{text}'.");

            var entries = value.Substring(1, value.Length - 2);
            if (entries.Length == 0)
                return Array.Empty<float>();

            var parts = entries.Split(',');
            var result = new float[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out result[i]))
                    throw new FormatException($"Invalid vector entry: '{parts[i]}'.");
            }

            return result;
        }

        internal static string FormatVector(IEnumerable<float> values)
            => "[" + string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture))) + "]";

        internal static async ValueTask<byte[]> ReadBytes(OpenGaussReadBuffer buf, int len, bool async)
        {
            var bytes = new byte[len];
            var offset = 0;
            while (offset < len)
            {
                if (buf.ReadBytesLeft == 0)
                    await buf.ReadMore(async);
                var count = Math.Min(buf.ReadBytesLeft, len - offset);
                buf.ReadBytes(bytes, offset, count);
                offset += count;
            }
            return bytes;
        }

        static float[] ParseBinary(byte[] bytes, bool isHalfVector)
        {
            if (bytes.Length < 4)
                throw new OpenGaussException("Invalid vector binary representation.");
            var dimensions = (bytes[0] << 8) | bytes[1];
            var elementSize = isHalfVector ? 2 : 4;
            if (bytes.Length != 4 + dimensions * elementSize)
                throw new OpenGaussException("Invalid vector binary representation.");

            var values = new float[dimensions];
            for (var i = 0; i < dimensions; i++)
            {
                var offset = 4 + i * elementSize;
                values[i] = isHalfVector
                    ? HalfToSingle(ReadUInt16(bytes, offset))
                    : ReadSingle(bytes, offset);
            }
            return values;
        }

        static ushort ReadUInt16(byte[] bytes, int offset)
            => (ushort)((bytes[offset] << 8) | bytes[offset + 1]);

        static float ReadSingle(byte[] bytes, int offset)
        {
            var littleEndian = new[] { bytes[offset + 3], bytes[offset + 2], bytes[offset + 1], bytes[offset] };
            return BitConverter.ToSingle(littleEndian, 0);
        }

        static float HalfToSingle(ushort value)
        {
            var sign = (uint)(value & 0x8000) << 16;
            var exponent = (value >> 10) & 0x1F;
            var mantissa = (uint)(value & 0x3FF);
            uint bits;
            if (exponent == 0)
            {
                if (mantissa == 0)
                    bits = sign;
                else
                {
                    while ((mantissa & 0x400) == 0)
                    {
                        mantissa <<= 1;
                        exponent--;
                    }
                    exponent++;
                    mantissa &= 0x3FF;
                    bits = sign | (uint)((exponent + 127 - 15) << 23) | (mantissa << 13);
                }
            }
            else if (exponent == 31)
                bits = sign | 0x7F800000 | (mantissa << 13);
            else
                bits = sign | (uint)((exponent + 127 - 15) << 23) | (mantissa << 13);

            return BitConverter.ToSingle(BitConverter.GetBytes((int)bits), 0);
        }
    }
}
