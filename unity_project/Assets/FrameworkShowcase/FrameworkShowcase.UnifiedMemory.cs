using System;
using GGFramework.Core;
using GGFramework.Core.Memory;
using GGFramework.GGClient.Memory;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        string unifiedResult = "模拟余量变化，同时分配 6 MiB 数组与 4 MiB 渲染纹理。";

        void DrawUnifiedMemory()
        {
            var policy = memory.Unified;
            if (policy != null)
            {
                var reading = policy.Reading;
                bool ios = ClientMemoryMonitor.MobilePlatform == "iOS";
                Heading($"{ClientMemoryMonitor.MobilePlatform} 统一预算 {Size(policy.BudgetBytes)}    {policy.Pressure}",
                    "图形内存与进程用量有重叠，分开观察。");
                GUILayout.Label($"{(ios ? "进程 footprint" : "进程 PSS")} {Counter(reading.Process)}    " +
                    $"{(ios ? "Metal 分配" : "系统图形统计")} {Counter(reading.Graphics)}", textStyle);
                GUILayout.Label($"{(ios ? "应用余量" : "系统高于低内存线")} {Counter(reading.Headroom)}    " +
                    $"预留 {Size(policy.ReserveBytes)}    驱动估算 {Counter(memory.Graphics.DriverEstimate)}", smallStyle);
                GUILayout.Label($"进程峰值 {Size(policy.PeakProcess)}    图形峰值 {Size(policy.PeakGraphics)}", smallStyle);
            }
            Button("移动端统一内存压测", () => RunUnifiedStress(),
                memory.Graphics.Available && (policy == null || policy.Pressure == MemoryPressure.Normal));
            GUILayout.Label(unifiedResult, smallStyle);
        }

        public bool RunUnifiedStress()
        {
            if (!memory.Graphics.Available) return false;
            var policy = new UnifiedMemory(10 * MiB, 4 * MiB);
            long available = 8 * MiB;
            using var monitor = new ClientMemoryMonitor(policy.BudgetBytes, null, policy,
                () => new MobileReading(null, null, available));
            var arrays = new BudgetedResourceCache<int, byte[]>(6 * MiB, _ => { });
            int released = 0;
            var targets = new BudgetedResourceCache<int, RenderTexture>(4 * MiB, rt =>
            {
                rt.Release();
                if (!rt.IsCreated()) released++;
                Destroy(rt);
            });
            monitor.Register(MemoryAccount.Cache("arrays", 6 * MiB, () => arrays));
            monitor.Gpu.Register(MemoryAccount.Cache("targets", 4 * MiB, () => targets));
            var original = RenderTexture.active;
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    var data = new byte[MiB];
                    for (int j = 0; j < data.Length; j += 4096) data[j] = (byte)(i + 1);
                    arrays.Add(i, data, MiB, i == 0);
                }
                FillTargets(targets, 4);
                void Expect(int cpu, int gpu, MemoryPressure level)
                {
                    monitor.Sample();
                    if (arrays.Count != cpu || targets.Count != gpu || released != 4 - gpu ||
                        monitor.UsedBytes != cpu * MiB || monitor.Gpu.UsedBytes != gpu * MiB ||
                        policy.Pressure != level) throw new InvalidOperationException($"统一回收失败 {level}");
                }
                Expect(6, 4, MemoryPressure.Normal);
                available = 2 * MiB;
                Expect(3, 2, MemoryPressure.Warning);
                available = 0;
                Expect(1, 1, MemoryPressure.Critical);
                if (!arrays.TryGet(0, out var held) || held[MiB - 4096] != 1 ||
                    !targets.TryGet(0, out var pinned) || !pinned.IsCreated())
                    throw new InvalidOperationException("统一回收丢失保护项");
                available = 8 * MiB;
                Expect(1, 1, MemoryPressure.Normal);
                if (monitor.EffectiveBudgetBytes != 6 * MiB || monitor.Gpu.EffectiveBudgetBytes != 4 * MiB)
                    throw new InvalidOperationException("预算未恢复");
                arrays.UnpinAll();
                targets.UnpinAll();
                available = 0;
                Expect(0, 0, MemoryPressure.Critical);
                unifiedResult = "通过 · CPU 6 → 3 → 1 MiB，GPU 4 → 2 → 1 MiB，预算已恢复，解除保护后均已释放。";
                Log(unifiedResult);
                return true;
            }
            catch (Exception error)
            {
                unifiedResult = "失败 · " + error.Message;
                throw;
            }
            finally
            {
                RenderTexture.active = original;
                arrays.Clear();
                targets.Clear();
            }
        }
    }
}
