using System;
using System.Collections.Generic;
using GGFramework.Core;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        public sealed class BudgetAsset
        {
            public string Key;
            public Texture2D Texture;
            internal bool Protected;
        }

        public sealed class BudgetRequest
        {
            public string Key;
            public int Sequence;
        }

        public const long BudgetAssetBytes = 64 * 64 * 4;
        private readonly Dictionary<string, BudgetAsset> budgetAssets = new Dictionary<string, BudgetAsset>(StringComparer.Ordinal);
        private readonly List<ResourceRequestQueue<string, BudgetRequest>.Lease> runningBudgetRequests = new List<ResourceRequestQueue<string, BudgetRequest>.Lease>();
        private readonly List<string> budgetStartOrder = new List<string>();
        private ResourceRequestQueue<string, BudgetRequest>.Lease cancelledBudgetLease;
        public BudgetedResourceCache<string, BudgetAsset> BudgetCache { get; private set; }
        public ResourceRequestQueue<string, BudgetRequest> BudgetRequests { get; private set; }
        public int BudgetRequestCreations { get; private set; }
        public string BudgetStartOrder { get { return string.Join(" → ", budgetStartOrder); } }
        public string BudgetStatus { get; private set; }
        public string QueueStatus { get; private set; }

        public void ResetBudgetExperience()
        {
            if (disposed) return;
            DisposeBudgetExperience();
            BudgetRequestCreations = 0;
            budgetStartOrder.Clear();
            cancelledBudgetLease = null;
            BudgetCache = new BudgetedResourceCache<string, BudgetAsset>(24 * 1024, asset =>
            {
                budgetAssets.Remove(asset.Key); // Drop this display owner's reference before Destroy.
                if (asset.Texture != null) Destroy(asset.Texture);
                Log("Cache release：" + asset.Key);
            }, StringComparer.Ordinal);
            BudgetRequests = new ResourceRequestQueue<string, BudgetRequest>(2, StringComparer.Ordinal);
            BudgetStatus = "每张运行时纹理声明 16 KiB；预算 24 KiB。先加载 A、B，再 trim。";
            QueueStatus = "受控模拟完成：入队 A、重复 A、B、C，观察去重和两个准入槽位。";
        }

        public Texture2D BudgetTexture(string key)
        {
            BudgetAsset value;
            return budgetAssets.TryGetValue(key, out value) ? value.Texture : null;
        }

        public void LoadBudgetAsset(string key)
        {
            if (disposed) return;
            BudgetAsset asset;
            if (!BudgetCache.TryGet(key, out asset))
            {
                var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                texture.name = "Showcase budget " + key;
                Color32 color = key == "A" ? new Color32(50, 184, 209, 255)
                    : key == "B" ? new Color32(238, 163, 73, 255) : new Color32(167, 120, 225, 255);
                var pixels = new Color32[64 * 64];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                asset = new BudgetAsset { Key = key, Texture = texture };
                try { BudgetCache.Add(key, asset, BudgetAssetBytes); }
                catch { Destroy(texture); throw; }
                budgetAssets.Add(key, asset);
            }
            asset.Protected = true;
            BudgetStatus = "访问 " + key + "：更新 LRU，并保护到整个范围结束。Add 不自动 trim。";
            Log(BudgetStatus);
        }

        public void TrimBudgetCache()
        {
            if (disposed) return;
            BudgetCache.TrimToBudget();
            BudgetStatus = "Trim 完成；受保护条目可使总权重超过预算。";
            Log(BudgetStatus);
        }

        public void EndBudgetScope(string keepKey = null)
        {
            if (disposed) return;
            BudgetCache.UnpinAll();
            foreach (var item in budgetAssets.Values) item.Protected = false;
            BudgetAsset kept;
            if (keepKey != null && BudgetCache.TryGet(keepKey, out kept)) kept.Protected = true;
            BudgetCache.TrimToBudget();
            BudgetStatus = keepKey == null ? "结束整个范围，按 LRU 回收空闲条目。" : "解除旧范围，只继续保护 " + keepKey + "，再 trim。";
            Log(BudgetStatus);
        }

        public void SetBudget(long bytes)
        {
            if (disposed) return;
            BudgetCache.BudgetBytes = bytes;
            BudgetStatus = "预算改为 " + FormatUtil.DataSize(BudgetCache.BudgetBytes) + "；保护范围内不会被 trim。";
            Log(BudgetStatus);
        }

        public void ClearBudgetCache()
        {
            if (disposed) return;
            BudgetCache.Clear();
            BudgetStatus = "显示拥有者解除所有引用，Clear 强制清理（包括受保护条目）。";
            Log(BudgetStatus);
        }

        public ResourceRequestQueue<string, BudgetRequest>.Lease EnqueueBudgetRequest(string key)
        {
            if (disposed) return null;
            var lease = BudgetRequests.GetOrCreate(key, () => new BudgetRequest { Key = key, Sequence = ++BudgetRequestCreations });
            QueueStatus = "请求 " + key + " → 租约 #" + lease.Value.Sequence + "；同键待办复用同一个租约。";
            Log(QueueStatus);
            PumpBudgetRequests();
            return lease;
        }

        private void PumpBudgetRequests()
        {
            BudgetRequests.Pump(lease =>
            {
                runningBudgetRequests.Add(lease);
                budgetStartOrder.Add(lease.Key);
                Log("Queue start：" + lease.Key + " #" + lease.Value.Sequence);
            });
        }

        public bool CompleteBudgetRequest(ResourceRequestQueue<string, BudgetRequest>.Lease lease)
        {
            if (disposed) return false;
            if (!BudgetRequests.Complete(lease))
            {
                QueueStatus = "忽略过时、重复或未运行租约；当前槽位不变。";
                Log(QueueStatus);
                return false;
            }
            runningBudgetRequests.Remove(lease);
            QueueStatus = "完成 " + lease.Key + " #" + lease.Value.Sequence + "，宿主显式 Pump 下一项。";
            Log(QueueStatus);
            PumpBudgetRequests();
            return true;
        }

        public bool CompleteNextBudgetRequest()
        {
            return !disposed && runningBudgetRequests.Count > 0 && CompleteBudgetRequest(runningBudgetRequests[0]);
        }

        public void SetBudgetConcurrency(int value)
        {
            if (disposed) return;
            BudgetRequests.MaxConcurrency = value;
            PumpBudgetRequests();
            QueueStatus = "并发上限 " + value + "；降低上限不会终止现有工作。";
            Log(QueueStatus);
        }

        public void CancelBudgetRequests()
        {
            if (disposed) return;
            if (runningBudgetRequests.Count > 0) cancelledBudgetLease = runningBudgetRequests[0];
            var cancelled = BudgetRequests.CancelAll();
            runningBudgetRequests.Clear();
            QueueStatus = "已使 " + cancelled.Length + " 个租约失效。此例无真实 I/O；正式宿主随后 abort。";
            Log(QueueStatus);
        }

        public bool ReplayCancelledBudgetResult() { return CompleteBudgetRequest(cancelledBudgetLease); }

        private void DisposeBudgetExperience(ShowcaseCleanup shutdown = null)
        {
            var cleanup = shutdown ?? new ShowcaseCleanup();
            cleanup.Run("Budget requests", () => BudgetRequests?.CancelAll());
            runningBudgetRequests.Clear();
            cleanup.Run("Budget cache", () => BudgetCache?.Clear());
            if (shutdown == null) cleanup.ThrowIfFailed();
        }

        private void DrawBudgetExperience()
        {
            Heading("Core 0.4 预览：资源预算与请求队列", "上半区使用真实运行时纹理演示加权 LRU 和范围保护；下半区手动完成模拟请求，演示准入、去重与取消租约。两项 API 相互独立。");
            Button("重置本页示例", ResetBudgetExperience);
            GUILayout.Label("缓存：预算 " + FormatUtil.DataSize(BudgetCache.BudgetBytes) + " / 总权重 " + FormatUtil.DataSize(BudgetCache.TotalBytes)
                + " / 保护 " + FormatUtil.DataSize(BudgetCache.PinnedBytes) + "\n条目 " + BudgetCache.Count + " / 已移除 " + BudgetCache.Evictions, textStyle);
            GUILayout.BeginHorizontal();
            foreach (string key in new[] { "A", "B", "C" })
            {
                GUILayout.BeginVertical(GUILayout.Width(110));
                var texture = BudgetTexture(key);
                if (texture != null) GUILayout.Label(texture, GUILayout.Width(64), GUILayout.Height(64));
                Button("加载 / 访问 " + key, () => LoadBudgetAsset(key));
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("Trim 到预算", TrimBudgetCache);
            Button("结束范围，只保留 A", () => EndBudgetScope("A"));
            Button("结束整个范围", () => EndBudgetScope());
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("预算 0", () => SetBudget(0));
            Button("预算 24 KiB", () => SetBudget(24 * 1024));
            Button("解除显示并清空", ClearBudgetCache);
            GUILayout.EndHorizontal();
            GUILayout.Label(BudgetStatus, smallStyle);
            GUILayout.Label("权重是声明值，不代表实测 GPU / 进程内存；保护是整个范围的布尔标记，不是逐消费者引用计数。", smallStyle);
            GUILayout.Space(16);
            GUILayout.Label("队列：待办 " + BudgetRequests.PendingCount + "（含运行 " + BudgetRequests.ActiveCount + "） / 上限 " + BudgetRequests.MaxConcurrency
                + " / 峰值 " + BudgetRequests.PeakActiveCount + " / 已取消 " + BudgetRequests.CancelledCount + "\n工厂创建 " + BudgetRequestCreations + " / 启动顺序 " + BudgetStartOrder, textStyle);
            GUILayout.BeginHorizontal();
            Button("入队 A / 再次 A", () => EnqueueBudgetRequest("A"));
            Button("入队 B", () => EnqueueBudgetRequest("B"));
            Button("入队 C", () => EnqueueBudgetRequest("C"));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("完成最早运行项", () => CompleteNextBudgetRequest(), BudgetRequests.ActiveCount > 0);
            Button("取消整个范围", CancelBudgetRequests, BudgetRequests.PendingCount > 0);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("重放已取消回调", () => ReplayCancelledBudgetResult(), cancelledBudgetLease != null);
#endif
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Button("并发 1", () => SetBudgetConcurrency(1));
            Button("并发 2", () => SetBudgetConcurrency(2));
            GUILayout.EndHorizontal();
            GUILayout.Label(QueueStatus, smallStyle);
            GUILayout.Label("先取消，再重新入队同键，再重放旧回调。旧租约不会影响新请求；真实 I/O 终止和过时结果释放仍由宿主负责。", smallStyle);
        }
    }
}
