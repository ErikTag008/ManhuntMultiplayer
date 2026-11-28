using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;

namespace Project.Assets._Project._Scripts.Networking
{
    // Local mode has no Workshop: only the maps in the local library folder exist
    public class DisabledWorkshopMapService : IWorkshopMapService
    {
        private static readonly WorkshopMapFolder[] NoMaps = Array.Empty<WorkshopMapFolder>();

        public event Action OnInstalledMapsChanged { add { } remove { } }

        public bool IsAvailable => false;
        public IReadOnlyList<WorkshopMapFolder> InstalledMaps => NoMaps;

        public UniTask RefreshSubscribed(CancellationToken token) => UniTask.CompletedTask;

        public UniTask<bool> Download(ulong itemId, Action<float> onProgress, CancellationToken token) => UniTask.FromResult(false);
    }
}
