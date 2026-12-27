using System;
using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using UnityEngine;
using Unilacrum;
using MofuRun;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using Anatawa12.AvatarOptimizer.AnimatorParsersV2;

namespace Anatawa12.AvatarOptimizer;

internal sealed class AnimationIndex
{
    internal readonly HashSet<GameObject> Referenced = new();
    internal bool OpaqueController;
    internal void Index(BuildContext context)
    {
        var root = context.AvatarRootObject;
        var binding = context.Scene;
        var source = new VariableComponentPropModNode(root.transform,true);
        void Preserve(ComponentOrGameObject target, string property)
        {
            var entry = context.GetAnimationComponent(target);
            if (!entry.ContainsAnimationForFloat(property))
                entry.AddModification(property,source,ApplyState.Partially);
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
            foreach (var track in clip.BlendShapes) Add(objects[track.NodeId],"blendShape."+track.ShapeName);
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
                foreach (var field in snapshot.Fields) Scan(field);
            if (go.Node.Constraints.Count != 0 || go.Node.LookAt != null) Motion(go.Node.Id);
            foreach (var component in go.Node.Components)
            {
                if (component.ClassId == 95 && SceneBinding.Field(component.Properties,"m_Controller") is {} controller &&
                    SceneBinding.Field(controller,"fileID")?.Scalar != "0") OpaqueController = true;
            }
        }
        foreach (var descriptor in context.GetComponents<VRCAvatarDescriptor>())
        {
            if (descriptor.VisemeSkinnedMesh)
            {
                foreach (var name in descriptor.VisemeBlendShapes.Append(descriptor.MouthOpenBlendShapeName))
                    if (!string.IsNullOrEmpty(name)) Add(descriptor.VisemeSkinnedMesh.gameObject,"blendShape."+name);
            }
            var eyes = descriptor.customEyeLookSettings;
            if (eyes.eyelidsSkinnedMesh)
            {
                var frames = eyes.eyelidsSkinnedMesh.gameObject.Node.Deformation?.Frames;
                // Keep the channel order since the SDK stores numeric eyelid indices.
                if (frames != null) foreach (var frame in frames) Add(eyes.eyelidsSkinnedMesh.gameObject,"blendShape."+frame.Name);
            }
            if (descriptor.customizeAnimationLayers && descriptor.specialAnimationLayers.Concat(descriptor.baseAnimationLayers)
                .Any(layer => !layer.isDefault && layer.animatorController)) OpaqueController = true;
        }
        if (OpaqueController)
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
