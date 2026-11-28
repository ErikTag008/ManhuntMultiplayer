namespace Project.Assets._Project._Scripts.Networking
{
    // A Workshop item installed on this machine; its folder holds the same files a local library map has
    public readonly struct WorkshopMapFolder
    {
        public readonly ulong ItemId;
        public readonly string FolderPath;
        // when the item's latest version was published, in seconds since the Unix epoch
        public readonly long UpdatedUnixSeconds;

        public WorkshopMapFolder(ulong itemId, string folderPath, long updatedUnixSeconds)
        {
            ItemId = itemId;
            FolderPath = folderPath;
            UpdatedUnixSeconds = updatedUnixSeconds;
        }
    }
}
