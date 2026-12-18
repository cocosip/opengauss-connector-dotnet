using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using OpenGaussConnector;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{
    [TestFixture(MultiplexingMode.NonMultiplexing)]
    [TestFixture(MultiplexingMode.Multiplexing)]
    public class BatchInsertRewriteTests : MultiplexingTestBase
    {
        public BatchInsertRewriteTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }

        [Test]
        public async Task Rewrites_consecutive_single_row_inserts()
        {
            await using var conn = await OpenConnectionAsync(b => b.ReWriteBatchedInserts = true);
            await using var _ = await CreateTempTable(conn, "id INT, name TEXT", out var table);

            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (id, name) VALUES (@id, @name)") { Parameters = { new("id", 1), new("name", "one") } },
                    new($"INSERT INTO {table} (id, name) VALUES (@id, @name)") { Parameters = { new("id", 2), new("name", "two") } },
                    new($"INSERT INTO {table} (id, name) VALUES (@id, @name)") { Parameters = { new("id", 3), new("name", "three") } }
                }
            };

            await using (var reader = await batch.ExecuteReaderAsync())
                await reader.CloseAsync();

            Assert.That(batch.BatchCommands.Count, Is.EqualTo(1));
            Assert.That(batch.BatchCommands[0].RecordsAffected, Is.EqualTo(3));
            Assert.That(Convert.ToInt32(await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}")), Is.EqualTo(3));
            Assert.That(await conn.ExecuteScalarAsync($"SELECT name FROM {table} WHERE id = 2"), Is.EqualTo("two"));
        }

        [Test]
        public async Task Returns_rows_from_returning_and_keeps_parameter_order()
        {
            await using var conn = await OpenConnectionAsync(b => b.ReWriteBatchedInserts = true);
            await using var _ = await CreateTempTable(conn, "id INT", out var table);

            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (id) VALUES (@id) RETURNING id") { Parameters = { new("id", 10) } },
                    new($"INSERT INTO {table} (id) VALUES (@id) RETURNING id") { Parameters = { new("id", 20) } },
                    new($"INSERT INTO {table} (id) VALUES (@id) RETURNING id") { Parameters = { new("id", 30) } }
                }
            };

            var ids = new List<int>();
            await using (var reader = await batch.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                    ids.Add(reader.GetInt32(0));
                Assert.That(await reader.NextResultAsync(), Is.False);
            }

            Assert.That(ids, Is.EqualTo(new[] { 10, 20, 30 }));
            Assert.That(batch.BatchCommands.Count, Is.EqualTo(1));
        }

        [Test]
        public async Task Disabled_by_default_and_incompatible_shapes_are_not_rewritten()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id INT", out var table);

            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (id) VALUES (@id)") { Parameters = { new("id", 1) } },
                    new($"INSERT INTO {table} (id) VALUES (@id)") { Parameters = { new("id", 2) } }
                }
            };
            await using (var reader = await batch.ExecuteReaderAsync())
                await reader.CloseAsync();
            Assert.That(batch.BatchCommands.Count, Is.EqualTo(2));

            await using var mixed = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (id) VALUES (@id)") { Parameters = { new("id", 3) } },
                    new($"UPDATE {table} SET id = 4 WHERE id = 3")
                }
            };
            await using (var reader = await mixed.ExecuteReaderAsync())
                await reader.CloseAsync();
            Assert.That(mixed.BatchCommands.Count, Is.EqualTo(2));
        }

        [Test]
        public async Task Duplicate_key_fails_the_whole_rewritten_statement()
        {
            await using var conn = await OpenConnectionAsync(b => b.ReWriteBatchedInserts = true);
            await using var _ = await CreateTempTable(conn, "id INT PRIMARY KEY", out var table);

            await using var batch = new OpenGaussBatch(conn)
            {
                BatchCommands =
                {
                    new($"INSERT INTO {table} (id) VALUES (@id)") { Parameters = { new("id", 1) } },
                    new($"INSERT INTO {table} (id) VALUES (@id)") { Parameters = { new("id", 1) } }
                }
            };

            Assert.That(async () => await batch.ExecuteNonQueryAsync(), Throws.InstanceOf<PostgresException>());
            Assert.That(Convert.ToInt32(await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}")), Is.EqualTo(0));
        }
    }
}
