using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GGFramework.GGResource;
using UnityEngine;
using GroupResources = GGFramework.Demo.ResourceGroups.ResourceSystem;
using GroupRequest = GGFramework.Demo.ResourceGroups.ResourceItem;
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

        private GroupResources groupResources;
        private NativeBundleLoader groupBackend;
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
                groupResources = gameObject.AddComponent<GroupResources>();
                groupResources.UseShowcaseBackend(groupBackend);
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
            groupResources.Group = LobbyGroup;
            groupResources.AddResourceItem(new GroupRequest(SharedName, GroupResources.Tag.Other, GroupBundle, 0));
            groupResources.AddResourceItem(new GroupRequest(ExclusiveName, GroupResources.Tag.Other, GroupBundle, 1));
            groupResources.StartLoading(null, _ => lobbyDone = true);
            groupResources.Group = RoomGroup;
            groupResources.AddResourceItem(new GroupRequest(SharedName, GroupResources.Tag.Other, GroupBundle, 0));
            groupResources.StartLoading(null, _ => roomDone = true);
            BothGroupBatchesPending = !lobbyDone && !roomDone;
            ShowcaseSmoke.Check(BothGroupBatchesPending, "Lobby and Room batches are both pending", checks);
            yield return ShowcaseSmoke.Until(() => lobbyDone && roomDone, "Both resource groups complete");

            var room = groupResources.GetObject(GroupResources.Tag.Other, SharedName);
            ShowcaseSmoke.Check(groupResources.LoadNumber == 1 && groupResources.LoadTotal == 1 &&
                groupResources.GetObject(GroupResources.Tag.Other, ExclusiveName) == null, "Room has its own queue and cache", checks);
            groupResources.Group = LobbyGroup;
            var lobby = groupResources.GetObject(GroupResources.Tag.Other, SharedName);
            var sharedPayload = lobby?.assetObject as TextAsset;
            var exclusivePayload = groupResources.GetObject(GroupResources.Tag.Other, ExclusiveName)?.assetObject as TextAsset;
            ShowcaseSmoke.Check(sharedPayload != null && exclusivePayload != null &&
                room != null && !ReferenceEquals(room, lobby) && room.assetObject == sharedPayload,
                "Groups hold separate entries for the same Unity object", checks);
            ShowcaseSmoke.Check(groupResources.LoadNumber == 2 && groupResources.LoadTotal == 2,
                "Lobby completes both its requests", checks);

            // The bundle owns the imported TextAssets. Give the demonstration runtime-owned
            // copies so asserting destruction never depends on deleting an imported asset.
            sharedGroupAsset = new TextAsset(sharedPayload.text);
            lobbyOnlyAsset = new TextAsset(exclusivePayload.text);
            groupResources.SetObject(LobbyGroup, GroupResources.Tag.Other,
                new ResourceGroups.ResourceObject(GroupBundle, SharedName, sharedGroupAsset));
            groupResources.SetObject(RoomGroup, GroupResources.Tag.Other,
                new ResourceGroups.ResourceObject(GroupBundle, SharedName, sharedGroupAsset));
            groupResources.SetObject(LobbyGroup, GroupResources.Tag.Other,
                new ResourceGroups.ResourceObject(GroupBundle, ExclusiveName, lobbyOnlyAsset));
        }

        public void ReleaseLobbyGroup()
        {
            if (!GroupsLoaded || GroupsBusy || lobbyReleased) return;
            GroupsBusy = true;
            lobbyReleased = true;
            groupResources.ClearObjects(LobbyGroup);
            StartCoroutine(VerifyGroupRelease(false));
        }

        public void ReleaseRoomGroup()
        {
            if (!LobbyReleaseVerified || GroupsBusy || roomReleased) return;
            GroupsBusy = true;
            roomReleased = true;
            groupResources.ClearObjects(RoomGroup);
            StartCoroutine(VerifyGroupRelease(true));
        }

        private IEnumerator VerifyGroupRelease(bool finalOwner)
        {
            yield return null;
            groupResources.Group = LobbyGroup;
            bool lobbyEmpty = groupResources.GetAssets<TextAsset>(GroupResources.Tag.Other, GroupBundle) == null;
            groupResources.Group = RoomGroup;
            var room = groupResources.GetObject(GroupResources.Tag.Other, SharedName);
            if (!finalOwner)
            {
                LobbyReleaseVerified = lobbyEmpty && lobbyOnlyAsset == null &&
                    sharedGroupAsset != null && room?.assetObject == sharedGroupAsset &&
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
                    bothLoaded && bundle == null && dependency == null;
                GroupReport = RoomReleaseVerified ? "房间已清空，最后一组释放后共享对象已销毁。" : "房间释放验证失败。";
            }
            GroupsBusy = false;
            Log(GroupReport);
        }

        private string GroupProgress(string group, bool released)
        {
            if (released) return "已释放";
            if (groupResources == null) return "未加载";
            groupResources.Group = group;
            return $"{groupResources.LoadNumber}/{groupResources.LoadTotal}";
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

        private void DisposeGroupExperience()
        {
            if (groupResources)
            {
                groupResources.ClearObjects(LobbyGroup);
                groupResources.ClearObjects(RoomGroup);
                groupResources.StopAllCoroutines();
                Destroy(groupResources);
            }
            groupResources = null;
            groupBackend?.Dispose();
            groupBackend = null;
            sharedGroupAsset = lobbyOnlyAsset = null;
        }
    }
}
