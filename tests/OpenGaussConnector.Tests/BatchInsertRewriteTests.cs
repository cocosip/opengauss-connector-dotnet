using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using OpenGaussConnector;
using static OpenGaussConnector.Tests.TestUtil;

namespace OpenGaussConnector.Tests
{

    public abstract class BatchInsertRewriteTests : MultiplexingTestBase
    {
        public BatchInsertRewriteTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }

        [SkippableFact]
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

            Assert.Equal(1, batch.BatchCommands.Count);
            Assert.Equal(3, batch.BatchCommands[0].RecordsAffected);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3, Convert.ToInt32(await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}")));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual("two", await conn.ExecuteScalarAsync($"SELECT name FROM {table} WHERE id = 2"));
        }

        [SkippableFact]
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
                Assert.False(await reader.NextResultAsync());
            }

            Assert.Equal(new[] { 10, 20, 30 }, ids);
            Assert.Equal(1, batch.BatchCommands.Count);
        }

        [SkippableFact]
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
            Assert.Equal(2, batch.BatchCommands.Count);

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
            Assert.Equal(2, mixed.BatchCommands.Count);
        }

        [SkippableFact]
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

            {
                var __ex = Assert.ThrowsAnyAsync<PostgresException>(async () => await batch.ExecuteNonQueryAsync()).GetAwaiter().GetResult();
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, Convert.ToInt32(await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}")));
        }
    }
    public class BatchInsertRewriteTests_Case0 : BatchInsertRewriteTests
    {
        public BatchInsertRewriteTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class BatchInsertRewriteTests_Case1 : BatchInsertRewriteTests
    {
        public BatchInsertRewriteTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
