using System;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace GGFramework.Demo
{
    public sealed partial class ShowcaseServer
    {
        internal const string LegacyPackageAsset = "/bundles/ugui_v1/package-fixture.bundle";
        internal const string LegacyPackagePayload = "package-update";
        internal const string LegacyPackageManifest = LegacyPackageAsset + "|updated|14";

        private int legacyPackageRequests, legacyPackageRetryAttempts, legacyPackageFailureAttempts;
        internal int LegacyPackageRequests => Volatile.Read(ref legacyPackageRequests);
        internal int LegacyPackageRetryAttempts => Volatile.Read(ref legacyPackageRetryAttempts);
        internal int LegacyPackageFailureAttempts => Volatile.Read(ref legacyPackageFailureAttempts);

        private void SendLegacyPackageFixture(NetworkStream stream, string target)
        {
            const string prefix = "/legacy-package-check/";
            Interlocked.Increment(ref legacyPackageRequests);
            if (target.EndsWith("/" + Global.AssetPlistName, StringComparison.Ordinal))
            {
                WriteResponse(stream, "200 OK", "text/plain", Encoding.ASCII.GetBytes(LegacyPackageManifest));
            }
            else if (target == prefix + "retry" + LegacyPackageAsset)
            {
                if (Interlocked.Increment(ref legacyPackageRetryAttempts) == 1)
                    WriteResponse(stream, "503 Service Unavailable", "text/plain", Array.Empty<byte>());
                else
                    WriteResponse(stream, "200 OK", "application/octet-stream", Encoding.ASCII.GetBytes(LegacyPackagePayload));
            }
            else if (target == prefix + "cancel" + LegacyPackageAsset)
            {
                SendFixtureBytes(stream, heldDownload);
            }
            else
            {
                if (target == prefix + "failure" + LegacyPackageAsset)
                    Interlocked.Increment(ref legacyPackageFailureAttempts);
                WriteResponse(stream, "404 Not Found", "text/plain", Array.Empty<byte>());
            }
        }
    }
}
