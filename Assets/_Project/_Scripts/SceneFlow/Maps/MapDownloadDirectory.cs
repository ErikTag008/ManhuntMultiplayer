using Project.Assets._Project._Scripts.Networking;
using System;
using System.Collections.Generic;

namespace Project.Assets._Project._Scripts.SceneFlow.Maps
{
    // Every connected client's Workshop map downloads, as the server syncs them (MapDownloadSync); the same on every instance
    public class MapDownloadDirectory
    {
        private readonly List<MapDownloadState> _states = new();

        public event Action OnChanged;

        public IReadOnlyList<MapDownloadState> States => _states;

        public void SetStates(IEnumerable<MapDownloadState> states)
        {
            _states.Clear();
            _states.AddRange(states);
            OnChanged?.Invoke();
        }

        public void Clear()
        {
            if (_states.Count == 0) return;

            _states.Clear();
            OnChanged?.Invoke();
        }

        public bool TryGetState(ulong clientId, int mapIndex, out MapDownloadState state)
        {
            foreach (var candidate in _states)
            {
                if (candidate.ClientId != clientId || candidate.MapIndex != mapIndex) continue;

                state = candidate;
                return true;
            }

            state = default;
            return false;
        }

        public bool IsDownloading(ulong clientId, int mapIndex) =>
            TryGetState(clientId, mapIndex, out var state) && state.Status == MapDownloadStatus.Downloading;

        // how many clients are downloading the map, and the lowest percent among them (0 when none is)
        public int CountDownloading(int mapIndex, out int lowestPercent) => CountDownloading(mapIndex, null, out lowestPercent);

        public int CountOthersDownloading(int mapIndex, ulong clientId, out int lowestPercent) => CountDownloading(mapIndex, clientId, out lowestPercent);

        private int CountDownloading(int mapIndex, ulong? ignoredClientId, out int lowestPercent)
        {
            int count = 0;
            lowestPercent = MapDownloadState.MaxPercent;
            foreach (var state in _states)
            {
                if (state.MapIndex != mapIndex || state.Status != MapDownloadStatus.Downloading || state.ClientId == ignoredClientId) continue;

                count++;
                lowestPercent = Math.Min(lowestPercent, state.Percent);
            }

            if (count == 0) lowestPercent = 0;
            return count;
        }
    }
}
