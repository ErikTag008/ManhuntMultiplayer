using Cysharp.Threading.Tasks;
using Steamworks;
using Steamworks.Data;
using Steamworks.Ugc;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Project.Assets._Project._Scripts.Networking
{
    // Subscribed Workshop maps through Steam UGC. Steam keeps installed items in its own workshop folder,
    // so nothing is copied: the map library scans each item's install folder.
    public class SteamWorkshopMapService : IWorkshopMapService
    {
        // a copy still waiting for its update; its version is unknown, so it never claims to be the latest
        private const long UnknownUpdatedUnixSeconds = 0;

        private readonly SteamPlatform _steamPlatform;
        private readonly WorkshopSettings _settings;
        private readonly List<WorkshopMapFolder> _installedMaps = new();

        public event Action OnInstalledMapsChanged;

        public SteamWorkshopMapService(SteamPlatform steamPlatform, WorkshopSettings settings)
        {
            _steamPlatform = steamPlatform;
            _settings = settings;
        }

        public bool IsAvailable => _steamPlatform.IsReady;
        public IReadOnlyList<WorkshopMapFolder> InstalledMaps => _installedMaps;

        public async UniTask RefreshSubscribed(CancellationToken token)
        {
            if (!IsAvailable) return;

            var subscribedItems = new List<Item>();
            await FetchSubscribedItems(subscribedItems, token);
            // the maps already on disk show up now, before any slow download
            RebuildInstalledMaps(subscribedItems);

            bool hasDownloaded = false;
            foreach (var item in subscribedItems)
            {
                if (item.IsInstalled && !item.NeedsUpdate) continue;

                // Steam updates subscribed items on its own, but only when it gets to them; the map list needs them now
                if (await TryDownload(item.Id, null, token)) hasDownloaded = true;
                else EUtils.Logger.LogWarning($"[SteamWorkshopMapService] Workshop map {item.Id.Value} ({item.Title}) didn't download.");
            }

            if (hasDownloaded) RebuildInstalledMaps(subscribedItems);
        }

        public async UniTask<bool> Download(ulong itemId, Action<float> onProgress, CancellationToken token)
        {
            if (!IsAvailable) return false;

            var fileId = new PublishedFileId { Value = itemId };
            var details = await SteamUGC.QueryFileAsync(fileId).AsUniTask();
            token.ThrowIfCancellationRequested();
            if (!details.HasValue || !details.Value.HasTag(_settings.MapTag))
            {
                EUtils.Logger.LogWarning($"[SteamWorkshopMapService] Workshop item {itemId} isn't a map this game can find.");
                return false;
            }

            var item = details.Value;
            // subscribed, so Steam keeps it updated and it shows in the main menu's map list from now on
            if (!item.IsSubscribed && !await item.Subscribe().AsUniTask())
            {
                EUtils.Logger.LogWarning($"[SteamWorkshopMapService] Couldn't subscribe to Workshop map {itemId}; downloading it anyway.");
            }
            token.ThrowIfCancellationRequested();

            if (!await TryDownload(fileId, onProgress, token)) return false;
            if (!TryReplaceInstalled(item)) return false;

            OnInstalledMapsChanged?.Invoke();
            return true;
        }

        private async UniTask FetchSubscribedItems(List<Item> results, CancellationToken token)
        {
            var query = Query.Items
                .WhereUserSubscribed(SteamClient.SteamId)
                .WithTag(_settings.MapTag);

            for (int pageNumber = 1; pageNumber <= _settings.MaxSubscribedPages; pageNumber++)
            {
                var page = await query.GetPageAsync(pageNumber).AsUniTask();
                token.ThrowIfCancellationRequested();
                if (!page.HasValue) return;

                using var result = page.Value;
                foreach (var item in result.Entries) results.Add(item);
                if (result.ResultCount == 0 || results.Count >= result.TotalCount) return;
            }
        }

        // Facepunch only times a download out when it gets no token, so an item that never installs needs a timeout of its own
        private async UniTask<bool> TryDownload(PublishedFileId fileId, Action<float> onProgress, CancellationToken token)
        {
            using var timeoutCTS = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCTS.CancelAfter(TimeSpan.FromSeconds(_settings.DownloadTimeoutInSeconds));
            bool isDownloaded;
            try
            {
                isDownloaded = await SteamUGC.DownloadAsync(fileId, onProgress, _settings.DownloadPollIntervalInMilliseconds, timeoutCTS.Token).AsUniTask();
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                isDownloaded = false;
            }

            token.ThrowIfCancellationRequested();
            if (timeoutCTS.IsCancellationRequested) EUtils.Logger.LogWarning($"[SteamWorkshopMapService] Workshop map {fileId.Value} timed out.");
            return isDownloaded && !timeoutCTS.IsCancellationRequested;
        }

        private void RebuildInstalledMaps(List<Item> subscribedItems)
        {
            _installedMaps.Clear();
            foreach (var item in subscribedItems) TryAddInstalled(item);
            EUtils.Logger.Log($"[SteamWorkshopMapService] {_installedMaps.Count} of {subscribedItems.Count} subscribed Workshop maps are installed.");
            OnInstalledMapsChanged?.Invoke();
        }

        private bool TryReplaceInstalled(Item item)
        {
            for (int i = _installedMaps.Count - 1; i >= 0; i--)
            {
                if (_installedMaps[i].ItemId == item.Id.Value) _installedMaps.RemoveAt(i);
            }

            return TryAddInstalled(item);
        }

        // Directory is only set once the item is on disk
        private bool TryAddInstalled(Item item)
        {
            string folderPath = item.Directory;
            if (!item.IsInstalled || string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) return false;

            long updatedUnixSeconds = item.NeedsUpdate ? UnknownUpdatedUnixSeconds : ToUnixSeconds(item.Updated);
            _installedMaps.Add(new WorkshopMapFolder(item.Id.Value, folderPath, updatedUnixSeconds));
            return true;
        }

        // Facepunch converts Steam's Unix time without a local-time shift, so the difference is the same on every machine
        private static long ToUnixSeconds(DateTime time) => (long)(time - DateTime.UnixEpoch).TotalSeconds;
    }
}
