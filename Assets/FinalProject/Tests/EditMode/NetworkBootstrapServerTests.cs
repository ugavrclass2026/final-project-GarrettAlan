using FinalProject.Networking;
using NUnit.Framework;

namespace FinalProject.Tests
{
    // Task 40: the VelNet server comes from a git-ignored "host:port" file, not from the repo.
    public class NetworkBootstrapServerTests
    {
        [Test]
        public void HostAndPort_Parsed()
        {
            Assert.IsTrue(NetworkBootstrap.TryParseServer("example.org:5000", out var host, out var port));
            Assert.AreEqual("example.org", host);
            Assert.AreEqual(5000, port);
        }

        [Test]
        public void WhitespaceAndTrailingLines_Ignored()
        {
            Assert.IsTrue(NetworkBootstrap.TryParseServer("  10.0.0.5 : 5002 \r\n# comment\n", out var host, out var port));
            Assert.AreEqual("10.0.0.5", host);
            Assert.AreEqual(5002, port);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("example.org")]
        [TestCase("example.org:")]
        [TestCase(":5000")]
        [TestCase("example.org:abc")]
        [TestCase("example.org:70000")]
        public void Invalid_Rejected(string text)
        {
            Assert.IsFalse(NetworkBootstrap.TryParseServer(text, out _, out _));
        }
    }
}
