using System;
using System.Text;
using Xunit;
using OpenGaussConnector.Util;

namespace OpenGaussConnector.Tests
{
    public class SM3DigestTests
    {
        [SkippableFact]
        public void Sm3_matches_the_GB_T_32905_abc_vector()
        {
            var digest = SM3Digest.Hash(Encoding.ASCII.GetBytes("abc"));
            Assert.Equal("66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0", BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant());
        }
    }
}
