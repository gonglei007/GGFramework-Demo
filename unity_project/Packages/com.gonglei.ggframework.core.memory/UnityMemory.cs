using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace GGFramework.Core.Memory
{
    // Measure only owned native objects. Never walk references to shared clips, fonts or materials.
    public sealed class NativeMemoryProbe
    {
        readonly List<Component> components = new List<Component>();

        public static long Bytes(Object value) => value ? Math.Max(0, Profiler.GetRuntimeMemorySizeLong(value)) : 0;

        public long Tree(Transform root)
        {
            if (!root) return 0;
            long bytes = Bytes(root.gameObject);
            root.GetComponents(components);
            foreach (var component in components) bytes += Bytes(component);
            components.Clear();
            for (int i = 0; i < root.childCount; i++) bytes += Tree(root.GetChild(i));
            return bytes;
        }
    }

    /// <summary>Logical texture payload. Physical residency, tiling and driver overhead are not exposed per texture.</summary>
    public static class TextureFootprint
    {
        static long Chain(int width, int height, int levels, GraphicsFormat format)
        {
            if (format == GraphicsFormat.None) return 0;
            long bytes = 0;
            for (int i = 0; i < levels; i++)
            {
                bytes = checked(bytes + GraphicsFormatUtility.ComputeMipmapSize(width, height, format));
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
            }
            return bytes;
        }

        public static long Bytes(Texture2D texture)
        {
            if (!texture) return 0;
            int skipped = Math.Max(0, texture.activeMipmapLimit);
            return Chain(Math.Max(1, texture.width >> skipped), Math.Max(1, texture.height >> skipped),
                Math.Max(1, texture.mipmapCount - skipped), texture.graphicsFormat);
        }

        public static long Bytes(RenderTexture target)
        {
            if (!target || !target.IsCreated()) return 0;
            var d = target.descriptor;
            if (d.dimension != UnityEngine.Rendering.TextureDimension.Tex2D)
                throw new NotSupportedException("Register only 2D render targets.");
            long color = Chain(target.width, target.height, 1, d.graphicsFormat);
            long depth = Chain(target.width, target.height, 1, d.depthStencilFormat);
            long bytes = checked((color + depth) * d.msaaSamples);
            if (d.msaaSamples > 1 && !d.bindMS) bytes += color;
            if (d.useMipMap) bytes += Chain(target.width, target.height, target.mipmapCount, d.graphicsFormat) - color;
            return bytes;
        }
    }
}
