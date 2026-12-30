using System;
using System.Linq;
using System.Text;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class LargeObjectTests : TestBase
    {
        [Fact]
        public void Test()
        {
            using var conn = OpenConnection();
            using var transaction = conn.BeginTransaction();
            var manager = new OpenGaussLargeObjectManager(conn);
            var expected64BitSupport = conn.OpenGaussVersion is not null || conn.PostgreSqlVersion >= new Version(9, 3);
            Assert.Equal(expected64BitSupport, manager.Has64BitSupport);
            var oid = manager.Create();
            using (var stream = manager.OpenReadWrite(oid))
            {
                Assert.Equal(manager.Has64BitSupport, stream.Has64BitSupport);
                var buf = Encoding.UTF8.GetBytes("Hello");
                stream.Write(buf, 0, buf.Length);
                stream.Seek(0, System.IO.SeekOrigin.Begin);
                var buf2 = new byte[buf.Length];
                stream.Read(buf2, 0, buf2.Length);
                Assert.True(buf.SequenceEqual(buf2));

                Assert.Equal(5, stream.Position);

                Assert.Equal(5, stream.Length);

                stream.Seek(-1, System.IO.SeekOrigin.Current);
                Assert.Equal((int)'o', stream.ReadByte());

                manager.MaxTransferBlockSize = 3;

                stream.Write(buf, 0, buf.Length);
                stream.Seek(-5, System.IO.SeekOrigin.End);
                var buf3 = new byte[100];
                Assert.Equal(5, stream.Read(buf3, 0, 100));
                Assert.True(buf.SequenceEqual(buf3.Take(5)));

                stream.SetLength(43);
                Assert.Equal(43, stream.Length);
            }

            manager.Unlink(oid);

            transaction.Rollback();
        }

        [Fact]
        public void Seek_uses_64_bit_offset_when_supported()
        {
            using var conn = OpenConnection();
            using var transaction = conn.BeginTransaction();
            var manager = new OpenGaussLargeObjectManager(conn);
            if (!manager.Has64BitSupport)
                Assert.Skip("Server does not expose the 64-bit large-object functions.");

            var oid = manager.Create();
            try
            {
                using (var stream = manager.OpenReadWrite(oid))
                {
                    Assert.True(stream.Has64BitSupport);
                    const long offset = 3_000_000_000L;
                    Assert.Equal(offset, stream.Seek(offset, System.IO.SeekOrigin.Begin));
                    Assert.Equal(offset, stream.Position);
                    Assert.Equal(0, stream.Seek(0, System.IO.SeekOrigin.Begin));
                }

                manager.Unlink(oid);
            }
            finally
            {
                transaction.Rollback();
            }
        }
    }
}
