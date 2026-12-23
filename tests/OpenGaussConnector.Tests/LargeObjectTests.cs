using System.Linq;
using System.Text;
using Xunit;
using OpenGaussConnector;

namespace OpenGaussConnector.Tests
{
    public class LargeObjectTests : TestBase
    {
        [SkippableFact]
        public void Test()
        {
            using var conn = OpenConnection();
            using var transaction = conn.BeginTransaction();
            var manager = new OpenGaussLargeObjectManager(conn);
            var oid = manager.Create();
            using (var stream = manager.OpenReadWrite(oid))
            {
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
    }
}
