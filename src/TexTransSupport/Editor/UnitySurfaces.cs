// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using net.rs64.TexTransCore;
using net.rs64.TexTransCoreEngineForUnity;
using net.rs64.TexTransTool;
using net.rs64.TexTransTool.MultiLayerImage;
using UnityEngine;
using Channel = net.rs64.TexTransCore.TexTransCoreTextureChannel;
using Format = net.rs64.TexTransCore.TexTransCoreTextureFormat;

namespace MofuRun;

// TTT's ExternalToolAsLayer requires both a TTCEUnity engine and concrete
// UnityRenderTexture targets. Only create a Unity view when actually requested.
// Backend handlers must always receive their original ITTRenderTexture.
internal sealed class UnitySurfaces(ITexTransToolForUnity engine) : TTCEUnity, ITexTransToolForUnity, IDisposable
{
    internal static bool SupportsExternalLayers => typeof(TTCEUnity).IsAssignableFrom(typeof(UnitySurfaces));
    readonly RenderTargets targets = new(engine, scoped: false);
    bool disposed;

    sealed class Surface(ITTRenderTexture texture, RenderTargets targets) : UnityRenderTexture, ITTRenderTexture
    {
        RenderTexture view;
        internal ITTRenderTexture Texture => texture;
        public override RenderTexture RenderTexture => view ??= targets.Borrow(texture);
        public int Width => texture.Width;
        public int Hight => texture.Hight;
        public Channel ContainsChannel => texture.ContainsChannel;
        public string Name { get => texture.Name; set => texture.Name = value; }
        public void Dispose()
        {
            if (view) UnityEngine.Object.DestroyImmediate(view);
            texture.Dispose();
        }
    }

    static ITTRenderTexture Raw(ITTRenderTexture texture) => texture is Surface s ? s.Texture : texture;

    sealed class Handler(ITTComputeHandler inner) : ITTComputeHandler
    {
        public string Name { get => inner.Name; set => inner.Name = value; }
        public (uint x, uint y, uint z) WorkGroupSize => inner.WorkGroupSize;
        public int NameToID(string name) => inner.NameToID(name);
        public void SetTexture(int id, ITTRenderTexture tex) => inner.SetTexture(id, Raw(tex));
        public void SetStorageBuffer(int id, ITTStorageBuffer buffer) => inner.SetStorageBuffer(id, buffer);
        public void UploadConstantsBuffer<T>(int id, ReadOnlySpan<T> bytes) where T : unmanaged =>
            inner.UploadConstantsBuffer(id, bytes);
        public void Dispatch(uint x, uint y, uint z) => inner.Dispatch(x, y, z);
        public void Dispose() => inner.Dispose();
    }

    public ITTRenderTexture CreateRenderTexture(int width, int height, Channel channel = Channel.RGBA) =>
        new Surface(engine.CreateRenderTexture(width, height, channel), targets);
    public RenderTexture GetReferenceRenderTexture(ITTRenderTexture texture) =>
        texture is Surface surface ? surface.RenderTexture : engine.GetReferenceRenderTexture(texture);
    public ITTRenderTexture UploadTexture(RenderTexture texture) =>
        new Surface(texture.Owner == targets ? engine.CloneRenderTexture(targets.Target(texture)) : engine.UploadTexture(texture), targets);
    public void CopyRenderTexture(ITTRenderTexture target, ITTRenderTexture source) =>
        engine.CopyRenderTexture(Raw(target), Raw(source));
    public void LoadTexture(ITTRenderTexture target, ITTDiskTexture source) =>
        engine.LoadTexture(Raw(target), source is RenderTextureAsDiskTexture { TTRenderTexture: Surface s }
            ? new RenderTextureAsDiskTexture(s.Texture) : source);
    public void UploadTexture<T>(ITTRenderTexture target, ReadOnlySpan<T> bytes, Format format) where T : unmanaged =>
        engine.UploadTexture(Raw(target), bytes, format);
    public void DownloadTexture<T>(Span<T> data, Format format, ITTRenderTexture source) where T : unmanaged =>
        engine.DownloadTexture(data, format, Raw(source));
    public ITTDiskTexture Wrapping(Texture2D texture) => engine.Wrapping(texture);
    public ITTDiskTexture Wrapping(TTTImportedImage imported) => engine.Wrapping(imported);
    public Format PrimaryTextureFormat => engine.PrimaryTextureFormat;
    public ITTBlendKey QueryBlendKey(string name) => engine.QueryBlendKey(name);
    public ITexTransStandardComputeKey StandardComputeKey => engine.StandardComputeKey;
    public T GetExKeyQuery<T>() where T : ITTExtraComputeKeyQuery => engine.GetExKeyQuery<T>();
    public ITTComputeHandler GetComputeHandler(ITTComputeKey key) => new Handler(engine.GetComputeHandler(key));
    public ITTStorageBuffer AllocateStorageBuffer<T>(int count, bool downloadable = false) where T : unmanaged =>
        engine.AllocateStorageBuffer<T>(count, downloadable);
    public ITTStorageBuffer UploadStorageBuffer<T>(ReadOnlySpan<T> data, bool downloadable = false) where T : unmanaged =>
        engine.UploadStorageBuffer(data, downloadable);
    public void DownloadBuffer<T>(Span<T> data, ITTStorageBuffer buffer) where T : unmanaged =>
        engine.DownloadBuffer(data, buffer);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        targets.Dispose();
        (engine as IDisposable)?.Dispose();
    }
}
