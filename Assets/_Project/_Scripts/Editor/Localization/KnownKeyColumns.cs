using CsvHelper;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor.Localization;
using UnityEditor.Localization.Plugins.CSV.Columns;
using UnityEngine.Localization.Tables;

namespace Project.Assets._Project._Scripts.Editor.Localization
{
    // The key column for importing translations: a row only lands on a key that still exists with the same id and name,
    // so an old CSV can't bring back deleted keys or rename keys, and a key repeated in the CSV lands once.
    // Skipped rows are collected for the import report.
    public class KnownKeyColumns : CsvColumns, IKeyColumn
    {
        private readonly string _keyFieldName;
        private readonly string _idFieldName;
        private readonly List<string> _skippedKeys = new();
        private readonly HashSet<long> _readIds = new();

        private SharedTableData _sharedTableData;
        private int _keyFieldIndex;
        private int _idFieldIndex;

        public IReadOnlyList<string> SkippedKeys => _skippedKeys;

        public KnownKeyColumns(string keyFieldName, string idFieldName)
        {
            _keyFieldName = keyFieldName;
            _idFieldName = idFieldName;
        }

        public override void ReadBegin(StringTableCollection collection, CsvReader csvReader)
        {
            _sharedTableData = collection.SharedData;
            _skippedKeys.Clear();
            _readIds.Clear();
            _keyFieldIndex = csvReader.GetFieldIndex(_keyFieldName, isTryGet: true);
            _idFieldIndex = csvReader.GetFieldIndex(_idFieldName, isTryGet: true);
            if (_keyFieldIndex == -1) throw new InvalidDataException($"The CSV has no '{_keyFieldName}' column.");
        }

        public override void ReadEnd(StringTableCollection collection) => _sharedTableData = null;

        public SharedTableData.SharedTableEntry ReadKey(CsvReader reader)
        {
            string keyName = reader.GetField(_keyFieldIndex);
            if (string.IsNullOrEmpty(keyName)) return null;

            long id = 0;
            bool hasId = _idFieldIndex != -1 && reader.TryGetField(_idFieldIndex, out id);
            var entry = hasId ? _sharedTableData.GetEntry(id) : _sharedTableData.GetEntry(keyName);
            // the package rebuilds the key list from the returned entries, so a repeat would duplicate the key
            if (entry != null && entry.Key == keyName && _readIds.Add(entry.Id)) return entry;

            _skippedKeys.Add(keyName);
            return null;
        }

        public override void ReadRow(SharedTableData.SharedTableEntry keyEntry, CsvReader reader) { }

        // only used for importing; exports write keys with the package's KeyIdColumns
        public override void WriteBegin(StringTableCollection collection, CsvWriter csvWriter) => throw new NotSupportedException();

        public override void WriteRow(SharedTableData.SharedTableEntry keyEntry, IList<StringTableEntry> tableEntries, CsvWriter writer) => throw new NotSupportedException();
    }
}
