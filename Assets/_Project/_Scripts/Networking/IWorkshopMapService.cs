using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;

namespace Project.Assets._Project._Scripts.Networking
{
    // The Workshop maps this player is subscribed to and has installed. Steam does the downloading; the map library scans the folders.
    public interface IWorkshopMapService
    {
        // the installed folders changed, so the map library needs a rescan
        event Action OnInstalledMapsChanged;

        // false outside Steam mode or when Steam failed to start
        bool IsAvailable { get; }
        IReadOnlyList<WorkshopMapFolder> InstalledMaps { get; }

        // Lists the subscribed maps and brings outdated or missing ones up to date
        UniTask RefreshSubscribed(CancellationToken token);

        // Subscribes to the item and downloads it; progress runs from 0 to 1. False when it can't be downloaded.
        UniTask<bool> Download(ulong itemId, Action<float> onProgress, CancellationToken token);
    }
}
