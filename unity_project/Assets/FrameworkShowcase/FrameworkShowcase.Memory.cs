using System;
using GGFramework.Core;
using GGFramework.Core.Memory;
using GGFramework.GGClient.Memory;
using GGFramework.MemoryIntegration;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        internal const int MemoryTab = 14;
        const int MiB = 1024 * 1024;
        ClientMemoryMonitor memory;
        readonly BudgetedResourceCache<int, byte[]> stress = new BudgetedResourceCache<int, byte[]>(MiB, _ => { });
        string stressResult = "独立测试缓存 · 每轮最多 4 MiB，不触发系统内存警报";
        long profile;

        void StartMemory()
        {
            profile = ClientMemoryMonitor.DeviceBudget(SystemInfo.systemMemorySize);
            memory = new ClientMemoryMonitor(profile, Log);
            long Share(int percent) => memory.BudgetBytes * percent / 100;
            MemoryAccount Textures(bool gpu, long limit) => GGResourceMemory.Textures<BudgetAsset>(limit, gpu,
                () => budgetAssets.Values, asset => asset.Texture, asset => asset.Protected, () => BudgetCache.Trim(0),
                () => SharedBadge?.Asset, () => VisiblePageCard?.Asset, () => CachedResource?.Asset, () => borrowedGroupAsset);
            memory.Register(Textures(false, Share(35)));
            var tokens = new NativeMemoryProbe();
            memory.Register(new MemoryAccount("Core", Share(5), () =>
            {
                long held = 0, idle = 0;
                for (int i = 0; i < tokenRoot.childCount; i++)
                {
                    var child = tokenRoot.GetChild(i);
                    if (child.gameObject.activeSelf) held += tokens.Tree(child);
                    else if (pool.CountInactive != 0) idle += tokens.Tree(child);
                }
                return new MemoryUsage(held, idle);
            }, _ => pool.Clear(), MemoryBasis.UnityObject));
            memory.Register(GGClientMemory.Runtime(Share(5), runtime, messages));
            memory.Register(GGUIMemory.Hierarchy(Share(10), () => Ui, () => Ui.transform.parent,
                () => MemoryUsage.Text(PageLoadedContent),
                () => selected != 4 && selected != 0 && !PageLoadBusy && StartupData == null,
                () => PageLoadedContent = string.Empty));
            memory.Register(GGAudioMemory.MeasuredChannels(Share(10), () => optionalAudio, () => optionalAudioHost,
                () => !musicEnabled && selected != 8 && optionalAudio.MusicPosition == 0, ReleaseIdleAudio,
                () => softEffect, () => brightEffect, () => demoMusic));
            bool CanUnload() => selected != 9 && !loadingHit && hitScope?.CanUnload == true;
            memory.Register(GGRenderingMemory.MeasuredEffects(Share(15), () => hitScope?.Player,
                CanUnload, () => CloseHitScene(), () => hitScope?.NativeBytes ?? 0));
            var graphics = memory.Gpu;
            graphics.Register(Textures(true, graphics.BudgetBytes / 2));
            graphics.Register(GGRenderingMemory.Preview(graphics.BudgetBytes * 4 / 10, () => hitScope?.Player,
                () => hitScope?.Preview, CanUnload, () => CloseHitScene()));
            graphics.Register(GGUIMemory.Atlas(graphics.BudgetBytes / 10,
                () => font && font.material ? font.material.mainTexture as Texture2D : null));
            if (memory.Unified != null)
                memory.Unified.GraphicsLimitBytes = profile * 2;
            else if (!Application.isEditor && memory.Graphics.DeviceMiB > 0)
                memory.DedicatedLimitBytes = memory.Graphics.DeviceMiB * (long)MiB * 85 / 100;
            memory.Register(GGDataMemory.Config(Share(10), () => Catalog, row =>
                4 + MemoryUsage.Text(row.Id) + MemoryUsage.Text(row.Name) + MemoryUsage.Text(row.Icon) + MemoryUsage.Text(row.Related),
                () => selected != ShopTab && ShopBatch == null && StartupData?.Preload?.Products == null,
                () => products = CreateShopTable()));
            memory.Register(GGNetworkMemory.Transport(Share(7), () => MemoryUsage.Text(lastHttpResult)
                + MemoryUsage.Text(dialogMessage) + MemoryUsage.Text(retryRoute) + (NetworkBusy ? requestPayload : 0),
                () => dnsResolver == null ? 0 : MemoryUsage.Text(dnsStatus),
                () => !dnsBusy && !NetworkBusy && selected != 3, ReleaseIdleDns, () => httpClient, () => dnsBusiness));
            memory.Register(GGUserMemory.Session(Share(3), () => channelSession, () => AuthSignedIn ? authSession.UserId : null,
                () => MemoryUsage.Text(AuthStatus),
                () => !AuthBusy && !AuthSignedIn && !AuthNeedsLogin && selected != 5 && selected != OnlineTab,
                () => AuthStatus = string.Empty));
            memory.Register(MemoryAccount.Cache("压力测试", MiB, () => stress));
            memory.Sample();
        }

        void ReleaseIdleAudio()
        {
            optionalAudio.Dispose();
            optionalAudio = null;
            Destroy(softEffect);
            Destroy(brightEffect);
            Destroy(demoMusic);
            Destroy(optionalAudioHost);
            softEffect = brightEffect = demoMusic = null;
            optionalAudioHost = null;
        }

        void ReleaseIdleDns()
        {
            if (dnsBusiness?.InFlightCount > 0) return;
            ReleaseAll(DisposeHttpDns);
            dnsResolver = null;
            dnsBusiness = null;
            dnsProvider = null;
            dnsStatus = string.Empty;
        }

        public void RunMemoryStress()
        {
            stress.Clear();
            try
            {
                if (memory.Accounts.Count != 10) throw new InvalidOperationException("模块注册不完整");
                for (int i = 0; i < 16; i++)
                {
                    var data = new byte[MiB / 4];
                    for (int pos = 0; pos < data.Length; pos += 4096) data[pos] = (byte)(i + 1);
                    stress.Add(i, data, data.Length);
                }
                stress.UnpinAll();
                if (!stress.TryGet(0, out var held)) throw new InvalidOperationException("缺少保护项");
                memory.Sample();
                foreach (var account in memory.Accounts)
                    if (account.Error != null) throw new InvalidOperationException(account.Name + " " + account.Error);
                long after = stress.TotalBytes;
                if (after != MiB || stress.PinnedBytes != MiB / 4)
                    throw new InvalidOperationException("自动裁剪结果异常");
                memory.Sample(true);
                if (stress.TotalBytes != MiB / 4 || !stress.TryGet(0, out var kept) ||
                    !ReferenceEquals(held, kept) || kept[0] != 1)
                    throw new InvalidOperationException("保护项校验失败");
                stress.UnpinAll();
                stress.Trim(0);
                if (stress.Count != 0) throw new InvalidOperationException("未完全释放");
                stressResult = "通过 · 4 MiB → 自动裁剪 1 MiB → 紧急回收后保护 256 KiB → 释放 0 B";
                Log(stressResult);
            }
            catch (Exception e)
            {
                stressResult = "失败 · " + e.Message;
                throw;
            }
            finally { stress.Clear(); memory.Sample(); }
        }

        static string Size(long bytes) => bytes >= MiB ? $"{bytes / (double)MiB:0.##} MiB" :
            bytes >= 1024 ? $"{bytes / 1024.0:0.#} KiB" : $"{bytes} B";

        void DrawMemory()
        {
            Heading("内存监控", "每秒采样 · 仅统计接入对象和数据载荷。Unity、托管堆和 GPU 数据有重叠，请勿相加。");
            GUILayout.Label($"Unity 已分配 {Size(memory.UnityBytes)}    托管堆已用 {Size(memory.ManagedBytes)}    系统低内存事件 {memory.LowMemoryEvents}", textStyle);
            GUILayout.Label($"模块合计 {Size(memory.UsedBytes)} / {Size(memory.EffectiveBudgetBytes)}    峰值 {Size(memory.PeakBytes)}    {memory.Pressure}", headingStyle);
            GUILayout.BeginHorizontal();
            Button("立即采样", () => memory.Sample());
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Button("模拟低内存", () => memory.Sample(true));
#endif
            Button("运行压力测试", RunMemoryStress);
            GUILayout.EndHorizontal();
            GUILayout.Label(stressResult, smallStyle);
            GUILayout.Label("模拟低内存和压测都会清理各模块可回收项，包括空闲池和历史日志。", smallStyle);
            DrawUnifiedMemory();
            DrawGpuMemory();
            Heading("模块内存", "原生对象由 Unity 计量，托管载荷只统计已知字段和缓冲区。");
            DrawAccounts(memory);
        }

        void DrawAccounts(BudgetGroup group)
        {
            foreach (var a in group.Accounts)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(a.Name, textStyle, GUILayout.Width(110));
                var rect = GUILayoutUtility.GetRect(60, 18, GUILayout.ExpandWidth(true));
                Fill(rect, new Color(.12f, .18f, .25f));
                rect.width *= Mathf.Clamp01((float)a.Usage.UsedBytes / Math.Max(1, a.BudgetBytes));
                Fill(rect, a.Pressure == MemoryPressure.Normal ? new Color(.1f,.73f,.65f) : new Color(1f,.55f,.19f));
                GUILayout.Label($" {Size(a.Usage.UsedBytes)} / {Size(a.BudgetBytes)} · {a.Error ?? a.Pressure.ToString()}", smallStyle, GUILayout.Width(270));
                GUILayout.EndHorizontal();
                string basis = a.Basis == MemoryBasis.Estimated ? "估算" : a.Basis == MemoryBasis.Declared ? "声明权重" :
                    a.Basis == MemoryBasis.Mixed ? "混合计量" : a.Basis == MemoryBasis.Payload ? "数据载荷" :
                    a.Basis == MemoryBasis.GraphicsFormat ? "格式计算" : "原生对象";
                GUILayout.Label($"{basis}    峰值 {Size(a.PeakBytes)}    保护 {Size(a.Usage.PinnedBytes)}    可回收 {Size(a.Usage.ReclaimableBytes)}    已回收 {Size(a.ReleasedBytes)} / {a.TrimCount} 次", smallStyle);
                GUILayout.Space(5);
            }
        }
    }
}
