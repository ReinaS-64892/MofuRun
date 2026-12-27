using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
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
    void BindSceneReferences()
    {
        var referenced=new HashSet<Object>();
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
            if(f.IsReference) Use((string)f.Value);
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
        foreach(var go in Objects.Values)
        {
            var n=go.Node;
            if(n.Camera!=null || n.Light!=null || n.MeshCollider || n.Lods.Count!=0 ||
                n.Snapshots.Count!=0 || n.LookAt!=null || n.Constraints.Count!=0 || n.LegacyPlayer!=null ||
                n.HumanoidAvatarSource!=null || n.GenericAvatarSource!=null) referenced.Add(go);
            foreach(var lod in n.Lods) foreach(var id in lod.RendererIds) Use(id);
            if(n.LookAt is {} look) {Use(look.TargetId);Use(look.UpId);}
            foreach(var constraint in n.Constraints)
            {
                foreach(var source in constraint.Sources) Use(source.NodeId);
                Use(constraint.Aim?.WorldUpId);
            }
            foreach(var snapshot in n.Snapshots.Values)
                foreach(var f in snapshot.Fields) Snapshot(f);
            foreach(var c in go.GetComponents<StoredComponent>())
                c.references=LocalReferences(c.Source.Properties).Select(id=>Local.GetValueOrDefault(id)).Where(o=>o).ToArray();
        }
        Root.AddComponent<SceneReferences>().references=referenced.ToArray();
    }
}
