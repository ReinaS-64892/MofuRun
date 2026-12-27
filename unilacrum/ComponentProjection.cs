using System;

namespace Unilacrum.AssetBundle;

// The prefab importer handles only a subset of the writer's classes.
// Expose the same layouts to project components created by build passes.
internal sealed partial class ComponentLayout
{
    static ComponentLayout()
    {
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
