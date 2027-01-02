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
    internal static partial class TexturePixels
    {
        // ImageResult only exposes the byte decoder. Use the same stb loader
        // before its final 16-to-8 conversion (StbImageSharp allocates HGlobal).
        internal static unsafe byte[] Decode16(Stream stream,int width,int height)
        {
            int w,h,channels;
            var context=new StbImage.stbi__context(stream);
            var pixels=StbImage.stbi__load_and_postprocess_16bit(context,&w,&h,&channels,4);
            if(pixels==null)throw new InvalidDataException("Invalid 16-bit image");
            try
            {
                if(w!=width || h!=height)throw new InvalidDataException("Texture dimensions changed");
                return new ReadOnlySpan<byte>(pixels,checked(w*h*8)).ToArray();
            }
            finally { Marshal.FreeHGlobal((IntPtr)pixels); }
        }
    }

    internal abstract partial class EditorContext
    {
        internal Texture2D WhiteTexture;
        internal int NextReadback;
        internal readonly Dictionary<int, byte[]> Readbacks = new();
    }
}

namespace UnityEngine.Rendering
{
    // Both PASU and LNU wait for each request and consume its data once.
    // LNU stack-allocates requests. Keep the pixels in the editor session
    // and use a blittable handle, including when several mips are pending.
    public static class AsyncGPUReadback
    {
        public static AsyncGPUReadbackRequest Request(RenderTexture source, int mipIndex) =>
            Request(source, mipIndex, Experimental.Rendering.GraphicsFormatUtility.GetTextureFormat(source.graphicsFormat));

        public static AsyncGPUReadbackRequest Request(RenderTexture source, int mipIndex, TextureFormat format)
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
            if (format == TextureFormat.RGBA32 && source.Pass is {} pass)
            {
                var bytes = new byte[width * height * 4];
                pass.Read(source, MemoryMarshal.Cast<byte,Color32>(bytes));
                session.Readbacks.Add(id, bytes);
            }
            else if (format == TextureFormat.RGBA32)
                session.Readbacks.Add(id, MemoryMarshal.AsBytes(source.ReadPixelsSpan.Slice(offset, width * height)).ToArray());
            else
            {
                var layout = MofuRun.TexturePixels.PixelLayout(format);
                if (layout.Decode != null) throw new NotSupportedException(format.ToString());
                var data = new byte[layout.Size(width, height)];
                for (int i = 0; i < width * height; i++)
                    MofuRun.TexturePixels.WriteColor(source.ReadColor(offset + i), data.AsSpan(i * layout.Bytes, layout.Bytes), format);
                session.Readbacks.Add(id, data);
            }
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
            if (!isReadable) throw new NotSupportedException("Pixel views require readable texture data.");
            _ = LevelRange(mipLevel);
            int offset = ByteOffset(mipLevel);
            int length = ByteOffset(mipLevel + 1) - offset;
            return GetRawTextureData<byte>().GetSubArray(offset, length).Reinterpret<T>(1);
        }

        public void SetPixelData<T>(NativeArray<T> data, int mipLevel, int sourceDataStartIndex = 0) where T : unmanaged =>
            SetPixelBytes(MemoryMarshal.AsBytes(data.AsReadOnlySpan()[sourceDataStartIndex..]), mipLevel);

        // Only referenced by PhotoshopGradationMapLayer's editor debug menu.
        public byte[] EncodeToPNG() => throw new NotSupportedException("Editor PNG export is unavailable during avatar builds.");

        public bool LoadImage(byte[] bytes)
        {
            using var input = new MemoryStream(bytes, writable: false);
            if (ImageInfo.FromStream(input) is not { } info ||
                info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > 67108864)
                return false;
            input.Position = 0;
            bool high = info.BitsPerChannel == 16;
            var data = high ? MofuRun.TexturePixels.Decode16(input, info.Width, info.Height)
                : ImageResult.FromStream(input, ColorComponents.RedGreenBlueAlpha).Data;
            mipmapCount = mipmapCount == 1 ? 1 : 1 + System.Numerics.BitOperations.Log2((uint)Math.Max(info.Width, info.Height));
            Allocate(info.Width, info.Height, mipmapCount, defer: high);
            AttachEncoding(high ? TextureFormat.RGBA64 : TextureFormat.RGBA32, null);
            discarded = false;
            if (high)
            {
                ImportNativeImage(data, info.Width, info.Height);
                return true;
            }
            ImportImage(data, info.Width, info.Height);
            Apply();
            return true;
        }
    }
}
