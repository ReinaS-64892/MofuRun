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
    // TTCE-Wgpu tracks mutable resources in HashSets and records commands
    // in one encoder per context. Keep context creation, use and disposal on
    // the build thread. Import workers never receive these handles.
    internal static RenderTargets BeginBlits() => Device().BeginRenderPass(scoped: false);

    internal static void EndBuild() => device?.EndBuild();
}

internal sealed class MofuDevice : TTCEWgpuDeviceWithTTT4Unity
{
    internal MofuDevice() : base(Environment.GetEnvironmentVariable("MFR_PREFER_GPU") == "1"
        ? RequestDevicePreference.DiscreteGPU : RequestDevicePreference.Auto, Format.Float) { }

    // The upstream device retains contexts until shutdown. Reuse the drawing
    // context but release targets and cached uploads at each scope boundary.
    MofuContext drawing;
    internal RenderTargets BeginRenderPass(bool scoped = true) =>
        new(drawing ??= CreateContext<MofuContext>(), scoped);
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
        if (texture.HighPrecisionRead)
            UploadTexture<UnityEngine.Color>(target, texture.GetPixels(), Format.Float);
        else
        {
            texture.RefreshPreview();
            UploadBytes(target, texture.ReadPixelsSpan.Slice(0, texture.width * texture.height));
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
        else UploadBytes(target, texture.ReadPixelsSpan.Slice(0, texture.width * texture.height));
        return target;
    }

    // TTCE-Wgpu's format converter dispatches whole 16x16 groups only.
    // Use native float uploads when conversion would skip the last row or column.
    void UploadBytes(ITTRenderTexture target, ReadOnlySpan<Color32> pixels)
    {
        if ((target.Width > 16 && target.Width % 16 != 0) || (target.Hight > 16 && target.Hight % 16 != 0))
        {
            var colors = new UnityEngine.Color[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) colors[i] = pixels[i];
            UploadTexture<UnityEngine.Color>(target, colors, Format.Float);
        }
        else UploadTexture<Color32>(target, pixels, Format.Byte);
    }

    void ITexTransRenderTextureIO.UploadTexture<T>(ITTRenderTexture target, ReadOnlySpan<T> data, Format format)
    {
        if (format == Format.Byte && target.ContainsChannel == Channel.RGBA)
            UploadBytes(target, MemoryMarshal.Cast<T, Color32>(data));
        else UploadTexture(target, data, format);
    }

    void ITexTransRenderTextureIO.DownloadTexture<T>(Span<T> data, Format format, ITTRenderTexture source)
    {
        // The upstream readback requires at least 64x64, and wgpu requires
        // 256-byte row alignment. Pad, never resize, then strip each row.
        int width = source.Width, height = source.Hight;
        int bytes = EnginUtil.GetPixelParByte(format, source.ContainsChannel);
        if (width >= 64 && height >= 64 && width * bytes % 256 == 0 && height % 16 == 0)
        {
            DownloadTexture(data, format, source);
            return;
        }
        if (source.ContainsChannel != Channel.RGBA) throw new NotSupportedException("Unaligned single/dual-channel TTCE readback");
        int stride = (width + 63) & ~63;
        using var padded = CreateRenderTexture(stride, Math.Max((height + 15) & ~15, 64));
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
