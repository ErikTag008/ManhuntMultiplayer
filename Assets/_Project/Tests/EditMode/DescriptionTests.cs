using NUnit.Framework;
using Project.Assets._Project._Scripts.Cosmetics;
using Project.Assets._Project._Scripts.Networking;
using Project.Assets._Project._Scripts.Player.Abilities;
using Project.Assets._Project._Scripts.Player.Drops;
using Project.Assets._Project._Scripts.Player.Emotes;
using Project.Assets._Project._Scripts.SceneFlow;
using Project.Assets._Project._Scripts.UI.HUD;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace Project.Assets._Project.Tests.EditMode
{
    public class DescriptionTests
    {
        private const string EnglishCode = "en";
        private const string SecondsArgument = "seconds";
        private const string KeyPlaceholder = "E";

        [Test]
        public void DropCatalogEffects_AllHaveEnglishNameAndFormattableDescription()
        {
            foreach (var catalog in LoadAll<DropCatalog>())
            {
                foreach (var effect in catalog.Effects)
                {
                    if (effect == null) continue;

                    AssertHasEnglishText(effect.DisplayName, $"{effect.name} name");
                    AssertFormatsSeconds(effect.Description, effect.DurationInSeconds, $"{effect.name} description");
                }
            }
        }

        [Test]
        public void AbilityCatalogAbilities_AllHaveEnglishNameReadyHintAndFormattableDescription()
        {
            foreach (var catalog in LoadAll<AbilityCatalog>())
            {
                foreach (var ability in catalog.Abilities)
                {
                    if (ability == null) continue;

                    AssertHasEnglishText(ability.DisplayName, $"{ability.name} name");
                    AssertHasEnglishText(ability.ReadyHint, $"{ability.name} ready hint");
                    Assert.DoesNotThrow(() => string.Format(GetEnglishEntry(ability.ReadyHint).Value, KeyPlaceholder), $"{ability.name} ready hint");
                    AssertFormatsSeconds(ability.Description, ability.ActiveDurationInSeconds, $"{ability.name} description");
                }
            }
        }

        [Test]
        public void EmoteCatalogEmotes_AllHaveEnglishName()
        {
            foreach (var catalog in LoadAll<EmoteCatalog>())
            {
                foreach (var emote in catalog.Emotes)
                {
                    if (emote != null) AssertHasEnglishText(emote.DisplayName, $"{emote.name} name");
                }
            }
        }

        [Test]
        public void CosmeticsMapsAndDefaultLobbyName_AllHaveEnglishText()
        {
            foreach (var item in LoadAll<CosmeticItem>()) AssertHasEnglishText(item.DisplayName, $"{item.name} name");
            foreach (var map in LoadAll<MapDefinition>()) AssertHasEnglishText(map.DisplayName, $"{map.name} name");
            foreach (var data in LoadAll<LobbyConfigData>()) AssertHasEnglishText(data.DefaultName, $"{data.name} default name");
        }

        [Test]
        public void GameHUDState_NotifyDropTaken_PassesNameDescriptionAndGoodness()
        {
            var state = new GameHUDState();
            string takenName = null;
            string takenDescription = null;
            bool takenIsGood = true;
            state.OnDropTaken += (effectName, description, isGood) =>
            {
                takenName = effectName;
                takenDescription = description;
                takenIsGood = isGood;
            };

            state.NotifyDropTaken("Revealed", "Catchers see you through walls for 8 s", false);

            Assert.AreEqual("Revealed", takenName);
            Assert.AreEqual("Catchers see you through walls for 8 s", takenDescription);
            Assert.IsFalse(takenIsGood);
        }

        [Test]
        public void GameHUDState_SetSpectating_RaisesOnlyOnChange()
        {
            var state = new GameHUDState();
            int raisedCount = 0;
            state.OnSpectatingChanged += () => raisedCount++;

            state.SetSpectating(true);
            state.SetSpectating(true);
            state.SetSpectating(false);

            Assert.AreEqual(2, raisedCount);
            Assert.IsFalse(state.IsSpectating);
        }

        private static void AssertHasEnglishText(LocalizedString text, string label)
        {
            Assert.IsFalse(text.IsEmpty, $"{label} has no table entry");
            var entry = GetEnglishEntry(text);
            Assert.IsNotNull(entry, $"{label} is missing from the English table");
            Assert.IsFalse(string.IsNullOrWhiteSpace(entry.Value), $"{label} is empty in English");
        }

        private static void AssertFormatsSeconds(LocalizedString text, float seconds, string label)
        {
            AssertHasEnglishText(text, label);
            var arguments = new Dictionary<string, object> { [SecondsArgument] = seconds };
            string formatted = GetEnglishEntry(text).GetLocalizedString(arguments);
            Assert.IsFalse(formatted.Contains("{"), $"{label} left a placeholder: {formatted}");
        }

        private static StringTableEntry GetEnglishEntry(LocalizedString text)
        {
            var collection = LocalizationEditorSettings.GetStringTableCollection(text.TableReference);
            Assert.IsNotNull(collection, $"no table {text.TableReference}");
            var table = (StringTable)collection.GetTable(new LocaleIdentifier(EnglishCode));
            return table.GetEntryFromReference(text.TableEntryReference);
        }

        private static T[] LoadAll<T>() where T : Object
        {
            string[] guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");
            var assets = new T[guids.Length];
            for (int i = 0; i < guids.Length; i++) assets[i] = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[i]));
            return assets;
        }
    }
}
