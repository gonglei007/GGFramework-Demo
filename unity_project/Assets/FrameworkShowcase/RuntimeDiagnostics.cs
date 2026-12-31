#if !GG_DEMO_NO_DIAGNOSTICS
using System;
using GGFramework.GGResource.Groups;
using UnityEngine;

namespace GGFramework.Demo
{
    public sealed partial class StartupShowcase
    {
        private readonly RuntimePanel diagnostics = new();

        private RuntimeSnapshot CaptureDiagnostics()
        {
            var step = flow?.Current ?? default;
            return new RuntimeSnapshot
            {
                Startup = true,
                State = flow == null ? "配置不可用" : step.State.ToString(),
                Phase = entering ? "进入大厅" : step.Stage ?? "等待启动",
                Entry = (current?.IsOnline ?? online) ? "联机" : "离线",
                Started = step.CompletedStages, Total = step.TotalStages,
                Preloaded = current?.Batch?.Holds ?? 0,
                UpdateRetries = current?.Update?.Retries ?? -1,
                RetryLimit = settings?.MaxRecoveryRetries ?? 0
            };
        }
    }

    public partial class FrameworkShowcase
    {
        internal readonly RuntimePanel Diagnostics = new();

        internal RuntimeSnapshot CaptureDiagnostics()
        {
            if (!ready || disposed) return default;

            // These are the two pages registered by InitializeLobby. Read actual GGUI membership
            // rather than mirroring navigation events or asking the system to create another page.
            string top = CurrentPage?.Name;
            string stack = top;
            if (top != null && Ui.IsPageInStack("Home") && Ui.IsPageInStack("Inventory"))
                stack = top == "Inventory" ? "Home → Inventory" : "Inventory → Home";

            return new RuntimeSnapshot
            {
                Phase = Flying ? "星轨挑战 · " + flight : changingAccount ? "切换账号" : rooms.IsSwitching ? "场景切换" :
                    Restoring ? "联机恢复" : recovery.IsRecovering ? "资料恢复" : AuthBusy ? "认证请求" : "大厅运行期",
                State = runtime.State.ToString(), Started = runtime.StartedCount, Total = runtime.ModuleCount,
                Entry = StartupData == null ? "独立大厅" : StartupSession == null ? "离线启动" : "联机启动",
                Session = sessionNumber, Scene = rooms.CurrentName, Switching = rooms.IsSwitching,
                Badge = SharedBadge?.HoldCount ?? 0, Account = accountCard?.HoldCount ?? 0,
                Page = pageCard?.HoldCount ?? 0, Room = ActiveRoomCard?.HoldCount ?? 0,
                Candidate = CandidateCard?.HoldCount ?? 0,
                ActiveAssets = ActiveLoad?.Holds ?? 0, PendingAssets = PendingLoad?.Holds ?? 0,
                Preloaded = StartupData?.Preload?.Holds ?? 0, Local = CachedResource?.HoldCount ?? 0,
                Shop = ShopHolds, Effects = hitScope?.Leases ?? 0,
                LobbyShared = LobbyHolds, RoomShared = RoomHolds,
                LobbyExclusive = groupResources?.Inspect(LobbyGroup, ResourceTag.Other, ExclusiveName)?.HoldCount ?? 0,
                // Deliberately omit URLs, payloads, credentials, user identifiers and exception text.
                Route = diagnosticRoute, HttpId = httpSequence, Busy = NetworkBusy,
                HttpStatus = NetworkHttpStatus, BusinessCode = NetworkCode, ManualRetries = manualRetries,
                RetryAvailable = retryRoute != null && HasNetworkDialog, Dialog = HasNetworkDialog,
                ProfileRetries = Math.Max(0, recovery.Attempts - 1),
                OnlineRetries = Math.Max(0, (online?.Recovery.Attempts ?? 0) - 1),
                RetryLimit = retryPolicy.MaxRetries, UpdateRetries = StartupData?.UpdateRetries ?? -1,
                Socket = online?.WaitingToReconnect == true || socketRetryAt >= 0 ? "等待重连" :
                    SocketConnected ? "已连接" : socketWanted ? "正在连接" : "未连接",
                SocketRetries = socketWanted && online == null ? socketRetries : 0,
                StarAssets = TargetHolds,
                StarOwner = settlement && settlement.IsShowing() ? settlement.Parent?.Name : null,
                Pages = stack, Top = top, WindowOwner = WindowShowing ? window.Parent?.Name : null
            };
        }
    }
}
#endif
