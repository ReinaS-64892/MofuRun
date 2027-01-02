// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Runtime.InteropServices;
using MofuRun;
using net.rs64.TexTransCore;
using net.rs64.TexTransCoreEngineForWgpu;
using UnityEngine;
using Format = net.rs64.TexTransCore.TexTransCoreTextureFormat;
using Channel = net.rs64.TexTransCore.TexTransCoreTextureChannel;

namespace net.rs64.TexTransTool;

// The editor uses a device holder tied to assembly reload. Here one device
// serves consecutive builds, each with its own context and acquired textures.
internal static class TTCEWgpuDeviceWithTTT4UnityHolder
{
    static MofuDevice device;
    internal static MofuDevice Device() => device ??= WgpuRuntime.Open(() => new MofuDevice());
    static TTCEWgpuDeviceWithTTT4UnityHolder() =>
        AppDomain.CurrentDomain.ProcessExit += (_, _) => device?.Dispose();
    internal static void EndBuild() => device?.EndBuild();
}

internal sealed class MofuDevice : TTCEWgpuDeviceWithTTT4Unity
{
    internal MofuDevice() : base(Environment.GetEnvironmentVariable("MFR_PREFER_GPU") == "1"
        ? RequestDevicePreference.DiscreteGPU : RequestDevicePreference.Auto) { }

    internal RenderTargets BeginRenderPass() => new(CreateContext<MofuContext>(), ownEngine: true);
    UnitySurfaces active;
    public new UnitySurfaces GetTTCEWgpuContext() => active = new UnitySurfaces(CreateContext<MofuContext>());
    internal void EndBuild()
    {
        active?.Dispose();
        active = null;
    }
}

internal sealed class MofuContext : TTCEWgpuWithTTT4Unity, ITexTransToolForUnity
{
    // Scene textures already have decoded pixels, even for non-readable
    // source assets. Avoid a lossy simulated sRGB -> RGBA8 -> sRGB blit.
    ITTDiskTexture ITexTransToolForUnity.Wrapping(Texture2D texture)
    {
        var target = CreateRenderTexture(texture.width, texture.height);
        target.Name = texture.name;
        if (texture.DirectPixels)
            UploadTexture<UnityEngine.Color>(target, texture.GetPixels(), Format.Float);
        else
        {
            texture.RefreshPreview();
            UploadTexture<Color32>(target, texture.ReadPixelsSpan.Slice(0, texture.width * texture.height), Format.Byte);
        }
        if (!texture.isDataSRGB) this.LinearToGamma(target);
        return new RenderTextureAsDiskTexture(target);
    }

    ITTRenderTexture ITexTransToolForUnity.UploadTexture(RenderTexture texture)
    {
        var target = CreateRenderTexture(texture.width, texture.height);
        var references = ((MofuDevice)_device)._referenceRenderTexture;
        var source = references.FirstOrDefault(pair => pair.Value == texture).Key;
        if (source != null) CopyRenderTexture(target, source);
        else UploadTexture<Color32>(target, texture.ReadPixelsSpan.Slice(0, texture.width * texture.height), Format.Byte);
        return target;
    }

    void ITexTransRenderTextureIO.DownloadTexture<T>(Span<T> data, Format format, ITTRenderTexture source)
    {
        // The upstream readback requires at least 64x64, and wgpu requires
        // 256-byte row alignment. Pad, never resize, then strip each row.
        int width = source.Width, height = source.Hight;
        int bytes = EnginUtil.GetPixelParByte(format, source.ContainsChannel);
        if (width >= 64 && height >= 64 && width * bytes % 256 == 0)
        {
            DownloadTexture(data, format, source);
            return;
        }
        if (source.ContainsChannel != Channel.RGBA) throw new NotSupportedException("Unaligned single/dual-channel TTCE readback");
        int stride = (width + 63) & ~63;
        using var padded = CreateRenderTexture(stride, Math.Max(height, 64));
        using (var shader = GetComputeHandler(GenealCompute["MofuReadback"]))
        {
            shader.SetTexture(shader.NameToID("Source"), source);
            shader.SetTexture(shader.NameToID("Destination"), padded);
            shader.UploadConstantsBuffer<int>(shader.NameToID("Region"), [width, height, 0, 0]);
            shader.DispatchWithTextureSize(source);
        }
        var raw = new byte[checked(stride * padded.Hight * bytes)];
        DownloadTexture<byte>(raw, format, padded);
        var output = MemoryMarshal.AsBytes(data);
        for (int row = 0; row < height; ++row)
            raw.AsSpan(row * stride * bytes, width * bytes).CopyTo(output[(row * width * bytes)..]);
    }
}

// Only compiled to satisfy the editor backend branch of RenderersDomain.
internal sealed class TTCEUnityWithTTT4Unity : TTCEWgpuWithTTT4Unity
{
    public TTCEUnityWithTTT4Unity(ITexTransUnityDiskUtil disk) =>
        throw new NotSupportedException("MofuRun requires TTCE-Wgpu");
}
