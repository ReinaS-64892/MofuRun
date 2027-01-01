// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.CompilerServices;
using net.puk06.TexStackEditor;
using net.puk06.TexStackEditor.Editor.Config;
using net.puk06.TexStackEditor.Editor.Extension;
using net.puk06.TexStackEditor.Editor.Localization;
using net.puk06.TexStackEditor.Editor.Services.Graphics;
using net.rs64.TexTransTool;
using UnityEngine;

namespace MofuRun;

internal static class TexStack
{
    // TSE normally finds the holder by Unity assembly name. Supply the shared
    // device before TSE can create its own and scan the working directory.
    [UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "s_wgpuDevice")]
    static extern ref TTCEWgpuDeviceWithTTT4Unity Device(TTCEGraphicsContext context);

    static TexStack()
    {
        TSEProjectConfig.instance.GraphicsBackend = TSEGraphicsBackendKind.TexTransCoreWgpu;
        // The upstream singleton reads Packages/... relative to the project.
        string previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = AppContext.BaseDirectory;
            _ = Localizer.Instance;
        }
        finally { Environment.CurrentDirectory = previous; }
    }

    internal static void Prepare(GameObject root)
    {
        foreach (var stack in root.GetComponentsInChildren<TSELayerStack>(false))
        {
            if (!stack.TargetTexture) continue;
            var (width, height) = CanvasSize(stack.transform);
            if (width != 0 && (width < 64 || height < 64 || width % 64 != 0))
                throw new InvalidDataException($"TexStackEditor '{stack.name}' ({width}x{height}): TTCE-Wgpu requires at least 64x64 and a width divisible by 64.");
            Device(null) ??= TTCEWgpuDeviceWithTTT4UnityHolder.Device();
        }
    }

    // TSE reads the largest layer dimensions directly from Wgpu. Unaligned
    // RGBA8 rows can abort the native process before NDMF can report an error.
    static (int, int) CanvasSize(Transform parent)
    {
        int width = 0, height = 0;
        foreach (Transform child in parent)
        {
            if (!child.TryGetComponent<TSELayerNode>(out var node) || !node.IsActiveTSEComponent()) continue;
            var (w, h) = node switch
            {
                TSETextureLayer layer when layer.LayerTexture => (layer.LayerTexture.width, layer.LayerTexture.height),
                TSELayerFolder => CanvasSize(child),
                _ => (0, 0)
            };
            width = Math.Max(width, w);
            height = Math.Max(height, h);
        }
        return (width, height);
    }
}
