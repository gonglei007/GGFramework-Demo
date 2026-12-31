using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using GGFramework.GGClient.Flow;
using GGFramework.GGResource.Groups;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private readonly Dictionary<Scene, RoomLoad> roomLoads = new();
        private RoomLoad ActiveLoad => roomLoads.TryGetValue(rooms.Current, out var load) ? load : null;
        private RoomLoad PendingLoad
        {
            get
            {
                foreach (var pair in roomLoads)
                    if (pair.Key != rooms.Current) return pair.Value;
                return null;
            }
        }

        private sealed class RoomLoad : LimitedBatch
        {
            private const string Group = "practice-assets";
            private const int Panel = 0, Config = 1, Emblem = 2, Star = 3, Cue = 4;
            private static readonly Type[] Types =
                { typeof(GameObject), typeof(TextAsset), typeof(Texture2D), typeof(Texture2D), typeof(AudioClip) };
            private readonly string[] keys;
            private readonly FlowStage<Scene> stage;
            private readonly IResourceInfo[] entries = new IResourceInfo[Types.Length];
            private readonly FrameworkShowcase host;
            private readonly int missing;
            internal readonly Scene Room;
            internal bool Pause, HoldLateForTest;
            internal int Ignored, Deferred;
            internal RoomPanel View { get; private set; }
            internal IResourceInfo Template => entries[Panel];
            internal IResourceInfo Decoration => entries[Star];
            private int retained;
            internal int Holds => stage.Context.IsCurrent ? retained : 0;
            internal bool Paused => Pause && Completed >= 2;

            internal RoomLoad(FrameworkShowcase host, FlowStage<Scene> stage, Scene room, bool training,
                int limit, bool fail, bool skipStar, bool pause) : base("场景 · " + (training ? "训练场" : "补给站"), BatchPriority.Critical, Types.Length, limit)
            {
                this.host = host;
                this.stage = stage;
                Room = room;
                Pause = pause;
                missing = fail ? Emblem : skipStar ? Star : -1;
                keys = new[] { "RoomPanel", training ? "Training" : "Supply",
                    training ? "Shop/Shield" : "Shop/Crystal", "Shop/Star", "RoomArrival" };
            }

            internal async Task PrepareAsync()
            {
                await DispatchAsync(host, StartRead, stage.Context.Cancellation);
                stage.Context.Cancellation.ThrowIfCancellationRequested();
                var data = JsonUtility.FromJson<RoomPanel.Details>(((TextAsset)entries[Config].Asset).text);
                if (string.IsNullOrWhiteSpace(data?.title) || string.IsNullOrWhiteSpace(data.objective))
                    throw new InvalidOperationException("场景配置无效");
                // Instantiate the inactive prefab once. Only the committed scene can play its cue.
                var instance = Object.Instantiate((GameObject)Template.Asset);
                SceneManager.MoveGameObjectToScene(instance, Room);
                View = instance.GetComponent<RoomPanel>();
                View.Bind(data, (Texture2D)entries[Emblem].Asset,
                    (Texture2D)Decoration?.Asset, (AudioClip)entries[Cue]?.Asset);
            }

            private void StartRead(int index, Action<Exception> done)
            {
                if (!stage.Context.IsCurrent) { done(new OperationCanceledException()); return; }
                string key = keys[index];
                var cached = index == missing ? null : host.localResourceGroups.FindAsset(Group, ResourceTag.Other, key);
                var request = cached ? null : Resources.LoadAsync(ResourceFolder + "/" +
                    (index == missing ? "__missing_room_asset__" : key), Types[index]);
                host.StartCoroutine(Deliver(index, cached, request == null ? null : Track(request), done));
            }

            private IEnumerator Deliver(int index, Object cached, ResourceRequest request, Action<Exception> done)
            {
                yield return request; // A cache hit still crosses the same cancellation boundary.
                // In the diagnostic pause, let all first-wave workers reach the Unity
                // thread before delivering cache hits. Task.Run may dispatch across frames.
                while (Pause && CanDeliver && stage.Context.IsCurrent && BatchBudget.Shared.Active.Count == 1 && Started < Math.Min(Limit, Total))
                    yield return null;
                while (Paused && ((CanDeliver && stage.Context.IsCurrent) || HoldLateForTest)) yield return null;
                if (!CanDeliver || !stage.Context.IsCurrent)
                {
                    Ignored++;
                    done(new OperationCanceledException());
                    yield break;
                }

                try
                {
                    var asset = cached ? cached : request.asset;
                    if (!asset)
                    {
                        if (index < Star) throw new InvalidOperationException("缺少必要场景资源 " + keys[index]);
                        Deferred++;
                    }
                    else Retain(index, asset);
                    stage.Report((Completed + 1f) / Total);
                }
                catch (Exception error) { done(error); yield break; }
                done(null);
            }

            private void Retain(int index, Object asset)
            {
                var groups = host.localResourceGroups;
                string key = keys[index];
                var entry = groups.Inspect(Group, ResourceTag.Other, key);
                if (entry == null)
                {
                    // Only texture copies are owned by Groups. Never destroy imported Unity assets.
                    bool copy = asset is Texture2D;
                    entry = groups.RegisterAsset(Group, ResourceTag.Other, ResourceFolder, key,
                        copy ? Object.Instantiate(asset) : asset, ownsAsset: copy);
                }
                var handle = HoldCached(groups, Group, key) ?? throw new InvalidOperationException("无法持有 " + key);
                stage.Context.Own(handle);
                entries[index] = entry;
                retained++;
            }
        }

        private async Task<Scene> SwitchRoomAsync(string name, bool fail = false, int limit = 2,
            bool skipStar = false, bool pause = false)
        {
            var flow = rooms;
            var result = await flow.SwitchAsync(name, async stage =>
            {
                var room = SceneManager.CreateScene("ClientRoom-" + GetEntityId() + "-" + ++roomNumber);
                stage.Context.Defer("Unload practice room", () =>
                {
                    if (room.isLoaded) SceneManager.UnloadSceneAsync(room);
                });
                BindRoom(stage.Context, room, name);
                var load = new RoomLoad(this, stage, room, name == "训练场", limit, fail, skipStar, pause);
                roomLoads.Add(room, load);
                stage.Context.Defer("Forget room resources", () => roomLoads.Remove(room));
                await load.PrepareAsync();
                return room;
            });
            if (flow != rooms || flow.Current != result) throw new OperationCanceledException();
            shots = points = lastPoints = 0;
            travelNotice = null;
            roomLoads[result].View.gameObject.SetActive(true);
            return result;
        }

        private int roomLimit = 2;
        private bool pauseNextRoom, skipNextStar;

        private void DrawRoomLoad(bool available)
        {
            var active = ActiveLoad;
            active?.View.Draw(textStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("下次切场并发", smallStyle);
            foreach (int limit in new[] { 1, 2, 4 })
                if (GUILayout.Toggle(roomLimit == limit, limit.ToString(), GUI.skin.button)) roomLimit = limit;
            pauseNextRoom = GUILayout.Toggle(pauseNextRoom, "暂留 2/5");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            skipNextStar = GUILayout.Toggle(skipNextStar, "缺少装饰");
#endif
            GUILayout.EndHorizontal();
            var pending = PendingLoad;
            var sample = pending ?? active;
            if (sample != null)
            {
                GUILayout.Label($"{sample.Backend}  ·  {(pending == null ? "当前" : "候选")} {sample.Completed}/{sample.Total}" +
                    $"  ·  加载中 {sample.Running}  排队 {sample.Queued}  峰值 {sample.Peak}/{sample.Limit}" +
                    $"  持有 {sample.Holds}  降级 {sample.Deferred}  共享模板 × {sample.Template?.HoldCount ?? 0}", smallStyle);
                var bar = GUILayoutUtility.GetRect(0, 7, GUILayout.ExpandWidth(true));
                GUI.Box(bar, GUIContent.none);
                bar.width *= sample.Progress;
                GUI.DrawTexture(bar, Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0,
                    new Color(.23f, .8f, .71f), 0, 0);
            }
            if (pending?.Paused == true) Button("继续交付", () => pending.Pause = false);
            GUILayout.BeginHorizontal();
            Button("进入训练场", () => ChangeRoom("训练场"), available && rooms.CurrentName != "训练场");
            Button("进入补给站", () => ChangeRoom("补给站"), available && rooms.CurrentName != "补给站");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("模拟切场失败", () => ChangeRoom("故障场景", true), available);
#endif
            Button("取消切换", rooms.Cancel, rooms.IsSwitching);
            GUILayout.EndHorizontal();
        }
    }
}
