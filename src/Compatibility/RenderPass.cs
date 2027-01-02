// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEngine;

namespace MofuRun;

// Pixel bounds use the same half-open intervals as the CPU atlas rasterizer.
internal readonly record struct BlitRegion(int X, int Y, int Width, int Height, Vector4 Rect,
    Vector3 U, Vector3 V, bool Clip, Vector4 Scale, Vector4 Bias)
{
    internal static BlitRegion Full(RenderTexture target) =>
        new(0, 0, target.width, target.height, new(0,0,1,1), new(1,0,0), new(0,1,0), false, new(1,1,1,1), default);
}

// Installed only while an upstream texture pass owns the render targets.
internal abstract class RenderPass : IDisposable
{
    internal abstract void Blit(Texture source, RenderTexture target, bool copy);
    internal abstract void Draw(Texture source, RenderTexture target, BlitRegion region);
    internal abstract void DrawMesh(Mesh mesh, Material material, int pass);
    internal abstract void Clear(RenderTexture target, Color32 color);
    internal abstract void Read(RenderTexture source, Span<Color> destination);
    internal abstract void Read(RenderTexture source, Span<Color32> destination);
    internal abstract void Release(RenderTexture target);
    public abstract void Dispose();
}
