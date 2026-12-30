using System;

namespace Unilacrum.AssetBundle;

// The prefab importer handles only a subset of the writer's classes.
// Expose the same layouts to project components created by build passes.
internal sealed partial class ComponentLayout
{
    static ComponentLayout()
    {
        // Standalone components use the same player fields as the writer's
        // dedicated MeshRenderer and root Animator paths (RenderingTree,
        // TypeTree.Create). The tree type and the reference resolver's
        // snapshot type are different for runtime animator controllers.
        Layouts.TryAdd("MeshFilter",new("UnityEngine.CoreModule","UnityEngine","MeshFilter",[
            Link("m_Mesh","Mesh")],33,fixedSize:true));
        Layouts.TryAdd("MeshRenderer",new("UnityEngine.CoreModule","UnityEngine","MeshRenderer",[
            ..RendererFields(),Link("m_AdditionalVertexStreams","Mesh",1),Link("m_EnlightenVertexStream","Mesh",1)],23));
        Layouts.TryAdd("SkinnedMeshRenderer",new("UnityEngine.CoreModule","UnityEngine","SkinnedMeshRenderer",[
            ..RendererFields(),Int("m_Quality",0x800000),Bool("m_UpdateWhenOffscreen",0),
            Bool("m_SkinnedMotionVectors"),Link("m_Mesh","Mesh"),
            new("vector","m_Bones",-1,TypeTree.Variable|TypeTree.Align|1,
                element:Link("data","Transform"),childFlags:1),
            List("m_BlendShapeWeights",Float("data")),Link("m_RootBone","Transform"),
            new("AABB","m_AABB",24,members:[V3("m_Center"),V3("m_Extent")]),
            Bool("m_DirtyAABB",TypeTree.Align|1)],137,2));
        const int animator=0x800000;
        Layouts.TryAdd("Animator",new("UnityEngine.AnimationModule","UnityEngine","Animator",[
            new("UInt8","m_Enabled",1,TypeTree.Align|0x101,source:"bool"),Link("m_Avatar","Avatar"),
            new("PPtr<RuntimeAnimatorController>","m_Controller",12,source:"PPtr<$RuntimeAnimatorController>"),
            Int("m_CullingMode"),Int("m_UpdateMode"),Bool("m_ApplyRootMotion",animator),
            Bool("m_LinearVelocityBlending",animator),Bool("m_StabilizeFeet",animator),
            Bool("m_AnimatePhysics",animator|TypeTree.Align),Bool("m_HasTransformHierarchy",animator),
            Bool("m_AllowConstantClipSamplingOptimization",animator),Bool("m_KeepAnimatorStateOnDisable",animator),
            Bool("m_WriteDefaultValuesOnDisable",animator|TypeTree.Align)],95,7,true));
        // Shared line settings from MA Samples/Fingerpen.prefab.
        static TypeTree.PlayerField LineParameters()=>Group("m_Parameters","LineParameters",3,
            Float("widthMultiplier"),Curve("widthCurve"),Gradient("colorGradient"),
            Int("numCornerVertices"),Int("numCapVertices"),EnumValue("alignment"),EnumValue("textureMode"),
            V2("textureScale"),Float("shadowBias"),Bool("generateLightingData"));
        Layouts.TryAdd("TrailRenderer",new("UnityEngine.CoreModule","UnityEngine","TrailRenderer",[
            ..RendererFields(),Float("m_Time"),LineParameters(),Float("m_MinVertexDistance"),
            EnumValue("m_MaskInteraction"),Bool("m_Autodestruct",0),Bool("m_Emitting",0),
            Bool("m_ApplyActiveColorSpace")],96,3));
        Layouts.TryAdd("LineRenderer",new("UnityEngine.CoreModule","UnityEngine","LineRenderer",[
            ..RendererFields(),List("m_Positions",V3("data")),LineParameters(),
            Bool("m_UseWorldSpace",0),Bool("m_Loop",0),Bool("m_ApplyActiveColorSpace")],120,2));
        // Supplemental MofuRun schema from MA's RaycastAndPhysBone prefab
        // and the documented version and optional origin fields.
        // https://creators.vrchat.com/avatars/avatar-components/raycast/
        Layouts.TryAdd("VRCRaycast",new("VRCSDK3A","VRC.SDK3.Avatars.Components","VRCRaycast",[
            EnumValue("version"),Link("rootTransform","$Transform"),
            V3("raycastDirection"),Float("distance"),AvatarFlag("applyTransformScale"),
            EnumValue("collisionMode"),LayerMask("customCollisionLayers"),
            Link("resultTransform","$Transform"),AvatarFlag("applyRotation"),V3("alignmentAxis"),
            EnumValue("behaviorOnMiss"),String("parameter"),AvatarFlag("param_HitValue"),
            Float("param_RatioValue"),Float("param_DistanceValue")]));
    }

    internal static ComponentLayout ManagedLayout(string name) =>
        Layouts.TryGetValue(name,out var layout) && layout.Managed ? layout :
            throw new NotSupportedException($"No managed layout for {name}");
}

internal sealed partial class TypeTree
{
    internal static IReadOnlyList<PlayerField> AvatarFields=>Rig;
}
