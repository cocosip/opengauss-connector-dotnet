using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenGaussConnector;
using OpenGaussConnector.Types;
using Xunit;
using static OpenGaussConnector.Tests.TestUtil;
using OpenGaussConnector.Internal;

namespace OpenGaussConnector.Tests
{
    public abstract class CopyTests : MultiplexingTestBase
    {
        #region Issue 2257

        [SkippableFact]
        public async Task Issue2257()
        {
            await using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table1);
            await using var __ = await GetTempTableName(conn, out var table2);

            const int rowCount = 1000000;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"CREATE TABLE {table1} AS SELECT * FROM generate_series(1, {rowCount}) id";
                await cmd.ExecuteNonQueryAsync();
                cmd.CommandText = $"ALTER TABLE {table1} ADD CONSTRAINT {table1}_pk PRIMARY KEY (id)";
                await cmd.ExecuteNonQueryAsync();
                cmd.CommandText = $"CREATE TABLE {table2} (master_id integer NOT NULL REFERENCES {table1} (id))";
                await cmd.ExecuteNonQueryAsync();
            }

            await using var writer = conn.BeginBinaryImport($"COPY {table2} FROM STDIN BINARY");
            writer.Timeout = TimeSpan.FromMilliseconds(3);
            var e = Assert.Throws<OpenGaussException>(() =>
            {
                for (var i = 1; i <= rowCount; ++i)
                {
                    writer.StartRow();
                    writer.Write(i);
                }

                writer.Complete();
            })!;
            Assert.IsType<TimeoutException>(e.InnerException);
        }

        #endregion

        #region Raw

        [SkippableTheory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Raw_binary_roundtrip(bool async)
        {
            using var conn = await OpenConnectionAsync();
            //var iterations = Conn.BufferSize / 10 + 100;
            //var iterations = Conn.BufferSize / 10 - 100;
            const int iterations = 500;

            await using var _ = await GetTempTableName(conn, out var table);

            using (var tx = conn.BeginTransaction())
            {
                await conn.ExecuteNonQueryAsync($@"CREATE TABLE {table} (field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER)");

                // Preload some data into the table
                using (var cmd =
                    new OpenGaussCommand($"INSERT INTO {table} (field_text, field_int4) VALUES (@p1, @p2)", conn))
                {
                    cmd.Parameters.AddWithValue("p1", OpenGaussDbType.Text, "HELLO");
                    cmd.Parameters.AddWithValue("p2", OpenGaussDbType.Integer, 8);
                    for (var i = 0; i < iterations; i++)
                    {
                        await cmd.ExecuteNonQueryAsync();
                    }
                }

                await tx.CommitAsync();
            }

            var data = new byte[10000];
            var len = 0;
            using (var outStream = async
                ? await conn.BeginRawBinaryCopyAsync($"COPY {table} (field_text, field_int4) TO STDIN BINARY")
                : conn.BeginRawBinaryCopy($"COPY {table} (field_text, field_int4) TO STDIN BINARY"))
            {
                StateAssertions(conn);

                while (true)
                {
                    var read = outStream.Read(data, len, data.Length - len);
                    if (read == 0)
                        break;
                    len += read;
                }

                Assert.True(len > conn.Settings.ReadBufferSize);
                Assert.True(len < data.Length);
            }

            await conn.ExecuteNonQueryAsync($"TRUNCATE {table}");

            using (var inStream = async
                ? await conn.BeginRawBinaryCopyAsync($"COPY {table} (field_text, field_int4) FROM STDIN BINARY")
                : conn.BeginRawBinaryCopy($"COPY {table} (field_text, field_int4) FROM STDIN BINARY"))
            {
                StateAssertions(conn);

                inStream.Write(data, 0, len);
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(iterations, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Dispose_in_middle_of_raw_binary_export()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER);
INSERT INTO {table} (field_text, field_int4) VALUES ('HELLO', 8)");

            var data = new byte[3];
            using (var inStream = conn.BeginRawBinaryCopy($"COPY {table} (field_text, field_int4) TO STDIN BINARY"))
            {
                // Read some bytes
                var len = inStream.Read(data, 0, data.Length);
                Assert.Equal(data.Length, len);
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Dispose_in_middle_of_raw_binary_import()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($@"CREATE TABLE {table} (field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER)");

            var inStream = conn.BeginRawBinaryCopy($"COPY {table} (field_text, field_int4) FROM STDIN BINARY");
            inStream.Write(OpenGaussRawCopyStream.BinarySignature, 0, OpenGaussRawCopyStream.BinarySignature.Length);
            {
                var __ex = Assert.Throws<PostgresException>(() => inStream.Dispose());
                Assert.Equal("22P04", __ex.SqlState);
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Cancel_raw_binary_import()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);
            await conn.ExecuteNonQueryAsync($@"CREATE TABLE {table} (field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER)");

            var garbage = new byte[] { 1, 2, 3, 4 };
            using (var s = conn.BeginRawBinaryCopy($"COPY {table} (field_text, field_int4) FROM STDIN BINARY"))
            {
                s.Write(garbage, 0, garbage.Length);
                s.Cancel();
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Import_large_value_raw()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);

            var data = new byte[conn.Settings.WriteBufferSize + 10];
            var dump = new byte[conn.Settings.WriteBufferSize + 200];
            var len = 0;

            // Insert a blob with a regular insert
            using (var cmd = new OpenGaussCommand($"INSERT INTO {table} (blob) VALUES (@p)", conn))
            {
                cmd.Parameters.AddWithValue("p", data);
                await cmd.ExecuteNonQueryAsync();
            }

            // Raw dump out
            using (var outStream = conn.BeginRawBinaryCopy($"COPY {table} (blob) TO STDIN BINARY"))
            {
                while (true)
                {
                    var read = outStream.Read(dump, len, dump.Length - len);
                    if (read == 0)
                        break;
                    len += read;
                }
                Assert.True(len < dump.Length);
            }

            await conn.ExecuteNonQueryAsync($"TRUNCATE {table}");

            // And raw dump back in
            using (var inStream = conn.BeginRawBinaryCopy($"COPY {table} (blob) FROM STDIN BINARY"))
            {
                inStream.Write(dump, 0, len);
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_table_definition_raw_binary_copy()
        {
            using var conn = await OpenConnectionAsync();
            Assert.Throws<PostgresException>(() => conn.BeginRawBinaryCopy("COPY table_is_not_exist (blob) TO STDOUT BINARY"));
            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));

            Assert.Throws<PostgresException>(() => conn.BeginRawBinaryCopy("COPY table_is_not_exist (blob) FROM STDIN BINARY"));
            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_format_raw_binary_copy()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");
            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);
                Assert.Throws<ArgumentException>(() => conn.BeginRawBinaryCopy($"COPY {table} (blob) TO STDOUT"));
                Assert.Equal(ConnectionState.Broken, conn.FullState);
            }

            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);
                Assert.Throws<ArgumentException>(() => conn.BeginRawBinaryCopy($"COPY {table} (blob) FROM STDIN"));
                Assert.Equal(ConnectionState.Broken, conn.FullState);
            }
        }

        #endregion

        #region Binary

        //[Test, Description("Roundtrips some data")]
        public async Task Binary_roundtrip(bool async)
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT", out var table);

            var longString = new StringBuilder(conn.Settings.WriteBufferSize + 50).Append('a').ToString();

            using (var writer = async
                ? await conn.BeginBinaryImportAsync($"COPY {table} (field_text, field_int2) FROM STDIN BINARY")
                : conn.BeginBinaryImport($"COPY {table} (field_text, field_int2) FROM STDIN BINARY"))
            {
                StateAssertions(conn);

                writer.StartRow();
                writer.Write("Hello");
                writer.Write((short)8, OpenGaussDbType.Smallint);

                writer.WriteRow("Something", (short)9);

                writer.StartRow();
                writer.Write(longString, "text");
                writer.WriteNull();

                var rowsWritten = writer.Complete();
                Assert.Equal(3UL, rowsWritten);
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));

            using (var reader = async
                ? await conn.BeginBinaryExportAsync($"COPY {table} (field_text, field_int2) TO STDIN BINARY")
                : conn.BeginBinaryExport($"COPY {table} (field_text, field_int2) TO STDIN BINARY"))
            {
                StateAssertions(conn);

                Assert.Equal(2, reader.StartRow());
                Assert.Equal("Hello", reader.Read<string>());
                Assert.Equal(8, reader.Read<int>(OpenGaussDbType.Smallint));

                Assert.Equal(2, reader.StartRow());
                Assert.False(reader.IsNull);
                Assert.Equal("Something", reader.Read<string>());
                reader.Skip();

                Assert.Equal(2, reader.StartRow());
                Assert.Equal(longString, reader.Read<string>());
                Assert.True(reader.IsNull);
                reader.Skip();

                Assert.Equal(-1, reader.StartRow());
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Cancel_binary_import()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);

            using (var writer = conn.BeginBinaryImport($"COPY {table} (field_text, field_int4) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write("Hello");
                writer.Write(8);
                // No commit should rollback
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/657")]
        public async Task Import_bytea()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field BYTEA", out var table);

            var data = new byte[] { 1, 5, 8 };

            using (var writer = conn.BeginBinaryImport($"COPY {table} (field) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(data, OpenGaussDbType.Bytea);
                var rowsWritten = writer.Complete();
                Assert.Equal((ulong)1, rowsWritten);
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data, await conn.ExecuteScalarAsync($"SELECT field FROM {table}"));
        }

        [SkippableFact]
        public async Task Import_string_array()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field TEXT[]", out var table);

            var data = new[] { "foo", "a", "bar" };
            using (var writer = conn.BeginBinaryImport($"COPY {table} (field) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(data, OpenGaussDbType.Array | OpenGaussDbType.Text);
                var rowsWritten = writer.Complete();
                Assert.Equal((ulong)1, rowsWritten);
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data, await conn.ExecuteScalarAsync($"SELECT field FROM {table}"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/816")]
        public async Task Import_string_with_buffer_length()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field TEXT", out var table);

            var data = new string('a', conn.Settings.WriteBufferSize);
            using (var writer = conn.BeginBinaryImport($"COPY {table} (field) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(data, OpenGaussDbType.Text);
                var rowsWritten = writer.Complete();
                Assert.Equal((ulong)1, rowsWritten);
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(data, await conn.ExecuteScalarAsync($"SELECT field FROM {table}"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/662")]
        public async Task Import_direct_buffer()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);

            using var writer = conn.BeginBinaryImport($"COPY {table} (blob) FROM STDIN BINARY");
            // Big value - triggers use of the direct write optimization
            var data = new byte[conn.Settings.WriteBufferSize + 10];

            writer.StartRow();
            writer.Write(data);
            writer.StartRow();
            writer.Write(data);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_table_definition_binary_import()
        {
            using var conn = await OpenConnectionAsync();
            // Connection should be kept alive after PostgresException was triggered
            Assert.Throws<PostgresException>(() => conn.BeginBinaryImport("COPY table_is_not_exist (blob) FROM STDIN BINARY"));
            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_format_binary_import()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);
            Assert.Throws<ArgumentException>(() => conn.BeginBinaryImport($"COPY {table} (blob) FROM STDIN"));
            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_table_definition_binary_export()
        {
            using var conn = await OpenConnectionAsync();
            // Connection should be kept alive after PostgresException was triggered
            Assert.Throws<PostgresException>(() => conn.BeginBinaryExport("COPY table_is_not_exist (blob) TO STDOUT BINARY"));
            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_format_binary_export()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);
            Assert.Throws<ArgumentException>(() => conn.BeginBinaryExport($"COPY {table} (blob) TO STDOUT"));
            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableFact(Skip = "Unreliable")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/661")]
        public async Task Unexpected_exception_binary_import()
        {
            if (IsMultiplexing)
                return;

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);

            var data = new byte[conn.Settings.WriteBufferSize + 10];

            var writer = conn.BeginBinaryImport($"COPY {table} (blob) FROM STDIN BINARY");

            using (var conn2 = await OpenConnectionAsync())
                conn2.ExecuteNonQuery($"SELECT pg_terminate_backend({conn.ProcessID})");

            Thread.Sleep(50);
            {
                var __ex = Assert.Throws<IOException>(() =>
            {
                writer.StartRow();
                writer.Write(data);
                writer.Dispose();
            });
            }

            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableFact(Skip = "Explicit")]
        [IssueLink("https://github.com/opengauss/opengauss/issues/657")]
        public async Task Import_bytea_massive()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field BYTEA", out var table);

            const int iterations = 10000;
            var data = new byte[1024 * 1024];

            using (var writer = conn.BeginBinaryImport($"COPY {table} (field) FROM STDIN BINARY"))
            {
                for (var i = 0; i < iterations; i++)
                {
                    if (i % 100 == 0)
                        Console.WriteLine("Iteration " + i);
                    writer.StartRow();
                    writer.Write(data, OpenGaussDbType.Bytea);
                }
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(iterations, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        //[Test]
        public async Task Export_long_string()
        {
            const int iterations = 100;
            using var conn = await OpenConnectionAsync();
            var len = conn.Settings.WriteBufferSize;
            await using var _ = await CreateTempTable(conn, "foo1 TEXT, foo2 TEXT, foo3 TEXT, foo4 TEXT, foo5 TEXT", out var table);
            using (var cmd = new OpenGaussCommand($"INSERT INTO {table} VALUES (@p, @p, @p, @p, @p)", conn))
            {
                cmd.Parameters.AddWithValue("p", new string('x', len));
                for (var i = 0; i < iterations; i++)
                    await cmd.ExecuteNonQueryAsync();
            }

            using (var reader = conn.BeginBinaryExport($"COPY {table} (foo1, foo2, foo3, foo4, foo5) TO STDIN BINARY"))
            {
                for (var row = 0; row < iterations; row++)
                {
                    Assert.Equal(5, reader.StartRow());
                    for (var col = 0; col < 5; col++)
                        Assert.Equal(len, reader.Read<string>().Length);
                }
            }
        }

        //[Test, IssueLink("https://github.com/opengauss/opengauss/issues/1134")]
        public async Task Read_bit_string()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);

            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (bits BIT(3), bitarray BIT(3)[]);
INSERT INTO {table} (bits, bitarray) VALUES (B'101', ARRAY[B'101', B'111'])");

            using var reader = conn.BeginBinaryExport($"COPY {table} (bits, bitarray) TO STDIN BINARY");
            reader.StartRow();
            Assert.Equal(new BitArray(new[] { true, false, true }), reader.Read<BitArray>());
            Assert.Equal(new[]
            {
                new BitArray(new[] { true, false, true }),
                new BitArray(new[] { true, true, true })
            }, reader.Read<BitArray[]>());
        }

        //[Test]
        public async Task Array()
        {
            var expected = new[] { 8 };

            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "arr INTEGER[]", out var table);

            using (var writer = conn.BeginBinaryImport($"COPY {table} (arr) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(expected);
                var rowsWritten = writer.Complete();
                Assert.Equal((ulong)1, rowsWritten);
            }

            using (var reader = conn.BeginBinaryExport($"COPY {table} (arr) TO STDIN BINARY"))
            {
                reader.StartRow();
                Assert.Equal(expected, reader.Read<int[]>());
            }
        }

        //[Test]
        public async Task Enum()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: connection-specific mapping");

            using var conn = await OpenConnectionAsync();
            await conn.ExecuteNonQueryAsync("CREATE TYPE pg_temp.mood AS ENUM ('sad', 'ok', 'happy')");
            conn.ReloadTypes();
            conn.TypeMapper.MapEnum<Mood>();

            await conn.ExecuteNonQueryAsync("CREATE TEMP TABLE data (mymood mood, mymoodarr mood[])");

            using (var writer = conn.BeginBinaryImport("COPY data (mymood, mymoodarr) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(Mood.Happy);
                writer.Write(new[] { Mood.Happy });
                var rowsWritten = writer.Complete();
                Assert.Equal((ulong)1, rowsWritten);
            }

            using (var reader = conn.BeginBinaryExport("COPY data (mymood, mymoodarr) TO STDIN BINARY"))
            {
                reader.StartRow();
                Assert.Equal(Mood.Happy, reader.Read<Mood>());
                Assert.Equal(new[] { Mood.Happy }, reader.Read<Mood[]>());
            }
        }

        enum Mood { Sad, Ok, Happy };

        //[Test]
        public async Task Read_null_as_nullable()
        {
            using var connection = await OpenConnectionAsync();
            using var exporter = connection.BeginBinaryExport("COPY (SELECT NULL::int) TO STDOUT BINARY");

            exporter.StartRow();

            Assert.Null(exporter.Read<int?>());
        }

        //[Test]
        public async Task Read_null_as_non_nullable_throws()
        {
            using var connection = await OpenConnectionAsync();
            using var exporter = connection.BeginBinaryExport("COPY (SELECT NULL::int) TO STDOUT BINARY");

            exporter.StartRow();

            Assert.Throws<InvalidCastException>(() => exporter.Read<int>());
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1440")]
        public async Task Error_during_import()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INT, CONSTRAINT uq UNIQUE(foo)", out var table);

            var writer = conn.BeginBinaryImport($"COPY {table} (foo) FROM STDIN BINARY");
            writer.StartRow();
            writer.Write(8);
            writer.StartRow();
            writer.Write(8);
            {
                var __ex = Assert.Throws<PostgresException>(() => writer.Complete());
                Assert.Equal("23505", __ex.SqlState);
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Import_cannot_write_after_commit()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INT", out var table);
            try
            {
                using var writer = conn.BeginBinaryImport($"COPY {table} (foo) FROM STDIN BINARY");
                writer.StartRow();
                writer.Write(8);
                var rowsWritten = writer.Complete();
                Assert.Equal((ulong)1, rowsWritten);
                writer.StartRow();
                Assert.Fail("StartRow should have thrown");
            }
            catch (InvalidOperationException)
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
            }
        }

        [SkippableFact]
        public async Task Import_commit_in_middle_of_row()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INT, bar TEXT", out var table);

            try
            {
                using var writer = conn.BeginBinaryImport($"COPY {table} (foo, bar) FROM STDIN BINARY");
                writer.StartRow();
                writer.Write(8);
                writer.Write("hello");
                writer.StartRow();
                writer.Write(9);
                writer.Complete();
                Assert.Fail("Commit should have thrown");
            }
            catch (InvalidOperationException)
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
            }
        }

        [SkippableFact]
        public async Task Import_exception_does_not_commit()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INT", out var table);

            try
            {
                using var writer = conn.BeginBinaryImport($"COPY {table} (foo) FROM STDIN BINARY");
                writer.StartRow();
                writer.Write(8);
                throw new Exception("FOO");
            }
            catch (Exception e) when (e.Message == "FOO")
            {
                OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2347")]
        public async Task Write_column_out_of_bounds_throws()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 INTEGER", out var table);

            using var writer = conn.BeginBinaryImport($"COPY {table} (field_text, field_int2) FROM STDIN BINARY");
            StateAssertions(conn);

            writer.StartRow();
            writer.Write("Hello");
            writer.Write(8, OpenGaussDbType.Smallint);

            Assert.Throws<InvalidOperationException>(() => writer.Write("I should not be here"));

            writer.StartRow();
            writer.Write("Hello");
            writer.Write(8, OpenGaussDbType.Smallint);

            Assert.Throws<InvalidOperationException>(() => writer.Write("I should not be here", OpenGaussDbType.Text));

            writer.StartRow();
            writer.Write("Hello");
            writer.Write(8, OpenGaussDbType.Smallint);

            Assert.Throws<InvalidOperationException>(() => writer.Write("I should not be here", "text"));
            Assert.Throws<InvalidOperationException>(() => writer.WriteRow("Hello", 8, "I should not be here"));
        }

        [SkippableFact]
        public async Task Cancel_raw_binary_export_when_not_consumed_and_then_Dispose()
        {
            await using var conn = await OpenConnectionAsync();
            // This must be large enough to cause Postgres to queue up CopyData messages.
            var stream = conn.BeginRawBinaryCopy("COPY (select md5(random()::text) as id from generate_series(1, 100000)) TO STDOUT BINARY");
            var buffer = new byte[32];
            await stream.ReadAsync(buffer, 0, buffer.Length);
            stream.Cancel();
            Assert.Null(Record.ExceptionAsync(async () => await stream.DisposeAsync()).GetAwaiter().GetResult());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        //[Test]
        public async Task Cancel_binary_export_when_not_consumed_and_then_Dispose()
        {
            await using var conn = await OpenConnectionAsync();
            // This must be large enough to cause Postgres to queue up CopyData messages.
            var exporter = conn.BeginBinaryExport("COPY (select md5(random()::text) as id from generate_series(1, 100000)) TO STDOUT BINARY");
            await exporter.StartRowAsync();
            await exporter.ReadAsync<string>();
            exporter.Cancel();
            Assert.Null(Record.ExceptionAsync(async () => await exporter.DisposeAsync()).GetAwaiter().GetResult());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        #endregion

        #region Text

        [SkippableTheory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Text_import(bool async)
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);
            const string line = "HELLO\t1\n";

            // Short write
            var writer = async
                ? await conn.BeginTextImportAsync($"COPY {table} (field_text, field_int4) FROM STDIN")
                : conn.BeginTextImport($"COPY {table} (field_text, field_int4) FROM STDIN");
            StateAssertions(conn);
            writer.Write(line);
            writer.Dispose();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table} WHERE field_int4=1"));
            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => writer.Write(line));
            }

            await conn.ExecuteNonQueryAsync($"TRUNCATE {table}");

            // Long (multi-buffer) write
            var iterations = OpenGaussWriteBuffer.MinimumSize / line.Length + 100;
            writer = async
                ? await conn.BeginTextImportAsync($"COPY {table} (field_text, field_int4) FROM STDIN")
                : conn.BeginTextImport($"COPY {table} (field_text, field_int4) FROM STDIN");
            for (var i = 0; i < iterations; i++)
                writer.Write(line);
            writer.Dispose();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(iterations, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table} WHERE field_int4=1"));
        }

        [SkippableFact]
        public async Task Cancel_text_import()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);

            var writer = (OpenGaussCopyTextWriter)conn.BeginTextImport($"COPY {table} (field_text, field_int4) FROM STDIN");
            writer.Write("HELLO\t1\n");
            writer.Cancel();
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Text_import_empty()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);

            using (conn.BeginTextImport($"COPY {table} (field_text, field_int4) FROM STDIN"))
            {
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(0, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableTheory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Text_export(bool async)
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);

            await conn.ExecuteNonQueryAsync($@"
CREATE  TABLE {table} (field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER);
INSERT INTO {table} (field_text, field_int4) VALUES ('HELLO', 1)");

            var chars = new char[30];

            // Short read
            var reader = async
                ? await conn.BeginTextExportAsync($"COPY {table} (field_text, field_int4) TO STDIN")
                : conn.BeginTextExport($"COPY {table} (field_text, field_int4) TO STDIN");
            StateAssertions(conn);
            Assert.Equal(8, reader.Read(chars, 0, chars.Length));
            Assert.Equal("HELLO\t1\n", new string(chars, 0, 8));
            Assert.Equal(0, reader.Read(chars, 0, chars.Length));
            Assert.Equal(0, reader.Read(chars, 0, chars.Length));
            reader.Dispose();
            {
                var __ex = Assert.Throws<ObjectDisposedException>(() => reader.Read(chars, 0, chars.Length));
            }

            await conn.ExecuteNonQueryAsync($"TRUNCATE {table}");
        }

        [SkippableTheory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Text_import_csv(bool async)
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id INT, name TEXT, note TEXT", out var table);

            var writer = async
                ? await conn.BeginTextImportAsync($"COPY {table} (id, name, note) FROM STDIN WITH (FORMAT csv, HEADER true)")
                : conn.BeginTextImport($"COPY {table} (id, name, note) FROM STDIN WITH (FORMAT csv, HEADER true)");
            writer.Write("id,name,note\r\n1,\"hello, world\",\"line \"\"quoted\"\"\"\r\n2,plain,\r\n");
            writer.Dispose();

            using var cmd = new OpenGaussCommand($"SELECT id, name, note FROM {table} ORDER BY id", conn);
            using var reader = await cmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(1, reader.GetInt32(0));
            Assert.Equal("hello, world", reader.GetString(1));
            Assert.Equal("line \"quoted\"", reader.GetString(2));
            Assert.True(await reader.ReadAsync());
            Assert.Equal(2, reader.GetInt32(0));
            Assert.Equal("plain", reader.GetString(1));
            Assert.True(reader.IsDBNull(2));
            Assert.False(await reader.ReadAsync());
        }

        [SkippableTheory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Text_export_csv(bool async)
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "id INT, name TEXT, note TEXT", out var table);
            await conn.ExecuteNonQueryAsync(
                $"INSERT INTO {table} (id, name, note) VALUES " +
                "(1, 'hello, world', 'line \"quoted\"'), (2, 'plain', NULL)");

            var reader = async
                ? await conn.BeginTextExportAsync($"COPY {table} (id, name, note) TO STDOUT WITH (FORMAT csv, HEADER true)")
                : conn.BeginTextExport($"COPY {table} (id, name, note) TO STDOUT WITH (FORMAT csv, HEADER true)");
            var csv = reader.ReadToEnd().Replace("\r\n", "\n");
            reader.Dispose();

            Assert.StartsWith("id,name,note\n", csv);
            Assert.Contains("1,\"hello, world\",\"line \"\"quoted\"\"\"\n", csv);
            Assert.Contains("2,plain,\n", csv);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        public async Task Dispose_in_middle_of_text_export()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await GetTempTableName(conn, out var table);

            await conn.ExecuteNonQueryAsync($@"
CREATE TABLE {table} (field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER);
INSERT INTO {table} (field_text, field_int4) VALUES ('HELLO', 1)");
            var reader = conn.BeginTextExport($"COPY {table} (field_text, field_int4) TO STDIN");
            reader.Dispose();
            // Make sure the connection is still OK
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_table_definition_text_import()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");
            using var conn = await OpenConnectionAsync();
            Assert.Throws<PostgresException>(() => conn.BeginTextImport("COPY table_is_not_exist (blob) FROM STDIN"));
            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_format_text_import()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);
            Assert.Throws<Exception>(() => conn.BeginTextImport($"COPY {table} (blob) FROM STDIN BINARY"));
            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_table_definition_text_export()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");
            using var conn = await OpenConnectionAsync();
            Assert.Throws<PostgresException>(() => conn.BeginTextExport("COPY table_is_not_exist (blob) TO STDOUT"));
            Assert.Equal(ConnectionState.Open, conn.FullState);
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2330")]
        public async Task Wrong_format_text_export()
        {
            if (IsMultiplexing)
                Skip.If(true, "Multiplexing: fails");
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "blob BYTEA", out var table);
            Assert.Throws<Exception>(() => conn.BeginTextExport($"COPY {table} (blob) TO STDOUT BINARY"));
            Assert.Equal(ConnectionState.Broken, conn.FullState);
        }

        [SkippableFact]
        public async Task Cancel_text_export_when_not_consumed_and_then_Dispose()
        {
            await using var conn = await OpenConnectionAsync();
            // This must be large enough to cause Postgres to queue up CopyData messages.
            var reader = (OpenGaussCopyTextReader)conn.BeginTextExport("COPY (select md5(random()::text) as id from generate_series(1, 100000)) TO STDOUT");
            var buffer = new char[32];
            await reader.ReadAsync(buffer, 0, buffer.Length);
            reader.Cancel();
            Assert.Null(Record.Exception(reader.Dispose));
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, await conn.ExecuteScalarAsync("SELECT 1"));
        }

        #endregion

        #region Other

        [SkippableFact]
        public async Task Prepended_messages()
        {
            using var conn = await OpenConnectionAsync();
            conn.BeginTransaction();
            await Text_import(async: false);
        }

        [SkippableFact]
        public async Task Undefined_table_throws()
        {
            using var conn = await OpenConnectionAsync();
            {
                var __ex = Assert.Throws<PostgresException>(() => conn.BeginBinaryImport("COPY undefined_table (field_text, field_int2) FROM STDIN BINARY"));
                Assert.Equal("42P01", __ex.SqlState);
            }

        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/621")]
        public async Task Close_during_copy_throws()
        {
            // TODO: Check no broken connections were returned to the pool
            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);
                conn.BeginBinaryImport($"COPY {table} (field_text, field_int4) FROM STDIN BINARY");
            }

            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);
                conn.BeginBinaryExport($"COPY {table} (field_text, field_int2) TO STDIN BINARY");
            }

            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);
                conn.BeginRawBinaryCopy($"COPY {table} (field_text, field_int4) FROM STDIN BINARY");
            }

            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);
                conn.BeginRawBinaryCopy($"COPY {table} (field_text, field_int4) TO STDIN BINARY");
            }

            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);
                conn.BeginTextImport($"COPY {table} (field_text, field_int4) FROM STDIN");
            }

            using (var conn = await OpenConnectionAsync())
            {
                await using var _ = await CreateTempTable(conn, "field_text TEXT, field_int2 SMALLINT, field_int4 INTEGER", out var table);
                conn.BeginTextExport($"COPY {table} (field_text, field_int4) TO STDIN");
            }
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/994")]
        public async Task Non_ascii_column_name()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "non_ascii_éè TEXT", out var table);
            using (conn.BeginBinaryImport($"COPY {table} (non_ascii_éè) FROM STDIN BINARY")) { }
        }

        [SkippableFact]
        [IssueLink("https://stackoverflow.com/questions/37431054/08p01-insufficient-data-left-in-message-for-nullable-datetime/37431464")]
        public async Task Write_null_values()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo1 INT, foo2 UUID, foo3 INT, foo4 UUID", out var table);

            using (var writer = conn.BeginBinaryImport($"COPY {table} (foo1, foo2, foo3, foo4) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(DBNull.Value, OpenGaussDbType.Integer);
                writer.Write((string?)null, OpenGaussDbType.Uuid);
                writer.Write(DBNull.Value);
                writer.Write((string?)null);
                var rowsWritten = writer.Complete();
                Assert.Equal((ulong)1, rowsWritten);
            }
            using (var cmd = new OpenGaussCommand($"SELECT foo1,foo2,foo3,foo4 FROM {table}", conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                Assert.True(reader.Read());
                for (var i = 0; i < reader.FieldCount; i++)
                    Assert.True(reader.IsDBNull(i));
            }
        }

        [SkippableFact]
        public async Task Write_different_types()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INT, bar INT[]", out var table);

            using (var writer = conn.BeginBinaryImport($"COPY {table} (foo, bar) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(3.0, OpenGaussDbType.Integer);
                writer.Write((object)new[] { 1, 2, 3 });
                writer.StartRow();
                writer.Write(3, OpenGaussDbType.Integer);
                writer.Write((object)new List<int> { 4, 5, 6 });
                var rowsWritten = writer.Complete();
                Assert.Equal((ulong)2, rowsWritten);
            }
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(2, await conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}"));
        }

        [SkippableFact]
        public async Task Within_transaction()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INT", out var table);

            using (var tx = conn.BeginTransaction())
            using (var writer = conn.BeginBinaryImport($"COPY {table} (foo) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(1);
                writer.Dispose();
                // Don't complete
                await tx.CommitAsync();
            }

            using (var tx = conn.BeginTransaction())
            using (var writer = conn.BeginBinaryImport($"COPY {table} (foo) FROM STDIN BINARY"))
            {
                writer.StartRow();
                writer.Write(2);
                writer.Complete();
                // Don't commit
            }

            using (var tx = conn.BeginTransaction())
            {
                using (var writer = conn.BeginBinaryImport($"COPY {table} (foo) FROM STDIN BINARY"))
                {
                    writer.StartRow();
                    writer.Write(3);
                    writer.Complete();
                }
                await tx.CommitAsync();
            }

            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(1, conn.ExecuteScalarAsync($"SELECT COUNT(*) FROM {table}").GetAwaiter().GetResult());
            OpenGaussConnector.Tests.TestUtil.AssertValueEqual(3, conn.ExecuteScalarAsync($"SELECT foo FROM {table}").GetAwaiter().GetResult());
        }


        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/4199")]
        public async Task Copy_is_not_supported_in_regular_command_execution()
        {
            using var conn = await OpenConnectionAsync();
            await using var _ = await CreateTempTable(conn, "foo INT", out var table);

            {
                var __ex = Assert.ThrowsAsync<NotSupportedException>(() => conn.ExecuteNonQueryAsync($@"
COPY {table} (foo) FROM stdin;
1
2
\.
")).GetAwaiter().GetResult();
            }

        }

        #endregion

        #region Utils

        /// <summary>
        /// Checks that the connector state is properly managed for COPY operations
        /// </summary>
        void StateAssertions(OpenGaussConnection conn)
        {
            Assert.Equal(ConnectorState.Copy, conn.Connector!.State);
            Assert.Equal(ConnectionState.Open, conn.State);
            Assert.Equal(ConnectionState.Open | ConnectionState.Fetching, conn.FullState);
            {
                var __ex = Assert.ThrowsAsync<OpenGaussOperationInProgressException>(async () => await conn.ExecuteScalarAsync("SELECT 1")).GetAwaiter().GetResult();
            }

        }

        #endregion

        public CopyTests(MultiplexingMode multiplexingMode) : base(multiplexingMode) { }
    }
    public class CopyTests_Case0 : CopyTests
    {
        public CopyTests_Case0() : base(MultiplexingMode.NonMultiplexing) { }
    }

    public class CopyTests_Case1 : CopyTests
    {
        public CopyTests_Case1() : base(MultiplexingMode.Multiplexing) { }
    }

}
