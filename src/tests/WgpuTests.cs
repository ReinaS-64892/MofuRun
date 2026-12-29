using System;
using MofuRun;
using net.rs64.TexTransCore;
using net.rs64.TexTransCore.MultiLayerImageCanvas;
using net.rs64.TexTransCoreEngineForWgpu;

internal static class WgpuTests
{
    internal static void Run()
    {
        var original = Environment.CurrentDirectory;
        using var device = WgpuRuntime.Open(() => new TTCEWgpuDeviceWidthShaderDictionary());
        if (Environment.CurrentDirectory != original) throw new Exception("TTCE working directory");
        using var context = device.GetTTCEWgpuContext();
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
    }
}
