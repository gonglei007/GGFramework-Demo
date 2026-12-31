#if !GG_DEMO_NO_DIAGNOSTICS
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGClient.Runtime;
using GGFramework.GGResource.Groups;
using UnityEngine;
using static GGFramework.Demo.SkyportUI;

namespace GGFramework.Demo
{
    internal enum RuntimeFault { Deadline, Missing, Disconnect, Expire, Unavailable }

    internal sealed partial class RuntimePanel
    {
        private static readonly string[] actions = { "任务超时", "资源缺失", "断开连接", "Token 过期", "资料 503" };
        private CancellationTokenSource probe;
        internal string Outcome { get; private set; }
        internal bool Probing => probe != null;

        partial void ClearFaults()
        {
            var previous = probe;
            probe = null; // Cancel may resume the previous task synchronously.
            Outcome = null;
            previous?.Cancel();
        }

        private float DrawFaults(SkyportUI ui, FrameworkShowcase lobby)
        {
            float width = (ui.W - 64 - 32) / actions.Length;
            string hint = Frozen ? "恢复刷新后可操作" : Probing ? "正在恢复，请稍候" :
                lobby.CanProbeOnline ? "联机已就绪" : "后三项需联机探索并完成订阅";
            ui.Text(new Rect(32, 86, ui.W-64, 26), "故障注入  /  仅开发版    ·    " + hint, 16, Gold);
            for (int i = 0; i < actions.Length; ++i)
            {
                var kind = (RuntimeFault)i;
                var area = new Rect(32 + i*(width+8), 116, width, 39);
                if (Open && !Frozen && !Probing && lobby.CanProbe(kind))
                {
                    if (ui.Action(area, actions[i], false, 16)) _ = InjectAsync(lobby, kind);
                }
                else ui.Text(area, actions[i], 16, Mist, true);
            }
            ui.Text(new Rect(32, 160, ui.W-64, 28), Outcome ?? "本机演练。关闭面板停止观察，联机恢复由大厅继续。", 15, Paper);
            return 196;
        }

        internal async Task<bool> InjectAsync(FrameworkShowcase lobby, RuntimeFault kind)
        {
            if (!Open || Frozen || Probing || !lobby || !ReferenceEquals(lobby.Diagnostics, this) ||
                !lobby.CanProbe(kind)) return false;
            using var attempt = new CancellationTokenSource();
            probe = attempt;
            string title = actions[(int)kind];
            Outcome = title + "  ·  等待恢复";
            string result = null;
            try
            {
                result = await lobby.ProbeAsync(kind, attempt.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                // Use the type only. A message or stack can contain credentials or an endpoint.
                if (probe == attempt) lobby.Log("诊断中止 · " + error.GetType().Name);
            }
            if (probe != attempt) return false;
            probe = null;
            next = 0;
            Outcome = title + "  ·  " + (result ?? "未恢复，请检查当前状态后重试");
            lobby.Log(Outcome);
            return result != null;
        }
    }

    public partial class FrameworkShowcase
    {
        internal bool CanProbeOnline => !disposed && ready && LiveReady && AuthSignedIn && !AuthBusy && !armingDisconnect &&
            !online.PairNextCheck && !changingAccount;

        internal bool CanProbe(RuntimeFault kind)
        {
            if (!ready || disposed || changingAccount || runtime.State != ClientState.Running) return false;
            return kind switch
            {
                RuntimeFault.Deadline or RuntimeFault.Missing => true,
                RuntimeFault.Disconnect or RuntimeFault.Expire => CanProbeOnline,
                RuntimeFault.Unavailable => CanProbeOnline && retryPolicy.MaxRetries > 0,
                _ => false
            };
        }

        internal async Task<string> ProbeAsync(RuntimeFault kind, CancellationToken token)
        {
            if (kind == RuntimeFault.Missing || kind == RuntimeFault.Deadline)
                return await ProbeLocalAsync(kind, token);

            var session = online;
            int runs = session.Runs, connections = session.Connections, refreshes = AuthRefreshSuccesses;
            int unauthorized = AuthUnauthorizedResponses, unavailable = AuthServer.Auth.UnavailableReplies;
            int cursor = session.Cursor;
            if (kind == RuntimeFault.Disconnect) DropShowcaseSocketFromServer();
            else
            {
                if (kind == RuntimeFault.Expire && !AuthServer.Auth.ExpireAccess(false)) return null;
                if (kind == RuntimeFault.Unavailable) AuthServer.Auth.FailNextProfile();
                _ = RecoverOnlineAsync("诊断校验");
            }

            // Observe the existing recovery. Never register another subscriber or cancel the lobby.
            double deadline = Time.realtimeSinceStartupAsDouble + 30;
            do
            {
                await Awaitable.NextFrameAsync(token);
                token.ThrowIfCancellationRequested();
                if (disposed || session != online || !session.Scope.IsCurrent || session.Runs > runs + 1 ||
                    Time.realtimeSinceStartupAsDouble > deadline) return null;
            }
            while (session.Runs == runs || Restoring);

            if (!LiveReady || socketServer.ActiveSubscriptions != 1 || !socketServer.IsSubscribed(SocketConnectionId))
                return null;
            int retries = session.Recovery.Attempts - 1;
            if (kind == RuntimeFault.Disconnect)
                return session.Connections == connections + 1 && session.Cursor >= cursor + 2
                    ? $"已重连  ·  补拉 {session.Cursor - cursor} 条  ·  订阅 1  ·  重试 {retries}" : null;
            if (kind == RuntimeFault.Expire)
                return AuthUnauthorizedResponses == unauthorized + 1 && AuthRefreshSuccesses == refreshes + 1
                    ? $"401 × 1  ·  刷新 1 次  ·  订阅 1  ·  重试 {retries}" : null;
            return AuthServer.Auth.UnavailableReplies == unavailable + 1 && retries == 1
                ? "资料已恢复  ·  重试 1 次  ·  订阅 1" : null;
        }

        // Use the same Resources backend in an isolated group. Never reset or release a user's leases.
        private async Task<string> ProbeLocalAsync(RuntimeFault kind, CancellationToken token)
        {
            const string group = "diagnostic-probe";
            using var groups = CreateLocalGroups();
            async Task<Exception> Read(string name)
            {
                var done = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var cancellation = token.Register(() => done.TrySetCanceled(token));
                groups.Reset(group);
                groups.Add(group, new GroupResourceRequest<ResourceTag>(name, ResourceTag.Other, ResourceFolder, 0));
                groups.Start(group, null, error => done.TrySetResult(error));
                var error = await done.Task;
                token.ThrowIfCancellationRequested();
                return error;
            }

            if (kind == RuntimeFault.Deadline)
            {
                // Withhold one completion past the real scheduler deadline, then deliver it late.
                var batch = new LimitedBatch("诊断 · 超时", BatchPriority.Background, 1, 1, 750);
                Action<Exception> held = null;
                try
                {
                    await batch.DispatchAsync(this, (_, finish) =>
                    {
                        batch.Track(Resources.LoadAsync<TextAsset>(ResourceFolder + "/" + ConfigName));
                        held = finish;
                    }, token);
                    return null;
                }
                catch (TimeoutException) when (held != null)
                {
                    held(null);
                    if (batch.Report.Late != 1 || batch.Report.State != BatchState.TimedOut) return null;
                }
            }
            else if (await Read("Missing") is not FileNotFoundException ||
                     groups.Inspect(group, ResourceTag.Other, "Missing") != null) return null;

            token.ThrowIfCancellationRequested();
            if (await Read(ConfigName) != null) return null;
            using (var lease = HoldCached(groups, group, ConfigName))
                if (lease == null || groups.Inspect(group, ResourceTag.Other, ConfigName)?.HoldCount != 1) return null;
            return groups.Inspect(group, ResourceTag.Other, ConfigName) == null
                ? "配置读取成功  ·  重试 1 次  ·  临时持有 1 → 0" : null;
        }
    }
}
#endif
#endif
