using System;
using System.Text.Json;
using OpenGaussConnector;
using OpenGaussConnector.Tests;
using OpenGaussConnector.Types;

var connectionString = TestEnvironment.GetConnectionString();

await using var conn = new OpenGaussConnection(connectionString);
await conn.OpenAsync();
await using var cmd = new OpenGaussCommand(
    "SELECT 'Hello World', 42, ARRAY[1,2,3], @p, true, 12.5::numeric, '2026-01-02'::date, " +
    "'[1,3)'::int4range, '{\"a\":1}'::jsonb, '00000000-0000-0000-0000-000000000001'::uuid, '\\x0102'::bytea",
    conn);
cmd.Parameters.AddWithValue("p", 7);
await using var reader = await cmd.ExecuteReaderAsync();
while (await reader.ReadAsync())
{
    var value = reader.GetFieldValue<string>(0);
    if (value != "Hello World")
        throw new Exception($"Got {value} instead of the expected 'Hello World'");
    if (reader.GetFieldValue<int>(1) != 42)
        throw new Exception("Unexpected int value");
    var array = reader.GetFieldValue<int[]>(2);
    if (array.Length != 3 || array[1] != 2)
        throw new Exception("Unexpected int array value");
    if (reader.GetFieldValue<int>(3) != 7)
        throw new Exception("Unexpected parameter value");
    if (!reader.GetFieldValue<bool>(4))
        throw new Exception("Unexpected bool value");
    if (reader.GetFieldValue<decimal>(5) != 12.5m)
        throw new Exception("Unexpected numeric value");
    if (reader.GetFieldValue<DateTime>(6) != new DateTime(2026, 1, 2))
        throw new Exception("Unexpected date value");
    var range = reader.GetFieldValue<OpenGaussRange<int>>(7);
    if (range.LowerBound != 1 || range.UpperBound != 3 || range.UpperBoundIsInclusive)
        throw new Exception("Unexpected range value");
    using var json = reader.GetFieldValue<JsonDocument>(8);
    if (json.RootElement.GetProperty("a").GetInt32() != 1)
        throw new Exception("Unexpected json value");
    if (reader.GetFieldValue<Guid>(9) != new Guid("00000000-0000-0000-0000-000000000001"))
        throw new Exception("Unexpected uuid value");
    var bytes = reader.GetFieldValue<byte[]>(10);
    if (bytes.Length != 2 || bytes[0] != 1 || bytes[1] != 2)
        throw new Exception("Unexpected bytea value");
}
