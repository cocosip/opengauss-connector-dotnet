using System;
using System.Text;
using NUnit.Framework;
using OpenGaussConnector;
using OpenGaussConnector.Types;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Live coverage for the type names that exist only in openGauss B (MySQL compatibility) mode.
    /// These tests require a B-mode database in OPENGAUSS_TEST_DB and are ignored on PG/A databases.
    /// </summary>
    [TestFixture]
    public class CompatibilityModeTypeTests : TestBase
    {
        [Test]
        public void B_mode_extra_types_are_read()
        {
            using var conn = OpenConnection();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Ignore("Requires a B-mode database in OPENGAUSS_TEST_DB");

            using var cmd = new OpenGaussCommand(
                "SELECT 1::uint1, 65535::uint2, 4294967295::uint4, 18446744073709551615::uint8, " +
                "'2024'::year, 'ab'::varbinary(8), 'ab'::binary, 'blob'::tinyblob, 'blob'::longblob", conn);
            using var reader = cmd.ExecuteReader();
            Assert.That(reader.Read(), Is.True);

            Assert.That(reader.GetFieldType(0), Is.EqualTo(typeof(byte)));
            Assert.That(reader.GetValue(0), Is.EqualTo((byte)1));
            Assert.That(reader.GetValue(1), Is.EqualTo((ushort)65535));
            Assert.That(reader.GetValue(2), Is.EqualTo(4294967295u));
            Assert.That(reader.GetValue(3), Is.EqualTo(18446744073709551615ul));
            Assert.That(reader.GetValue(4), Is.EqualTo(2024u));
            Assert.That(Encoding.ASCII.GetString((byte[])reader.GetValue(5)), Is.EqualTo("ab"));
            Assert.That(Encoding.ASCII.GetString((byte[])reader.GetValue(6)), Is.EqualTo("ab"));
            Assert.That(Encoding.ASCII.GetString((byte[])reader.GetValue(7)), Is.EqualTo("blob"));
            Assert.That(Encoding.ASCII.GetString((byte[])reader.GetValue(8)), Is.EqualTo("blob"));
        }

        [Test]
        public void B_mode_extra_types_resolve_as_array_elements()
        {
            using var conn = OpenConnection();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Ignore("Requires a B-mode database in OPENGAUSS_TEST_DB");

            using var cmd = new OpenGaussCommand(
                "SELECT ARRAY[1::uint1, 2::uint1], ARRAY[1::uint2, 2::uint2], ARRAY['a'::varbinary(4), 'b'::varbinary(4)]", conn);
            using var reader = cmd.ExecuteReader();
            Assert.That(reader.Read(), Is.True);

            Assert.That(reader.GetValue(0), Is.EqualTo(new byte[] { 1, 2 }));
            Assert.That(reader.GetValue(1), Is.EqualTo(new ushort[] { 1, 2 }));
            Assert.That(reader.GetValue(2), Is.EqualTo(new[] { new byte[] { (byte)'a' }, new byte[] { (byte)'b' } }));
        }

        [Test]
        public void B_mode_extra_type_parameter_roundtrips_with_DataTypeName()
        {
            using var conn = OpenConnection();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Ignore("Requires a B-mode database in OPENGAUSS_TEST_DB");

            using var cmd = new OpenGaussCommand("SELECT @p::uint1, @q::varbinary(4)", conn);
            cmd.Parameters.Add(new OpenGaussParameter("p", (byte)42) { DataTypeName = "uint1" });
            cmd.Parameters.Add(new OpenGaussParameter("q", new byte[] { 1, 2, 3, 4 }) { DataTypeName = "varbinary" });
            using var reader = cmd.ExecuteReader();
            Assert.That(reader.Read(), Is.True);
            Assert.That(reader.GetValue(0), Is.EqualTo((byte)42));
            Assert.That(reader.GetValue(1), Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
        }

        [Test]
        public void B_mode_extra_types_roundtrip_with_public_enum()
        {
            using var conn = OpenConnection();
            if (conn.CompatibilityMode != OpenGaussCompatibilityMode.B)
                Assert.Ignore("Requires a B-mode database in OPENGAUSS_TEST_DB");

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
            Assert.That(reader.Read(), Is.True);
            Assert.That(reader.GetValue(0), Is.EqualTo(byte.MaxValue));
            Assert.That(reader.GetValue(1), Is.EqualTo(ushort.MaxValue));
            Assert.That(reader.GetValue(2), Is.EqualTo(uint.MaxValue));
            Assert.That(reader.GetValue(3), Is.EqualTo(ulong.MaxValue));
            Assert.That(reader.GetValue(4), Is.EqualTo(2024u));
            Assert.That(reader.GetFieldValue<byte[]>(5), Is.EqualTo(new byte[] { 1, 2 }));
            Assert.That(reader.GetFieldValue<byte[]>(6), Is.EqualTo(new byte[] { 3, 4 }));
            Assert.That(reader.GetFieldValue<byte[]>(7), Is.EqualTo(new byte[] { 5 }));
            Assert.That(reader.GetFieldValue<byte[]>(8), Is.EqualTo(new byte[] { 6 }));
            Assert.That(reader.GetFieldValue<byte[]>(9), Is.EqualTo(new byte[] { 7 }));
        }
    }
}
