using System;
using UnityEngine;
using net.rs64.TexTransTool;
using MofuRun;
using net.rs64.TexTransCore;
using net.rs64.TexTransCore.MultiLayerImageCanvas;
using net.rs64.TexTransCoreEngineForWgpu;

internal static class WgpuTests
{
    internal static void Run()
    {
        var original = Environment.CurrentDirectory;
        using var device = WgpuRuntime.Open(() => new MofuDevice());
        if (Environment.CurrentDirectory != original) throw new Exception("TTCE working directory");
        using var context = ((TTCEWgpuDeviceWidthShaderDictionary)device).GetTTCEWgpuContext();
        using var texture = context.CreateRenderTexture(64, 64);
        byte[] source = new byte[64 * 64 * 4];
        for (int i = 0; i < source.Length; i++) source[i] = (byte)(i * 7 & 254);
        context.UploadTexture<byte>(texture, source, TexTransCoreTextureFormat.Byte);
        context.AlphaMultiply(texture, .5f);
        var result = new byte[source.Length];
        context.DownloadTexture<byte>(result, TexTransCoreTextureFormat.Byte, texture);
        for (int i = 0; i < result.Length; i++)
            if (result[i] != (i % 4 == 3 ? source[i] / 2 : source[i]))
                throw new Exception($"TTCE AlphaMultiply mismatch at byte {i}");
        Console.WriteLine("PASS TTCE-Wgpu AlphaMultiply");

        // TTC 0.3 adds this GrabBlend shader. Exercise discovery, binding,
        // dispatch and readback on the upstream Wgpu context itself.
        new ClipPostScreen().GrabBlending(context, texture);
        context.DownloadTexture<byte>(result, TexTransCoreTextureFormat.Byte, texture);
        for (int i = 0; i < result.Length; i += 4)
        {
            int alpha = source[i + 3] / 2;
            if (result[i + 3] != alpha) throw new Exception($"ClipPostScreen changed alpha at byte {i + 3}");
            for (int c = i; c < i + 3; c++)
            {
                float expected = 255 - (255 - source[c]) * alpha / 255f;
                if (Math.Abs(result[c] - expected) > 1)
                    throw new Exception($"ClipPostScreen mismatch at byte {c}: {result[c]} vs {expected}");
            }
        }
        Console.WriteLine("PASS TTCE-Wgpu ClipPostScreen");

        var originalTarget = RenderTexture.active;
        foreach (var wrap in Enum.GetValues<TextureWrapMode>())
        {
            var cpu = ReferenceAtlas(wrap);
            using var pass = device.BeginRenderPass();
            var gpu = Atlas(wrap);
            if (pass.UploadCount != 2) throw new Exception($"Expected one frozen and one mutable upload, got {pass.UploadCount}");
            for (int i = 0; i < cpu.Length; i++)
            {
                var a = cpu[i];
                var b = gpu[i];
                if (Math.Abs(a.r-b.r)>1 || Math.Abs(a.g-b.g)>1 || Math.Abs(a.b-b.b)>1 || Math.Abs(a.a-b.a)>1)
                    throw new Exception($"TTCE atlas mismatch at {i} ({wrap}): {a} vs {b}");
            }
        }
        Console.WriteLine("PASS TTCE AAO atlas transforms, clipping, wrapping and upload invalidation");
        using (device.BeginRenderPass())
        {
            var input = new Texture2D(2, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            input.SetPixels32([new(0, 0, 0, 0), new(255, 128, 0, 255)]);
            var linear = new RenderTexture(3, 1, 0);
            var copy = new RenderTexture(3, 1, 0);
            Graphics.Blit(input, linear);
            Graphics.CopyTexture(linear, copy);
            linear.Release();
            var output = RenderTexture.GetTemporary(3, 1, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(copy, output);
            RenderTexture.active = output;
            var image = new Texture2D(3, 1, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, 3, 1), 0, 0);
            var pixels = image.GetPixels32();
            if (pixels[0] != default || pixels[1] is not { r: >= 187 and <= 188, g: >= 91 and <= 94, a: 127 or 128 }
                || pixels[2] is not { r: 255, g: 127 or 128, a: 255 })
                throw new Exception($"TTCE bilinear blit and copy: {string.Join(", ", pixels)}");
            RenderTexture.ReleaseTemporary(output);
        }
        if (RenderTexture.active != originalTarget || EditorPackages.Rendering != null)
            throw new Exception("Leaked render pass");
        Console.WriteLine("PASS TTCE RenderTexture Blit and CopyTexture");
    }

    // Independent CPU oracle for these three overlapping rectangles.
    static Color32[] ReferenceAtlas(TextureWrapMode wrap)
    {
        var input = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = wrap };
        input.SetPixels32([new(255,0,0,255), new(0,255,0,0), new(0,0,255,128), new(80,100,120,255)]);
        var result = new Color32[97 * 43];
        for (int y = 0; y < 43; y++)
        for (int x = 0; x < 97; x++)
        {
            float u = (x+.5f)/97, v = (y+.5f)/43;
            var p = default(Color32);
            if (u < .7f && v >= .1f && v < .7f)
            {
                input.filterMode = FilterMode.Bilinear;
                p = input.Encode(input.Sample(-.37f+2.24f*((u+.1f)/.8f), -.18f+1.63f*((v-.1f)/.6f)));
            }
            if (u >= .25f && v < .75f)
            {
                input.filterMode = FilterMode.Point;
                var c = input.Sample(1.11f-v/.75f, 1.3f*((u-.25f)/.75f)-.14f);
                if (c.a > 0) p = input.Encode(c);
            }
            result[y*97+x] = v >= .75f ? new(35,84,135,255) : p;
        }
        return result;
    }

    static Color32[] Atlas(TextureWrapMode wrap)
    {
        var source = new Texture2D(2, 2, TextureFormat.RGBA32, 1, false, true) { wrapMode = wrap };
        source.AdoptPixels([255,0,0,255, 0,255,0,0, 0,0,255,128, 80,100,120,255]);
        var target = new RenderTexture(97, 43, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var before = RenderTexture.active;
        try
        {
            var helper = new Material(Shader.Find("MergeTextureHelper"));
            helper.SetVector("_Rect", new Vector4(-.1f, .1f, .8f, .6f));
            helper.SetVector("_SrcRect", new Vector4(-.37f, -.18f, 2.24f, 1.63f));
            helper.SetInt("_NoClip", 1);
            Graphics.Blit(source, target, helper);
            var v2 = new Material(Shader.Find("MergeTextureHelperV2"));
            v2.SetVector("_Rect", new Vector4(.25f, 0, .75f, .75f));
            v2.SetMatrix(Shader.PropertyToID("_MainTexTransform"),
                new Matrix4x4 { m01 = -1, m02 = 1.11f, m10 = 1.3f, m12 = -.14f });
            source.filterMode = FilterMode.Point;
            Graphics.Blit(source, target, v2);
            source.SetPixels32([new(35,84,135,255), default, default, default]);
            helper.SetVector("_Rect", new Vector4(0, .75f, 1, .25f));
            helper.SetVector("_SrcRect", new Vector4(0, 0, .25f, .25f));
            Graphics.Blit(source, target, helper);
            RenderTexture.active = target;
            var output = new Texture2D(97, 43, TextureFormat.RGBA32, false);
            output.ReadPixels(new Rect(0, 0, 97, 43), 0, 0);
            return output.GetPixels32();
        }
        finally
        {
            RenderTexture.active = before;
            target.Release();
        }
    }
}
