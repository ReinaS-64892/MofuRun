// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Constraint.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;
using VRC.SDK3.Dynamics.Contact.Components;

namespace MofuRun;

internal static class BuiltinComponents
{
    internal const string PhysBones = "2a2c05204084d904aa4945ccff20d8e5";
    internal const string Avatars = "67cc4cb7839cd3741b63733d5adf0442";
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
        // Avatar Optimizer, ComponentInfos.VRCSDK.cs (VRCPerPlatformOverridesInformation).
        [("45da21a324e147228aaee066e399bff0",11500000)]=typeof(VRCPerPlatformOverrides),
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
}

// An opaque component remains serialized and participates in dependency tracing.
internal sealed class StoredComponent : Component
{
    [SerializeField] internal UnityEngine.Object[] references=[];
    [SerializeField] internal bool MissingScript;
}
