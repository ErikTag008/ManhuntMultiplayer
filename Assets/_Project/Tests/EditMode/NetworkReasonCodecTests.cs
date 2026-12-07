using NUnit.Framework;
using Project.Assets._Project._Scripts.Networking;

namespace Project.Assets._Project.Tests.EditMode
{
    public class NetworkReasonCodecTests
    {
        [Test]
        public void Encode_ThenDecode_GivesTheReasonBack()
        {
            Assert.IsTrue(NetworkReasonCodec.TryDecode(NetworkReasonCodec.Encode(NetworkReason.Kicked), out var reason, out var argument));
            Assert.AreEqual(NetworkReason.Kicked, reason);
            Assert.IsNull(argument);
        }

        [Test]
        public void Argument_KeepsSeparatorsAndEmptyText()
        {
            Assert.IsTrue(NetworkReasonCodec.TryDecode(NetworkReasonCodec.Encode(NetworkReason.MapMissing, "A|B map"), out var reason, out var argument));
            Assert.AreEqual(NetworkReason.MapMissing, reason);
            Assert.AreEqual("A|B map", argument);

            Assert.IsTrue(NetworkReasonCodec.TryDecode(NetworkReasonCodec.Encode(NetworkReason.MapBroken, string.Empty), out _, out argument));
            Assert.AreEqual(string.Empty, argument);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("Disconnected by the server")]
        [TestCase("#reason:")]
        [TestCase("#reason:Unknown")]
        [TestCase("#reason:3")]
        [TestCase("#reason:None")]
        [TestCase("#reason:kicked")]
        [TestCase("#reason:+3")]
        [TestCase("#reason: Kicked")]
        public void TextThatIsNotAReason_IsNotDecoded(string text)
        {
            Assert.IsFalse(NetworkReasonCodec.TryDecode(text, out var reason, out var argument));
            Assert.AreEqual(NetworkReason.None, reason);
            Assert.IsNull(argument);
        }
    }
}
