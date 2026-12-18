using System;
using System.Text;
using NUnit.Framework;
using OpenGaussConnector.Util;

namespace OpenGaussConnector.Tests
{
    [TestFixture]
    public class SM3DigestTests
    {
        [Test]
        public void Sm3_matches_the_GB_T_32905_abc_vector()
        {
            var digest = SM3Digest.Hash(Encoding.ASCII.GetBytes("abc"));
            Assert.That(BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant(),
                Is.EqualTo("66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0"));
        }
    }
}
