using System;
using System.Text;
using NUnit.Framework;
using OpenGaussConnector;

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
    }
}
