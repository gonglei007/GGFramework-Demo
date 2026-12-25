using System;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.GGClient.Recovery;
using GGFramework.GGClient.Runtime;
using GGFramework.GGUser.Auth;
using Newtonsoft.Json.Linq;
using SimpleJson;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        // Only the online startup handoff opts in. Profile-only retries have a different result
        // and must never join a pending transport/subscription recovery.
        private sealed class OnlineSession
        {
            internal readonly ClientScope Scope;
            internal readonly GameServerSession Auth;
            internal readonly ClientRecovery Recovery;
            internal string Stage;
            internal int Runs, Joins, Checks, Connections, Subscriptions, Pulls;
            internal int SubscribedGeneration = -1;
            internal int Cursor, Score, Replayed, Pushes, Snapshots;
            internal bool InitialProfileValid;
            internal bool PairNextCheck;
            internal bool WaitingToReconnect;

            internal OnlineSession(IClientContext parent, GameServerSession auth, RetryPolicy policy, bool validated)
            {
                Scope = parent.CreateChild("Online recovery");
                Auth = auth;
                Recovery = new ClientRecovery(Scope, policy);
                InitialProfileValid = validated;
            }
        }

        private OnlineSession online;
        private bool Restoring => online?.Recovery.IsRecovering == true;
        private bool LiveReady => online != null && SocketConnected && !Restoring &&
            online.SubscribedGeneration == socketGeneration && runtime.State == ClientState.Running;

        private Task BeginOnlineAsync(bool validated)
        {
            if (!OnlineEnabled || !AuthSignedIn || changingAccount || disposed)
                return Task.CompletedTask;
            if (online == null)
            {
                if (socketWanted) CloseShowcaseSocket();
                online = new OnlineSession(runtime.SessionContext, authSession, retryPolicy, validated);
                socketWanted = true;
                SocketDisconnects = SocketPushCount = SocketConnectionId = 0;
                SocketEcho = SocketPush = "";
            }
            return RecoverOnlineAsync("联机接入");
        }

        private void ReportRecovery(OnlineSession current, string stage)
        {
            current.Stage = stage;
            Log($"联机恢复 #{current.Runs} · {stage}");
        }

        private async Task RecoverOnlineAsync(string reason)
        {
            var current = online;
            if (current == null || !current.Scope.IsCurrent || changingAccount || disposed ||
                runtime.State != ClientState.Running) return;
            bool joining = current.Recovery.IsRecovering;
            if (joining) current.Joins++;
            else
            {
                current.Runs++;
                ReportRecovery(current, reason);
            }
            RecoveryResult result;
            try
            {
                result = await current.Recovery.RecoverAsync(ct => RestoreOnlineAsync(current, ct));
            }
            catch (OperationCanceledException) when (!current.Scope.IsCurrent) { return; }
            catch (Exception error)
            {
                if (!joining && current.Scope.IsCurrent) Log("联机恢复中止：" + error.Message);
                result = RecoveryResult.Exhausted;
            }
            if (joining || !current.Scope.IsCurrent || online != current) return;
            if (result == RecoveryResult.LoginRequired)
            {
                CloseShowcaseSocket();
                SetAuthStatus("会话已失效，请重新登录游戏服。");
            }
            else if (result == RecoveryResult.Exhausted)
            {
                socketServer?.CancelPendingDrop();
                InvalidateSocketAttempt();
                SocketStatus = "连接未恢复";
                ReportRecovery(current, "恢复失败，可手动重试");
            }
        }

        private async Task<RecoveryResult> RestoreOnlineAsync(OnlineSession current, CancellationToken ct)
        {
            try
            {
                current.WaitingToReconnect = false;
                while (runtime.State == ClientState.Suspended) await Awaitable.NextFrameAsync(ct);
                ct.ThrowIfCancellationRequested();
                if (!current.InitialProfileValid)
                {
                    ReportRecovery(current, "验证游戏服会话");
                    current.Checks++;
                    bool paired = current.PairNextCheck;
                    current.PairNextCheck = false;
                    Task<GameServerHttpResponse> Read() =>
                        ShowcaseRecoveryRequests.ReadAsync(current.Auth, ShowcaseAuthFixture.Profile, ct);
                    // Start both protected reads before awaiting either. GGUser owns refresh and
                    // 401 replay. ClientRecovery retries one read on a subsequent 503 attempt.
                    var replies = paired ? await Task.WhenAll(Read(), Read()) : new[] { await Read() };
                    ct.ThrowIfCancellationRequested();
                    if (AuthNeedsLogin || !AuthSignedIn || Array.Exists(replies, r => r.StatusCode == 401))
                        return RecoveryResult.LoginRequired;
                    if (Array.Exists(replies, r => !r.IsSuccess && r.StatusCode != 503))
                        return RecoveryResult.Exhausted;
                    if (Array.Exists(replies, r => r.StatusCode == 503))
                    {
                        if (!SocketConnected && retryPolicy.CanRetry(current.Recovery.Attempts - 1))
                        {
                            current.WaitingToReconnect = true;
                            ReportRecovery(current, "资料 503 · 等待重连");
                        }
                        return RecoveryResult.Retry;
                    }
                    var response = replies[0];
                    if (!(ShowcaseServer.ReadJsonObject(response.Body) is JObject profile) ||
                        Value(profile, "platformUid") != current.Auth.UserId ||
                        !int.TryParse(Value(profile, "sessionGeneration"), out var generation))
                        return RecoveryResult.Exhausted;
                    AuthGeneration = generation;
                    AuthStatus = $"会话 #{generation} 已验证 · 金币 {Value(profile, "coins")}";
                }
                current.InitialProfileValid = false;
                while (runtime.State == ClientState.Suspended) await Awaitable.NextFrameAsync(ct);
                ct.ThrowIfCancellationRequested();
                if (!SocketConnected)
                {
                    ReportRecovery(current, "建立长连接");
                    socketServer ??= new ShowcaseWebSocketServer();
                    current.Connections++;
                    StartSocketAttempt(false);
                    int attempt = socketGeneration;
                    while (!SocketConnected && attempt == socketGeneration)
                        await Awaitable.NextFrameAsync(ct);
                    ct.ThrowIfCancellationRequested();
                    if (attempt != socketGeneration) return RecoveryResult.Retry;
                }

                int connection = socketGeneration;
                if (current.SubscribedGeneration != connection)
                {
                    ReportRecovery(current, "订阅积分变化");
                    var ack = await ScoreRequestAsync("score.subscribe", new JsonObject(), connection, ct);
                    ct.ThrowIfCancellationRequested();
                    if (connection != socketGeneration || ack == null || (string)ack["topic"] != "score" ||
                        Convert.ToInt32(ack["connection"]) != SocketConnectionId) return RecoveryResult.Retry;
                    current.SubscribedGeneration = connection;
                    current.Subscriptions++;
                }

                ReportRecovery(current, "补拉遗漏积分");
                var delta = await ScoreRequestAsync("score.changes", new JsonObject { ["after"] = current.Cursor }, connection, ct);
                ct.ThrowIfCancellationRequested();
                if (connection != socketGeneration || delta == null) return RecoveryResult.Retry;
                if (!ApplyScoreChanges(current, delta)) return RecoveryResult.Retry;
                current.Pulls++;
                ReportRecovery(current, $"已同步至 #{current.Cursor}");
                return RecoveryResult.Restored;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                ct.ThrowIfCancellationRequested();
                if (AuthNeedsLogin) return RecoveryResult.LoginRequired;
                Log("联机请求失败：" + error.Message);
                return RecoveryResult.Retry;
            }
        }

        private async Task<JsonObject> ScoreRequestAsync(string route, JsonObject request, int generation, CancellationToken ct)
        {
            if (!ShowcaseRecoveryRequests.CanRepeatSocketRequest(route))
                throw new InvalidOperationException("This socket command cannot be replayed.");
            JsonObject reply = null;
            var hold = route == "score.changes" ? nextCatchUp : null;
            socketClient.Request(route, request, data => socketUpdates.Enqueue((generation, () =>
            {
                if (hold == null) { reply = data; return; }
                if (data == null) throw new InvalidOperationException("Missing catch-up reply");
                hold.Release = () => socketUpdates.Enqueue((generation, () =>
                {
                    hold.Applied = true;
                    reply = data;
                }));
            })));
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (reply == null && generation == socketGeneration)
            {
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                {
                    InvalidateSocketAttempt();
                    break;
                }
                await Awaitable.NextFrameAsync(ct);
            }
            return reply;
        }

        private static bool ApplyScoreChanges(OnlineSession current, JsonObject delta)
        {
            int end = Convert.ToInt32(delta["seq"]);
            if (end < current.Cursor) return true; // A newer live push already arrived.
            int cursor = current.Cursor, score = current.Score;
            int total = Convert.ToInt32(delta["total"]);
            if ((bool)delta["snapshot"])
            {
                score = total;
                cursor = end;
            }
            else
            {
                foreach (JsonObject row in (JsonArray)delta["changes"])
                {
                    int seq = Convert.ToInt32(row["seq"]);
                    if (seq <= cursor) continue;
                    if (seq != cursor + 1) return false;
                    score += Convert.ToInt32(row["points"]);
                    cursor = seq;
                }
            }
            if (cursor != end || score != total) return false;
            if ((bool)delta["snapshot"]) current.Snapshots++;
            else current.Replayed += cursor - current.Cursor;
            current.Cursor = cursor;
            current.Score = score;
            return true;
        }

        private void ReceiveScore(int generation, JsonObject row)
        {
            var current = online;
            if (current == null || current.SubscribedGeneration != generation) return;
            int seq = Convert.ToInt32(row["seq"]);
            if (seq <= current.Cursor) return;
            if (seq != current.Cursor + 1)
            {
                _ = RecoverOnlineAsync("发现序号缺口");
                return;
            }
            current.Score += Convert.ToInt32(row["points"]);
            current.Cursor = seq;
            current.Pushes++;
            Log($"订阅推送 #{seq} · 当前积分 {current.Score}");
        }
    }
}
