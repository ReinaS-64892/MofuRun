// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using net.puk06.TexStackEditor;
using net.puk06.TexStackEditor.Editor.Localization;
using net.rs64.TexTransTool;
using UnityEngine;

namespace MofuRun;

internal static class TexStack
{
    static TexStack()
    {
        // The upstream singleton reads Packages/... relative to the project.
        string previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = AppContext.BaseDirectory;
            _ = Localizer.Instance;
        }
        finally { Environment.CurrentDirectory = previous; }
    }

    internal static IDisposable Prepare(GameObject root) =>
        root.GetComponentsInChildren<TSELayerStack>(false).Any(stack => stack.TargetTexture)
            ? TTCEWgpuDeviceWithTTT4UnityHolder.Device().BeginRenderPass() : null;
}
