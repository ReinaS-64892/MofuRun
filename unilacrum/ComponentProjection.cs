using System;

namespace Unilacrum.AssetBundle;

// The prefab importer handles only a subset of the writer's classes.
// Expose the same layouts to project components created by build passes.
internal sealed partial class ComponentLayout
{
    static ComponentLayout()
    {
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
