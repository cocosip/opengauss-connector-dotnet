using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenGaussConnector.Types
{
    /// <summary>
    /// Represents an openGauss <c>sparsevec</c> value: a fixed number of dimensions with only non-zero entries stored.
    /// </summary>
    public sealed class OpenGaussSparseVector : IEquatable<OpenGaussSparseVector>
    {
        /// <summary>
        /// The total number of dimensions in the vector.
        /// </summary>
        public int Dimensions { get; }

        /// <summary>
        /// The one-based indices of the stored entries, in ascending order.
        /// </summary>
        public IReadOnlyList<int> Indices { get; }

        /// <summary>
        /// The stored values corresponding to <see cref="Indices"/>.
        /// </summary>
        public IReadOnlyList<float> Values { get; }

        /// <summary>
        /// Creates a sparse vector from one-based indices and their values.
        /// </summary>
        public OpenGaussSparseVector(int dimensions, IReadOnlyList<int> indices, IReadOnlyList<float> values)
        {
            if (dimensions <= 0)
                throw new ArgumentOutOfRangeException(nameof(dimensions), "Dimensions must be positive.");
            if (indices == null)
                throw new ArgumentNullException(nameof(indices));
            if (values == null)
                throw new ArgumentNullException(nameof(values));
            if (indices.Count != values.Count)
                throw new ArgumentException("Indices and values must have the same length.", nameof(values));

            var indexArray = indices.ToArray();
            var valueArray = values.ToArray();
            for (var i = 0; i < indexArray.Length; i++)
            {
                if (indexArray[i] < 1 || indexArray[i] > dimensions)
                    throw new ArgumentOutOfRangeException(nameof(indices),
                        $"Index {indexArray[i]} is outside the valid range 1..{dimensions}.");
                if (i > 0 && indexArray[i] <= indexArray[i - 1])
                    throw new ArgumentException("Indices must be strictly increasing.", nameof(indices));
            }

            Dimensions = dimensions;
            Indices = indexArray;
            Values = valueArray;
        }

        /// <summary>
        /// Parses the openGauss text representation, for example <c>{1:1.5,3:2.5}/5</c>.
        /// </summary>
        public static OpenGaussSparseVector Parse(string value)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            var text = value.Trim();
            var slash = text.LastIndexOf('/');
            var close = text.IndexOf('}');
            if (text.Length < 4 || text[0] != '{' || close < 0 || slash != close + 1)
                throw new FormatException($"Invalid sparsevec text: '{value}'.");
            if (!int.TryParse(text.Substring(slash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out var dimensions))
                throw new FormatException($"Invalid sparsevec dimensions: '{value}'.");

            var indices = new List<int>();
            var values = new List<float>();
            var entries = text.Substring(1, close - 1);
            if (entries.Length > 0)
            {
                foreach (var entry in entries.Split(','))
                {
                    var colon = entry.IndexOf(':');
                    if (colon <= 0 ||
                        !int.TryParse(entry.Substring(0, colon), NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out var index) ||
                        !float.TryParse(entry.Substring(colon + 1), NumberStyles.Float,
                            CultureInfo.InvariantCulture, out var number))
                        throw new FormatException($"Invalid sparsevec entry: '{entry}'.");

                    indices.Add(index);
                    values.Add(number);
                }
            }

            return new OpenGaussSparseVector(dimensions, indices, values);
        }

        /// <inheritdoc />
        public override string ToString()
        {
            var entries = string.Join(",",
                Indices.Select((index, i) => $"{index}:{Values[i].ToString(CultureInfo.InvariantCulture)}"));
            return $"{{{entries}}}/{Dimensions}";
        }

        /// <inheritdoc />
        public bool Equals(OpenGaussSparseVector? other)
            => other is not null &&
               Dimensions == other.Dimensions &&
               Indices.SequenceEqual(other.Indices) &&
               Values.SequenceEqual(other.Values);

        /// <inheritdoc />
        public override bool Equals(object? obj) => Equals(obj as OpenGaussSparseVector);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                var hash = 17;
                hash = hash * 31 + Dimensions;
                foreach (var index in Indices)
                    hash = hash * 31 + index;
                foreach (var value in Values)
                    hash = hash * 31 + value.GetHashCode();
                return hash;
            }
        }
    }
}
