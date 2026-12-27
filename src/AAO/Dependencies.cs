using System;
using System.Collections.Generic;
using System.Linq;
using MofuRun;
using nadena.dev.ndmf;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using Dependency = Anatawa12.AvatarOptimizer.GCComponentInfo.DependencyType;

namespace Anatawa12.AvatarOptimizer;

// Supply the scene-specific edges. AAO owns reachability, mark/sweep and merge decisions.
internal class ComponentDependencyRetriever(BuildContext context,bool preserveEndBone,GCComponentInfoContext info)
{
    internal static Predicate<string> GetRootAnimatorParameters(GameObject avatar) => _ => true;
    public void RetriveAllUsages()
    {
        var scene = context.Scene;
        var root = info.GetInfo(context.AvatarRootTransform);
        var index = context.GetState<AnimationIndex>();
        root.MarkEntrypoint();
        var skeleton = new HashSet<string>();
        foreach (var go in scene.Objects.Values.Where(g => g))
        {
            var description = go.Node.HumanoidAvatar ?? go.Node.CopiedHumanDescription;
            if (description != null) skeleton.UnionWith(description.Skeleton.Select(b => b.Name));
            if (go.Node.GenericAvatar != null) skeleton.Add(go.Node.GenericAvatar.RootMotionTransform);
        }
        foreach (var go in index.Referenced.Where(g=>g))
            foreach (var c in go.Components.Where(c => c is not AvatarTagComponent)) root.AddDependency(c);
        foreach (var entry in info.AllInformation)
        {
            var c = entry.Component;
            var go = c.gameObject;
            var n = go.Node;
            void Use(string id,Dependency kind = Dependency.Normal)
            {
                if (!string.IsNullOrEmpty(id) && scene.Objects.TryGetValue(id,out var target) && target)
                    entry.AddDependency(target.transform,kind);
            }
            foreach (var required in RequireComponentCache.GetRequiredComponents(c.GetType()))
                foreach (var dependency in go.GetComponents(required)) entry.AddDependency(dependency,Dependency.RequireComponent);
            switch(c)
            {
                case Transform t:
                    if (t.parent && preserveEndBone && t.name.EndsWith("end",StringComparison.OrdinalIgnoreCase))
                        info.GetInfo(t.parent).AddDependency(t);
                    if (n.Camera != null || n.Light != null || n.MeshCollider || n.Lods.Count != 0 ||
                        n.Snapshots.Count != 0 || n.LookAt != null || n.Constraints.Count != 0 ||
                        n.GenericAvatar != null || n.HumanoidAvatar != null || n.LegacyPlayer != null ||
                        n.HumanoidAvatarSource != null || n.GenericAvatarSource != null || skeleton.Contains(t.name))
                        root.AddDependency(t);
                    foreach (var level in n.Lods)
                        foreach (var id in level.RendererIds)
                            entry.AddDependency(scene.Objects[id].GetComponent<Renderer>());
                    if (n.LookAt is {} look) { Use(look.TargetId); Use(look.UpId); }
                    foreach (var constraint in n.Constraints)
                    {
                        foreach (var source in constraint.Sources) Use(source.NodeId);
                        Use(constraint.Aim?.WorldUpId);
                    }
                    if (n.MeshCollider) entry.AddDependency(go.GetComponent<Renderer>());
                    break;
                case Renderer:
                    // A typed renderer is part of its node in Unilacrum. Preserve it if its transform is retained.
                    entry.MarkEntrypoint();
                    info.GetInfo(go.transform).AddDependency(c);
                    entry.AddDependency(go.GetComponent<MeshFilter>());
                    if (n.Deformation is {} skin)
                    {
                        Use(skin.RootBoneId);
                        foreach (var bone in skin.Bones) Use(bone.NodeId,Dependency.Bone);
                    }
                    break;
                case MeshFilter:
                case AvatarTagComponent:
                case nadena.dev.modular_avatar.core.AvatarTagComponent:
                    break;
                case VRCPhysBoneBase pb:
                    entry.MarkHeavyBehaviour();
                    if (!string.IsNullOrEmpty(pb.parameter) || index.OpaqueController) entry.MarkEntrypoint();
                    foreach (var transform in pb.GetAffectedTransforms())
                    {
                        entry.AddDependency(transform,Dependency.PhysBone);
                        if (entry.Activeness != false) info.GetInfo(transform).AddDependency(pb,Dependency.ExternalNormal);
                    }
                    foreach (var collider in pb.colliders.Where(x => x)) entry.AddDependency(collider);
                    break;
                case VRCPhysBoneColliderBase collider:
                    entry.AddDependency(collider.GetRootTransform());
                    if (collider.globalCollision != VRCPhysBoneBase.AdvancedBool.False) entry.MarkEntrypoint();
                    foreach (var ignored in collider.globalIgnoredPhysBones) entry.AddDependency(ignored);
                    break;
                default:
                    // Unknown scripts and built-ins are roots even when their fields are not understood.
                    root.AddDependency(c);
                    if (c.Source != null)
                        foreach (var id in SceneBinding.LocalReferences(c.Source.Properties))
                            if (scene.Local.TryGetValue(id,out var target) && target)
                                entry.AddDependency(target is GameObject targetGo ? targetGo.transform : target as Component);
                    break;
            }
        }
    }
}
