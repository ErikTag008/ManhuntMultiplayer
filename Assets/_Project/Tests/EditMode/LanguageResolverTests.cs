using NUnit.Framework;
using Project.Assets._Project._Scripts.Languages;
using UnityEngine;

namespace Project.Tests.EditMode
{
    public class LanguageResolverTests
    {
        private static readonly string[] Selectable = { "en", "de", "pt-BR", "en-XA" };
        private static readonly string[] Automatic = { "en", "de", "pt-BR" };
        private const string Fallback = "en";

        [Test]
        public void Resolve_SavedChoiceWins()
        {
            Assert.AreEqual("de", LanguageResolver.Resolve("de", new[] { "pt-BR" }, Selectable, Automatic, Fallback));
        }

        [Test]
        public void Resolve_SavedPseudoLocaleIsKept()
        {
            Assert.AreEqual("en-XA", LanguageResolver.Resolve("en-XA", new[] { "de" }, Selectable, Automatic, Fallback));
        }

        [Test]
        public void Resolve_UnknownSavedCodeFallsToPreferred()
        {
            Assert.AreEqual("de", LanguageResolver.Resolve("ja", new[] { "de" }, Selectable, Automatic, Fallback));
        }

        [Test]
        public void Resolve_PlatformBeforeSystem()
        {
            Assert.AreEqual("pt-BR", LanguageResolver.Resolve(string.Empty, new[] { "pt-BR", "de" }, Selectable, Automatic, Fallback));
        }

        [Test]
        public void Resolve_SameLanguageOtherRegionMatches()
        {
            Assert.AreEqual("pt-BR", LanguageResolver.Resolve(string.Empty, new[] { "pt" }, Selectable, Automatic, Fallback));
        }

        [Test]
        public void Resolve_AutomaticNeverPicksPseudoLocale()
        {
            Assert.AreEqual("en", LanguageResolver.Resolve(string.Empty, new[] { "en-XA" }, Selectable, Automatic, Fallback));
        }

        [Test]
        public void Resolve_NoMatchUsesFallback()
        {
            Assert.AreEqual("en", LanguageResolver.Resolve(null, new[] { "ja", "ko" }, Selectable, Automatic, Fallback));
        }

        [Test]
        public void Resolve_MissingFallbackUsesFirstLocale()
        {
            Assert.AreEqual("de", LanguageResolver.Resolve(null, new string[0], Selectable, new[] { "de", "pt-BR" }, Fallback));
        }

        [Test]
        public void Resolve_NoLocalesReturnsNull()
        {
            Assert.IsNull(LanguageResolver.Resolve("de", new[] { "de" }, new string[0], new string[0], Fallback));
        }

        [Test]
        public void TryGetLocaleCode_MapsSteamLanguagesIgnoringCase()
        {
            var settings = ScriptableObject.CreateInstance<LanguageSettings>();

            Assert.IsTrue(settings.TryGetLocaleCode("schinese", out string chinese));
            Assert.AreEqual("zh-Hans", chinese);
            Assert.IsTrue(settings.TryGetLocaleCode("Brazilian", out string portuguese));
            Assert.AreEqual("pt-BR", portuguese);
            Assert.IsFalse(settings.TryGetLocaleCode("klingon", out _));
            Assert.IsFalse(settings.TryGetLocaleCode(null, out _));

            Object.DestroyImmediate(settings);
        }
    }
}
