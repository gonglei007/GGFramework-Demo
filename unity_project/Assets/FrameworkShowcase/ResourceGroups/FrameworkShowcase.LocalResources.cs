using System;
using System.Collections;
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

        public bool ResourceBusy { get; private set; }
        public string ResourceStatus { get; private set; } = "尚未加载";
        public GroupResource CachedResource => localResourceGroups?.Find(LocalGroup, ResourceTag.Other, ConfigName);

        private void InitializeLocalResources()
        {
            localResourceGroups = new LocalGroups(
                (folder, name, asset, completed) => StartCoroutine(ReadLocalResource(folder, name, asset, completed)),
                (folder, name, asset) => new GroupResource(folder, name, asset),
                ownsLoadedAssets: true);
        }

        public void LoadResource(bool missing = false)
        {
            if (ResourceBusy) return;
            if (!missing && CachedResource != null)
            {
                localResourceGroups.Retain(LocalGroup, ResourceTag.Other, ConfigName);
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
                if (error != null)
                {
                    ResourceStatus = error is FileNotFoundException
                        ? "资源不存在；可继续加载正常资源"
                        : "资源加载失败：" + error.Message;
                }
                else
                {
                    localResourceGroups.Retain(LocalGroup, ResourceTag.Other, name);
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
            localResourceGroups.Release(LocalGroup, ResourceTag.Other, ConfigName);
            ResourceStatus = CachedResource == null ? "引用归零，缓存已释放" : "已释放一个引用，资源仍可使用";
            Log(ResourceStatus);
        }
    }
}
