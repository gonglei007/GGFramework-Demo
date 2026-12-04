namespace GGFramework.Demo
{
    // Attached to the showcase as a scoped downloader, never as the module singleton.
    public sealed class ShowcaseDownloadOwner : GGFramework.GGNetwork.DownloadSystem
    {
        public new void OnDestroy()
        {
            // The inherited OnDisable already shuts down this instance's transfers.
        }
    }
}
