// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KRT.VRCQuestTools.Components;
using KRT.VRCQuestTools.Ndmf;
using KRT.VRCQuestTools.Models;
using KRT.VRCQuestTools.Models.Unity;
using nadena.dev.modular_avatar.core;
using Unilacrum.AssetBundle;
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
            .Run("Check VQT Fallback Avatar", ctx =>
            {
                if (ctx.AvatarRootObject.GetComponentInChildren<FallbackAvatar>(true))
                    Debug.LogWarning("VQT Fallback Avatar detected. MofuRun does not update the fallback tag after upload.");
            })
            .Then.Run("Apply VQT Vertex Color Removers", ctx =>
            {
                foreach (var remover in ctx.AvatarRootObject.GetComponentsInChildren<VertexColorRemover>(true))
                    remover.RemoveVertexColor();
            })
            .Then.Run(BuildTargetConfigurationPass.Instance)
            .Then.Run(PlatformGameObjectRemoverPass.Instance)
            .Then.Run(PlatformComponentRemoverPass.Instance)
            .Then.Run("Prepare VQT avatar conversion", ctx =>
            {
                var root = ctx.AvatarRootObject;
                if (!Mobile(root)) return;
                var settings = root.GetComponentsInChildren<AvatarConverterSettings>(true);
                if (settings.Length==0) return;
                if (settings.Length!=1 || settings[0].gameObject!=root || !root.GetComponent<VRCAvatarDescriptor>())
                    throw new InvalidDataException("VQT Avatar Converter Settings requires one instance on the avatar descriptor root.");
                if (!root.GetComponent<ModularAvatarConvertConstraints>()) root.AddComponent<ModularAvatarConvertConstraints>();
            });
        InPhase(BuildPhase.Generating)
            .Run(AssignNetworkIDsPass.Instance);
        InPhase(BuildPhase.Transforming)
            .AfterPlugin("net.rs64.tex-trans-tool")
            .AfterPlugin("nadena.dev.modular-avatar")
            .Run("Convert VQT materials (Transforming)", ctx => Convert(ctx.AvatarRootObject, AvatarConverterNdmfPhase.Transforming))
            .Then.Run(RemoveVertexColorPass.Instance);
        InPhase(BuildPhase.Transforming)
            .BeforePlugin("MantisLODEditor.ndmf")
            .Run(MeshFlipperPass.Instance);
        InPhase(BuildPhase.Optimizing)
            .AfterPlugin("net.rs64.tex-trans-tool")
            .BeforePlugin("com.anatawa12.avatar-optimizer")
            .Run("Convert VQT materials (Optimizing)", ctx => Convert(ctx.AvatarRootObject, AvatarConverterNdmfPhase.Optimizing))
            .Then.Run(MeshFlipperAfterPolygonReductionPass.Instance)
            .Then.Run("Remove unsupported components from VQT Converted Avatar", ctx =>
            {
                var root = ctx.AvatarRootObject;
                if (!root.GetComponent<ConvertedAvatar>()) return;
                var remover = new ComponentRemover();
                foreach (var component in remover.GetUnsupportedComponentsInChildren(root,true))
                    Debug.LogWarning($"VQT Converted Avatar removes unsupported {component.GetType().Name} on {component.gameObject.name}.");
                remover.RemoveUnsupportedComponentsInChildren(root,true);
            })
            .Then.Run(MenuIconResizerPass.Instance)
            .Then.Run(RemoveVRCQuestToolsComponentsPass.Instance);
    }

    static bool Mobile(GameObject root) => NdmfHelper.ResolveBuildTarget(root)==KRT.VRCQuestTools.Models.BuildTarget.Android;

    static void Convert(GameObject root, AvatarConverterNdmfPhase phase)
    {
        if (!Mobile(root)) return;
        var primary = root.GetComponents<IMaterialConversionComponent>().FirstOrDefault(c => c.IsPrimaryRoot);
        if ((primary?.NdmfPhase ?? AvatarConverterNdmfPhase.Auto).Resolve(root)!=phase) return;
        var swaps = root.GetComponentsInChildren<MaterialSwap>(true);
        var overrides = root.GetComponentsInChildren<MaterialConversionSettings>(true);
        if (primary==null && swaps.Length==0 && overrides.Length==0) return;
        if (primary?.RemoveExtraMaterialSlots==true)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = renderer is SkinnedMeshRenderer smr ? smr.sharedMesh :
                    renderer is MeshRenderer ? renderer.GetComponent<MeshFilter>()?.sharedMesh : null;
                if (mesh && renderer.sharedMaterials.Length>mesh.subMeshCount)
                    renderer.sharedMaterials = renderer.sharedMaterials.Take(mesh.subMeshCount).ToArray();
            }
        }

        // AvatarConverter.CreateMaterialConvertSettingsMap uses first mapping wins.
        var choices = new Dictionary<Material,IMaterialConvertSettings>();
        void Add(Material source,IMaterialConvertSettings choice)
        {
            if (!source || choice==null) throw new InvalidDataException("Incomplete VQT material conversion setting.");
            if (choice is MaterialReplaceSettings replace && (!replace.material || !Supported(replace.material)))
                throw new InvalidDataException($"Invalid VQT mobile replacement for {source.name}.");
            choices.TryAdd(source,choice);
        }
        foreach (var setting in overrides)
        foreach (var item in setting.additionalMaterialConvertSettings) Add(item.targetMaterial,item.materialConvertSettings);
        foreach (var swap in swaps)
        foreach (var mapping in swap.materialMappings)
            Add(mapping.originalMaterial,new MaterialReplaceSettings { material=mapping.replacementMaterial });
        var avatar = root.GetComponent<AvatarConverterSettings>();
        if (avatar)
        {
            foreach (var item in avatar.additionalMaterialConvertSettings) Add(item.targetMaterial,item.materialConvertSettings);
            new ComponentRemover().RemoveUnsupportedComponentsInChildren(root,true);
            if (avatar.removeAvatarDynamics && avatar.HasLegacyAvatarDynamicsSettings) RemoveLegacyDynamics(root,avatar);
            if (avatar.resizeExpressionsMenuIcons || avatar.compressExpressionsMenuIcons || root.GetComponentInChildren<MenuIconResizer>(true))
            {
                var icons = root.GetComponentInChildren<MenuIconResizer>(true) ?? root.AddComponent<MenuIconResizer>();
                icons.resizeModeAndroid = avatar.resizeExpressionsMenuIcons ? avatar.expressionsMenuIconResizeMode : MenuIconResizer.TextureResizeMode.DoNotResize;
                icons.compressTextures = avatar.compressExpressionsMenuIcons;
                icons.mobileTextureFormat = avatar.expressionsMenuIconMobileTextureFormat;
            }
        }
        var replacements = new Dictionary<Material,Material>();
        var descriptor = root.GetComponent<VRCAvatarDescriptor>();
        var controllers = root.GetComponentsInChildren<Animator>(true).Select(a => a.runtimeAnimatorController);
        if (descriptor)
            controllers = controllers.Concat(descriptor.baseAnimationLayers.Concat(descriptor.specialAnimationLayers)
                .Where(l => !l.isDefault).Select(l => l.animatorController));
        var clips = controllers.Where(c => c).SelectMany(c => c.animationClips)
            .Where(c => c && !VRCSDKUtility.IsExampleAsset(c)).Distinct().ToArray();
        var materials = root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
            .Concat(clips.SelectMany(c => UnityAnimationUtility.GetMaterials(c)));
        var black = new Texture2D(4,4,TextureFormat.RGBA32,false) { name="VQT Black" };
        System.Array.Fill(black.pixels,(Color32)Color.black);
        foreach (var material in materials.Where(m => m).Distinct())
        {
            var original = ObjectRegistry.GetReference(material).Object as Material ?? material;
            var choice = choices.GetValueOrDefault(material) ?? choices.GetValueOrDefault(original) ?? primary?.DefaultMaterialConvertSettings;
            if (choice==null && primary!=null)
                throw new InvalidDataException($"Missing VQT default material setting for {material.name}.");
            if (choice is MaterialReplaceSettings replace) replacements.Add(material,replace.material);
            else if (choice!=null && !Supported(material))
                replacements.Add(material,Generate(material,choice,black));
        }
        if (replacements.Count==0) return;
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

    // VQT 3 uses the platform removal passes unless a legacy keep list has entries.
#pragma warning disable CS0618
    static void RemoveLegacyDynamics(GameObject root, AvatarConverterSettings settings)
    {
        foreach (var bone in root.GetComponentsInChildren<VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBone>(true))
        {
            if (!settings.physBonesToKeep.Contains(bone)) UnityEngine.Object.DestroyImmediate(bone);
            else for (int i=0;i<bone.colliders.Count;i++)
                if (!settings.physBoneCollidersToKeep.Any(c=>c==bone.colliders[i])) bone.colliders[i]=null;
        }
        foreach (var collider in root.GetComponentsInChildren<VRC.SDK3.Dynamics.PhysBone.Components.VRCPhysBoneCollider>(true))
            if (!settings.physBoneCollidersToKeep.Contains(collider)) UnityEngine.Object.DestroyImmediate(collider);
        foreach (var contact in root.GetComponentsInChildren<VRC.Dynamics.ContactBase>(true))
            if (!contact.localOnly && !settings.contactsToKeep.Contains(contact)) UnityEngine.Object.DestroyImmediate(contact);
    }
#pragma warning restore CS0618

    static bool Supported(Material material)
    {
        if (!material.shader || !material.shader.name.StartsWith("VRChat/Mobile/",System.StringComparison.Ordinal)) return false;
        return AndroidShader.ForMaterial(material.shader.Guid).Name==material.shader.name;
    }

    static Material Generate(Material source,IMaterialConvertSettings choice,Texture2D black)
    {
        string name = source.shader?.name ?? "";
        MaterialBase input = name.Contains("lilToon",System.StringComparison.OrdinalIgnoreCase)
            ? new LilToonMaterial(source) : name is "Standard" or "Standard (Specular setup)"
            ? new StandardMaterial(source) : throw new System.NotSupportedException($"VQT cannot convert {source.name} with shader {name}.");
        IMaterialGenerator generator = choice switch
        {
            ToonStandardConvertSettings settings when input is LilToonMaterial lil => new LilToonToonStandardGenerator(lil,settings,black,false),
            ToonStandardConvertSettings settings => new GenericToonStandardGenerator(input,settings,black,false),
            ToonLitConvertSettings settings => new ToonLitGenerator(settings),
            MatCapLitConvertSettings settings => new MatCapLitGenerator(settings),
            _ => throw new System.NotSupportedException($"VQT material settings for {source.name}")
        };
        Material result = null;
        generator.GenerateMaterial(input,EditorUserBuildSettings.activeBuildTarget,false,null,m => result=m).WaitForCompletion();
        if (!result) throw new InvalidDataException($"VQT did not generate a material for {source.name}.");
        result.name += " (VQT)";
        // The upstream flat ramp is a static Lazy asset. Resolve it per scene,
        // since builds in a single process can use different SDK packages.
        if (input is LilToonMaterial { UseShadow:false } && choice is ToonStandardConvertSettings)
            result.SetTexture("_Ramp",SceneBinding.Current.QuestFlatRamp());
        SceneBinding.Current.BindMobileMaterial(result);
        if (choice.MobileTextureFormat!=MobileTextureFormat.NoOverride)
            foreach (var tex in result.textures.Values.OfType<Texture2D>().Where(t => t.Id==null && t!=black && t!=Texture2D.whiteTexture && t.format==TextureFormat.RGBA32))
                tex.AttachEncoding((TextureFormat)choice.MobileTextureFormat,null);
        return result;
    }
}
