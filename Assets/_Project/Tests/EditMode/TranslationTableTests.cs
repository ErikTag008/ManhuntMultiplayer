using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace Project.Assets._Project.Tests.EditMode
{
    // Checks every string table against the source language, so a translation (imported from CSV or typed in Unity)
    // can't lose or invent a placeholder, or stop being formatted the way its source is.
    public class TranslationTableTests
    {
        // the name at the start of {name}, {0}, {seconds:0} or {count:plural:...}
        private static readonly Regex PlaceholderPattern = new(@"\{([A-Za-z0-9_]+)");

        [Test]
        public void EveryKey_HasSourceText()
        {
            var problems = new List<string>();
            foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
            {
                var sourceTable = GetSourceTable(collection);
                foreach (var key in collection.SharedData.Entries)
                {
                    var entry = sourceTable.GetEntry(key.Id);
                    if (entry == null || string.IsNullOrEmpty(entry.Value)) problems.Add($"{collection.TableCollectionName}/{key.Key}");
                }
            }

            Assert.IsEmpty(problems, "Keys without source-language text:\n" + string.Join("\n", problems));
        }

        [Test]
        public void Translations_KeepTheSourcePlaceholders()
        {
            var problems = new List<string>();
            foreach (var (collection, sourceEntry, entry) in GetTranslatedEntries())
            {
                var expected = GetPlaceholders(sourceEntry.Value, sourceEntry.IsSmart);
                var actual = GetPlaceholders(entry.Value, sourceEntry.IsSmart);
                if (!expected.SequenceEqual(actual)) problems.Add($"{collection.TableCollectionName}/{entry.Key} ({entry.Table.LocaleIdentifier.Code}): expected {{{string.Join(", ", expected)}}}, got {{{string.Join(", ", actual)}}}");
            }

            Assert.IsEmpty(problems, "Translations with different placeholders:\n" + string.Join("\n", problems));
        }

        [Test]
        public void Translations_AreSmartWhenTheSourceIs()
        {
            var problems = new List<string>();
            foreach (var (collection, sourceEntry, entry) in GetTranslatedEntries())
            {
                if (entry.IsSmart != sourceEntry.IsSmart) problems.Add($"{collection.TableCollectionName}/{entry.Key} ({entry.Table.LocaleIdentifier.Code})");
            }

            Assert.IsEmpty(problems, "Translations whose smart-string setting differs from the source (re-import the CSVs):\n" + string.Join("\n", problems));
        }

        private static IEnumerable<(StringTableCollection collection, StringTableEntry sourceEntry, StringTableEntry entry)> GetTranslatedEntries()
        {
            foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
            {
                var sourceTable = GetSourceTable(collection);
                foreach (var table in collection.StringTables.Where(table => table != sourceTable))
                {
                    foreach (var entry in table.Values)
                    {
                        if (string.IsNullOrEmpty(entry.Value)) continue;

                        var sourceEntry = sourceTable.GetEntry(entry.KeyId);
                        if (sourceEntry != null) yield return (collection, sourceEntry, entry);
                    }
                }
            }
        }

        private static StringTable GetSourceTable(StringTableCollection collection)
        {
            var sourceTable = collection.GetTable(LocalizationSettings.ProjectLocale.Identifier) as StringTable;
            Assert.IsNotNull(sourceTable, $"{collection.TableCollectionName} has no table for the project locale.");
            return sourceTable;
        }

        // Sorted, so a translation may reorder placeholders. A plain format must keep every "{0}" (a hint can show the key
        // twice); a smart string may repeat a name, since a language's plural adds "{count:plural:...}" next to "{count}".
        private static List<string> GetPlaceholders(string text, bool isSmart)
        {
            var names = PlaceholderPattern.Matches(text).Select(match => match.Groups[1].Value);
            if (isSmart) names = names.Distinct();
            return names.OrderBy(name => name, StringComparer.Ordinal).ToList();
        }
    }
}
