#if !GG_DEMO_NO_DIAGNOSTICS
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Threading.Tasks;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        internal async Task VerifyLocalFaultsAsync(Action<string> passed)
        {
            void Check(bool ok, string label) => CheckIsolation(ok, "Fault panel " + label, passed);
            var panel = Diagnostics;
            panel.Show();
            try
            {
                Check(!await panel.InjectAsync(this, RuntimeFault.Disconnect) &&
                    !await panel.InjectAsync(this, RuntimeFault.Expire) &&
                    !await panel.InjectAsync(this, RuntimeFault.Unavailable) && !socketWanted && authSession == null,
                    "Offline probes never open an online session");
                panel.ToggleFreeze();
                Check(!await panel.InjectAsync(this, RuntimeFault.Deadline) && panel.Outcome == null,
                    "A frozen panel rejects injection");
                panel.ToggleFreeze();

                var budget = BatchBudget.Shared;
                int occupied = budget.Occupied;
                var pending = panel.InjectAsync(this, RuntimeFault.Deadline);
                Check(panel.Probing && !await panel.InjectAsync(this, RuntimeFault.Missing),
                    "Repeated input cannot start a second probe");
                panel.Close();
                panel.Show();
                await pending;
                await WaitUntil(() => budget.Draining == 0, "probe cancellation");
                Check(!panel.Probing && panel.Outcome == null && budget.Occupied == occupied,
                    "Close cancels local work without publishing to a reopened panel");

                bool recovered = await panel.InjectAsync(this, RuntimeFault.Deadline);
                await WaitUntil(() => budget.Draining == 0, "probe timeout");
                var last = budget.History[budget.History.Count - 1];
                Check(recovered && last.State == BatchState.TimedOut && last.Late == 1 &&
                    budget.Occupied == occupied && panel.Outcome.Contains("重试 1 次"),
                    "Timeout releases admission and ignores one late callback before recovery");

                LoadResource();
                await WaitUntil(() => !ResourceBusy, "probe config");
                var copy = BorrowConfig();
                bool missing = await panel.InjectAsync(this, RuntimeFault.Missing);
                bool preserved = copy && BorrowConfig() == copy && LocalHolds == 1 &&
                    CaptureDiagnostics().Local == 1 && panel.Outcome.Contains("1 → 0");
                ReleaseResource();
                await Awaitable.NextFrameAsync();
                Check(missing && preserved && !copy && LocalHolds == 0 && CachedResource == null,
                    "Missing resource retries once without changing the live group or retaining the copy");
            }
            finally { panel.Close(); }
        }

        internal async Task VerifyOnlineFaultsAsync(Action<string> passed)
        {
            void Check(bool ok, string label) => CheckIsolation(ok, "Fault panel " + label, passed);
            var panel = Diagnostics;
            panel.Show();
            var session = online;
            var peer = socketServer;
            var service = AuthServer.Auth;
            int reads = service.ProfileRequests, refresh = AuthRefreshSuccesses, rejected = AuthUnauthorizedResponses;
            int subscriptions = peer.SubscriptionRequests, logins = service.LoginRequests;
            try
            {
                Check(await panel.InjectAsync(this, RuntimeFault.Unavailable) && service.ProfileRequests == reads + 2 &&
                    CaptureDiagnostics().OnlineRetries == 1 && session.Recovery.Attempts == 2,
                    "Transient 503 consumes exactly one recovery retry");
                Check(await panel.InjectAsync(this, RuntimeFault.Expire) && AuthSignedIn &&
                    AuthRefreshSuccesses == refresh + 1 && AuthUnauthorizedResponses == rejected + 1 &&
                    service.ProfileRequests == reads + 4 && service.LoginRequests == logins &&
                    CaptureDiagnostics().OnlineRetries == 0 && peer.SubscriptionRequests == subscriptions,
                    "Expired access refreshes once without login or stale retry counts");
                int before = session.Cursor, score = session.Score;
                Check(await panel.InjectAsync(this, RuntimeFault.Disconnect) && session.Cursor == before + 2 &&
                    session.Score == score + 5 && peer.SubscriptionRequests == subscriptions + 1 &&
                    peer.ActiveSubscriptions == 1 && peer.PeakSubscriptions == 1 && CaptureDiagnostics().OnlineRetries == 0,
                    "Disconnect replays both missing scores with one live subscription");
                string output = string.Join("\n", messages) + panel.Outcome;
                // The fixture rotates both grants. Check even the previous access value after refresh.
                Check(!service.ContainsCredential(output) &&
                    !System.Text.RegularExpressions.Regex.IsMatch(output, "[0-9a-fA-F]{32}"),
                    "Probe output contains no session credentials or channel ticket");

                int runs = session.Runs;
                var pending = panel.InjectAsync(this, RuntimeFault.Expire);
                panel.Close();
                panel.Show();
                bool delivered = await pending;
                await WaitUntil(() => !Restoring, "close during refresh");
                Check(!delivered && !panel.Probing && panel.Outcome == null && session.Runs == runs + 1 &&
                    AuthRefreshSuccesses == refresh + 2 && LiveReady && peer.ActiveSubscriptions == 1,
                    "Closing during refresh drops observation but preserves lobby recovery");
                panel.Close();
                int pushes = session.Pushes;
                RequestScore();
                await WaitUntil(() => session.Pushes > pushes, "post-probe push");
                Check(session.Pushes == pushes + 1 && session.Score == score + 6 &&
                    peer.ActiveSubscriptions == 1 && !await panel.InjectAsync(this, RuntimeFault.Disconnect),
                    "Closed panel rejects injection and the lobby receives each push once");
            }
            finally { panel.Close(); }
        }
    }
}
#endif
#endif
