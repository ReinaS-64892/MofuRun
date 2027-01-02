// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using net.rs64.TexTransCore;
using UnityEngine;
using Color = UnityEngine.Color;
using Format = net.rs64.TexTransCore.TexTransCoreTextureFormat;

namespace MofuRun;

internal sealed partial class RenderTargets : RenderPass
{
    readonly ITexTransCoreEngine engine;
    readonly Dictionary<RenderTexture, ITTRenderTexture> targets = new();
    readonly RenderPass previous;
    readonly RenderTexture active;

    readonly HashSet<RenderTexture> borrowed = new();
    readonly bool scoped;

    internal RenderTargets(ITexTransCoreEngine engine, bool scoped)
    {
        this.engine = engine;
        active = RenderTexture.active;
        previous = EditorPackages.Rendering;
        this.scoped = scoped;
        if (scoped) EditorPackages.Rendering = this;
    }

    // TTT owns this texture. The Unity view can be used between NDMF passes
    // without routing unrelated tools through this engine.
    internal RenderTexture Borrow(ITTRenderTexture texture)
    {
        var view = new RenderTexture(texture.Width, texture.Hight, this) { name = texture.Name };
        borrowed.Add(view);
        if (EditorContext.Active is {} scene) scene.External = this;
        targets.Add(view, texture);
        return view;
    }

    internal ITTComputeHandler Shader(string name) =>
        engine.GetComputeHandler(engine.GetExKeyQuery<IQuayGeneraleComputeKey>().GenealCompute[name]);

    internal ITTRenderTexture Target(RenderTexture texture)
    {
        if (texture.Owner != null && texture.Owner != this)
            throw new InvalidOperationException("RenderTexture belongs to another context.");
        if (texture.width > 8192 || texture.height > 8192 || texture.mipmapCount != 1 || texture.volumeDepth != 1)
            throw new NotSupportedException("TTCE requires a single 2D surface up to 8192 pixels per side.");
        if (!targets.TryGetValue(texture, out var result))
        {
            targets.Add(texture, result = engine.CreateRenderTexture(texture.width, texture.height));
            texture.Owner = this;
        }
        return result;
    }

    internal ITTRenderTexture UploadLinear(Texture texture) => Upload(texture, true);

    ITTRenderTexture Upload(Texture texture, bool linear = false)
    {
        if (texture.width > 8192 || texture.height > 8192)
            throw new NotSupportedException($"TTCE input too large: {texture.width}x{texture.height}");
        var result = engine.CreateRenderTexture(texture.width, texture.height);
        try
        {
            UploadCount++;
            if (texture is Texture2D { HighPrecisionRead: true } image)
                engine.UploadTexture<Color>(result, image.GetPixels(), Format.Float);
            else if (texture is RenderTexture { Surface: {} surface })
                engine.UploadTexture<Color>(result, surface.AsSpan(0, texture.width * texture.height), Format.Float);
            else engine.UploadTexture<Color32>(result, texture.ReadPixelsSpan[..(texture.width * texture.height)], Format.Byte);
            if (linear && texture.isDataSRGB) engine.GammaToLinear(result);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    // AAO draws one atlas island at a time. Keep only the last immutable
    // source resident. Mutable arrays can be edited through escaped views.
    ITTRenderTexture cached, white;
    object cachedPixels;
    internal int UploadCount { get; private set; }

    ITTRenderTexture Input(Texture source, out ITTRenderTexture temporary)
    {
        temporary = null;
        if (!source)
        {
            if (white == null)
            {
                white = engine.CreateRenderTexture(1, 1);
                engine.ColorFill(white, new(1, 1, 1, 1));
            }
            return white;
        }
        if (source is RenderTexture rt && (rt.Owner != null || scoped)) return Target(rt);
        if (source is Texture2D { HighPrecisionRead: false } image) image.RefreshPreview();
        if (source is Texture2D { HighPrecisionRead: true } || source.ImmutablePixels is not {} pixels) return temporary = Upload(source);
        if (!ReferenceEquals(cachedPixels, pixels) || cached.Width != source.width || cached.Hight != source.height)
        {
            cached?.Dispose();
            cached = Upload(source);
            cachedPixels = pixels;
        }
        return cached;
    }

    internal override void Blit(Texture source, RenderTexture target, bool copy)
    {
        if (ReferenceEquals(source, target)) throw new ArgumentException("Cannot blit a surface onto itself.");
        if (copy || (source.width == target.width && source.height == target.height && source.isDataSRGB == target.sRGB))
        {
            var input = Input(source, out var temporary);
            using (temporary) engine.CopyRenderTexture(Target(target), input);
        }
        else Draw(source, target, BlitRegion.Full(target));
    }

    internal override void Draw(Texture source, RenderTexture target, BlitRegion region)
    {
        var input = Input(source, out var temporary);
        using var lifetime = temporary;
        // Preserve a clear or previous CPU draw when starting a partial atlas.
        if (target.Owner == null && target.HasStorage && (region.Clip ||
            region.Width != target.width || region.Height != target.height))
        {
            targets.Add(target, Upload(target));
            target.Owner = this;
        }
        var output = Target(target);
        using var shader = Shader("MofuBlit");
        shader.SetTexture(shader.NameToID("Source"), input);
        shader.SetTexture(shader.NameToID("Destination"), output);
        var r = region.Rect;
        var u = region.U;
        var v = region.V;
        var scale = region.Scale;
        var bias = region.Bias;
        shader.UploadConstantsBuffer<float>(shader.NameToID("Region"),
            [input.Width, input.Hight, target.width, target.height,
             region.X, region.Y, region.Width, region.Height,
             r.x, r.y, r.z, r.w,
             u.x, u.y, u.z, region.Clip ? 1 : 0,
             v.x, v.y, v.z, source?.filterMode == FilterMode.Point ? 1 : 0,
             source?.isDataSRGB == true ? 1 : 0, target.sRGB ? 1 : 0,
             (int)(source?.wrapModeU ?? TextureWrapMode.Clamp), (int)(source?.wrapModeV ?? TextureWrapMode.Clamp),
             scale.x, scale.y, scale.z, scale.w, bias.x, bias.y, bias.z, bias.w]);
        shader.DispatchWithSize((region.Width, region.Height));
    }

    internal override void Clear(RenderTexture target, Color32 color) =>
        engine.ColorFill(Target(target), new(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f));

    internal override void Read(RenderTexture source, Span<Color> destination) =>
        engine.DownloadTexture<Color>(destination, Format.Float, Target(source));

    internal override void Read(RenderTexture source, Span<Color32> destination) =>
        engine.DownloadTexture<Color32>(destination, Format.Byte, Target(source));

    internal override void Release(RenderTexture target)
    {
        if (!targets.Remove(target, out var resource)) return;
        target.Owner = null;
        if (!borrowed.Remove(target)) resource.Dispose();
        else if (borrowed.Count == 0 && EditorContext.Active?.External == this) EditorContext.Active.External = null;
    }

    public override void Dispose()
    {
        if (scoped)
        {
            EditorPackages.Rendering = previous;
            RenderTexture.active = active;
        }
        foreach (var (target, resource) in targets)
        {
            target.Owner = null;
            if (borrowed.Contains(target)) UnityEngine.Object.DestroyImmediate(target);
            else resource.Dispose();
        }
        if (EditorContext.Active?.External == this) EditorContext.Active.External = null;
        targets.Clear();
        borrowed.Clear();
        cached?.Dispose();
        white?.Dispose();
    }
}
