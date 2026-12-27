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
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using UnityEngine.Animations;
using VRC.SDK3.Dynamics.PhysBone.Components;
using VRC.SDK3.Dynamics.Contact.Components;

namespace MofuRun;

// Only concrete types explicitly enabled here can be instantiated from a scene.
internal static class ScriptCatalog
{
    internal const string PhysBones = "2a2c05204084d904aa4945ccff20d8e5";
    internal const string Avatars = "67cc4cb7839cd3741b63733d5adf0442";
    internal const string Trace = "8ad67726f6714ccbbb27913837ce7b15";
    private static readonly Type[] Supported =
    [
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
    // Use the same identity for scene components and animation bindings.
    // IDs are the public MonoScript identifiers for the declared type names.
    // https://discussions.unity.com/t/yaml-fileid-hash-function-for-dll-scripts/541112
    // Constraint references also appear in VRLabs/Contact-Tracker.
    internal const string Constraints="58e2f01a24261a14cb82e6d3399e8b16";
    internal const string Contacts="80f1b8067b0760e4bb45023bc2e9de66";
    static readonly Dictionary<(string Guid,long Id),Type> sdkScripts=new()
    {
        [(PhysBones,1661641543)]=typeof(VRCPhysBone),
        [(PhysBones,-1631200402)]=typeof(VRCPhysBoneCollider),
        [(Contacts,-802764141)]=typeof(VRCContactSender),
        [(Contacts,-1450912254)]=typeof(VRCContactReceiver),
        [(Constraints,1116338486)]=typeof(VRCPositionConstraint),
        [(Constraints,1788371120)]=typeof(VRCRotationConstraint),
        [(Constraints,41250163)]=typeof(VRCScaleConstraint),
        [(Constraints,575728033)]=typeof(VRCParentConstraint),
        [(Constraints,-926596935)]=typeof(VRCAimConstraint),
        [(Constraints,-372946275)]=typeof(VRCLookAtConstraint),
        [("4ecd63eff847044b68db9453ce219299",-1427037861)]=typeof(VRC.Core.PipelineManager),
        [(Avatars,1610797297)]=typeof(VRCSpatialAudioSource),
        [(Avatars,542108242)]=typeof(VRCAvatarDescriptor),
        [(Avatars,120943834)]=typeof(VRCStation),
        [(Avatars,1472509199)]=typeof(VRCRaycast),
        [(Avatars,-1888410255)]=typeof(VRCHeadChop),
        [(Avatars,798808286)]=typeof(VRCImpostorSettings),
        [(Avatars,306702890)]=typeof(VRCImpostorEnvironment)
    };
    internal static IEnumerable<Type> SdkComponents => sdkScripts.Values;
    internal static Type SdkScript(string guid,long local)=>sdkScripts.GetValueOrDefault((guid,local));
    private static readonly Dictionary<string,(string Name, Type Type)> Scripts = ReadMetadata();

    internal static IEnumerable<(string Guid,string Name)> BuildScripts=>Scripts.Where(pair=>pair.Value.Type!=null)
        .Select(pair=>(pair.Key,pair.Value.Type.FullName)).OrderBy(pair=>pair.FullName,StringComparer.Ordinal);

    private static Dictionary<string,(string,Type)> ReadMetadata()
    {
        var assembly = typeof(ScriptCatalog).Assembly;
        var scripts = new Dictionary<string,(string,Type)>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".cs.meta", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name));
            string file = name.Split('.')[^3];
            var type = Supported.SingleOrDefault(t =>
            {
                string prefix=t.Namespace.StartsWith("net.rs64.TexTransTool")?"TexTransTool.Runtime.":
                    t.Namespace.StartsWith("Anatawa12")?"AvatarOptimizer.Runtime.":
                    t.Namespace.StartsWith("nadena.dev.ndmf")?"ndmf.Runtime.":"modular_avatar.Runtime.";
                return name.Contains(prefix) && (t.Name==file || t.Name=="ModularAvatar"+file ||
                    file=="SelectiveColorAdjustmentLayer" && t==typeof(net.rs64.TexTransTool.MultiLayerImage.SelectiveColoringAdjustmentLayer) ||
                    file=="PortableVisemes" && t==typeof(PortableBlendshapeVisemes) ||
                    file=="PortableDynamicCollider" && t==typeof(PortableDynamicBoneCollider));
            });
            while (reader.ReadLine() is string line)
                if (line.StartsWith("guid: ")) { scripts.Add(line[6..].Trim(), (file,type)); break; }
        }
        foreach (var type in Supported)
            if (!scripts.Values.Any(item => item.Item2 == type)) throw new InvalidDataException($"Missing metadata for {type.Name}");
        return scripts;
    }

    internal static readonly Dictionary<int,Type> NativeConstraints=new()
    {
        [1818360608]=typeof(PositionConstraint),[1818360609]=typeof(RotationConstraint),[1818360610]=typeof(ScaleConstraint),
        [1773428102]=typeof(ParentConstraint),[895512359]=typeof(AimConstraint),[1183024399]=typeof(LookAtConstraint)
    };
    // https://docs.unity3d.com/2022.3/Documentation/Manual/ClassIDReference.html
    internal static readonly Dictionary<int,Type> NativeComponents=new()
    {
        [20]=typeof(Camera),[54]=typeof(Rigidbody),[64]=typeof(MeshCollider),[65]=typeof(BoxCollider),
        [82]=typeof(AudioSource),[96]=typeof(TrailRenderer),[108]=typeof(Light),[120]=typeof(LineRenderer),
        [59]=typeof(HingeJoint),[138]=typeof(FixedJoint),[144]=typeof(CharacterJoint),[145]=typeof(SpringJoint),
        [153]=typeof(ConfigurableJoint),[183]=typeof(Cloth),[124]=typeof(FlareLayer),[111]=typeof(Animation),
        [135]=typeof(SphereCollider),[136]=typeof(CapsuleCollider),[198]=typeof(ParticleSystem),[199]=typeof(ParticleSystemRenderer)
    };
    internal static Type SnapshotType(string name)=>NativeComponents.Values.FirstOrDefault(t=>t.Name==name) ?? SdkType(name) ?? NativeConstraints.Values.FirstOrDefault(t=>t.Name==name);
    internal static Type SdkType(string name) => sdkScripts.Values.FirstOrDefault(t => t.Name == name || t.FullName == name);

    internal static bool IsBuildScript(SceneComponent source) =>
        source.ClassId==114 && SceneBinding.Field(source.ScriptReference,"guid") is {} guid &&
        Scripts.TryGetValue(guid.Scalar,out var entry) && entry.Type!=null;

    internal static Type Resolve(SceneComponent source,string schema)
    {
        if(source.ClassId==23)return typeof(MeshRenderer);
        if(source.ClassId==33)return typeof(MeshFilter);
        if (NativeConstraints.TryGetValue(source.ClassId,out var native))return native;
        if (NativeComponents.TryGetValue(source.ClassId,out var builtin))return builtin;
        if (source.ClassId==95) return typeof(Animator);
        if (source.ClassId != 114) return typeof(StoredComponent);
        var script = SceneBinding.Field(source.ScriptReference,"guid")?.Scalar.ToLowerInvariant();
        if (script != null && Scripts.TryGetValue(script,out var entry))
            return entry.Type ?? throw new NotSupportedException($"Unsupported script {entry.Name}");
        var identifier = SceneBinding.Field(source.Properties,"m_EditorClassIdentifier")?.Scalar;
        var name = schema ?? identifier?.Split("::").Last();
        var id = SceneBinding.Field(source.ScriptReference,"fileID")?.Scalar;
        if(long.TryParse(id,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out var local)
            && SdkScript(script,local) is {} sdkType)return sdkType;
        return SdkType(name) ?? typeof(StoredComponent);
    }
}

// An opaque component remains serialized and participates in dependency tracing.
internal sealed class StoredComponent : Component
{
    [SerializeField] internal UnityEngine.Object[] references=[];
    [SerializeField] internal bool MissingScript;
}
