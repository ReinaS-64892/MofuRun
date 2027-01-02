// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using net.rs64.TexTransCore;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MofuRun;

// The same package resources may arrive as serialized references or Resources.Load paths.
internal static class TransferShaders
{
    const string Folder = "FBXUVTextureTransfer/";
    internal static Object Asset(Type type,string guid) => guid switch
    {
        "6325fb63fd088ee4b8b8738c496c13ee" => Load(type,Folder+"TransferTriangles"),
        "64ab804115e48cc45bfe650518628833" => Load(type,Folder+"PixelProcess"),
        "ffed2754a1c21db45be5bf74363cbe0d" => Load(type,Folder+"EyeTransfer"),
        "5a1d58ba747340c19080cd17a4064254" => Load(type,Folder+"MakeupTransfer"),
        "6ef9437e0feb7e44a9e70d0cf07fb115" => Load(type,Folder+"BodyOverlayTransfer"),
        _ => null
    };

    internal static Object Load(Type type,string path)
    {
        if (type == typeof(Shader) && path is Folder+"TransferTriangles" or Folder+"EyeTransfer"
            or Folder+"MakeupTransfer" or Folder+"BodyOverlayTransfer") return Shader.Find("Hidden/"+path);
        if (type != typeof(ComputeShader) || path != Folder+"PixelProcess") return null;
        return processor;
    }

    static readonly ComputeShader processor = new()
        {
            name = "PixelProcess", RunKernel = Dispatch,
            Kernels = ["InitializeSeeds","PropagateSeeds","ResolveFill","Dilate8Connected","CompositeStraightAlpha","WriteTSELayer"]
        };

    static void Dispatch(ComputeShader kernel,int x,int y)
    {
        var p = kernel.Parameters;
        var name = kernel.ActiveKernel;
        var output = name switch
        {
            "InitializeSeeds" or "PropagateSeeds" => "_SeedWrite",
            "ResolveFill" or "Dilate8Connected" => "_Output",
            _ => "_Destination"
        };
        var target = (RenderTexture)p[output];
        var pass = (RenderTargets)(target.Pass ?? EditorContext.Current.Blits);
        using var shader = pass.Shader("FBXUV"+name);
        void Bind(string key) => shader.SetTexture(shader.NameToID(key),pass.Target((RenderTexture)p[key]));
        Bind(output);
        if (name is not ("InitializeSeeds" or "PropagateSeeds")) Bind("_Source");
        if (name is "InitializeSeeds" or "ResolveFill" or "Dilate8Connected") Bind("_Mask");
        if (name is "PropagateSeeds" or "ResolveFill") Bind("_SeedRead");
        int[] size = name == "WriteTSELayer" ? [target.width,target.height] : (int[])p["_TextureSize"];
        int[] offset = name == "CompositeStraightAlpha" ? (int[])p["_DestinationOffset"] : [0,0];
        int Int(string key) => p.TryGetValue(key,out var v) ? (int)(float)v : 0;
        if (x != (size[0]+7)/8 || y != (size[1]+7)/8) throw new NotSupportedException(name);
        shader.UploadConstantsBuffer<int>(shader.NameToID("Params"),
            [size[0],size[1],offset[0],offset[1],target.width,target.height,Int("_Jump"),Int("_DecodeSRGB")]);
        shader.DispatchWithSize((size[0],size[1]));
    }
}
