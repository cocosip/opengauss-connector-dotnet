using System.Threading.Tasks;
using System.IO;
using OpenGaussConnector.Internal;
using OpenGaussConnector.Util;
using Xunit;

namespace OpenGaussConnector.Tests
{
    public class WriteBufferTests
     : IAsyncLifetime
    {
        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/1275")]
        public void Write_zero_characters()
        {
            // Fill up the buffer entirely
            WriteBuffer.WriteBytes(new byte[WriteBuffer.Size], 0, WriteBuffer.Size);
            Assert.Equal(0, WriteBuffer.WriteSpaceLeft);

            int charsUsed;
            bool completed;
            WriteBuffer.WriteStringChunked("hello", 0, 5, true, out charsUsed, out completed);
            Assert.Equal(0, charsUsed);
            Assert.False(completed);
            WriteBuffer.WriteStringChunked("hello".ToCharArray(), 0, 5, true, out charsUsed, out completed);
            Assert.Equal(0, charsUsed);
            Assert.False(completed);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2849")]
        public void Chunked_string_encoding_fits()
        {
            WriteBuffer.WriteBytes(new byte[WriteBuffer.Size - 1], 0, WriteBuffer.Size - 1);
            Assert.Equal(1, WriteBuffer.WriteSpaceLeft);

            var charsUsed = 1;
            var completed = true;
            // This unicode character is three bytes when encoded in UTF8
            Assert.Null(Record.Exception(() => WriteBuffer.WriteStringChunked("\uD55C", 0, 1, true, out charsUsed, out completed)));
            Assert.Equal(0, charsUsed);
            Assert.False(completed);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/2849")]
        public void Chunked_byte_array_encoding_fits()
        {
            WriteBuffer.WriteBytes(new byte[WriteBuffer.Size - 1], 0, WriteBuffer.Size - 1);
            Assert.Equal(1, WriteBuffer.WriteSpaceLeft);

            var charsUsed = 1;
            var completed = true;
            // This unicode character is three bytes when encoded in UTF8
            Assert.Null(Record.Exception(() => WriteBuffer.WriteStringChunked("\uD55C".ToCharArray(), 0, 1, true, out charsUsed, out completed)));
            Assert.Equal(0, charsUsed);
            Assert.False(completed);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3733")]
        public void Chunked_string_encoding_fits_with_surrogates()
        {
            WriteBuffer.WriteBytes(new byte[WriteBuffer.Size - 1]);
            Assert.Equal(1, WriteBuffer.WriteSpaceLeft);

            var charsUsed = 1;
            var completed = true;
            var cyclone = "🌀";

            Assert.Null(Record.Exception(() => WriteBuffer.WriteStringChunked(cyclone, 0, cyclone.Length, true, out charsUsed, out completed)));
            Assert.Equal(0, charsUsed);
            Assert.False(completed);
        }

        [SkippableFact]
        [IssueLink("https://github.com/opengauss/opengauss/issues/3733")]
        public void Chunked_char_array_encoding_fits_with_surrogates()
        {
            WriteBuffer.WriteBytes(new byte[WriteBuffer.Size - 1]);
            Assert.Equal(1, WriteBuffer.WriteSpaceLeft);

            var charsUsed = 1;
            var completed = true;
            var cyclone = "🌀";

            Assert.Null(Record.Exception(() => WriteBuffer.WriteStringChunked(cyclone.ToCharArray(), 0, cyclone.Length, true, out charsUsed, out completed)));
            Assert.Equal(0, charsUsed);
            Assert.False(completed);
        }

#pragma warning disable CS8625
        public void SetUp()
        {
            Underlying = new MemoryStream();
            WriteBuffer = new OpenGaussWriteBuffer(null, Underlying, null, OpenGaussReadBuffer.DefaultSize, PGUtil.UTF8Encoding);
        }
#pragma warning restore CS8625

        // ReSharper disable once InconsistentNaming
        OpenGaussWriteBuffer WriteBuffer = default!;
        // ReSharper disable once InconsistentNaming
        MemoryStream Underlying = default!;

        public Task InitializeAsync()
        {
            SetUp();
            return Task.CompletedTask;
        }

        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }
    }
}
