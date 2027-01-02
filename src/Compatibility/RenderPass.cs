// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEngine;

namespace MofuRun;

// Installed only while an upstream texture pass owns the render targets.
internal abstract class RenderPass : IDisposable
{
    internal abstract void Blit(Texture source, RenderTexture target, bool copy);
    internal abstract void Clear(RenderTexture target, Color32 color);
    internal abstract void Read(RenderTexture source, Span<Color32> destination);
    internal abstract void Release(RenderTexture target);
    public abstract void Dispose();
}
