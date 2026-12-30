using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Anatawa12.AvatarOptimizer.API;
using Unilacrum;
using Object=UnityEngine.Object;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // MA collects unreferenced GameObjects through SerializedObject. Expose
    // references from native Unilacrum tracks, constraints and opaque scripts.
    private sealed class SceneReferences : Component
    {
        [SerializeField] internal Object[] references;
    }
    [ComponentInformation(typeof(SceneReferences))]
    private sealed class SceneUse : ComponentInformation<SceneReferences>
    {
        protected override void CollectMutations(SceneReferences component,ComponentMutationsCollector collector)
        {
            Current.AnimationIndex.Index(Current,collector);
        }
        protected override void CollectDependency(SceneReferences component,ComponentDependencyCollector collector)
        {
            collector.MarkEntrypoint();
            foreach(var go in Current.AnimationIndex.Referenced.Where(go=>go))
                foreach(var used in go.Components)
                    if(used is not Anatawa12.AvatarOptimizer.AvatarTagComponent and not SceneReferences)
                        collector.AddDependency(used).EvenIfDependantDisabled();
            foreach(var reference in component.references)
                if(Current.Replacement(reference) is {} target)
                    collector.AddDependency(target is GameObject go?go.transform:(Component)target).EvenIfDependantDisabled();
        }
    }

    [ComponentInformation(typeof(StoredComponent))]
    private sealed class StoredUse : ComponentInformation<StoredComponent>
    {
        protected override void CollectDependency(StoredComponent component,ComponentDependencyCollector collector)
        {
            if(Current.IsMeaningless(component.Source))return;
            collector.MarkEntrypoint();
            foreach(var reference in component.references)
                if(Current.Replacement(reference) is {} target)
                    collector.AddDependency(target is GameObject go?go.transform:(Component)target).EvenIfDependantDisabled();
        }
    }

    // BindMeshes projects these records onto an actual renderer. Retaining
    // the record as a separate component also keeps inactive skins alive.
    static bool RendererRecord(SceneNode node,ObjectSnapshot snapshot) =>
        node.MeshId.Length!=0 && snapshot.Key is "Renderer.settings" or "Renderer.materials" or "SkinnedMeshRenderer.settings";

    // Let AAO's providers decide which modeled links are live. Component
    // order and network IDs are regenerated after the build.
    internal IEnumerable<SnapshotField> OpaqueFields(SceneNode node,ObjectSnapshot snapshot)
    {
        if(IsPlaybackInput(snapshot.Key) || snapshot.Key=="GameObject.components")yield break;
        if(RendererRecord(node,snapshot))
        {
            // Unmodeled links such as m_StaticBatchRoot still require protection.
            foreach(var field in snapshot.Fields)
                if(field.Name is not ("m_ProbeAnchor" or "m_LightProbeVolumeOverride" or "m_RootBone" or "m_Materials"))
                    yield return field;
            yield break;
        }
        if(!snapshotTargets.TryGetValue(snapshot.Key,out var target))
        {
            foreach(var field in snapshot.Fields)yield return field;
            yield break;
        }
        var fields=UnityEditor.AssetGraph.Fields(target.GetType());
        foreach(var field in snapshot.Fields)
            if(field.Name is not ("m_GameObject" or "networkIDs") && !fields.Any(f=>f.Name==field.Name))
                yield return field;
    }

    void BindSceneReferences()
    {
        var referenced=new HashSet<Object>();
        // MA sweeps transform-only nodes before AAO collects mutations.
        // Make the same unresolved animation dependencies visible to both.
        if(AnimationIndex.ProtectAll)
            foreach(var go in Objects.Values)referenced.Add(go.transform);
        // MA's garbage collection handles Animator controller paths. An
        // Animation curve can also address a transform-only GameObject.
        foreach(var targets in legacyTargets.Values)
            foreach(var target in targets.Values)
                referenced.Add(target.transform);
        void Use(string id)
        {
            if(id!=null && Objects.TryGetValue(id,out var go)) referenced.Add(go.transform);
        }
        void UsePath(string path)
        {
            if(!string.IsNullOrEmpty(path) && Root.transform.Find(path) is {} t) referenced.Add(t);
        }
        void Snapshot(SnapshotField f)
        {
            if(f.IsReference)
            {
                string id=(string)f.Value;
                if(snapshotTargets.TryGetValue(id,out var target))referenced.Add(target);
                else Use(id);
            }
            if(f.Name=="path" && f.Value is string path) UsePath(path);
            foreach(var child in f.Children) Snapshot(child);
        }
        foreach(var clip in Scene.Data.Animations.Concat(Scene.Data.AnimationPreviews))
        {
            foreach(var t in clip.Transforms) Use(t.NodeId);
            foreach(var t in clip.BlendShapes) Use(t.NodeId);
            foreach(var t in clip.Properties) Use(t.NodeId);
            foreach(var t in clip.Visibility) Use(t.NodeId);
            if(clip.Motion!=null)
            {
                Use(clip.Motion.RootId);
                Use(clip.Motion.Root?.NodeId);
                Use(clip.Motion.Node?.NodeId);
            }
            foreach(var c in clip.ImportedCurves) UsePath(c.Path);
            if(clip.Mask!=null) foreach(var mask in clip.Mask.Transforms) UsePath(mask.Path);
        }
        var skeleton=new HashSet<string>();
        foreach(var go in Objects.Values)
        {
            var node=go.Node;
            var description=node.HumanoidAvatar ?? node.CopiedHumanDescription;
            if(description!=null)
            {
                // A compiled avatar or the original FBX stores its own pose, including
                // accessory nodes. Only mapped joints must survive by virtue
                // of the humanoid rig. Mesh, animation and script links are
                // tracked separately. Avoid pinning namesakes on other rigs.
                if((node.Snapshots.ContainsKey("Animator.avatar") || RigSources.ContainsKey(node.Id)) &&
                    go.GetComponent<Animator>() is {isHuman:true} animator)
                {
                    foreach(var human in description.Human)
                        if(Enum.TryParse<HumanBodyBones>(human.HumanName.Replace(" ",""),true,out var id) &&
                            animator.GetBoneTransform(id) is {} joint)referenced.Add(joint);
                        else skeleton.Add(human.BoneName);
                }
                else skeleton.UnionWith(description.Skeleton.Select(b=>b.Name));
            }
            if(node.GenericAvatar!=null)skeleton.Add(node.GenericAvatar.RootMotionTransform);
        }
        foreach(var go in Objects.Values)
        {
            var n=go.Node;
            if(skeleton.Contains(n.Name) || n.Camera!=null || n.Light!=null || n.MeshCollider || n.Lods.Count!=0 ||
                n.Snapshots.Values.Any(s=>s.Key!="GameObject.components" && !RendererRecord(n,s) && !snapshotTargets.ContainsKey(s.Key)) ||
                n.LookAt!=null || n.Constraints.Count!=0 || n.LegacyPlayer!=null ||
                n.HumanoidAvatarSource!=null || n.GenericAvatarSource!=null) referenced.Add(go);
            if(n.MeshCollider && go.GetComponent<Renderer>() is {} r)referenced.Add(r);
            // A renderer with unresolved geometry is not an empty mesh.
            // Keep the component and its dependencies for later resolution.
            if(n.MeshId.Length==0)
                foreach(var component in go.Components.Where(c=>c.Source!=null && c is MeshRenderer or SkinnedMeshRenderer or MeshFilter))
                {
                    referenced.Add(component);
                    referenced.UnionWith(LocalReferences(component.Source.Properties));
                }
            foreach(var lod in n.Lods) foreach(var id in lod.RendererIds)
                if(Objects[id].GetComponent<Renderer>() is {} renderer)referenced.Add(renderer);
            if(n.LookAt is {} look) {Use(look.TargetId);Use(look.UpId);}
            foreach(var constraint in n.Constraints)
            {
                foreach(var source in constraint.Sources) Use(source.NodeId);
                Use(constraint.Aim?.WorldUpId);
            }
            foreach(var snapshot in n.Snapshots.Values)
                foreach(var f in OpaqueFields(n,snapshot)) Snapshot(f);
            foreach(var c in go.GetComponents<StoredComponent>())
                c.references=LocalReferences(c.Source.Properties).ToArray();
        }
        Root.AddComponent<SceneReferences>().references=referenced.ToArray();
    }
}
