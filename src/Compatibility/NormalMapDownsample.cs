// SPDX-License-Identifier: AGPL-3.0-or-later
// VRCQuestTools 3.0.4 NormalMapDownsample.compute (MIT, Copyright (c) 2020 kurotu).
using System;
using V = System.Numerics.Vector3;

namespace UnityEngine;

public struct RenderTextureDescriptor(int width, int height, RenderTextureFormat colorFormat)
{
    public RenderTextureDescriptor(int width,int height,RenderTextureFormat colorFormat,int depthBufferBits)
        : this(width,height,colorFormat) => this.depthBufferBits = depthBufferBits;
    public int width = width, height = height, depthBufferBits;
    public RenderTextureFormat colorFormat = colorFormat;
    public int msaaSamples = 1, volumeDepth = 1;
    public Rendering.TextureDimension dimension;
    public bool autoGenerateMips;
    public bool sRGB = true, useMipMap, enableRandomWrite;
}

public partial class RenderTexture
{
    public int depth => 0;
    public int antiAliasing => 1;
    public bool IsCreated() => Owner != null || HasStorage;
    public RenderTextureDescriptor descriptor => new(width,height,Surface == null ? RenderTextureFormat.ARGB32 : RenderTextureFormat.ARGBFloat)
        { sRGB = sRGB, enableRandomWrite = enableRandomWrite, useMipMap = useMipMap };
    public static RenderTexture GetTemporary(RenderTextureDescriptor d)
    {
        if (d.colorFormat is not (RenderTextureFormat.ARGB32 or RenderTextureFormat.ARGBFloat) || d.useMipMap || d.depthBufferBits != 0)
            throw new NotSupportedException("Expected a single-level color render texture without depth.");
        return GetTemporary(d.width,d.height,0,d.colorFormat,d.sRGB ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
    }
}

// VQT uses the CPU kernel. Other bundled shaders supply their own dispatch.
public sealed partial class ComputeShader : Object
{
    internal ComputeShader() { }
    Texture input;
    RenderTexture output;
    Vector2Int inputSize, outputSize;
    bool rgb;

    internal string[] Kernels = ["CSMain"];
    internal string ActiveKernel;
    public bool HasKernel(string name) => Array.IndexOf(Kernels,name)>=0;
    public int FindKernel(string kernel)
    {
        int index = Array.IndexOf(Kernels,kernel);
        return index >= 0 ? index : throw new NotSupportedException(kernel);
    }

    public void SetTexture(int kernel, string name, Texture texture)
    {
        if ((uint)kernel >= Kernels.Length) throw new ArgumentOutOfRangeException(nameof(kernel));
        if (RunKernel != null) Bind(name, texture);
        else if (name == "_Input") input = texture;
        else if (name == "_Result") output = (RenderTexture)texture;
        else throw new NotSupportedException(name);
    }

    public void SetBool(string name, bool value)
    {
        if (RunKernel != null) { Bind(name, value ? 1f : 0f); return; }
        if (name != "_InputRGB") throw new NotSupportedException(name);
        rgb = value;
    }

    public void SetInts(string name, int x, int y)
    {
        if (RunKernel != null) Bind(name, new[] { x, y });
        else if (name == "_InputSize") inputSize = new(x,y);
        else if (name == "_OutputSize") outputSize = new(x,y);
        else throw new NotSupportedException(name);
    }

    public void Dispatch(int kernel, int x, int y, int z)
    {
        if ((uint)kernel >= Kernels.Length || z != 1 || x < 0 || y < 0) throw new NotSupportedException("Expected a 2D CSMain dispatch.");
        if (RunKernel != null)
        {
            ActiveKernel = Kernels[kernel];
            try { RunKernel(this, x, y); }
            finally
            {
                if (Kernels.Length == 1) Parameters.Clear();
                else
                {
                    // PixelProcess shares scalar settings across dispatches and rebinds each texture.
                    foreach (var pair in Parameters)
                        if (pair.Value is Texture) Parameters.Remove(pair.Key);
                }
            }
            return;
        }
        if (!input || !output || input == output || inputSize != new Vector2Int(input.width,input.height)
            || outputSize != new Vector2Int(output.width,output.height) || input.isDataSRGB || output.sRGB)
            throw new InvalidOperationException("NormalMapDownsample requires two linear textures matching the specified sizes.");

        var src = input.ReadPixelsSpan;
        var dst = output.pixels;
        float sx = (float)input.width/output.width, sy = (float)input.height/output.height;
        int width = Math.Min(output.width,checked(x*8)), height = Math.Min(output.height,checked(y*8));
        for (int row=0;row<height;row++)
        for (int col=0;col<width;col++)
        {
            V sum = V.Zero;
            float total = 0;
            for (int dy=0;dy<4;dy++)
            for (int dx=0;dx<4;dx++)
            {
                // HLSL int2 truncates towards zero, including at the top and left edges.
                int ix = (int)((col+.5f)*sx + (dx-1.5f) + .5f);
                int iy = (int)((row+.5f)*sy + (dy-1.5f) + .5f);
                if ((uint)ix >= input.width || (uint)iy >= input.height) continue;
                var p = src[iy*input.width+ix];
                float nx = (rgb ? p.r : p.a)*(2f/255)-1, ny = p.g*(2f/255)-1;
                var normal = rgb ? V.Normalize(new V(nx,ny,p.b*(2f/255)-1))
                    : new V(nx,ny,MathF.Sqrt(Mathf.Clamp01(1-nx*nx-ny*ny)));
                bool midX = dx is 1 or 2, midY = dy is 1 or 2;
                float weight = midX && midY ? .2096f : midX || midY ? .0858f : .0352f;
                sum += weight*normal;
                total += weight;
            }
            var n = sum == V.Zero ? V.UnitZ : V.Normalize(sum/total);
            dst[row*output.width+col] = output.Encode(new Color(n.X*.5f+.5f,n.Y*.5f+.5f,n.Z*.5f+.5f,1));
        }
    }
}
