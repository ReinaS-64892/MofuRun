using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anatawa12.AvatarOptimizer;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // NDMF virtualizes Animator controllers. Animation components have their
    // own clip lists, with paths relative to each component's GameObject.
    readonly Dictionary<Animation,Dictionary<EditorCurveBinding,GameObject>> legacyTargets=new();

    void CaptureLegacyBindings()
    {
        legacyTargets.Clear();
        foreach(var owner in Root.GetComponentsInChildren<Animation>(true))
        {
            var targets=new Dictionary<EditorCurveBinding,GameObject>();
            foreach(var clip in owner.clips.Append(owner.clip).Where(c=>c).Distinct())
            foreach(var key in clip.curves.Keys.Concat(clip.objectCurves.Keys))
            {
                var target=AnimationUtility.ResolvePlaybackTarget(owner.gameObject,key);
                if(target)targets[key]=target is Component c?c.gameObject:(GameObject)target;
            }
            if(targets.Count>0)legacyTargets.Add(owner,targets);
        }
    }

    internal void RemapLegacyBindings()
    {
        foreach(var (owner,targets) in legacyTargets)
        {
            if(!owner)continue;
            var edits=new Dictionary<EditorCurveBinding,EditorCurveBinding?>();
            foreach(var (key,before) in targets)
            {
                var property=key.propertyName;
                GameObject target;
                if(typeof(Renderer).IsAssignableFrom(key.type))
                    (target,property)=MapRenderer(before.Node.Id,property);
                else target=Replacement(before) as GameObject;
                if(!target){edits.Add(key,null);continue;}
                var path=Utils.RelativePath(owner.transform,target.transform) ??
                    throw new InvalidDataException($"Animation target {target.name} moved outside {owner.name}");
                if(path!=key.path || property!=key.propertyName)
                    edits.Add(key,key with {path=path,propertyName=property});
            }
            if(edits.Count==0)continue;
            var copies=new Dictionary<AnimationClip,AnimationClip>();
            AnimationClip Remap(AnimationClip original)
            {
                if(!original)return null;
                if(copies.TryGetValue(original,out var known))return known;
                if(!original.curves.Keys.Concat(original.objectCurves.Keys).Any(edits.ContainsKey))return original;
                var copy=Object.Instantiate(original);
                copy.ClearCurves();
                foreach(var (key,curve) in original.curves)
                    if(edits.GetValueOrDefault(key,key) is {} dest)copy.curves.Add(dest,curve);
                foreach(var (key,curve) in original.objectCurves)
                    if(edits.GetValueOrDefault(key,key) is {} dest)copy.objectCurves.Add(dest,curve);
                return copies[original]=copy;
            }
            owner.clip=Remap(owner.clip);
            owner.clips=owner.clips.Select(Remap).ToArray();
        }
        if(legacyTargets.Count!=0)CaptureLegacyBindings();
    }
}
