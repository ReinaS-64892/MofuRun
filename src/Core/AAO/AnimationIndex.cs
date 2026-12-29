using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using UnityEngine;
using Unilacrum;
using Anatawa12.AvatarOptimizer;
using Processors = Anatawa12.AvatarOptimizer.Processors;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using Anatawa12.AvatarOptimizer.API;

namespace MofuRun;

internal sealed class AnimationIndex
{
    internal readonly HashSet<GameObject> Referenced = new();
    internal bool OpaqueController;
    internal bool MissingProjectClip;
    internal bool PlayerProjection;
    internal bool ProtectAll => OpaqueController || MissingProjectClip && !PlayerProjection;
    internal void Index(SceneBinding binding,ComponentMutationsCollector collector)
    {
        var root=binding.Root;
        var seen=new HashSet<(ComponentOrGameObject,string)>();
        void Preserve(ComponentOrGameObject target,string property)
        {
            if(!seen.Add((target,property))) return;
            if(target.Value is GameObject go) collector.ModifyProperties(go,[property]);
            else collector.PreserveProperties((Component)target.Value,[property]);
        }
        var objects = binding.Objects;
        var scene = binding.Scene;
        GameObject At(string path) => binding.OriginalPath(path) ?? (path.Length == 0 ? root : root.transform.Find(path)?.gameObject);
        void Add(GameObject go,string property)
        {
            if (!go) return;
            Referenced.Add(go);
            if (property == Props.IsActive) Preserve(go,property);
            else foreach (var c in go.Components)
                Preserve(c,property);
        }
        void Motion(string id)
        {
            if (id == "" || !objects.TryGetValue(id,out var go) || !go) return;
            Referenced.Add(go);
            foreach (var prop in Processors.TraceAndOptimizes.Properties.TransformProperties)
                Preserve(go.transform,prop);
        }
        foreach (var clip in scene.Data.Animations.Concat(scene.Data.AnimationPreviews))
        {
            foreach (var track in clip.Transforms) Motion(track.NodeId);
            if (clip.Motion != null)
            {
                Motion(clip.Motion.RootId);
                if (clip.Motion.Root != null) Motion(clip.Motion.Root.NodeId);
                if (clip.Motion.Node != null) Motion(clip.Motion.Node.NodeId);
            }
            foreach (var track in clip.BlendShapes)
                Add(objects[track.NodeId],SceneBinding.ShapeProperty(binding.ChannelName(track.ShapeName,track.NameOccurrence)));
            foreach (var track in clip.Visibility) Add(objects[track.NodeId],"m_Enabled");
            foreach (var track in clip.Properties) Add(objects[track.NodeId],track.HasMaterialSlot ? $"m_Materials.Array.data[{track.MaterialSlot}]" : "property."+track.Property);
            foreach (var curve in clip.ImportedCurves) Add(At(curve.Path),curve.Curve?.Name ?? curve.HumanCurve);
            if (clip.Mask != null) foreach (var mask in clip.Mask.Transforms) Add(At(mask.Path),"mask");
        }
        void Scan(SnapshotField field)
        {
            if (field.IsReference && objects.TryGetValue((string)field.Value,out var target)) Referenced.Add(target);
            if (field.Children.FirstOrDefault(f => f.Name == "path")?.Value is string path &&
                field.Children.FirstOrDefault(f => f.Name == "property")?.Value is string prop)
                Add(At(path),prop);
            foreach (var child in field.Children) Scan(child);
        }
        foreach (var go in objects.Values.Where(g=>g))
        {
            foreach (var snapshot in go.Node.Snapshots.Values)
                foreach (var field in binding.OpaqueFields(go.Node,snapshot)) Scan(field);
            if (go.Node.Constraints.Count != 0 || go.Node.LookAt != null) Motion(go.Node.Id);
        }
        // AAO uses the SDK playable layers in place of the root Animator on
        // VRChat. Unilacrum can retain a separate controller for local playback.
        if(root.GetComponent<VRCAvatarDescriptor>() && root.GetComponent<Animator>()?.runtimeAnimatorController is {} local)
            foreach(var clip in local.animationClips)
                foreach(var key in clip.curves.Keys.Concat(clip.objectCurves.Keys))
                    Add(key.path==""?root:root.transform.Find(key.path)?.gameObject,key.propertyName);
        // The projected player has a null motion when the complete project
        // contains no such clip. Editable packages keep broader protection
        // for a future build that can supply the missing asset.
        if (ProtectAll)
        {
            foreach (var obj in objects.Values.Where(g=>g))
            {
                Referenced.Add(obj);
                Preserve(obj,Props.IsActive);
                foreach (var c in obj.Components) Preserve(c,Props.EnabledFor(c));
                if (obj.GetComponent<SkinnedMeshRenderer>() is { sharedMesh: {} mesh } smr)
                    foreach (var shape in mesh.Shapes) Preserve(smr,"blendShape."+shape.Name);
                Motion(obj.Node.Id);
            }
            Console.Error.WriteLine("External animator controller: preserving potentially animated objects and channels.");
        }
    }
}
