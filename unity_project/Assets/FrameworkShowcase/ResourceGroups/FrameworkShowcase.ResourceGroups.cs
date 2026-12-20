using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GGFramework.GGResource;
using GGFramework.GGResource.Groups;
using UnityEngine;
using GroupManager = GGFramework.GGResource.Groups.ResourceGroups;
using GroupRequest = GGFramework.GGResource.Groups.GroupResourceRequest<GGFramework.GGResource.Groups.ResourceTag>;
using Path = System.IO.Path;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        public const string GroupBundle = "showcasegroups";
        public const string GroupManifest = "groups-manifest.json";
        public const string GroupDependency = "showcasegroups-dependency";
        public const string GroupDependencyAsset = "Assets/FrameworkShowcase/ResourceGroups/Fixtures/group-dependency.txt";
        private const string LobbyGroup = "lobby";
        private const string RoomGroup = "room";
        private const string SharedName = "group-shared";
        private const string ExclusiveName = "group-exclusive";
        public static readonly string[] GroupBundleAssets =
        {
            "Assets/FrameworkShowcase/ResourceGroups/Fixtures/group-shared.txt",
            "Assets/FrameworkShowcase/ResourceGroups/Fixtures/group-exclusive.txt"
        };

        private GroupManager groupResources;
        private NativeBundleLoader groupBackend;
        // The loader owns this original until both groups exit. Keep it only as an unload probe.
        private TextAsset borrowedGroupAsset;
        private IDisposable lobbyShared, lobbyExclusive, roomShared;
        private int SharedHolds(string group) =>
            groupResources?.Find(group, ResourceTag.Other, SharedName)?.refCount ?? 0;
        internal int LobbyHolds => SharedHolds(LobbyGroup);
        internal int RoomHolds => SharedHolds(RoomGroup);
        private TextAsset sharedGroupAsset;
        private TextAsset lobbyOnlyAsset;
        private bool lobbyReleased, roomReleased;

        public bool GroupsBusy { get; private set; }
        public bool GroupsLoaded { get; private set; }
        public bool BothGroupBatchesPending { get; private set; }
        public bool LobbyReleaseVerified { get; private set; }
        public bool RoomReleaseVerified { get; private set; }
        public string GroupReport { get; private set; } = "先构建示例包，再开始双组加载。";

        public void StartGroupExperience()
        {
            if (GroupsBusy) return;
            DisposeGroupExperience();
            GroupsLoaded = BothGroupBatchesPending = LobbyReleaseVerified = RoomReleaseVerified = false;
            lobbyReleased = roomReleased = false;
            string folder = Path.Combine(Application.streamingAssetsPath, "ShowcaseBundles");
            if (!File.Exists(Path.Combine(folder, GroupBundle)) || !File.Exists(Path.Combine(folder, GroupDependency)))
            {
                GroupReport = "请先运行 GGFramework / Demo / Build Sample Bundles。";
                return;
            }
            try
            {
                groupBackend = new NativeBundleLoader(new Uri(Path.GetFullPath(folder) + Path.DirectorySeparatorChar));
                groupResources = new GroupManager(ReadGroupBundle);
            }
            catch (Exception error)
            {
                DisposeGroupExperience();
                GroupReport = "资源初始化失败：" + error.Message;
                return;
            }
            GroupsBusy = true;
            var checks = new List<string>();
            StartCoroutine(ShowcaseSmoke.RunExercise(LoadGroups(checks), checks, (success, report) =>
            {
                GroupsBusy = false;
                GroupsLoaded = success;
                GroupReport = success ? "两组加载完成。先释放大厅，再释放房间。" : report;
                Log(GroupReport);
                if (!success) DisposeGroupExperience();
            }));
        }

        private IEnumerator LoadGroups(List<string> checks)
        {
            yield return groupBackend.Load(GroupBundle, new[] { GroupDependency });
            var dependency = groupBackend.GetLoadedBundle(GroupDependency);
            var dependencyAsset = dependency.LoadAssetAsync<TextAsset>(GroupDependencyAsset);
            yield return dependencyAsset;
            ShowcaseSmoke.Check(dependencyAsset.asset is TextAsset, "Native file loader preloads a declared dependency", checks);

            bool lobbyDone = false, roomDone = false;
            Exception lobbyError = null, roomError = null;
            var tag = ResourceTag.Other;
            groupResources.Add(LobbyGroup, new GroupRequest(SharedName, tag, GroupBundle, 0));
            groupResources.Add(LobbyGroup, new GroupRequest(ExclusiveName, tag, GroupBundle, 1));
            groupResources.Start(LobbyGroup, null, error => { lobbyError = error; lobbyDone = true; });
            groupResources.Add(RoomGroup, new GroupRequest(SharedName, tag, GroupBundle, 0));
            groupResources.Start(RoomGroup, null, error => { roomError = error; roomDone = true; });
            BothGroupBatchesPending = !lobbyDone && !roomDone;
            ShowcaseSmoke.Check(BothGroupBatchesPending, "Lobby and Room batches are both pending", checks);
            yield return ShowcaseSmoke.Until(() => lobbyDone && roomDone, "Both resource groups complete");
            if (lobbyError != null) throw lobbyError;
            if (roomError != null) throw roomError;

            var room = groupResources.Find(RoomGroup, tag, SharedName);
            ShowcaseSmoke.Check(groupResources.Progress(RoomGroup).Completed == 1 &&
                groupResources.Progress(RoomGroup).Total == 1 &&
                groupResources.FindAsset(RoomGroup, tag, ExclusiveName) == null, "Room has its own queue and cache", checks);
            var lobby = groupResources.Find(LobbyGroup, tag, SharedName);
            var sharedPayload = groupResources.FindAsset(LobbyGroup, tag, SharedName) as TextAsset;
            var exclusivePayload = groupResources.FindAsset(LobbyGroup, tag, ExclusiveName) as TextAsset;
            ShowcaseSmoke.Check(sharedPayload != null && exclusivePayload != null &&
                room != null && lobby != null && !ReferenceEquals(room, lobby) &&
                room.refCount == 0 && lobby.refCount == 0 && room.assetObject == sharedPayload,
                "Groups hold separate entries for the same Unity object", checks);
            ShowcaseSmoke.Check(groupResources.Progress(LobbyGroup).Completed == 2 && groupResources.Progress(LobbyGroup).Total == 2,
                "Lobby completes both its requests", checks);

            // The bundle owns the imported TextAssets. Give the demonstration runtime-owned
            // copies so asserting destruction never depends on deleting an imported asset.
            borrowedGroupAsset = sharedPayload;
            sharedGroupAsset = new TextAsset(sharedPayload.text);
            lobbyOnlyAsset = new TextAsset(exclusivePayload.text);
            groupResources.Put(LobbyGroup, tag,
                new GroupResource(GroupBundle, SharedName, sharedGroupAsset));
            groupResources.Put(RoomGroup, tag,
                new GroupResource(GroupBundle, SharedName, sharedGroupAsset));
            groupResources.Put(LobbyGroup, tag,
                new GroupResource(GroupBundle, ExclusiveName, lobbyOnlyAsset));
            lobbyShared = HoldCached(groupResources, LobbyGroup, SharedName);
            lobbyExclusive = HoldCached(groupResources, LobbyGroup, ExclusiveName);
            roomShared = HoldCached(groupResources, RoomGroup, SharedName);
            if (lobbyShared == null || lobbyExclusive == null || roomShared == null)
                throw new InvalidOperationException("Missing runtime group copy.");
        }

        private void ReleaseGroup(string group, ShowcaseCleanup cleanup)
        {
            if (group == LobbyGroup)
            {
                cleanup.Run("Lobby shared", () => lobbyShared?.Dispose());
                cleanup.Run("Lobby exclusive", () => lobbyExclusive?.Dispose());
                lobbyShared = lobbyExclusive = null;
            }
            else
            {
                cleanup.Run("Room shared", () => roomShared?.Dispose());
                roomShared = null;
            }
            cleanup.Run(group, () => groupResources?.Clear(group));
        }

        public void ReleaseLobbyGroup()
        {
            if (!GroupsLoaded || GroupsBusy || lobbyReleased) return;
            GroupsBusy = true;
            lobbyReleased = true;
            ReleaseAll(cleanup => ReleaseGroup(LobbyGroup, cleanup));
            StartCoroutine(VerifyGroupRelease(false));
        }

        public void ReleaseRoomGroup()
        {
            if (!LobbyReleaseVerified || GroupsBusy || roomReleased) return;
            GroupsBusy = true;
            roomReleased = true;
            ReleaseAll(cleanup => ReleaseGroup(RoomGroup, cleanup));
            StartCoroutine(VerifyGroupRelease(true));
        }

        private IEnumerator VerifyGroupRelease(bool finalOwner)
        {
            yield return null;
            var tag = ResourceTag.Other;
            bool lobbyEmpty = groupResources.FindBundle<TextAsset>(LobbyGroup, tag, GroupBundle) == null;
            var room = groupResources.FindAsset(RoomGroup, tag, SharedName);
            if (!finalOwner)
            {
                LobbyReleaseVerified = lobbyEmpty && lobbyOnlyAsset == null &&
                    sharedGroupAsset != null && room == sharedGroupAsset && RoomHolds == 1 && borrowedGroupAsset != null &&
                    groupBackend.GetLoadedBundle(GroupBundle) != null &&
                    groupBackend.GetLoadedBundle(GroupDependency) != null;
                GroupReport = LobbyReleaseVerified
                    ? "大厅已清空，专属对象已销毁。房间仍可读取共享对象：" + sharedGroupAsset.text.Trim()
                    : "大厅释放验证失败。";
            }
            else
            {
                var bundle = groupBackend.GetLoadedBundle(GroupBundle);
                var dependency = groupBackend.GetLoadedBundle(GroupDependency);
                bool bothLoaded = bundle != null && dependency != null;
                groupBackend.Dispose();
                groupBackend = null;
                RoomReleaseVerified = lobbyEmpty && room == null && sharedGroupAsset == null &&
                    bothLoaded && bundle == null && dependency == null && borrowedGroupAsset == null;
                GroupReport = RoomReleaseVerified ? "房间已清空，最后一组释放后共享对象已销毁。" : "房间释放验证失败。";
            }
            GroupsBusy = false;
            Log(GroupReport);
        }

        private string GroupProgress(string group, bool released)
        {
            if (released) return "已释放";
            if (groupResources == null) return "未加载";
            var progress = groupResources.Progress(group);
            return $"{progress.Completed}/{progress.Total} · 共享持有 {SharedHolds(group)}";
        }

        private void DrawGroupExperience()
        {
            GUILayout.Space(18);
            Heading("新版 GGResource · 双组隔离", "大厅加载共享与专属配置，房间同时加载同一共享配置。依次释放两组，观察共享对象何时销毁。");
            GUILayout.Label($"大厅 {GroupProgress(LobbyGroup, lobbyReleased)}    房间 {GroupProgress(RoomGroup, roomReleased)}", textStyle);
            GUILayout.BeginHorizontal();
            Button("并行加载两组", StartGroupExperience, !GroupsBusy);
            Button("释放大厅", ReleaseLobbyGroup, GroupsLoaded && !GroupsBusy && !lobbyReleased);
            Button("释放房间", ReleaseRoomGroup, LobbyReleaseVerified && !GroupsBusy && !roomReleased);
            GUILayout.EndHorizontal();
            GUILayout.Label(GroupReport, smallStyle);
        }

        private void DisposeGroupExperience(ShowcaseCleanup shutdown = null)
        {
            var cleanup = shutdown ?? new ShowcaseCleanup();
            ReleaseGroup(LobbyGroup, cleanup);
            ReleaseGroup(RoomGroup, cleanup);
            cleanup.Run("Resource groups", () => groupResources?.Dispose());
            groupResources = null;
            cleanup.Run("Group backend", () => groupBackend?.Dispose());
            groupBackend = null;
            borrowedGroupAsset = sharedGroupAsset = lobbyOnlyAsset = null;
            if (shutdown == null) cleanup.ThrowIfFailed();
        }
    }
}
