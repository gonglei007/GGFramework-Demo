using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GGFramework.GGResource.Groups;
using UnityEngine;
using LocalGroups = GGFramework.GGResource.Groups.ResourceGroups<
    GGFramework.GGResource.Groups.ResourceTag,
    GGFramework.GGResource.Groups.GroupResourceRequest<GGFramework.GGResource.Groups.ResourceTag>,
    GGFramework.GGResource.Groups.GroupResource>;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        private const string LocalGroup = "showcase";
        private const string ResourceFolder = "FrameworkShowcase";
        private const string ConfigName = "Config";

        private LocalGroups localResourceGroups;
        private readonly Stack<IDisposable> configLeases = new();
        internal int LocalHolds => configLeases.Count;
        internal TextAsset BorrowConfig() =>
            localResourceGroups?.FindAsset(LocalGroup, ResourceTag.Other, ConfigName) as TextAsset;

        // Only for entries already published on this thread. Do not leave a waiter on a miss.
        private static IDisposable HoldCached(LocalGroups groups, string group, string name)
        {
            bool delivered = false;
            var handle = groups.AcquireAsset(group, ResourceTag.Other, name, asset => delivered = asset != null);
            if (delivered) return handle;
            handle.Dispose();
            return null;
        }


        public bool ResourceBusy { get; private set; }
        public string ResourceStatus { get; private set; } = "尚未加载";
        public IResourceInfo CachedResource => localResourceGroups?.Inspect(LocalGroup, ResourceTag.Other, ConfigName);

        private void InitializeLocalResources() => localResourceGroups = CreateLocalGroups();

        private LocalGroups CreateLocalGroups()
        {
            return new LocalGroups(
                (folder, name, asset, completed) => StartCoroutine(ReadLocalResource(folder, name, asset, completed)),
                (folder, name, asset) => new GroupResource(folder, name, asset),
                ownsLoadedAssets: true);
        }

        public void LoadResource(bool missing = false)
        {
            if (ResourceBusy) return;
            if (!missing && BorrowConfig() && HoldCached(localResourceGroups, LocalGroup, ConfigName) is IDisposable cached)
            {
                configLeases.Push(cached);
                ResourceStatus = "缓存命中；引用 +1";
                Log(ResourceStatus);
                return;
            }

            ResourceBusy = true;
            ResourceStatus = "异步加载中…";
            string name = missing ? "Missing" : ConfigName;
            // Reset the previous request batch while retaining live cache entries.
            localResourceGroups.Reset(LocalGroup);
            localResourceGroups.Add(LocalGroup, new GroupResourceRequest<ResourceTag>(
                name, ResourceTag.Other, ResourceFolder, 0));
            localResourceGroups.Start(LocalGroup, null, error =>
            {
                ResourceBusy = false;
                var lease = error == null ? HoldCached(localResourceGroups, LocalGroup, name) : null;
                if (lease == null)
                {
                    ResourceStatus = error == null || error is FileNotFoundException
                        ? "资源不存在；可继续加载正常资源"
                        : "资源加载失败：" + error.Message;
                }
                else
                {
                    configLeases.Push(lease);
                    ResourceStatus = "Unity Resources → GGResource Groups 缓存成功";
                }
                Log(ResourceStatus);
            });
        }

        private static IEnumerator ReadLocalResource(string folder, string name,
            Action<UnityEngine.Object> asset, Action<Exception> completed)
        {
            string path = folder + "/" + name;
            var request = Resources.LoadAsync<TextAsset>(path);
            yield return request;
            if (!(request.asset is TextAsset source) || !source)
            {
                completed(new FileNotFoundException("Missing Resources asset: " + path));
                yield break;
            }

            // Give Groups a runtime-owned copy so it can release it without destroying the imported asset.
            asset(new TextAsset(source.text) { name = name });
            completed(null);
        }

        public void ReleaseResource()
        {
            if (configLeases.Count == 0) return;
            configLeases.Pop().Dispose();
            ResourceStatus = CachedResource == null ? "引用归零，缓存已释放" : "已释放一个引用，资源仍可使用";
            Log(ResourceStatus);
        }

        private void DisposeLocalResources(ShowcaseCleanup cleanup)
        {
            while (configLeases.Count > 0)
                cleanup.Run("Config handle", configLeases.Pop().Dispose);
            cleanup.Run("Local groups", () => localResourceGroups?.Dispose());
        }
    }
}
