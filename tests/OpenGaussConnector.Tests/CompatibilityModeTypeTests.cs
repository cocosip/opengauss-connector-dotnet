using System;
using System.Text;
using Xunit;
using OpenGaussConnector;
using OpenGaussConnector.Types;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Live coverage for the type names that exist only in openGauss B (MySQL compatibility) mode.
    /// These tests require a B-mode database in OPENGAUSS_TEST_DB and are ignored on PG/A databases.
    /// </summary>
    public class CompatibilityModeTypeTests : TestBase
    {
        [SkippableFact]
        public void B_mode_extra_types_are_read()
        {
            using var conn = OpenConnection();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Skip.If(true, "Requires a B-mode database in OPENGAUSS_TEST_DB");

            using var cmd = new OpenGaussCommand(
                "SELECT 1::uint1, 65535::uint2, 4294967295::uint4, 18446744073709551615::uint8, " +
                "'2024'::year, 'ab'::varbinary(8), 'ab'::binary, 'blob'::tinyblob, 'blob'::longblob", conn);
            using var reader = cmd.ExecuteReader();
            Assert.True(reader.Read());

            Assert.Equal(typeof(byte), reader.GetFieldType(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((byte)1, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((ushort)65535, reader.GetValue(1));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(4294967295u, reader.GetValue(2));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(18446744073709551615ul, reader.GetValue(3));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2024u, reader.GetValue(4));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("ab", Encoding.ASCII.GetString((byte[])reader.GetValue(5)));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("ab", Encoding.ASCII.GetString((byte[])reader.GetValue(6)));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("blob", Encoding.ASCII.GetString((byte[])reader.GetValue(7)));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("blob", Encoding.ASCII.GetString((byte[])reader.GetValue(8)));
        }

        [SkippableFact]
        public void B_mode_extra_types_resolve_as_array_elements()
        {
            using var conn = OpenConnection();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Skip.If(true, "Requires a B-mode database in OPENGAUSS_TEST_DB");

            using var cmd = new OpenGaussCommand(
                "SELECT ARRAY[1::uint1, 2::uint1], ARRAY[1::uint2, 2::uint2], ARRAY['a'::varbinary(4), 'b'::varbinary(4)]", conn);
            using var reader = cmd.ExecuteReader();
            Assert.True(reader.Read());

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new byte[] { 1, 2 }, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new ushort[] { 1, 2 }, reader.GetValue(1));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new[] { new byte[] { (byte)'a' }, new byte[] { (byte)'b' } }, reader.GetValue(2));
        }

        [SkippableFact]
        public void B_mode_extra_type_parameter_roundtrips_with_DataTypeName()
        {
            using var conn = OpenConnection();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Skip.If(true, "Requires a B-mode database in OPENGAUSS_TEST_DB");

            using var cmd = new OpenGaussCommand("SELECT @p::uint1, @q::varbinary(4)", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p", (byte)42) { DataTypeName = "uint1" });
            cmd.Parameters.Add(new OpenGaussParameter("q", new byte[] { 1, 2, 3, 4 }) { DataTypeName = "varbinary" });
            using var reader = cmd.ExecuteReader();
            Assert.True(reader.Read());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual((byte)42, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(new byte[] { 1, 2, 3, 4 }, reader.GetValue(1));
        }

        [SkippableFact]
        public void B_mode_extra_types_roundtrip_with_public_enum()
        {
            using var conn = OpenConnection();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Skip.If(true, "Requires a B-mode database in OPENGAUSS_TEST_DB");

            using var cmd = new OpenGaussCommand(
                "SELECT @u1, @u2, @u4, @u8, @y, @vb, @bin, @tb, @mb, @lb", conn);
            cmd.Parameters.Add(new OpenGaussParameter("u1", OpenGaussDbType.UInt1) { Value = byte.MaxValue });
            cmd.Parameters.Add(new OpenGaussParameter("u2", OpenGaussDbType.UInt2) { Value = ushort.MaxValue });
            cmd.Parameters.Add(new OpenGaussParameter("u4", OpenGaussDbType.UInt4) { Value = uint.MaxValue });
            cmd.Parameters.Add(new OpenGaussParameter("u8", OpenGaussDbType.UInt8) { Value = ulong.MaxValue });
            cmd.Parameters.Add(new OpenGaussParameter("y", OpenGaussDbType.Year) { Value = 2024u });
            cmd.Parameters.Add(new OpenGaussParameter("vb", OpenGaussDbType.Varbinary) { Value = new byte[] { 1, 2 } });
            cmd.Parameters.Add(new OpenGaussParameter("bin", OpenGaussDbType.Binary) { Value = new byte[] { 3, 4 } });
            cmd.Parameters.Add(new OpenGaussParameter("tb", OpenGaussDbType.TinyBlob) { Value = new byte[] { 5 } });
            cmd.Parameters.Add(new OpenGaussParameter("mb", OpenGaussDbType.MediumBlob) { Value = new byte[] { 6 } });
            cmd.Parameters.Add(new OpenGaussParameter("lb", OpenGaussDbType.LongBlob) { Value = new byte[] { 7 } });

            using var reader = cmd.ExecuteReader();
            Assert.True(reader.Read());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(byte.MaxValue, reader.GetValue(0));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(ushort.MaxValue, reader.GetValue(1));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(uint.MaxValue, reader.GetValue(2));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(ulong.MaxValue, reader.GetValue(3));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2024u, reader.GetValue(4));
            Assert.Equal(new byte[] { 1, 2 }, reader.GetFieldValue<byte[]>(5));
            Assert.Equal(new byte[] { 3, 4 }, reader.GetFieldValue<byte[]>(6));
            Assert.Equal(new byte[] { 5 }, reader.GetFieldValue<byte[]>(7));
            Assert.Equal(new byte[] { 6 }, reader.GetFieldValue<byte[]>(8));
            Assert.Equal(new byte[] { 7 }, reader.GetFieldValue<byte[]>(9));
        }
    }
}
