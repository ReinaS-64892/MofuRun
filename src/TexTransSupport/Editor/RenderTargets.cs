// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using net.rs64.TexTransCore;
using UnityEngine;
using Format = net.rs64.TexTransCore.TexTransCoreTextureFormat;

namespace MofuRun;

internal sealed class RenderTargets : RenderPass
{
    readonly ITexTransCoreEngine engine;
    readonly Dictionary<RenderTexture, ITTRenderTexture> targets = new();
    readonly RenderPass previous;
    readonly RenderTexture active;

    readonly IDisposable owner;

    internal RenderTargets(ITexTransCoreEngine engine, bool ownEngine = false)
    {
        this.engine = engine;
        if (ownEngine) owner = (IDisposable)engine;
        active = RenderTexture.active;
        previous = EditorPackages.Rendering;
        EditorPackages.Rendering = this;
    }

    internal ITTComputeHandler Shader(string name) =>
        engine.GetComputeHandler(engine.GetExKeyQuery<IQuayGeneraleComputeKey>().GenealCompute[name]);

    internal ITTRenderTexture Target(RenderTexture texture)
    {
        if (texture.mipmapCount != 1 || texture.volumeDepth != 1)
            throw new NotSupportedException("TTCE requires a single 2D render surface.");
        if (!targets.TryGetValue(texture, out var result))
            targets.Add(texture, result = engine.CreateRenderTexture(texture.width, texture.height));
        return result;
    }

    internal ITTRenderTexture UploadLinear(Texture texture) => Upload(texture, true);

    ITTRenderTexture Upload(Texture texture, bool linear = false)
    {
        var result = engine.CreateRenderTexture(texture.width, texture.height);
        try
        {
            engine.UploadTexture<Color32>(result, texture.ReadPixelsSpan[..(texture.width * texture.height)], Format.Byte);
            if (linear && texture.isDataSRGB) engine.GammaToLinear(result);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    internal override void Blit(Texture source, RenderTexture target, bool copy)
    {
        if (ReferenceEquals(source, target)) throw new ArgumentException("Cannot blit a surface onto itself.");
        var output = Target(target);
        using var upload = source is RenderTexture ? null : Upload(source);
        var input = upload ?? Target((RenderTexture)source);
        if (copy || (source.width == target.width && source.height == target.height && source.isDataSRGB == target.sRGB))
        {
            engine.CopyRenderTexture(output, input);
            return;
        }
        using var shader = Shader("MofuBlit");
        shader.SetTexture(shader.NameToID("Source"), input);
        shader.SetTexture(shader.NameToID("Destination"), output);
        shader.UploadConstantsBuffer<int>(shader.NameToID("Region"),
            [source.width, source.height, target.width, target.height,
             source.isDataSRGB ? 1 : 0, target.sRGB ? 1 : 0, source.filterMode == FilterMode.Point ? 1 : 0,
             (source.wrapModeU == TextureWrapMode.Repeat ? 1 : 0) | (source.wrapModeV == TextureWrapMode.Repeat ? 2 : 0)]);
        shader.DispatchWithTextureSize(output);
    }

    internal override void Read(RenderTexture source, Span<Color32> destination) =>
        engine.DownloadTexture<Color32>(destination, Format.Byte, Target(source));

    internal override void Release(RenderTexture target)
    {
        if (targets.Remove(target, out var resource)) resource.Dispose();
    }

    public override void Dispose()
    {
        EditorPackages.Rendering = previous;
        RenderTexture.active = active;
        foreach (var resource in targets.Values) resource.Dispose();
        targets.Clear();
        owner?.Dispose();
    }
}
