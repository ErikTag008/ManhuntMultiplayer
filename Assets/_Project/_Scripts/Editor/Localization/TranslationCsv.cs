using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.Localization.Plugins.CSV;
using UnityEditor.Localization.Plugins.CSV.Columns;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace Project.Assets._Project._Scripts.Editor.Localization
{
    // Hands string tables to translators as one CSV per table: Key, Id, Context (the key's shared comment), the source
    // language, then a text and a Notes column per translated language. Import reads back only the translated columns,
    // never the source text or the context, and only into keys that still exist.
    public static class TranslationCsv
    {
        private const string ExportPath = "Tools/Localization/Export Translation CSVs";
        private const string ImportPath = "Tools/Localization/Import Translation CSVs";
        private const string OpenFolderPath = "Tools/Localization/Open Translations Folder";
        private const string FolderPath = "Assets/_Project/Localization/Translations";
        private const string CsvExtension = ".csv";
        private const string KeyFieldName = "Key";
        private const string IdFieldName = "Id";
        private const string ContextFieldName = "Context";
        private const string NotesFieldSuffix = " Notes";
        private const string DialogTitle = "Translation CSVs";
        private const string DialogOk = "OK";
        private const string DialogImport = "Import";
        private const string DialogCancel = "Cancel";
        private const string SmartFlagsUndoName = "Copy Smart String Flags";

        // a BOM so spreadsheet apps open non-Latin text as UTF-8
        private static readonly Encoding CsvEncoding = new UTF8Encoding(true);

        [MenuItem(ExportPath)]
        private static void ExportFromMenu()
        {
            int count = ExportAll(FolderPath);
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog(DialogTitle, $"Exported {count} tables to {FolderPath}.", DialogOk);
        }

        [MenuItem(ImportPath)]
        private static void ImportFromMenu()
        {
            if (!EditorUtility.DisplayDialog(DialogTitle, $"Import the translated columns of every CSV in {FolderPath}? English text and context stay as they are.", DialogImport, DialogCancel)) return;

            string report = ImportAll(FolderPath);
            Debug.Log($"[{nameof(TranslationCsv)}] {report}");
            EditorUtility.DisplayDialog(DialogTitle, report, DialogOk);
        }

        [MenuItem(OpenFolderPath)]
        private static void OpenFolder()
        {
            Directory.CreateDirectory(FolderPath);
            EditorUtility.RevealInFinder(FolderPath);
        }

        public static int ExportAll(string folderPath)
        {
            Directory.CreateDirectory(folderPath);
            int count = 0;
            foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
            {
                using var writer = new StreamWriter(GetCsvPath(folderPath, collection), false, CsvEncoding);
                Csv.Export(writer, collection, CreateExportColumns(collection));
                count++;
            }

            return count;
        }

        public static string ImportAll(string folderPath)
        {
            var report = new StringBuilder();
            int importedCount = 0;
            foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
            {
                string path = GetCsvPath(folderPath, collection);
                if (!File.Exists(path)) continue;

                var keyColumns = new KnownKeyColumns(KeyFieldName, IdFieldName);
                var translatedBefore = GetTranslatedEntryIds(collection);
                using (var reader = new StreamReader(path, CsvEncoding))
                {
                    Csv.ImportInto(reader, collection, CreateImportColumns(collection, keyColumns), createUndo: true);
                }

                CopySmartFlags(collection);
                importedCount++;
                if (keyColumns.SkippedKeys.Count > 0) report.AppendLine($"{collection.TableCollectionName}: skipped unknown or repeated keys {string.Join(", ", keyColumns.SkippedKeys)}");

                // a blank cell in the CSV empties the translation it stands for
                translatedBefore.ExceptWith(GetTranslatedEntryIds(collection));
                if (translatedBefore.Count > 0) report.AppendLine($"{collection.TableCollectionName}: {translatedBefore.Count} translations cleared by blank cells");
            }

            report.Insert(0, $"Imported {importedCount} tables.\n");
            return report.ToString().TrimEnd();
        }

        private static List<CsvColumns> CreateExportColumns(StringTableCollection collection)
        {
            var columns = new List<CsvColumns>
            {
                new KeyIdColumns
                {
                    IncludeId = true,
                    IncludeSharedComments = true,
                    KeyFieldName = KeyFieldName,
                    IdFieldName = IdFieldName,
                    SharedCommentFieldName = ContextFieldName
                },
                CreateLocaleColumns(GetSourceLocale(), false)
            };

            foreach (var locale in GetTranslatedLocales(collection)) columns.Add(CreateLocaleColumns(locale, true));
            return columns;
        }

        private static List<CsvColumns> CreateImportColumns(StringTableCollection collection, KnownKeyColumns keyColumns)
        {
            var columns = new List<CsvColumns> { keyColumns };
            foreach (var locale in GetTranslatedLocales(collection)) columns.Add(CreateLocaleColumns(locale, true));
            return columns;
        }

        private static LocaleColumns CreateLocaleColumns(Locale locale, bool hasNotes) => new()
        {
            LocaleIdentifier = locale.Identifier,
            FieldName = locale.LocaleName,
            IncludeComments = hasNotes,
            CommentFieldName = locale.LocaleName + NotesFieldSuffix
        };

        private static Locale GetSourceLocale() => LocalizationSettings.ProjectLocale;

        private static IEnumerable<Locale> GetTranslatedLocales(StringTableCollection collection)
        {
            var sourceIdentifier = GetSourceLocale().Identifier;
            foreach (var table in collection.StringTables)
            {
                if (table.LocaleIdentifier == sourceIdentifier) continue;

                var locale = LocalizationEditorSettings.GetLocale(table.LocaleIdentifier);
                if (locale != null) yield return locale;
            }
        }

        private static HashSet<(LocaleIdentifier, long)> GetTranslatedEntryIds(StringTableCollection collection)
        {
            var ids = new HashSet<(LocaleIdentifier, long)>();
            var sourceIdentifier = GetSourceLocale().Identifier;
            foreach (var table in collection.StringTables)
            {
                if (table.LocaleIdentifier == sourceIdentifier) continue;

                foreach (var entry in table.Values)
                {
                    if (!string.IsNullOrEmpty(entry.Value)) ids.Add((table.LocaleIdentifier, entry.KeyId));
                }
            }

            return ids;
        }

        // a translation formats its placeholders only when it is a smart string like its source
        private static void CopySmartFlags(StringTableCollection collection)
        {
            if (collection.GetTable(GetSourceLocale().Identifier) is not StringTable sourceTable) return;

            Undo.RecordObjects(collection.StringTables.ToArray(), SmartFlagsUndoName);

            foreach (var table in collection.StringTables)
            {
                if (table == sourceTable) continue;

                foreach (var entry in table.Values)
                {
                    var sourceEntry = sourceTable.GetEntry(entry.KeyId);
                    bool isSmart = sourceEntry != null && sourceEntry.IsSmart;
                    if (entry.IsSmart == isSmart) continue;

                    entry.IsSmart = isSmart;
                    EditorUtility.SetDirty(table);
                }
            }

            AssetDatabase.SaveAssets();
        }

        private static string GetCsvPath(string folderPath, StringTableCollection collection) => Path.Combine(folderPath, collection.TableCollectionName + CsvExtension);
    }
}
