using System;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Threading.Tasks;
using OpenGaussConnector.Types;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests.Types
{
    /// <remarks>
    /// https://www.postgresql.org/docs/current/static/rangetypes.html
    /// </remarks>
    abstract public class RangeTests : MultiplexingTestBase
    , IAsyncLifetime
    {
        [SkippableFact]
        public async Task Range_resolution()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            var csb = new OpenGaussConnectionStringBuilder(ConnectionString)
            {
                ApplicationName = nameof(Range_resolution), // Prevent backend type caching in TypeHandlerRegistry
                Pooling = false
            };

            using var conn = await OpenConnectionAsync(csb);

            // Resolve type by OpenGaussDbType
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.AddWithValue("p", OpenGaussDbType.Range | OpenGaussDbType.Integer, DBNull.Value);
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("int4range", reader.GetDataTypeName(0));
                }
            }

            // Resolve type by ClrType (type inference)
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", Value = new OpenGaussRange<int>(3, 5) });
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("int4range", reader.GetDataTypeName(0));
                }
            }

            // Resolve type by DataTypeName
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT @p", conn))
            {
                cmd.Parameters.Add(new OpenGaussParameter { ParameterName = "p", DataTypeName = "int4range", Value = DBNull.Value });
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    reader.Read();
                    Assert.Equal("int4range", reader.GetDataTypeName(0));
                }
            }

            // Resolve type by OID (read)
            conn.ReloadTypes();
            using (var cmd = new OpenGaussCommand("SELECT int4range(3, 5)", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                reader.Read();
                Assert.Equal("int4range", reader.GetDataTypeName(0));
                Assert.Equal(new OpenGaussRange<int>(3, true, 5, false), reader.GetFieldValue<OpenGaussRange<int>>(0));
            }
        }

        [SkippableFact]
        public async Task Range()
        {
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p1, @p2, @p3, @p4", conn);
            var p1 = new OpenGaussParameter("p1", OpenGaussDbType.Range | OpenGaussDbType.Integer) { Value = OpenGaussRange<int>.Empty };
            var p2 = new OpenGaussParameter { ParameterName = "p2", Value = new OpenGaussRange<int>(1, 10) };
            var p3 = new OpenGaussParameter { ParameterName = "p3", Value = new OpenGaussRange<int>(1, false, 10, false) };
            var p4 = new OpenGaussParameter { ParameterName = "p4", Value = new OpenGaussRange<int>(0, false, true, 10, false, false) };
            Assert.Equal(OpenGaussDbType.Range | OpenGaussDbType.Integer, p2.OpenGaussDbType);
            cmd.Parameters.Add(p1);
            cmd.Parameters.Add(p2);
            cmd.Parameters.Add(p3);
            cmd.Parameters.Add(p4);
            using var reader = await cmd.ExecuteReaderAsync();
            reader.Read();

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("empty", reader[0].ToString());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("[1,11)", reader[1].ToString());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("[2,10)", reader[2].ToString());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("(,10)", reader[3].ToString());
        }

        [SkippableFact]
        public async Task Range_with_long_subtype()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing, ReloadTypes");

            using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync("CREATE TYPE pg_temp.textrange AS RANGE(subtype=text)");
            conn.ReloadTypes();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));

            var value = new OpenGaussRange<string>(
                new string('a', conn.Settings.WriteBufferSize + 10),
                new string('z', conn.Settings.WriteBufferSize + 10)
            );

            //var value = new OpenGaussRange<string>("bar", "foo");
            using var cmd = new OpenGaussCommand("SELECT @p", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p", OpenGaussDbType.Range | OpenGaussDbType.Text) { Value = value });
            using var reader = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess);
            reader.Read();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(value, reader[0]);
        }

        [SkippableFact]
        public void Equality_finite()
        {
            var r1 = new OpenGaussRange<int>(0, true, false, 1, false, false);

            //different bounds
            var r2 = new OpenGaussRange<int>(1, true, false, 2, false, false);
            Assert.False(r1 == r2);

            //lower bound is not inclusive
            var r3 = new OpenGaussRange<int>(0, false, false, 1, false, false);
            Assert.False(r1 == r3);

            //upper bound is inclusive
            var r4 = new OpenGaussRange<int>(0, true, false, 1, true, false);
            Assert.False(r1 == r4);

            var r5 = new OpenGaussRange<int>(0, true, false, 1, false, false);
            Assert.True(r1 == r5);

            //check some other combinations while we are here
            Assert.False(r2 == r3);
            Assert.False(r2 == r4);
            Assert.False(r3 == r4);
        }

        [SkippableFact]
        public void Equality_infinite()
        {
            var r1 = new OpenGaussRange<int>(0, false, true, 1, false, false);

            //different upper bound (lower bound shoulnd't matter since it is infinite)
            var r2 = new OpenGaussRange<int>(1, false, true, 2, false, false);
            Assert.False(r1 == r2);

            //upper bound is inclusive
            var r3 = new OpenGaussRange<int>(0, false, true, 1, true, false);
            Assert.False(r1 == r3);

            //value of lower bound shouldn't matter since it is infinite
            var r4 = new OpenGaussRange<int>(10, false, true, 1, false, false);
            Assert.True(r1 == r4);

            //check some other combinations while we are here
            Assert.False(r2 == r3);
            Assert.False(r2 == r4);
            Assert.False(r3 == r4);
        }

        [SkippableFact]
        public void GetHashCode_value_types()
        {
            OpenGaussRange<int> a = default;
            OpenGaussRange<int> b = OpenGaussRange<int>.Empty;
            OpenGaussRange<int> c = OpenGaussRange<int>.Parse("(,)");

            Assert.False(a.Equals(b));
            Assert.False(a.Equals(c));
            Assert.False(b.Equals(c));
            Assert.NotEqual(a.GetHashCode(), b.GetHashCode());
            Assert.NotEqual(a.GetHashCode(), c.GetHashCode());
            Assert.NotEqual(b.GetHashCode(), c.GetHashCode());
        }

        [SkippableFact]
        public void GetHashCode_reference_types()
        {
            OpenGaussRange<string> a = default;
            OpenGaussRange<string> b = OpenGaussRange<string>.Empty;
            OpenGaussRange<string> c = OpenGaussRange<string>.Parse("(,)");

            Assert.False(a.Equals(b));
            Assert.False(a.Equals(c));
            Assert.False(b.Equals(c));
            Assert.NotEqual(a.GetHashCode(), b.GetHashCode());
            Assert.NotEqual(a.GetHashCode(), c.GetHashCode());
            Assert.NotEqual(b.GetHashCode(), c.GetHashCode());
        }

        [SkippableFact]
        public async Task TimestampTz_range_with_DateTimeOffset()
        {
            // The default CLR mapping for timestamptz is DateTime, but it also supports DateTimeOffset.
            // The range should also support both, defaulting to the first.
            using var conn = await OpenConnectionAsync();
            using var cmd = new OpenGaussCommand("SELECT @p", conn);

            var dto1 = new DateTimeOffset(2010, 1, 3, 10, 0, 0, TimeSpan.Zero);
            var dto2 = new DateTimeOffset(2010, 1, 4, 10, 0, 0, TimeSpan.Zero);
            var range = new OpenGaussRange<DateTimeOffset>(dto1, dto2);
            cmd.Parameters.AddWithValue("p", range);
            using var reader = await cmd.ExecuteReaderAsync();

            await reader.ReadAsync();
            var actual = reader.GetFieldValue<OpenGaussRange<DateTimeOffset>>(0);
            Assert.Equal(range, actual);
        }

        public async Task OneTimeSetUp()
        {
            using var conn = await OpenConnectionAsync();
            TestUtil.MinimumPgVersion(conn, "9.2.0");
        }

        #region ParseTests

        [SkippableTheory]
        [MemberData(nameof(DateTimeRangeTheoryData))]
        public void Roundtrip_DateTime_ranges_through_ToString_and_Parse(OpenGaussRange<DateTime> input)
        {
            var wellKnownText = input.ToString();
            var result = OpenGaussRange<DateTime>.Parse(wellKnownText);
            Assert.Equal(input, result);
        }

        [SkippableTheory]
        [InlineData("empty")]
        [InlineData("EMPTY")]
        [InlineData("  EmPtY  ")]
        public void Parse_empty(string value)
        {
            var result = OpenGaussRange<int>.Parse(value);
            Assert.Equal(OpenGaussRange<int>.Empty, result);
        }

        [SkippableTheory]
        [InlineData("(0,1)")]
        [InlineData("(0,1]")]
        [InlineData("[0,1)")]
        [InlineData("[0,1]")]
        [InlineData(" [ 0 , 1 ] ")]
        public void Roundtrip_int_ranges_through_ToString_and_Parse(string input)
        {
            var result = OpenGaussRange<int>.Parse(input);
            Assert.Equal(input.Replace(" ", null), result.ToString());
        }

        [SkippableTheory]
        [InlineData("(1,1)", "empty")]
        [InlineData("[1,1)", "empty")]
        [InlineData("[,1]", "(,1]")]
        [InlineData("[1,]", "[1,)")]
        [InlineData("[,]", "(,)")]
        [InlineData("[-infinity,infinity]", "(,)")]
        [InlineData("[ -infinity , infinity ]", "(,)")]
        [InlineData("[-infinity,infinity)", "(,)")]
        [InlineData("(-infinity,infinity]", "(,)")]
        [InlineData("(-infinity,infinity)", "(,)")]
        [InlineData("[null,null]", "(,)")]
        [InlineData("[null,infinity]", "(,)")]
        [InlineData("[-infinity,null]", "(,)")]
        public void Int_range_Parse_ToString_returns_normalized_representations(string input, string normalized)
        {
            var result = OpenGaussRange<int>.Parse(input);
            Assert.Equal(normalized, result.ToString());
        }

        [SkippableTheory]
        [InlineData("(1,1)", "empty")]
        [InlineData("[1,1)", "empty")]
        [InlineData("[,1]", "(,1]")]
        [InlineData("[1,]", "[1,)")]
        [InlineData("[,]", "(,)")]
        [InlineData("[-infinity,infinity]", "(,)")]
        [InlineData("[ -infinity , infinity ]", "(,)")]
        [InlineData("[-infinity,infinity)", "(,)")]
        [InlineData("(-infinity,infinity]", "(,)")]
        [InlineData("(-infinity,infinity)", "(,)")]
        [InlineData("[null,null]", "(,)")]
        [InlineData("[null,infinity]", "(,)")]
        [InlineData("[-infinity,null]", "(,)")]
        public void Nullable_int_range_Parse_ToString_returns_normalized_representations(string input, string normalized)
        {
            var result = OpenGaussRange<int?>.Parse(input);
            Assert.Equal(normalized, result.ToString());
        }

        [SkippableTheory]
        [InlineData("(a,a)", "empty")]
        [InlineData("[a,a)", "empty")]
        [InlineData("[a,a]", "[a,a]")]
        [InlineData("(a,b)", "(a,b)")]
        public void String_range_Parse_ToString_returns_normalized_representations(string input, string normalized)
        {
            var result = OpenGaussRange<string>.Parse(input);
            Assert.Equal(normalized, result.ToString());
        }

        [SkippableTheory]
        [InlineData("(one,two)")]
        public void Roundtrip_string_ranges_through_ToString_and_Parse2(string input)
        {
            var result = OpenGaussRange<SimpleType>.Parse(input);
            Assert.Equal(input, result.ToString());
        }

        [SkippableTheory]
        [InlineData("0, 1)")]
        [InlineData("(0 1)")]
        [InlineData("(0, 1")]
        [InlineData(" 0, 1 ")]
        public void Parse_malformed_range_throws(string input)
    => Assert.Throws<FormatException>(() => OpenGaussRange<int>.Parse(input));

        [SkippableFact]
        public void TypeConverter()
        {
            // Arrange
            OpenGaussRange<int>.RangeTypeConverter.Register();
            var converter = TypeDescriptor.GetConverter(typeof(OpenGaussRange<int>));

            // Act
            Assert.IsAssignableFrom<OpenGaussRange<int>.RangeTypeConverter>(converter);
            Assert.True(converter.CanConvertFrom(typeof(string)));
            var result = converter.ConvertFromString("empty");

            // Assert
            Assert.Equal(OpenGaussRange<int>.Empty, result);
        }

        #endregion

        #region TheoryData

        [TypeConverter(typeof(SimpleTypeConverter))]
        class SimpleType
        {
            string? Value { get; }

            SimpleType(string? value)
            {
                Value = value;
            }

            public override string? ToString()
            {
                return Value;
            }

            class SimpleTypeConverter : TypeConverter
            {
                public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
                    => typeof(string) == sourceType;

                public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
                    => new SimpleType(value.ToString());
            }
        }

        // ReSharper disable once InconsistentNaming
        static readonly DateTime May_17_2018 = DateTime.Parse("2018-05-17");

        // ReSharper disable once InconsistentNaming
        static readonly DateTime May_18_2018 = DateTime.Parse("2018-05-18");

        /// <summary>
        /// Provides theory data for <see cref="OpenGaussRange{T}"/> of <see cref="DateTime"/>.
        /// </summary>
        public static object[][] DateTimeRangeTheoryData =>
            new object[][]
            {
                // (2018-05-17, 2018-05-18)
                new object[] { new OpenGaussRange<DateTime>(May_17_2018, false, false, May_18_2018, false, false) },

                // [2018-05-17, 2018-05-18]
                new object[] { new OpenGaussRange<DateTime>(May_17_2018, true, false, May_18_2018, true, false) },

                // [2018-05-17, 2018-05-18)
                new object[] { new OpenGaussRange<DateTime>(May_17_2018, true, false, May_18_2018, false, false) },

                // (2018-05-17, 2018-05-18]
                new object[] { new OpenGaussRange<DateTime>(May_17_2018, false, false, May_18_2018, true, false) },

                // (,)
                new object[] { new OpenGaussRange<DateTime>(default, false, true, default, false, true) },
                new object[] { new OpenGaussRange<DateTime>(May_17_2018, false, true, May_18_2018, false, true) },

                // (2018-05-17,)
                new object[] { new OpenGaussRange<DateTime>(May_17_2018, false, false, default, false, true) },
                new object[] { new OpenGaussRange<DateTime>(May_17_2018, false, false, May_18_2018, false, true) },

                // (,2018-05-18)
                new object[] { new OpenGaussRange<DateTime>(default, false, true, May_18_2018, false, false) },
                new object[] { new OpenGaussRange<DateTime>(May_17_2018, false, true, May_18_2018, false, false) }
            };

        #endregion

        public RangeTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }

        public async Task InitializeAsync()
        {
            await OneTimeSetUp();
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }
    }
    public class RangeTests_Case0 : RangeTests
    {
        public RangeTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class RangeTests_Case1 : RangeTests
    {
        public RangeTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
