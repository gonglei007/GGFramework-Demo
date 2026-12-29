using System;
using GGFramework.Core;
using GGFramework.Core.Memory;
using GGFramework.GGClient.Memory;
using UnityEngine;

namespace GGFramework.Demo
{
    public partial class FrameworkShowcase
    {
        string gpuResult = "压测将创建 8 张 512 × 512 的渲染纹理，验证回收后保护项仍可读。";

        static string Counter(long? bytes) => bytes.HasValue ? Size(bytes.Value) : "暂无数据";

        void DrawGpuMemory()
        {
            var gpu = memory.Gpu;
            var metrics = memory.Graphics;
            GUILayout.Space(12);
            Heading($"GPU 资源  {Size(gpu.UsedBytes)} / {Size(gpu.EffectiveBudgetBytes)}    {gpu.Pressure}",
                "按已登记纹理的格式与尺寸计算。下方进程计数覆盖整个编辑器或 Player。");
            if (memory.Unified == null)
                GUILayout.Label($"进程专用 {Counter(metrics.Dedicated)}    共享 {Counter(metrics.Shared)}    驱动估算 {Counter(metrics.DriverEstimate)}", textStyle);
            long guard = memory.Unified?.GraphicsLimitBytes ?? memory.DedicatedLimitBytes;
            string threshold = guard > 0 ? Size(guard) : "未启用";
            GUILayout.Label($"图形内存保护阈值 {threshold}    资源峰值 {Size(gpu.PeakBytes)}    本次释放 {Size(gpu.LastReleasedBytes)}", smallStyle);
            GUILayout.BeginHorizontal();
            Button("GPU 压测", () => RunGpuStress(), metrics.Available);
            Button("回收空闲 GPU 资源", () => gpu.Sample(true), metrics.Available);
            GUILayout.EndHorizontal();
            GUILayout.Label(metrics.Available ? gpuResult : "无图形设备，GPU 压测不可用。", smallStyle);
            DrawAccounts(gpu);
        }

        static void FillTargets(BudgetedResourceCache<int, RenderTexture> cache, int count)
        {
            var original = RenderTexture.active;
            for (int i = 0; i < count; i++)
            {
                var target = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                { name = "Memory probe " + i, useMipMap = false, antiAliasing = 1 };
                try
                {
                    if (!target.Create()) throw new InvalidOperationException("无法创建渲染纹理");
                    RenderTexture.active = target;
                    GL.Clear(false, true, i == 0 ? Color.red : Color.blue);
                    cache.Add(i, target, TextureFootprint.Bytes(target), i == 0);
                }
                catch
                {
                    RenderTexture.active = original;
                    target.Release();
                    Destroy(target);
                    throw;
                }
            }
            RenderTexture.active = original;
        }

        // Independent budget domain: neither the user's live limits nor active render target are changed.
        public bool RunGpuStress()
        {
            if (!memory.Graphics.Available) return false;
            int released = 0;
            using var budget = new BudgetGroup("GPU stress", 8 * MiB);
            var cache = new BudgetedResourceCache<int, RenderTexture>(8 * MiB, texture =>
            {
                texture.Release();
                if (texture.IsCreated()) throw new InvalidOperationException("RenderTexture.Release");
                released++;
                Destroy(texture);
            });
            var account = MemoryAccount.Cache("targets", 4 * MiB, () => cache);
            budget.Register(account);
            var original = RenderTexture.active;
            Texture2D pixel = null;
            try
            {
                FillTargets(cache, 8);
                void Expect(int count)
                {
                    if (account.Error != null || cache.Count != count || released != 8 - count ||
                        budget.UsedBytes != count * MiB || account.Usage.PinnedBytes != (count > 0 ? MiB : 0))
                        throw new InvalidOperationException($"回收后预期 {count} 张，实际 {cache.Count} 张，{account.Error}");
                }
                budget.Sample();
                Expect(4);
                if (budget.PeakBytes != 8 * MiB) throw new InvalidOperationException("峰值不匹配");
                budget.SetBudget(2 * MiB);
                budget.Sample();
                Expect(2);
                budget.Sample(true);
                Expect(1);
                if (!cache.TryGet(0, out var held) || !held.IsCreated())
                    throw new InvalidOperationException("保护项丢失");
                RenderTexture.active = held;
                pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
                pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                var result = pixel.GetPixel(0, 0);
                if (result.r < .95f || result.g > .05f || result.b > .05f)
                    throw new InvalidOperationException("保护纹理像素校验失败");
                RenderTexture.active = original;
                cache.UnpinAll();
                account.SetBudget(0);
                budget.Sample();
                Expect(0);
                gpuResult = "通过 · 8 → 4 → 2 → 1 → 0 MiB，保护纹理红色像素读回成功，8 张全部释放。";
                Log(gpuResult);
                return true;
            }
            catch (Exception error)
            {
                gpuResult = "失败 · " + error.Message;
                throw;
            }
            finally
            {
                RenderTexture.active = original;
                if (pixel) Destroy(pixel);
                cache.Clear();
            }
        }
    }
}
