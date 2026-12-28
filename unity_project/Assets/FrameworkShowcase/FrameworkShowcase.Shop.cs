using System;
using System.Collections;
using System.Collections.Generic;
using GGFramework.Core;
using GGFramework.GGData.Config;
using GGFramework.GGResource.Groups;
using Newtonsoft.Json;
using UnityEngine;

namespace GGFramework.Demo
{
    internal sealed class ShopProduct
    {
        [JsonProperty("id", Required = Required.Always)] public string Id { get; private set; }
        [JsonProperty("name", Required = Required.Always)] public string Name { get; private set; }
        [JsonProperty("price", Required = Required.Always)] public int Price { get; private set; }
        [JsonProperty("icon", Required = Required.Always)] public string Icon { get; private set; }
        [JsonProperty("related")] public string Related { get; private set; }

        public static string Validate(ShopProduct row)
        {
            if (string.IsNullOrWhiteSpace(row.Name)) return "商品名不能为空";
            if (row.Price <= 0) return "价格必须大于零";
            switch (row.Icon)
            {
                case "Tonic": case "Shield": case "Star": case "Crystal": return null;
                default: return "未知图标 " + row.Icon;
            }
        }
    }

    public partial class FrameworkShowcase
    {
        internal const int ShopTab = 11;
        private const string ShopGroup = "config-shop";
        private const string ShopPath = "FrameworkShowcase/Shop/";
        private readonly ConfigTable<ShopProduct> products = new ConfigTable<ShopProduct>(
            p => p.Id, ShopProduct.Validate, p => p.Related == null ? null : new[] { p.Related });
        private readonly GenerationScope shopGeneration = new GenerationScope();
        private readonly List<IDisposable> iconLeases = new List<IDisposable>();
        private readonly Dictionary<string, Texture2D> shopIcons = new Dictionary<string, Texture2D>();
        private string shopStatus;
        private Vector2 tabScroll;

        internal ConfigSnapshot<ShopProduct> Catalog => products.Current;
        internal string ShopStatus => shopStatus;
        internal int ShopHolds => shopIcons.Count;
        internal int ShopPending => iconLeases.Count - ShopHolds;
        internal int IconHolds(string id) =>
            localResourceGroups?.Inspect(ShopGroup, ResourceTag.Other, id)?.HoldCount ?? 0;
        internal int IgnoredShopIcons { get; private set; }
        internal Texture2D IconFor(string id) => shopIcons.TryGetValue(id, out var tex) ? tex : null;

        internal void SelectShowcaseTab(int tab)
        {
            contentScroll = Vector2.zero;
            if (tab == selected) return;
            if (selected == ShopTab) ClearShop();
            if (selected == AsyncTab) CancelAsyncPage();
            selected = tab;
            if (tab != ShopTab) return;
            if (Catalog == null) LoadCatalog("V1");
            else BindShop();
        }

        internal bool LoadCatalog(string name)
        {
            if (selected != ShopTab || disposed) return false;
            var asset = Resources.Load<TextAsset>(ShopPath + name);
            if (!products.TryReplace(asset ? asset.text : null, out string error))
            {
                shopStatus = $"拒绝 {name} · " + (Catalog == null ? "尚无有效配置" : $"保留 {Catalog.Version}") + " · " + error;
                Log(shopStatus);
                return false;
            }
            BindShop();
            Log(shopStatus);
            return true;
        }

        private void BindShop()
        {
            ClearShop();
            shopStatus = $"当前表 {Catalog.Version} · {Catalog.Items.Count} 件商品";
            var generation = shopGeneration.Capture();
            foreach (var item in Catalog.Items)
            {
                string id = item.Id;
                var handle = localResourceGroups.AcquireAsset(ShopGroup, ResourceTag.Other, id, asset =>
                {
                    if (generation.IsCurrent) shopIcons[id] = (Texture2D)asset;
                });
                iconLeases.Add(handle);
                StartCoroutine(ReadShopIcon(item, generation, handle));
            }
        }

        private IEnumerator ReadShopIcon(ShopProduct item, GenerationToken generation, IDisposable handle)
        {
            var request = Resources.LoadAsync<Texture2D>(ShopPath + item.Icon);
            yield return request;
            // Even cached icons arrive later than a same-frame table change.
            if (!generation.IsCurrent)
            {
                IgnoredShopIcons++;
                yield break;
            }
            if (!(request.asset is Texture2D source) || !source || !source.isReadable)
            {
                iconLeases.Remove(handle);
                handle.Dispose();
                shopStatus = "请检查图标文件及 Read/Write 导入设置 · " + item.Icon;
                Log(shopStatus);
                yield break;
            }
            // Groups owns only the runtime copy, never the shared Resources source.
            var icon = Instantiate(source);
            icon.name = item.Icon;
            icon.filterMode = FilterMode.Point;
            localResourceGroups.RegisterAsset(ShopGroup, ResourceTag.Other, ShopPath, item.Id, icon);
        }

        private void ClearShop()
        {
            shopGeneration.Advance();
            shopIcons.Clear();
            var cleanup = new ShowcaseCleanup();
            foreach (var handle in iconLeases) cleanup.Run("Shop icon", handle.Dispose);
            iconLeases.Clear();
            cleanup.Run("Shop group", () => localResourceGroups?.Clear(ShopGroup));
            cleanup.ThrowIfFailed();
        }

        private void DisposeShop()
        {
            try { ClearShop(); }
            finally { shopGeneration.Dispose(); }
        }

        private void DrawConfigShop()
        {
            Heading("GGData · 配置商店", "切换 V1 / V2 查看同一 ID 的新商品。尝试错误表，观察当前商品、价格和图标保持不变。");
            GUILayout.BeginHorizontal();
            Button("载入 V1", () => LoadCatalog("V1"));
            Button("更新 V2", () => LoadCatalog("V2"));
            Button("快速 V1 → V2", () => { LoadCatalog("V1"); LoadCatalog("V2"); });
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("重复 ID", () => LoadCatalog("Duplicate"));
            Button("缺少价格", () => LoadCatalog("Missing"));
            Button("引用不存在", () => LoadCatalog("Broken"));
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            GUILayout.Label(shopStatus, textStyle);
            GUILayout.Label($"等待图标 {ShopPending}    已持有 {ShopHolds}    已忽略旧回调 {IgnoredShopIcons}", smallStyle);
            var view = Catalog;
            if (view == null) return;
            foreach (var row in view.Items)
            {
                GUILayout.BeginHorizontal(GUI.skin.box);
                var icon = IconFor(row.Id);
                if (icon) GUILayout.Label(icon, GUILayout.Width(70), GUILayout.Height(70));
                else GUILayout.Label("加载中", smallStyle, GUILayout.Width(70), GUILayout.Height(70));
                GUILayout.BeginVertical();
                GUILayout.Label(row.Name, headingStyle);
                string more = row.Related == null ? "" : "    推荐搭配 · " + view.Get(row.Related).Name;
                GUILayout.Label("ID " + row.Id + more, smallStyle);
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                GUILayout.Label(row.Price + " 金币", headingStyle);
                GUILayout.EndHorizontal();
            }
        }
    }
}
