using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Live E07 coverage for reading large rows and large values through the driver.
    /// </summary>
    [TestFixture]
    public class ReaderLargePayloadTests : TestBase
    {
        [Test]
        public async Task Large_text_and_binary_values_roundtrip()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(
                "SELECT repeat('x', 200000), convert_to(repeat('y', 1000000), 'UTF8')", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.That(await reader.ReadAsync(), Is.True);
            Assert.That(reader.GetString(0).Length, Is.EqualTo(200000));
            Assert.That(reader.GetFieldValue<byte[]>(1).Length, Is.EqualTo(1000000));
        }

        [Test]
        public async Task Large_row_set_is_read_completely()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand("SELECT generate_series(1, 5000)", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            var count = 0;
            long sum = 0;
            while (await reader.ReadAsync())
            {
                count++;
                sum += reader.GetInt32(0);
            }

            Assert.That(count, Is.EqualTo(5000));
            Assert.That(sum, Is.EqualTo(5000L * 5001L / 2));
        }
    }
}
