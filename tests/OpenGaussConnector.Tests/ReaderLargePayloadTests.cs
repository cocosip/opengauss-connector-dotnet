using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    /// <summary>
    /// Live E07 coverage for reading large rows and large values through the driver.
    /// </summary>
    public class ReaderLargePayloadTests : TestBase
    {
        [SkippableFact]
        public async Task Large_text_and_binary_values_roundtrip()
        {
            await using var conn = await OpenConnectionAsync();
            await using var cmd = new OpenGaussCommand(
                "SELECT repeat('x', 200000), convert_to(repeat('y', 1000000), 'UTF8')", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(200000, reader.GetString(0).Length);
            Assert.Equal(1000000, reader.GetFieldValue<byte[]>(1).Length);
        }

        [SkippableFact]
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

            Assert.Equal(5000, count);
            Assert.Equal(5000L * 5001L / 2, sum);
        }
    }
}
