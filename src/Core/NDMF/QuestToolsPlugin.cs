// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KRT.VRCQuestTools.Components;
using KRT.VRCQuestTools.Ndmf;
using KRT.VRCQuestTools.Utils;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using nadena.dev.ndmf;

namespace MofuRun;

// VRCQuestToolsNdmfPlugin also registers Unity preview filters and the avatar
// converter. Register only the upstream passes whose components we can bind.
internal sealed class QuestToolsPlugin : Plugin<QuestToolsPlugin>
{
    public override string DisplayName => "VRCQuestTools";
    public override string QualifiedName => "com.github.kurotu.vrc-quest-tools";

    protected override void Configure()
    {
        InPhase(BuildPhase.Resolving)
            .BeforePlugin("nadena.dev.modular-avatar")
            .Run(BuildTargetConfigurationPass.Instance)
            .Then.Run(PlatformGameObjectRemoverPass.Instance)
            .Then.Run(PlatformComponentRemoverPass.Instance);
        InPhase(BuildPhase.Transforming)
            .BeforePlugin("MantisLODEditor.ndmf")
            .Run(MeshFlipperPass.Instance);
        InPhase(BuildPhase.Optimizing)
            .AfterPlugin("net.rs64.tex-trans-tool")
            .BeforePlugin("com.anatawa12.avatar-optimizer")
            .Run("Apply VQT material swaps", ctx => SwapMaterials(ctx.AvatarRootObject))
            .Then.Run(MeshFlipperAfterPolygonReductionPass.Instance)
            .Then.Run(RemoveVRCQuestToolsComponentsPass.Instance);
    }

    // Standalone Material Swap uses VQT's automatic Optimizing phase. Its mappings
    // apply avatar-wide, including materials cloned by earlier NDMF passes.
    static void SwapMaterials(GameObject root)
    {
        if (NdmfHelper.ResolveBuildTarget(root) != KRT.VRCQuestTools.Models.BuildTarget.Android) return;
        var swaps = root.GetComponentsInChildren<MaterialSwap>(true);
        if (swaps.Length == 0) return;

        var replacements = new Dictionary<Material, Material>();
        foreach (var swap in swaps)
        foreach (var mapping in swap.materialMappings)
        {
            if (!mapping.originalMaterial || !mapping.replacementMaterial)
                throw new InvalidDataException($"Incomplete VQT Material Swap on {swap.gameObject.name}.");
            var shader = mapping.replacementMaterial.shader;
            if (!shader || Unilacrum.AssetBundle.AndroidShader.ForMaterial(shader.Guid).Name != shader.name)
                throw new InvalidDataException($"VQT Material Swap requires a supported mobile shader on {mapping.replacementMaterial.name}.");
            replacements.TryAdd(mapping.originalMaterial, mapping.replacementMaterial);
        }
        if (replacements.Count == 0) return;

        var descriptor = root.GetComponent<VRCAvatarDescriptor>();
        var controllers = root.GetComponentsInChildren<Animator>(true).Select(a => a.runtimeAnimatorController);
        if (descriptor)
            controllers = controllers.Concat(descriptor.baseAnimationLayers.Concat(descriptor.specialAnimationLayers)
                .Where(l => !l.isDefault).Select(l => l.animatorController));
        var clips = controllers.Where(c => c).SelectMany(c => c.animationClips)
            .Where(c => c && !VRCSDKUtility.IsExampleAsset(c)).Distinct().ToArray();
        var materials = root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
            .Concat(clips.SelectMany(c => UnityAnimationUtility.GetMaterials(c)));
        foreach (var material in materials.Where(m => m).Distinct())
            if (ObjectRegistry.GetReference(material).Object is Material original &&
                replacements.TryGetValue(original, out var replacement))
                replacements.TryAdd(material, replacement);

        var combined = root.GetComponent<MaterialSwap>() ?? root.AddComponent<MaterialSwap>();
        combined.materialMappings = replacements.Select(pair => new MaterialSwap.MaterialMapping
            {originalMaterial = pair.Key, replacementMaterial = pair.Value}).ToList();
        combined.ApplyMaterialSwaps();

        // Controllers already belong to this isolated scene. Copy VQT's updated
        // object curves back into the bound clips to retain blend trees and layer links.
        foreach (var clip in clips)
        {
            if (!UnityAnimationUtility.GetMaterials(clip).Any(replacements.ContainsKey)) continue;
            var converted = UnityAnimationUtility.ReplaceAnimationClipMaterials(clip, replacements);
            foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(converted))
                AnimationUtility.SetObjectReferenceCurve(clip, binding, AnimationUtility.GetObjectReferenceCurve(converted, binding));
        }
    }
}
