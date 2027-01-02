// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Anatawa12.AvatarOptimizer;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.editor;
using nadena.dev.ndmf.preview;
using net.rs64.PAngelsStealersUtility;
using Suzuryg.FaceEmo.NDMF;
using RuntimeUtil = nadena.dev.ndmf.runtime.RuntimeUtil;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;
using Object = UnityEngine.Object;
using Mmd = enitimeago.NonDestructiveMMD;
using Prefabulous.Universal.Common.Runtime;
using Prefabulous.VRC.Runtime;
using VQT = KRT.VRCQuestTools.Components;
using FT = Aoyon.FaceTune;
using GokouKotori.FBXUVTextureTransfer;
using NarazakaVR = Narazaka.VRChat;
using Nekobako = net.nekobako;

namespace MofuRun;

// Only the compiled build tools participate in editor and resource discovery.
internal sealed class BuildPackages : EditorPackages
{
    static BuildPackages()
    {
        KRT.VRCQuestTools.Utils.VRCSDKUtility.MobileMaterial = material =>
            material.shader.name.StartsWith("VRChat/Mobile/",StringComparison.Ordinal) &&
            Unilacrum.AssetBundle.AndroidShader.ForMaterial(material.shader.Guid).Name==material.shader.name;
        KRT.VRCQuestTools.Utils.MaterialGeneratorUtility.MobileFormat = settings =>
            settings is KRT.VRCQuestTools.Models.IMaterialConvertSettings choice &&
            choice.MobileTextureFormat!=KRT.VRCQuestTools.Models.MobileTextureFormat.NoOverride
                ? (TextureFormat)choice.MobileTextureFormat : null;
    }

    // These plugins run only for avatars with one of the listed components.
    internal static readonly Type[] VRChatScripts =
    [
        typeof(net.puk06.PropertySyncer.MaterialPropertySync), typeof(net.puk06.ShadowSyncer.MaterialShadowSync),
        typeof(com.aoyon.OverallNDMFMeshSimplifier.OverallNdmfMeshSimplifier),
        typeof(jp.lilxyzw.ndmfmeshsimplifier.runtime.NDMFMeshSimplifier),
        typeof(Mmd.BlendShapeMappings), typeof(Mmd.RenameFaceForMmdComponent),
        typeof(Mmd.WriteDefaultsComponent), typeof(Mmd.RemoveAnimatorLayersComponent),
        typeof(PrefabulousChangeAvatarScale), typeof(PrefabulousBlankExpressions),
        typeof(PrefabulousMassBlendshapeSync), typeof(PrefabulousBlankFXAnimator),
        typeof(PrefabulousReplaceLocomotionAnimator), typeof(PrefabulousReplaceActionAnimator),
        typeof(io.github.azukimochi.LightLimitChangerSettings),
        typeof(VQT.PlatformTargetSettings), typeof(VQT.PlatformGameObjectRemover),
        typeof(VQT.PlatformComponentRemover), typeof(VQT.MeshFlipper), typeof(VQT.MaterialSwap),
        typeof(VQT.AvatarConverterSettings), typeof(VQT.MaterialConversionSettings), typeof(VQT.MenuIconResizer),
        typeof(VQT.NetworkIDAssigner), typeof(VQT.VertexColorRemover),
        typeof(VQT.ConvertedAvatar), typeof(VQT.FallbackAvatar),
        typeof(Numeira.ShaderFallbackSettings),
        typeof(FBXUVTextureTransferLayer), typeof(FBXUVBodyOverlayTransferLayer),
        typeof(FBXUVEyeTextureTransferLayer), typeof(FBXUVMakeupTransferLayer),
        typeof(net.puk06.TexStackEditor.TSELayerStack), typeof(net.puk06.TexStackEditor.TSELayerFolder),
        typeof(net.puk06.TexStackEditor.TSETextureLayer), typeof(net.puk06.TexStackEditor.TSEExternalToolLayer),
        typeof(net.puk06.TextureReplacer.PukoTextureReplacer),
        typeof(LuiStudio.Utilities.BlendShapeClamper.BlendShapeClamper),
        typeof(Meatwo310.HideOnUpload.HideOnUpload),
        typeof(Nekobako.BlinkSuppressor.Runtime.BlinkSuppressor),
        typeof(Nekobako.GestureWeightSmoothing.Runtime.GestureWeightSmoothing),
        typeof(NarazakaVR.SetActiveOnBuild.SetActiveOnBuild),
        typeof(NarazakaVR.AddPBCollider.AddPBCollider),
        typeof(NarazakaVR.ExcludeChildBones.ExcludeChildBones),
        typeof(NarazakaVR.AddMaterialSlots.AddMaterialSlots),
        typeof(NarazakaVR.ChangeRenderQueue.ChangeRenderQueue),
        typeof(NarazakaVR.FloorAdjuster.FloorAdjuster),
        typeof(NarazakaVR.FloorAdjuster.SkeletalFloorAdjuster),
        typeof(StealingStopAFK),
        typeof(BlinkDisabler), typeof(TrackingControlDisabler),
        typeof(lilToonNDMFUtility.lilToonMaterialNormalizer),
        typeof(lilToonNDMFUtility.lilToonMaterialOptimizer),
        typeof(lilToonNDMFUtility.lilToonMaterialPropertyUnificator),
        typeof(FT.ExpressionComponent), typeof(FT.ExpressionDataComponent),
        typeof(FT.MenuComponent), typeof(FT.SettingsComponent),
        typeof(FT.AvatarSettingsComponent), typeof(FT.AvatarControlComponent),
#pragma warning disable CS0618 // Recognize legacy components for editor-only cleanup without migrating them.
        typeof(FT.LegacyConditionComponent), typeof(FT.LegacyExpressionComponent), typeof(FT.LegacyExpressionDataComponent),
        typeof(FT.LegacyAdvancedEyeBlinkComponent), typeof(FT.LegacyAdvancedLipSyncComponent),
        typeof(FT.LegacyAllowTrackedBlendShapesComponent), typeof(FT.LegacyDisableHandTrackingComponent),
        typeof(FT.LegacyFacialStyleComponent), typeof(FT.LegacyOverrideFaceRendererComponent),
        typeof(FT.LegacyPatternComponent), typeof(FT.LegacyPresetComponent)
#pragma warning restore CS0618
    ];
    internal static readonly Type[] OptionalScripts =
    [
        typeof(Meshia.MeshSimplification.Ndmf.MeshiaMeshSimplifier),
        typeof(Meshia.MeshSimplification.Ndmf.MeshiaCascadingAvatarMeshSimplifier),
        typeof(Aoyon.MaterialEditor.MaterialEditorComponent),
        typeof(PrefabulousAssignUVTile), typeof(PrefabulousConvertBlendshapeConventions),
        typeof(PrefabulousDeletePolygons),
        typeof(PrefabulousEditAllMeshAnchorOverride), typeof(PrefabulousEditAllMeshBounds),
        typeof(PrefabulousGenerateBlendshapesFTE), typeof(PrefabulousReplaceTextures),
        typeof(jp.lilxyzw.anythingreplacer.runtime.AnythingReplacer),
        typeof(jp.lilxyzw.outlinesmoother.runtime.OutlineSmoother),
        typeof(Nekobako.BlendShapeModifier.Runtime.BlendShapeModifier),
        typeof(Nekobako.BoneWeightModifier.Runtime.BoneWeightModifier),
        typeof(Nekobako.BoneWeightModifier.Runtime.BoneWeightBinder),
        typeof(AnkletBraceletStealerScaler), typeof(MirroringTransform),
        typeof(CopyToSerializedComponentValue), ..VRChatScripts
    ];
    internal static readonly IReadOnlyList<Assembly> Tools =
    [
        typeof(nadena.dev.ndmf.BuildContext).Assembly,
        typeof(ModularAvatarMenuItem).Assembly,
        typeof(TraceAndOptimize).Assembly,
        typeof(net.rs64.TexTransTool.ITexTransToolTag).Assembly,
        typeof(net.rs64.TexTransTool.NDMF.NDMFPlugin).Assembly,
        typeof(KRT.VRCQuestTools.Ndmf.VRCQuestToolsNdmfPlugin).Assembly,
        ..OptionalScripts.Select(t => t.Assembly).Distinct()
    ];
    internal override IReadOnlyList<Assembly> Assemblies => Tools;

    // Some components ship separately from the plugin which consumes them.
    internal static Assembly PluginAssembly(Type script)
    {
        if (script == typeof(net.puk06.ShadowSyncer.MaterialShadowSync))
            return typeof(net.puk06.PropertySyncer.MaterialPropertySync).Assembly;
        if (script == typeof(PrefabulousChangeAvatarScale))
            return typeof(PrefabulousBlankExpressions).Assembly;
        return script.Assembly;
    }

    // Filter before PluginResolver constructs any plugin. A host may export
    // other plugins, and even an empty TTT session creates a native device.
    internal static IEnumerable<Type> Plugins(GameObject root, bool includeTexTransTool)
    {
        var active = Tools.ToHashSet();
        var components = root.GetComponentsInChildren<MonoBehaviour>(true).Select(c => c.GetType()).ToHashSet();
        foreach (var package in OptionalScripts.GroupBy(PluginAssembly))
            if (!package.Any(components.Contains)) active.Remove(package.Key);
        if (!includeTexTransTool) active.Remove(typeof(net.rs64.TexTransTool.NDMF.NDMFPlugin).Assembly);
        if (!active.Contains(typeof(VQT.PlatformTargetSettings).Assembly))
            active.Remove(typeof(KRT.VRCQuestTools.Ndmf.VRCQuestToolsNdmfPlugin).Assembly);
        return nadena.dev.ndmf.PluginResolver.FindPluginTypes().Where(type => active.Contains(type.Assembly));
    }

    // lilOptimizer reads the base file via AssetDatabase even when returning
    // text. Resolve both GUIDs against the private compiler staging directory.
    string lilInput,lilOptimized;
    Shader lilProperties;
    internal override Shader FindShader(string name)=>name=="Hidden/ltspass_proponly"?lilProperties:null;
    internal string OptimizeLilToon(string input,string optimized,Shader properties,Material[] materials,AnimationClip clip)
    {
        try
        {
            lilInput=input;
            lilOptimized=optimized;
            lilProperties=properties;
            return lilToon.lilOptimizer.GetOptimizedText(materials,[clip]);
        }
        finally
        {
            lilInput=lilOptimized=null;
            lilProperties=null;
        }
    }

    const string FaceTuneLocale = "a9a14ed168f25bc4dabf54f2e630fd78";
    internal override string PackagePath(string guid) => guid switch
    {
        "488c994003974b3ab2796371cf627bca" => Path.Combine(AppContext.BaseDirectory, "Localization", "MA"),
        "28b1340a11795724997e5bcda57804da" => Path.Combine(AppContext.BaseDirectory, "Localization", "MakeItMmd"),
        FaceTuneLocale => FaceTuneLocale,
        "1acd4e79a7d2c6c44aa8b97a1e33f20b" when lilToon.lilDirectoryManager.BuildDirectory!=null =>
            Path.Combine(AppContext.BaseDirectory,"lilToon","CustomShaderResources"),
        "8ff7f7d9c86e1154fb3aac5a8a8681bb" => lilInput,
        "571051a232e4af44a98389bda858df27" => lilOptimized,
        _ => null
    };

    Stream OpenResource(string name)
    {
        foreach (var assembly in Assemblies)
            if (assembly.GetManifestResourceStream(name) is { } stream) return stream;
        return null;
    }

    LocalizationAsset LoadLocalization(string path)
    {
        const string folder="8b53df9f2e18428bbba2165c4f2af9be/";
        string name=path switch
        {
            "5cb11a9adc5d7404d8c01d558a5c0af6"=>"NDMF.en-US.po",
            "87c99a0330751d842a030f1385973541"=>"NDMF.ja-JP.po",
            "6916b2591b094f87a5d0fff8ae0b2186"=>"NDMF.zh-Hans.po",
            "b1fe4225ad3686e46bb3257770364b6e"=>"NDMF.zh-Hant.po",
            "42db3dbd5755c844984648836a49629f"=>"TTT.ja_JP.po",
            "b6008be0d5fa3d242ba93f9a930df3c3"=>"TTT.en_US.po",
            _ when path.StartsWith("4658d62f77f5742458abe601082a1418/",StringComparison.Ordinal)=>"AOMaterialEditor."+path[33..],
            _ when path.StartsWith(FaceTuneLocale+"/",StringComparison.Ordinal)=>"FaceTune."+path[(FaceTuneLocale.Length+1)..],
            _ when path.StartsWith(folder,StringComparison.Ordinal)=>"AAO."+path[folder.Length..],
            _=>null
        };
        if(name==null)return null;
        using var stream=OpenResource(name);
        return stream==null?null:new LocalizationAsset(stream);
    }

    static readonly Lazy<Dictionary<string, string>> LightIcons = new(() =>
    {
        var assembly = typeof(io.github.azukimochi.LightLimitChangerSettings).Assembly;
        var icons = new Dictionary<string, string>();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".png.meta", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name));
            while (reader.ReadLine() is string line)
                if (line.StartsWith("guid: ", StringComparison.Ordinal)) icons.Add(line[6..].Trim(), name[..^5]);
        }
        return icons;
    });

    internal override Object LoadResource(Type type, string path) => TransferShaders.Load(type,path);

    internal override Object LoadAsset(Type type, string path, string guid)
    {
        if (TransferShaders.Asset(type,guid) is {} transfer) return transfer;
        if (type == typeof(Texture2D) && guid != null && LightIcons.Value.TryGetValue(guid, out var icon))
        {
            using var source = OpenResource(icon);
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            var texture = new Texture2D(2, 2) { name = icon[4..^4] };
            if (!texture.LoadImage(buffer.ToArray())) throw new InvalidDataException($"Invalid {icon}");
            return texture;
        }
        if (type == typeof(ComputeShader) && guid == "dfdb9399f59780a47b40e0be254b49af")
            return new ComputeShader { name = "NormalMapDownsample" };
        if (type == typeof(Texture2D) && guid == "9892cfb7b24bda2bf927eeaf5c79939f")
        {
            using var source = OpenResource("LNU.NormalMapDefault.png");
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            var normal = new Texture2D(2, 2, TextureFormat.RGBA32, true, true) { name = "NormalMapDefault" };
            if (!normal.LoadImage(buffer.ToArray())) throw new InvalidDataException("Invalid LNU default normal map.");
            return normal;
        }
        if (type == typeof(ComputeShader) && guid is "9dc07817fec58924b8d721b894a1d3e9" or "8e84498de768c184db955801fe3e6df8")
            return TexStackShaders.Create(guid == "9dc07817fec58924b8d721b894a1d3e9");
        if (type == typeof(LocalizationAsset)) return LoadLocalization(path);
        if (type == typeof(VisualTreeAsset) || type == typeof(StyleSheet))
        {
            // Only embedded package templates can select the supported UXML elements.
            if (!path.StartsWith("Packages/nadena.dev.modular-avatar/Editor/", StringComparison.Ordinal)) return null;
            using var file = OpenResource(path);
            return file == null ? null : VisualTreeAsset.Read(path, file);
        }
        if (type == typeof(AssetDescription) && SceneBinding.Active is { } scene)
            return scene.AssetDescriptions.GetValueOrDefault(guid);
        if (type == typeof(GameObject) && guid is "78828bfbcb4cb4ce3b00de044eb2d927" or
            "Packages/nadena.dev.modular-avatar/Assets/FixedPrefab.prefab")
            return SceneBinding.Current.FixedPrefab;
        if (type == typeof(AnimatorController)) return DefaultControllers.Lookup(guid);
        return null;
    }

    internal override void InitializeComponent(Component component)
    {
        // MA initializes the serialized control on its validation hook.
        if (component is ModularAvatarMenuItem menu) menu.Control ??= new();
    }

    internal override void InitializeEditor(Editor editor)
    {
        // Only the package templates referenced in AvatarParametersEditor.cs.meta.
        if (editor is not AvatarParametersEditor) return;
        const string root = "Packages/nadena.dev.modular-avatar/Editor/Inspector/Parameters/";
        const BindingFlags fields = BindingFlags.NonPublic | BindingFlags.Instance;
        var type = editor.GetType();
        type.GetField("uxml", fields).SetValue(editor, AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(root + "ParametersMainUI.uxml"));
        type.GetField("uss", fields).SetValue(editor, AssetDatabase.LoadAssetAtPath<StyleSheet>(root + "Parameters.uss"));
    }

    internal override VisualElement CreateElement(string name) => name switch
    {
        nameof(StateOverrideController) => new StateOverrideController(),
        nameof(ROSimulatorButton) => new ROSimulatorButton(),
        _ => throw new NotSupportedException("Unsupported UXML element " + name)
    };

    internal override bool DeferLog(LogType type, string message) => BuildDiagnostics.Deferred(type, message);
    internal override void NotifyObjectUpdate(Object obj) => ChangeNotifier.NotifyObjectUpdate(obj);
    internal override void FlushChanges() => ComputeContext.FlushInvalidates();

    internal override IEnumerable<GameObject> ResolveAnimationPath(GameObject root, string path) =>
        Anatawa12.AvatarOptimizer.Utils.ResolveAnimationPath(root, path, parent => parent.Children, child => child.name);
    internal override string RelativePath(Transform root, Transform target) => RuntimeUtil.RelativePath(root, target);
    internal override bool IsReservedParameter(string name) => ParameterPolicy.VRCSDKParameters.Contains(name);
    internal override float ClampParameter(float value, bool integer, int bits, bool flipped) =>
        ParameterConfig.ResolveClampedValue(value, integer ? ParameterSyncType.Int : ParameterSyncType.Float, bits, flipped);
    internal override int CountAffectedTransforms(VRCPhysBoneBase bone, HashSet<Transform> ignored) =>
        bone.GetAffectedTransforms(ignored).Count();
}
