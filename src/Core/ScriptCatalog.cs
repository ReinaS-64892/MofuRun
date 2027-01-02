using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anatawa12.AvatarOptimizer;
using nadena.dev.ndmf.runtime.components;
using nadena.dev.ndmf.multiplatform.components;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.vertex_filters;
using UnityEngine;
using Unilacrum;
using static MofuRun.BuiltinComponents;

namespace MofuRun;

// Only concrete types explicitly enabled here can be instantiated from a scene.
internal static class ScriptCatalog
{
    internal const string Trace = "8ad67726f6714ccbbb27913837ce7b15";
    private static readonly Type[] Supported =
    [
        ..BuildPackages.OptionalScripts,
        // Only concrete, compiled TTT build tags with a matching Runtime
        // MonoScript GUID can be instantiated. No input-supplied type lookup.
        ..typeof(net.rs64.TexTransTool.ITexTransToolTag).Assembly.GetTypes().Where(t =>
            !t.IsAbstract && typeof(MonoBehaviour).IsAssignableFrom(t) &&
            typeof(net.rs64.TexTransTool.ITexTransToolTag).IsAssignableFrom(t)),
        typeof(NDMFAvatarRoot),typeof(NDMFViewpoint),typeof(PortableBlendshapeVisemes),
        typeof(PortableDynamicBone),typeof(PortableDynamicBoneCollider),
        typeof(ModularAvatarPlatformFilter), typeof(ModularAvatarMoveTo), typeof(ModularAvatarRemoveVertexColor),
        typeof(ModularAvatarPBBlocker), typeof(ModularAvatarRenameVRChatCollisionTags),
        typeof(ModularAvatarMergeArmature),typeof(ModularAvatarBoneProxy),typeof(ModularAvatarScaleAdjuster),
        typeof(ModularAvatarMeshSettings),typeof(ModularAvatarReplaceObject),typeof(ModularAvatarFloorAdjuster),
        typeof(ModularAvatarOutfitRoot),typeof(MAMoveIndependently),typeof(ModularAvatarVisibleHeadAccessory),
        typeof(ModularAvatarMenuItem),typeof(ModularAvatarMenuInstaller),typeof(ModularAvatarMenuGroup),
        typeof(ModularAvatarMenuInstallTarget),typeof(ModularAvatarMergeAnimator),typeof(ModularAvatarMergeBlendTree),
        typeof(ModularAvatarParameters),typeof(ModularAvatarSyncParameterSequence),typeof(ModularAvatarVRChatSettings),typeof(ModularAvatarBlendshapeSync),
        typeof(ModularAvatarNativeFT),typeof(ModularAvatarGlobalCollider),typeof(ModularAvatarConvertConstraints),
        typeof(ModularAvatarWorldFixedObject),typeof(ModularAvatarWorldScaleObject),
        typeof(ModularAvatarObjectToggle),typeof(ModularAvatarShapeChanger),typeof(ModularAvatarMeshCutter),
        typeof(ModularAvatarMaterialSetter),typeof(ModularAvatarMaterialSwap),typeof(ModularAvatarReactiveMove),
        typeof(VertexFilterByAxisComponent),typeof(VertexFilterByBoneComponent),typeof(VertexFilterByMaskComponent),
        typeof(VertexFilterByShapeComponent),typeof(VertexFilterByUVTileComponent),
#pragma warning disable CS0618
        typeof(UnusedBonesByReferencesTool), typeof(MergePhysBone),
#pragma warning restore CS0618
        typeof(ClearEndpointPosition),typeof(ReplaceEndBoneWithEndpointPosition),
        typeof(FreezeBlendShape), typeof(RenameBlendShape), typeof(RemoveMeshByBlendShape),
        typeof(RemoveMeshInBox), typeof(RemoveMeshByUVTile), typeof(RemoveMeshByMask),
        typeof(MergeSkinnedMesh), typeof(MaxTextureSize), typeof(MergeMaterial), typeof(MergeToonLitMaterial),
        typeof(MergeBone), typeof(MakeChildren), typeof(RemoveZeroSizedPolygon), typeof(TraceAndOptimize)
    ];
    private static readonly Dictionary<string,(string Name, Type Type)> Scripts = ReadMetadata();

    internal static IEnumerable<(string Guid,string Name)> BuildScripts=>Scripts.Where(pair=>pair.Value.Type!=null)
        .Select(pair=>(pair.Key,pair.Value.Type.FullName)).OrderBy(pair=>pair.FullName,StringComparer.Ordinal);

    private static Dictionary<string,(string,Type)> ReadMetadata()
    {
        var scripts = new Dictionary<string,(string,Type)>(StringComparer.OrdinalIgnoreCase);
        foreach (var assembly in BuildPackages.Tools)
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".cs.meta", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name));
            string file = name.Split('.')[^3];
            var type = Supported.SingleOrDefault(t => t.Assembly == assembly &&
                (t.Name==file || t.Name=="ModularAvatar"+file ||
                 file=="SelectiveColorAdjustmentLayer" && t==typeof(net.rs64.TexTransTool.MultiLayerImage.SelectiveColoringAdjustmentLayer) ||
                 file=="PortableVisemes" && t==typeof(PortableBlendshapeVisemes) ||
                 file=="PortableDynamicCollider" && t==typeof(PortableDynamicBoneCollider)));
            if (type==null && assembly==typeof(KRT.VRCQuestTools.Components.PlatformTargetSettings).Assembly)
                file="VRCQuestTools."+file;
            while (reader.ReadLine() is string line)
                if (line.StartsWith("guid: ")) { scripts.Add(line[6..].Trim(), (file,type)); break; }
        }
        foreach (var type in Supported)
            if (!scripts.Values.Any(item => item.Item2 == type)) throw new InvalidDataException($"Missing metadata for {type.Name}");
        return scripts;
    }

    internal static bool IsBuildScript(SceneComponent source) =>
        source.ClassId==114 && SceneBinding.Field(source.ScriptReference,"guid") is {} guid &&
        Scripts.TryGetValue(guid.Scalar,out var entry) && entry.Type!=null;

    internal static Type Resolve(SceneComponent source,string schema,bool allowUnsupportedComponents)
    {
        if(source.ClassId==23)return typeof(MeshRenderer);
        if(source.ClassId==33)return typeof(MeshFilter);
        if (NativeConstraints.TryGetValue(source.ClassId,out var native))return native;
        if (NativeComponents.TryGetValue(source.ClassId,out var builtin))return builtin;
        if (source.ClassId==95) return typeof(Animator);
        if (source.ClassId != 114) return typeof(StoredComponent);
        var script = SceneBinding.Field(source.ScriptReference,"guid")?.Scalar.ToLowerInvariant();
        if (script != null && Scripts.TryGetValue(script,out var entry))
        {
            if (entry.Type != null) return entry.Type;
            if (!allowUnsupportedComponents) throw new NotSupportedException($"Unsupported script {entry.Name}");
            return typeof(StoredComponent);
        }
        return ResolveSdk(source,schema) ?? typeof(StoredComponent);
    }

    internal static Type ResolveSdk(SceneComponent source,string schema)
    {
        var script = SceneBinding.Field(source.ScriptReference,"guid")?.Scalar.ToLowerInvariant();
        var identifier = SceneBinding.Field(source.Properties,"m_EditorClassIdentifier")?.Scalar;
        var name = schema ?? identifier?.Split("::").Last();
        var id = SceneBinding.Field(source.ScriptReference,"fileID")?.Scalar;
        if(long.TryParse(id,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out var local)
            && SdkScript(script,local) is {} sdkType)return sdkType;
        return SdkType(name);
    }
}
