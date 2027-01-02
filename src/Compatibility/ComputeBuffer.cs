// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace UnityEngine;

public sealed class ComputeBuffer(int capacity, int stride) : IDisposable
{
    public int count => capacity;
    internal byte[] Data = new byte[checked(capacity * stride)];
    public void SetData<T>(T[] values) where T:struct => MemoryMarshal.AsBytes(values.AsSpan()).CopyTo(Data);
    public void SetData<T>(List<T> values) where T:struct => MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(values)).CopyTo(Data);
    public void Release() => Data = null;
    public void Dispose() => Release();
}

public partial class Material
{
    internal readonly Dictionary<string,ComputeBuffer> buffers = new();
    public void SetBuffer(string name, ComputeBuffer buffer) => buffers[name] = buffer;
}

public partial class Shader
{
    public bool isSupported => name.StartsWith("Hidden/FBXUVTextureTransfer/",StringComparison.Ordinal);
}

public partial class Material
{
    internal readonly Dictionary<string,Vector4[]> vectorArrays = new();
    public void SetVectorArray(string name, Vector4[] values) => vectorArrays[name] = values;
    public bool SetPass(int pass)
    {
        if (!shader.isSupported) return false;
        Graphics.CurrentPass = (this,pass);
        return true;
    }
}

public static partial class Graphics
{
    [ThreadStatic] internal static (Material Material,int Index) CurrentPass;
    public static void SetRenderTarget(RenderTexture target) => RenderTexture.active = target;
    public static void DrawMeshNow(Mesh mesh, Matrix4x4 matrix)
    {
        var (material,pass) = CurrentPass;
        CurrentPass = default;
        if (!material || matrix != Matrix4x4.identity || GL.sRGBWrite) throw new NotSupportedException();
        BlitPass(null,RenderTexture.active).DrawMesh(mesh,material,pass);
    }
    public static void CopyTexture(Texture2D src,int element,int mip,int x,int y,int w,int h,
        Texture2D dst,int targetElement,int targetMip,int dx,int dy)
    {
        if (element!=0 || mip!=0 || targetElement!=0 || targetMip!=0 || src.format!=TextureFormat.RGFloat ||
            dst.format!=src.format || x<0 || y<0 || dx<0 || dy<0 || w<0 || h<0 ||
            x>src.width-w || y>src.height-h || dx>dst.width-w || dy>dst.height-h) throw new NotSupportedException();
        for(int row=0;row<h;row++)
            src.NativeBytes.AsSpan(((y+row)*src.width+x)*8,w*8).CopyTo(dst.NativeBytes.AsSpan(((dy+row)*dst.width+dx)*8));
    }
}
public static partial class SystemInfo
{
    public static bool supportsComputeShaders => true;
    public static Rendering.CopyTextureSupport copyTextureSupport => Rendering.CopyTextureSupport.Basic;
}
