using NUnit.Framework;
using Project.Assets._Project._Scripts.Networking;

namespace Project.Assets._Project.Tests.EditMode
{
    public class LobbyMapKeyTests
    {
        [Test]
        public void BuiltInMap_KeyGivesItsIndexBack()
        {
            var key = LobbyMapKey.From(MapListing.BuiltIn(2, "Woods"));

            Assert.IsTrue(LobbyMapKey.TryGetBuiltInIndex(key, out int index));
            Assert.AreEqual(2, index);
        }

        [Test]
        public void BuiltInMap_KeyIgnoresTheName()
        {
            Assert.AreEqual(LobbyMapKey.From(MapListing.BuiltIn(1, "Town")), LobbyMapKey.From(MapListing.BuiltIn(1, "Stadt")));
        }

        [Test]
        public void BundleMap_IsKeyedByIdAndIsNotBuiltIn()
        {
            var key = LobbyMapKey.From(MapListing.Bundle("my_map", "My Map", "hash"));

            Assert.AreEqual(LobbyMapKey.From(MapListing.Bundle("my_map", "Other title", "other_hash")), key);
            Assert.IsFalse(LobbyMapKey.TryGetBuiltInIndex(key, out _));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("Woods")]
        [TestCase("builtin:x")]
        public void KeyWithoutABuiltInIndex_IsNotBuiltIn(string key)
        {
            Assert.IsFalse(LobbyMapKey.TryGetBuiltInIndex(key, out _));
        }
    }
}
