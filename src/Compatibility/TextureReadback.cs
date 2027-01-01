// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using StbImageSharp;
using Unity.Collections;
using UnityEngine;

namespace MofuRun
{
    internal abstract partial class EditorContext
    {
        internal Texture2D WhiteTexture;
        internal int NextReadback;
        internal readonly Dictionary<int, Color32[]> Readbacks = new();
    }
}

namespace UnityEngine.Rendering
{
    // Both PASU and LNU wait for each request and consume its data once.
    // LNU stack-allocates requests. Keep the pixels in the editor session
    // and use a blittable handle, including when several mips are pending.
    public static class AsyncGPUReadback
    {
        public static AsyncGPUReadbackRequest Request(RenderTexture source,int mipIndex,TextureFormat format)=>
            format==TextureFormat.RGBA32 ? Request(source,mipIndex) : throw new NotSupportedException(format.ToString());
        public static AsyncGPUReadbackRequest Request(RenderTexture source, int mipIndex)
        {
            if ((uint)mipIndex >= source.mipmapCount) throw new ArgumentOutOfRangeException(nameof(mipIndex));
            int width = source.width, height = source.height, offset = 0;
            for (int i = 0; i < mipIndex; i++)
            {
                offset += width * height;
                width = Math.Max(1, width / 2);
                height = Math.Max(1, height / 2);
            }
            var session = MofuRun.EditorContext.Current;
            int id = ++session.NextReadback;
            session.Readbacks.Add(id, source.ReadPixelsSpan.Slice(offset, width * height).ToArray());
            return new(id);
        }
    }

    public readonly struct AsyncGPUReadbackRequest
    {
        readonly int id;
        internal AsyncGPUReadbackRequest(int id) => this.id = id;
        public void WaitForCompletion() { }
        public NativeArray<T> GetData<T>() where T : unmanaged
        {
            if (!MofuRun.EditorContext.Current.Readbacks.Remove(id, out var pixels))
                throw new InvalidOperationException("No pending texture readback.");
            return NativeArray<T>.Wrap(pixels);
        }
    }
}

namespace UnityEngine
{
    public partial class Texture2D
    {
        public static Texture2D whiteTexture
        {
            get
            {
                var session=MofuRun.EditorContext.Current;
                if(session.WhiteTexture)return session.WhiteTexture;
                var white=new Texture2D(1,1,TextureFormat.RGBA32,false);
                white.SetPixel(0,0,Color.white);
                white.Apply(false);
                return session.WhiteTexture=white;
            }
        }
        public NativeArray<T> GetPixelData<T>(int mipLevel) where T : unmanaged
        {
            if (!isReadable || format != TextureFormat.RGBA32)
                throw new NotSupportedException("Pixel views require readable RGBA32 data.");
            var level = Level(mipLevel);
            int size = System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
            int offset = ByteOffset(mipLevel);
            if (offset % size != 0 || level.Length * 4 % size != 0)
                throw new ArgumentException("Pixel element size does not divide the mip level.");
            return GetRawTextureData<T>().GetSubArray(offset / size, level.Length * 4 / size);
        }

        public void SetPixelData<T>(NativeArray<T> data, int mipLevel) where T : unmanaged =>
            MemoryMarshal.AsBytes(data.AsReadOnlySpan()).CopyTo(MemoryMarshal.AsBytes(GetPixelData<T>(mipLevel).AsSpan()));

        // Only referenced by PhotoshopGradationMapLayer's editor debug menu.
        public byte[] EncodeToPNG() => throw new NotSupportedException("Editor PNG export is unavailable during avatar builds.");

        public bool LoadImage(byte[] bytes)
        {
            using var input = new MemoryStream(bytes, writable: false);
            if (ImageInfo.FromStream(input) is not { } info ||
                info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > 67108864)
                return false;
            input.Position = 0;
            var image = ImageResult.FromStream(input, ColorComponents.RedGreenBlueAlpha);
            FinishPixels();
            mipmapCount = mipmapCount == 1 ? 1 : 1 + System.Numerics.BitOperations.Log2((uint)Math.Max(image.Width, image.Height));
            Allocate(image.Width, image.Height, mipmapCount);
            AttachEncoding(TextureFormat.RGBA32, null);
            discarded = false;
            ImportImage(image.Data, image.Width, image.Height);
            Apply();
            return true;
        }
    }
}
