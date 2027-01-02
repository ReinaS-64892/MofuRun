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
}
