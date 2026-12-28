using System;
using System.Collections.Generic;
using System.Linq;
using MofuRun;
using UnityEngine;
using VRC.Core;
using VRC.SDK3;

namespace VRC.SDKBase.Validation;

// Expose only the subset of the SDK's avatar allowlist represented by this host.
// Build scripts and opaque scripts are never promoted by a matching name.
public static partial class AvatarValidation
{
    internal static readonly Type[] Common =
    [
        typeof(Transform), typeof(Animator), typeof(Animation), typeof(MeshRenderer),
        typeof(SkinnedMeshRenderer), typeof(MeshFilter), typeof(Cloth), typeof(Light),
        typeof(BoxCollider), typeof(SphereCollider), typeof(CapsuleCollider), typeof(Rigidbody),
        typeof(Joint), typeof(Camera), typeof(AudioSource), typeof(ONSPAudioSource),
        typeof(PipelineSaver), typeof(PipelineManager), typeof(ParticleSystem),
        typeof(ParticleSystemRenderer), typeof(TrailRenderer), typeof(LineRenderer), typeof(FlareLayer),
        .. BuiltinComponents.NativeConstraints.Values
    ];

    internal static readonly Type[] Sdk3 =
    [
        typeof(VRCTestMarker),
        // Script resolution also covers build metadata that cannot reach the player.
        .. BuiltinComponents.SdkComponents.Where(t => t.Namespace.StartsWith("VRC.SDK3.", StringComparison.Ordinal)
            && !typeof(IEditorOnly).IsAssignableFrom(t))
    ];

    public static readonly string[] ComponentTypeWhiteListCommon = Common.Select(t => t.FullName).ToArray();
    public static readonly string[] ComponentTypeWhiteListSdk3 = Sdk3.Select(t => t.FullName).ToArray();
}

public static class ValidationUtils
{
    public static HashSet<Type> WhitelistedTypes(string key, IEnumerable<string> names)
    {
        var requested = names.ToHashSet(StringComparer.Ordinal);
        var allowed = AvatarValidation.Common.Concat(AvatarValidation.Sdk3)
            .Where(t => requested.Contains(t.FullName)).ToHashSet();
        if (allowed.Contains(typeof(Joint)))
            allowed.UnionWith([typeof(CharacterJoint), typeof(ConfigurableJoint), typeof(FixedJoint),
                typeof(HingeJoint), typeof(SpringJoint)]);
        return allowed;
    }
}
