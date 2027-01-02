// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using net.rs64.TexTransCore;
using UnityEngine;

namespace MofuRun;

internal sealed partial class RenderTargets
{
    // Word offsets in FBXUVRaster.Data. One packed buffer keeps the eye and
    // makeup passes below the backend's storage binding limit.
    static readonly string[] Tables = [
        "_SourceTriangles","_SourceCellRanges","_SourceCellIndices",
        "_ExactTriangles","_ExactRanges","_ExactIndices",
        "_MouthTriangles","_MouthRanges","_MouthIndices",
        "_Points","_ManualPins","_SourceContour","_TargetContour",
        "_IrisTriangles","_IrisRanges","_IrisIndices",
        "_PupilTriangles","_PupilRanges","_PupilIndices",
        "_OcclusionTriangles","_OcclusionRanges","_OcclusionIndices",
        "_TargetTriangles","_TargetRanges","_TargetIndices"
    ];

    internal override void DrawMesh(Mesh mesh,Material material,int pass)
    {
        int kind = material.shader.name switch
        {
            "Hidden/FBXUVTextureTransfer/TransferTriangles" => 0,
            "Hidden/FBXUVTextureTransfer/MakeupTransfer" => 1,
            "Hidden/FBXUVTextureTransfer/EyeTransfer" => 2,
            "Hidden/FBXUVTextureTransfer/BodyOverlayTransfer" => 3,
            _ => throw new NotSupportedException(material.shader.name)
        };
        var target = RenderTexture.active;
        int w = target.width, h = target.height;
        var data = new List<int>(new int[Tables.Length]);
        for (int i=0;i<Tables.Length;i++)
        {
            data[i] = data.Count;
            if (material.buffers.TryGetValue(Tables[i],out var buffer))
                data.AddRange(MemoryMarshal.Cast<byte,int>(buffer.Data.AsSpan()));
            else if (material.vectorArrays.TryGetValue(Tables[i],out var vectors))
                data.AddRange(MemoryMarshal.Cast<Vector4,int>(vectors.AsSpan()));
        }
        int tiles = Bin(mesh,w,h,kind is 1 or 3,data);
        if (tiles < 0) return;
        using var shader = Shader("FBXUVRaster");
        using var geometry = engine.SetStorageBufferFromUpload(shader,shader.NameToID("Data"),CollectionsMarshal.AsSpan(data));
        void Bind(string key,ITTRenderTexture rt) => shader.SetTexture(shader.NameToID(key),rt);
        var source = material.GetTexture("_MainTex");
        using var image = pass == 0 && source ? UploadLinear(source) : engine.CreateRenderTexture(1,1);
        using var map = kind == 3 && pass == 0 ? Upload(material.GetTexture("_CorrespondenceMap")) : engine.CreateRenderTexture(1,1);
        using var islands = kind == 3 && pass != 1 ? Upload(material.GetTexture("_IslandMap")) : engine.CreateRenderTexture(1,1);
        Bind("Source",image);
        Bind("Correspondence",map);
        Bind("Islands",islands);
        Bind("Destination",Target(target));
        int I(string key) => material.GetInt(key);
        Vector4 V(string key) => material.GetVector(key);
        Vector4[] constants = [
            new(w,h,kind,pass), new(image.Width,image.Hight,BitConverter.Int32BitsToSingle(tiles),material.GetFloat("_RestoreSRGB")),
            new(I("_SourceGridSize"),I("_PointCount"),I("_UseExactMapping"),I("_UseMouthMapping")),
            new(I("_SourceCount"),I("_TargetCount"),I("_ManualCount"),I("_HasPupil")),
            new(I("_MapResolution"),material.GetFloat("_SameSourceIslandPixels"),0,0),
            V("_SourceBounds"),V("_Affine0"),V("_AffineU"),V("_AffineV"),
            V("_IrisBounds"),V("_PupilBounds"),V("_OcclusionBounds"),V("_TargetBounds"),V("_PupilCenters"),V("_PupilScale")
        ];
        shader.UploadConstantsBuffer<Vector4>(shader.NameToID("Params"),constants);
        shader.DispatchWithSize((w,h));
    }

    // Bin triangles into 16x16 tiles in draw order. The shader visits each
    // list backwards so the last covering primitive wins (Blend One Zero).
    static int Bin(Mesh mesh,int width,int height,bool normalized,List<int> data)
    {
        int cols = (width+15)/16, rows = (height+15)/16;
        var bins = new List<int>[cols*rows];
        var vertices = mesh.vertices;
        var uv = mesh.uv;
        var physical = mesh.uv2;
        var indices = mesh.triangles;
        if (indices.Length == 0) return -1;
        int start = data.Count;
        void Pair(float x,float y)
        {
            data.Add(BitConverter.SingleToInt32Bits(x));
            data.Add(BitConverter.SingleToInt32Bits(y));
        }
        for (int i=0;i<vertices.Length;i++)
        {
            var v = vertices[i];
            Pair(normalized ? v.x*width : v.x,normalized ? v.y*height : v.y);
            var q = i<uv.Length ? uv[i] : default;
            var p = i<physical.Length ? physical[i] : default;
            Pair(q.x,q.y);
            Pair(p.x,p.y);
        }
        int entries = 0;
        for (int i=0;i<indices.Length;i+=3)
        {
            int triangle = data.Count;
            int left=cols, top=rows, right=-1, bottom=-1;
            for (int j=0;j<3;j++)
            {
                int vertex = start+indices[i+j]*6;
                data.Add(vertex);
                int x=(int)MathF.Floor(BitConverter.Int32BitsToSingle(data[vertex])/16);
                int y=(int)MathF.Floor(BitConverter.Int32BitsToSingle(data[vertex+1])/16);
                left=Math.Min(left,x); top=Math.Min(top,y);
                right=Math.Max(right,x); bottom=Math.Max(bottom,y);
            }
            for (int y=Math.Max(0,top);y<=Math.Min(rows-1,bottom);y++)
            for (int x=Math.Max(0,left);x<=Math.Min(cols-1,right);x++)
            {
                if (++entries > 16*1024*1024) throw new NotSupportedException("UV mesh tile list too large.");
                (bins[y*cols+x] ??= new()).Add(triangle);
            }
        }
        int table = data.Count;
        data.AddRange(new int[bins.Length+1]);
        for (int i=0;i<bins.Length;i++)
        {
            data[table+i]=data.Count;
            if (bins[i]!=null) data.AddRange(bins[i]);
        }
        data[table+bins.Length]=data.Count;
        return table;
    }
}
