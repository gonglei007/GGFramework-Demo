using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GGFramework.Demo.Orchestration;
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
        private ConfigTable<ShopProduct> products = CreateShopTable();
        internal static ConfigTable<ShopProduct> CreateShopTable() => new(
            p => p.Id, ShopProduct.Validate, p => p.Related == null ? null : new[] { p.Related });
        private string shopStatus;
        private Vector2 tabScroll;

        internal ConfigSnapshot<ShopProduct> Catalog => products.Current;
        internal string ShopStatus => shopStatus;
        internal int ShopHolds => ShopBatch?.Icons.Count ?? 0;
        internal int ShopPending => ShopBatch == null ? 0 : ShopBatch.Total - ShopBatch.Completed;
        internal int IconHolds(string id) =>
            localResourceGroups?.Inspect(ShopGroup, ResourceTag.Other, id)?.HoldCount ?? 0;
        internal int IgnoredShopIcons { get; private set; }
        internal Texture2D IconFor(string id) => ShopBatch != null && ShopBatch.Icons.TryGetValue(id, out var tex) ? tex : null;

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

        internal bool LoadCatalog(string name, int pauseAfter = -1)
        {
            if (selected != ShopTab || disposed) return false;
            var asset = StartupData?.Preload?.Borrow("Shop/" + name);
            if (!asset) asset = Resources.Load<TextAsset>(ShopPath + name);
            if (!products.TryReplace(asset ? asset.text : null, out string error))
            {
                shopStatus = $"拒绝 {name} · " + (Catalog == null ? "尚无有效配置" : $"保留 {Catalog.Version}") + " · " + error;
                Log(shopStatus);
                return false;
            }
            BindShop(pauseAfter: pauseAfter);
            Log(shopStatus);
            return true;
        }

        internal sealed class IconBatch
        {
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource();
            internal readonly List<IDisposable> Leases = new List<IDisposable>();
            internal readonly Dictionary<string, Texture2D> Icons = new Dictionary<string, Texture2D>();
            internal readonly HashSet<string> Failed = new HashSet<string>();
            internal readonly int Total, Limit;
            internal readonly bool MissingFirst;
            internal int Started, Completed, Peak, PauseAfter;
            internal int Running => Started - Completed;

            internal IconBatch(int count, int limit, bool missingFirst, int pauseAfter)
            {
                Total = count;
                Limit = limit;
                MissingFirst = missingFirst;
                PauseAfter = pauseAfter;
            }
        }

        private int shopLimit = 2;
        internal IconBatch ShopBatch { get; private set; }

        internal void BindShop(bool missingFirst = false, int pauseAfter = -1)
        {
            ClearShop();
            var items = Catalog.Items;
            var batch = ShopBatch = new IconBatch(items.Count, shopLimit, missingFirst, pauseAfter);
            shopStatus = $"当前表 {Catalog.Version} · {items.Count} 件商品";
            if (AsyncDemo.Provider != null)
                _ = ScheduleIconsAsync(batch, items);
            else
                StartCoroutine(ScheduleIcons(batch, items));
        }

        internal void SetShopLimit(int limit)
        {
            if (limit != 1 && limit != 2 && limit != 4) throw new ArgumentOutOfRangeException(nameof(limit));
            shopLimit = limit;
            if (selected == ShopTab && Catalog != null) BindShop();
        }

        private async Task ScheduleIconsAsync(IconBatch batch, IReadOnlyList<ShopProduct> items)
        {
            try
            {
                await AsyncDemo.Provider.RunLimitedAsync(this, batch.Total, batch.Limit,
                    (index, done) => StartIcon(batch, items[index], index, done), batch.Stop.Token);
            }
            catch (OperationCanceledException) when (batch != ShopBatch) { }
            catch (Exception error) { FailShopBatch(batch, error); }
        }

        private IEnumerator ScheduleIcons(IconBatch batch, IReadOnlyList<ShopProduct> items)
        {
            while (batch == ShopBatch && batch.Started < batch.Total)
            {
                if (batch.Running >= batch.Limit) { yield return null; continue; }
                int index = batch.Started;
                try { StartIcon(batch, items[index], index, error => FailShopBatch(batch, error)); }
                catch (Exception error) { FailShopBatch(batch, error); }
            }
        }

        private void FailShopBatch(IconBatch batch, Exception error)
        {
            if (error == null || batch != ShopBatch) return;
            ClearShop();
            Log(shopStatus = "图标批次失败 · " + error.Message);
        }

        private void StartIcon(IconBatch batch, ShopProduct item, int index, Action<Exception> done)
        {
            if (batch != ShopBatch) { done(new OperationCanceledException()); return; }
            var handle = localResourceGroups.AcquireAsset(ShopGroup, ResourceTag.Other, item.Id, asset =>
            {
                if (batch == ShopBatch) batch.Icons[item.Id] = (Texture2D)asset;
            });
            batch.Leases.Add(handle);
            batch.Started++;
            batch.Peak = Math.Max(batch.Peak, batch.Running);
            string path = batch.MissingFirst && index == 0 ? "__missing_icon__" : item.Icon;
            var request = Resources.LoadAsync<Texture2D>(ShopPath + path);
            StartCoroutine(ReadShopIcon(batch, item, request, handle, done));
        }

        private IEnumerator ReadShopIcon(IconBatch batch, ShopProduct item, ResourceRequest request,
            IDisposable handle, Action<Exception> done)
        {
            yield return request;
            // Keep fast local reads visible. Pausing delivery also makes the cancellation race repeatable.
            float readyAt = Time.realtimeSinceStartup + 0.25f;
            while (batch == ShopBatch && (Time.realtimeSinceStartup < readyAt ||
                   (batch.PauseAfter >= 0 && batch.Completed >= batch.PauseAfter)))
                yield return null;

            if (batch != ShopBatch)
            {
                IgnoredShopIcons++;
                yield break; // The scheduler has already cancelled this wait.
            }

            try
            {
                if (request.asset is Texture2D source && source && source.isReadable)
                {
                    // Only the runtime copy belongs to Groups, never the shared Resources texture.
                    var icon = Instantiate(source);
                    icon.name = item.Icon;
                    icon.filterMode = FilterMode.Point;
                    localResourceGroups.RegisterAsset(ShopGroup, ResourceTag.Other, ShopPath, item.Id, icon);
                }
                else
                {
                    // A missing icon is a single item outcome. Let the rest of the queue run.
                    batch.Failed.Add(item.Id);
                    batch.Leases.Remove(handle);
                    handle.Dispose();
                    Log("图标缺失或未启用 Read/Write · " + item.Id);
                }
                batch.Completed++;
            }
            catch (Exception error) { done(error); yield break; }
            done(null);
        }

        internal void CancelShopBatch()
        {
            int completed = ShopBatch.Completed;
            ClearShop();
            shopStatus = $"已取消 · 完成 {completed}/{Catalog.Items.Count} · 已释放本批图标";
        }

        private void ClearShop()
        {
            var batch = ShopBatch;
            if (batch == null) return;
            ShopBatch = null; // Invalidate before cancellation or release can run a callback.
            var cleanup = new ShowcaseCleanup();
            cleanup.Run("Shop cancel", batch.Stop.Cancel);
            cleanup.Run("Shop token", batch.Stop.Dispose);
            batch.Icons.Clear();
            foreach (var handle in batch.Leases) cleanup.Run("Shop icon", handle.Dispose);
            batch.Leases.Clear();
            cleanup.Run("Shop group", () => localResourceGroups?.Clear(ShopGroup));
            cleanup.ThrowIfFailed();
        }

        internal IEnumerator QuickShopSwap()
        {
            if (!LoadCatalog("V1", pauseAfter: 0)) yield break;
            var batch = ShopBatch;
            while (batch == ShopBatch && batch.Started < Math.Min(batch.Limit, batch.Total))
                yield return null;
            if (batch != ShopBatch) yield break;
            batch.PauseAfter = -1;
            LoadCatalog("V2");
        }

        private void DrawConfigShop()
        {
            Heading("GGData · 配置商店", "切换 V1 / V2 查看同一 ID 的新商品。尝试错误表，观察当前商品、价格和图标保持不变。");
            GUILayout.BeginHorizontal();
            Button("载入 V1", () => LoadCatalog("V1"));
            Button("更新 V2", () => LoadCatalog("V2"));
            Button("快速 V1 → V2", () => StartCoroutine(QuickShopSwap()));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("重复 ID", () => LoadCatalog("Duplicate"));
            Button("缺少价格", () => LoadCatalog("Missing"));
            Button("引用不存在", () => LoadCatalog("Broken"));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("8 件集市", () => LoadCatalog("Market"));
            Button("并发 1", () => SetShopLimit(1), Catalog != null);
            Button("并发 2", () => SetShopLimit(2), Catalog != null);
            Button("并发 4", () => SetShopLimit(4), Catalog != null);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("重新加载", () => BindShop(), Catalog != null);
            Button("模拟首图缺失", () => BindShop(true), Catalog != null);
            if (ShopBatch != null && ShopBatch.PauseAfter >= 0)
                Button("继续交付", () => ShopBatch.PauseAfter = -1);
            else
                Button("暂留首批", () => BindShop(pauseAfter: 0), Catalog != null);
            Button("取消批次", CancelShopBatch, ShopPending > 0);
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            GUILayout.Label(shopStatus, textStyle);
            var batch = ShopBatch;
            string mode = AsyncDemo.Provider == null ? "协程" : "CsAsync";
            if (batch != null)
            {
                GUILayout.Label($"{mode} · 并发上限 {batch.Limit}    完成 {batch.Completed}/{batch.Total}    排队 {batch.Total - batch.Started}    加载中 {batch.Running}    峰值 {batch.Peak}", smallStyle);
                var bar = GUILayoutUtility.GetRect(0, 7, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    Fill(bar, new Color(0.12f, 0.17f, 0.23f));
                    float unit = bar.width / batch.Total;
                    bar.width = unit * ShopHolds;
                    Fill(bar, new Color(0.18f, 0.75f, 0.72f));
                    bar.x += bar.width;
                    bar.width = unit * batch.Failed.Count;
                    Fill(bar, new Color(1f, 0.63f, 0.28f));
                }
                GUILayout.Label($"已持有 {ShopHolds}    失败 {batch.Failed.Count}    已忽略旧回调 {IgnoredShopIcons}", smallStyle);
            }
            var view = Catalog;
            if (view == null) return;
            foreach (var row in view.Items)
            {
                GUILayout.BeginHorizontal(GUI.skin.box);
                var icon = IconFor(row.Id);
                if (icon) GUILayout.Label(icon, GUILayout.Width(70), GUILayout.Height(70));
                else GUILayout.Label(batch == null ? "已停止" : batch.Failed.Contains(row.Id) ? "缺图" : "加载中", smallStyle, GUILayout.Width(70), GUILayout.Height(70));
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
