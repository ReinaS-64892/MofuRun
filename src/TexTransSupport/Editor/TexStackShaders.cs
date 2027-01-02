// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using net.rs64.TexTransCore;
using UnityEngine;

namespace MofuRun;

// Bind the two CSMain kernels from TSE 1.6.0 to the MIT-licensed TTCE
// equivalents from puk06/TexStackEditor@2cfcaba (licenses/TexStackEditor.txt).
internal static class TexStackShaders
{
    internal static ComputeShader Create(bool processor) => new()
    {
        name = processor ? "TSE_TextureProcessor" : "TSE_TextureBlender",
        RunKernel = Dispatch
    };

    static void Dispatch(ComputeShader kernel, int x, int y)
    {
        if (EditorPackages.Rendering is not RenderTargets pass)
            throw new InvalidOperationException("TexStackEditor requires an active TTCE render pass.");
        var p = kernel.Parameters;
        float F(string name) => (float)p[name];
        Vector4 V(string name) => (Vector4)p[name];
        RenderTexture RT(string name) => (RenderTexture)p[name];
        var target = RT("_TargetTex");
        // Unity kernels use 16x16. Dispatch the same pixel extent with the
        // selected engine's actual work group size.
        if (x != (target.width + 15) / 16 || y != (target.height + 15) / 16)
            throw new NotSupportedException("Expected a full TexStackEditor canvas dispatch.");

        using var shader = pass.Shader(kernel.name);
        void Bind(string name, ITTRenderTexture texture) => shader.SetTexture(shader.NameToID(name), texture);
        void Run(ReadOnlySpan<float> constants)
        {
            shader.UploadConstantsBuffer<float>(shader.NameToID("gv"), constants);
            shader.DispatchWithSize((target.width, target.height));
        }
        Bind("TargetTex", pass.Target(target));
        if (kernel.name == "TSE_TextureBlender")
        {
            var backdrop = RT("_BaseTex");
            var layer = RT("_LayerTex");
            var pos = V("_LayerCompositePosition");
            var scale = V("_LayerCompositeScale");
            Bind("BaseTex", pass.Target(backdrop));
            Bind("LayerTex", pass.Target(layer));
            Run([target.width, target.height, backdrop.width, backdrop.height,
                 layer.width, layer.height, F("_LayerOpacity"), F("_LayerBlendMode"),
                 pos.x, pos.y, scale.x, scale.y, F("_LayerCompositeRotation"), 0, 0, 0]);
            return;
        }

        var source = RT("_SourceTex");
        var mask = (Texture)p["_MaskTex"];
        var scaleMask = V("_MaskTexScale");
        var from = (int[])p["_NormalSourceColor"];
        var to = (int[])p["_NormalTargetColor"];
        using var gradient = pass.UploadLinear((Texture)p["_V3Gradient"]);
        using var uploadedMask = mask is RenderTexture ? null : pass.UploadLinear(mask);
        Bind("SourceTex", pass.Target(source));
        Bind("MaskTex", uploadedMask ?? pass.Target((RenderTexture)mask));
        Bind("V3Gradient", gradient);
        Run([source.width, source.height, mask.width, mask.height,
             F("_UseMask"), F("_MaskSelectionType"), F("_IsBackgroundTransparent"), scaleMask.x,
             scaleMask.y, F("_ColorAdjustmentConfigurationEnabled"), F("_ColorMode"), F("_AdvancedColorConfigurationEnabled"),
             from[0], from[1], from[2], from[3], to[0], to[1], to[2], to[3],
             F("_V1Weight"), F("_V1Minimum"), 0, 0,
             F("_V2Weight"), F("_V2Radius"), F("_V2Minimum"), F("_V2IncludeOutside"),
             F("_V3GradientWidth"), 0, 0, 0,
             F("_Hue"), F("_Saturation"), F("_Value"), F("_Brightness"),
             F("_Contrast"), F("_Gamma"), F("_Exposure"), F("_Transparency")]);
    }
}
