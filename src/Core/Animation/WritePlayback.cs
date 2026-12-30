using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEditor.Animations;
using nadena.dev.modular_avatar.core;
using Unilacrum;
using Unilacrum.AssetBundle;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;
using Object=UnityEngine.Object;
using Layer=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.CustomAnimLayer;
using LayerType=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor.AnimLayerType;
using static MofuRun.PlaybackFields;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<Object,string> savedAssets=new();
    readonly HashSet<string> claimedKeys=new(StringComparer.Ordinal);
    readonly Queue<Object> pendingAssets=new();
    int nextPlaybackKey;

    string AssetKey(Object value)
    {
        if(value is Texture2D {destroyed:true,Id:{} icon} && icon.StartsWith(ExternalIcon,StringComparison.Ordinal))
            return icon;
        if(!value)return "";
        if(value is AudioClip {Origin:{} clip})return clip.Key;
        if(value is Texture texture)return ExportTexture(texture);
        if(value is Material material)return ExportMaterial(material);
        if(value is Transform {Origin:{} external})return external.Key;
        if(value is Component component)return snapshots.TryGetValue(component,out var s)?s.Key:
            dynamicsKeys.GetValueOrDefault(component,component.gameObject.Node.Id);
        if(value is GameObject go)return go.Node.Id;
        if(savedAssets.TryGetValue(value,out var known))return known;
        var prefix=value switch
        {
            AnimatorController=>"AvatarController.",AnimationClip=>"AvatarClip.",AvatarMask=>"AvatarMask.",
            StateMachineBehaviour=>"AvatarBehaviour.",VRCExpressionsMenu or VRCExpressionParameters=>"AvatarExpressions.",
            _=>throw new NotSupportedException("Unknown playback asset "+value.GetType().Name)
        };
        string key=value.Origin?.Key;
        if(key==null || !key.StartsWith(prefix,StringComparison.Ordinal) || !claimedKeys.Add(key))
        {
            do key=prefix+(nextPlaybackKey++).ToString(Invariant);
            while(Root.Node.Snapshots.ContainsKey(key) || !claimedKeys.Add(key));
        }
        savedAssets.Add(value,key);
        pendingAssets.Enqueue(value);
        return key;
    }

    // Feed SDK fields into Unilacrum's own typed player layout. The temporary
    // pointer number indicates presence only. References are resolved by key.
    V ScriptValue(object value)
    {
        if(value==null)return V.Reference(0);
        if(value is Object obj)
        {
            var key=AssetKey(obj);
            return key.Length==0?V.Reference(0):V.Mapping(("fileID",V.Text("1")),("$snapshot",V.Text(key)));
        }
        if(value is string text)return V.Text(text);
        if(value is bool flag)return V.Text(flag?"1":"0");
        if(value is Enum)return V.Text(Convert.ToInt32(value,Invariant).ToString(Invariant));
        if(value.GetType().IsPrimitive)return V.Text(Convert.ToString(value,Invariant));
        if(value is Vector2 v)return V.Mapping(("x",ScriptValue(v.x)),("y",ScriptValue(v.y)));
        if(value is Vector3 p)return Position(p);
        if(value is Quaternion q)return V.Mapping(("x",ScriptValue(q.x)),("y",ScriptValue(q.y)),("z",ScriptValue(q.z)),("w",ScriptValue(q.w)));
        if(value is AnimationCurve curve)return RawValue(CurveField("curve",curve));
        if(value is List<VRC.Dynamics.VRCConstraintSource> sources)return WriteSources(sources);
        if(value is string[] strings)return V.Sequence(strings.Select(s=>V.Text(s??"")).ToArray());
        if(value is IEnumerable sequence)return V.Sequence(sequence.Cast<object>().Select(ScriptValue).ToArray());
        return V.Mapping(ScriptMembers(value).ToArray());
    }

    IEnumerable<(string,V)> ScriptMembers(object value)
    {
        foreach(var field in value.GetType().GetFields(BindingFlags.Public|BindingFlags.Instance))
        {
            if(field.IsDefined(typeof(NonSerializedAttribute)))continue;
            var item=field.GetValue(value);
            if(item==null && !typeof(Object).IsAssignableFrom(field.FieldType))continue;
            yield return (field.Name,ScriptValue(item));
        }
    }

    static ObjectSnapshot ScriptData(string key,string type,IEnumerable<(string,V)> fields) =>
        AvatarScriptBuilder.Build(key,type,V.Mapping(fields.ToArray()),(_,ptr)=>ptr["$snapshot"].Scalar);

    ObjectSnapshot WriteScript(Object value,string key)
    {
        var members=ScriptMembers(value).Append(("m_Name",V.Text(value.name??"")));
        if(value is not VRCAnimatorPlayAudio || value.Origin is not {} source)
            return ScriptData(key,value.GetType().Name,members);

        // Keep serialized state outside the emulated public fields. Unresolved
        // pointers must survive .ulac round trips so a later --assets can bind them.
        foreach(var name in new[]{"m_Enabled","playbackIndex"})
            if(source.Fields.Find(name) is {} field)
                members=members.Append((name,field.Value is bool flag?ScriptValue(flag):SnapshotValue(field)));
        var data=ScriptData(key,value.GetType().Name,members);
        var fields=data.Fields.ToDictionary(f=>f.Name);
        foreach(var field in source.Fields)
        {
            bool retain=field.Name switch
            {
                "Clips"=>field.Children.Any(c=>!c.IsReference),
                "Source"=>field.IsReference || field.Children.TextOf("fileID","0")!="0",
                _=>false
            };
            if(retain)fields[field.Name]=field;
            else fields.TryAdd(field.Name,field);
        }
        return new(key,data.TypeName,fields.Values,data.TypeNamespace,data.AssemblyName);
    }

    void Store(ObjectSnapshot snapshot)
    {
        var root=Root.Node;
        if(root.Snapshots.TryGetValue(snapshot.Key,out var old))root.RemoveSnapshot(old);
        root.AddSnapshot(snapshot);
    }

    // A captured debug table can become stale after MA merges controllers
    // or AAO prunes states. Refresh it after projecting the final layer links.
    internal void RefreshAnimationHashes()
    {
        var root=Root.Node;
        if(!root.Snapshots.TryGetValue("AvatarDescriptor",out var descriptor) ||
            descriptor.Fields.Find("baseAnimationLayers") is not {} layers ||
            Unilacrum.AssetBundle.AvatarScriptData.AnimationHashes(root,layers) is not {} hashes)return;
        Store(new(descriptor.Key,descriptor.TypeName,
            descriptor.Fields.Where(f=>f.Name!="animationHashSet").Append(hashes),
            descriptor.TypeNamespace,descriptor.AssemblyName,descriptor.MonoScriptAssemblyName));
    }

    static bool HasContent(RuntimeAnimatorController ac)=>ac is AnimatorController controller &&
        (controller.Origin!=null || controller.layers.Any(l=>
            l.avatarMask || l.stateMachine && (l.stateMachine.stateMachines.Length>0 || l.stateMachine.behaviours.Length>0 ||
                l.stateMachine.states.Any(s=>!s.state.sdkLayerPlaceholder || s.state.motion || s.state.behaviours.Length!=0 ||
                    s.state.transitions.Length!=0))));

    // NDMF must see a controller object even when the source was a GUID
    // without a library. Retain those raw layer records independently of
    // the temporary controllers committed by the animator extensions.
    readonly Dictionary<LayerType,V> externalLayers=new();
    void TrackExternalLayers(VRCAvatarDescriptor descriptor,V fields)
    {
        void Track(string field,Layer[] layers)
        {
            foreach(var (layer,raw) in layers.Zip(Items(Field(fields,field))))
            {
                if(layer.isDefault || !layer.animatorController || layer.animatorController.Origin!=null)continue;
                AnimationIndex.OpaqueController=true;
                if(descriptor.gameObject!=Root)continue;
                // ComponentValue points into a flat document. FlushSdkFields
                // can resize an earlier field before WritePlayback uses this layer.
                var copy=new Unilacrum.Yaml.Wire.Document();
                raw.CopyTo(copy);
                externalLayers.Add(layer.type,V.FromDocument(copy));
            }
        }
        Track("baseAnimationLayers",descriptor.baseAnimationLayers);
        Track("specialAnimationLayers",descriptor.specialAnimationLayers);
    }

    bool replacedExternalLayer;
    // Runs at MA's RemoveLayerPass, after platform filtering. An explicit
    // replacement consumes none of the old controller's states or parameters.
    internal void CheckLayerMerges()
    {
        if(externalLayers.Count==0)return;
        var groups=Root.GetComponentsInChildren<ModularAvatarMergeAnimator>(true).GroupBy(m=>m.layerType);
        foreach(var group in groups)
        {
            if(!externalLayers.TryGetValue(group.Key,out var raw))continue;
            if(!group.Any(m=>m.mergeAnimatorMode==MergeAnimatorMode.Replace))
                throw MissingController(group.Key,raw);
            externalLayers.Remove(group.Key);
            replacedExternalLayer=true;
        }
    }
    static InvalidDataException MissingController(LayerType type,V raw)=>new(
        $"Cannot combine {type} with unresolved controller {Field(raw["animatorController"],"guid")?.Scalar ?? Field(raw["animatorController"],"$snapshot")?.Scalar}. Supply its controller and .meta via --assets.");

    bool ExportDescriptorPlayback(VRCAvatarDescriptor descriptor)
    {
        var root=Root.Node;
        var fields=new List<(string,V)>();
        var layers=descriptor.baseAnimationLayers.Concat(descriptor.specialAnimationLayers).GroupBy(l=>l.type)
            .ToDictionary(g=>g.Key,g=>g.Last());
        bool Active(Layer l)=>!l.isDefault && HasContent(l.animatorController);
        bool Has(LayerType type)=>externalLayers.ContainsKey(type) || layers.TryGetValue(type,out var l) && Active(l);
        V Get(LayerType type)
        {
            layers.TryGetValue(type,out var layer);
            if(externalLayers.TryGetValue(type,out var raw))
            {
                if(Active(layer))
                    throw MissingController(type,raw);
                return raw;
            }
            return ScriptValue(Active(layer) ? layer : new Layer{type=type,isDefault=true,isEnabled=layer.isEnabled,mask=layer.mask});
        }
        bool custom=replacedExternalLayer || layers.Values.Any(Active);
        bool expressions=descriptor.expressionParameters?.parameters?.Length>0 || descriptor.expressionsMenu?.controls.Count>0 ||
            descriptor.expressionParameters?.Origin!=null || descriptor.expressionsMenu?.Origin!=null;
        if(!custom && !expressions)return false;
        if(custom)
        {
            LayerType[] types=root.HumanoidAvatar!=null || Has(LayerType.Gesture) || Has(LayerType.Additive)
                ? [LayerType.Base,LayerType.Additive,LayerType.Gesture,LayerType.Action,LayerType.FX]
                : [LayerType.Base,LayerType.Action,LayerType.FX];
            fields.Add(("customizeAnimationLayers",V.Text("1")));
            fields.Add(("baseAnimationLayers",V.Sequence(types.Select(Get).ToArray())));
            fields.Add(("specialAnimationLayers",V.Sequence(Get(LayerType.Sitting),Get(LayerType.TPose),Get(LayerType.IKPose))));
        }
        if(expressions)
        {
            fields.Add(("customExpressions",V.Text("1")));
            fields.Add(("expressionsMenu",ScriptValue(descriptor.expressionsMenu)));
            fields.Add(("expressionParameters",ScriptValue(descriptor.expressionParameters)));
        }
        UpdateDescriptor(descriptor,fields);
        return true;
    }

    void UpdateDescriptor(VRCAvatarDescriptor descriptor,List<(string Name,V Value)> fields)
    {
        if(descriptor.Source!=null)
        {
            foreach(var (name,value) in fields)descriptor.Source.SetField(name,RawLinks(value));
            return;
        }
        var data=ScriptData("AvatarDescriptor",nameof(VRCAvatarDescriptor),fields);
        if(Root.Node.Snapshots.TryGetValue(data.Key,out var old))
        {
            var updated=new ObjectSnapshot(old.Data).Fields.ToDictionary(f=>f.Name);
            foreach(var f in data.Fields)
                if(f.Name!="m_Enabled" || !updated.ContainsKey(f.Name)) updated[f.Name]=f;
            data=new(data.Key,data.TypeName,updated.Values,data.TypeNamespace,data.AssemblyName,old.MonoScriptAssemblyName);
        }
        Store(data);
    }

    static V RawLinks(V data)
    {
        if(Field(data,"$snapshot") is {} pointer)return V.Mapping(("$snapshot",V.Text(pointer.Scalar)));
        if(data.Kind==Unilacrum.Yaml.Wire.Node.KindOneofCase.Sequence)return V.Sequence(data.Items.Select(RawLinks).ToArray());
        if(data.Kind==Unilacrum.Yaml.Wire.Node.KindOneofCase.Mapping)return V.Mapping(data.Entries.Select(p=>(p.Key.Scalar,RawLinks(p.Value))).ToArray());
        return data;
    }

    internal void WritePlayback()
    {
        var descriptor=Root.GetComponent<VRCAvatarDescriptor>();
        bool updated=descriptor && ExportDescriptorPlayback(descriptor);
        var animator=Root.GetComponent<Animator>();
        string controller=animator && HasContent(animator.runtimeAnimatorController)?AssetKey(animator.runtimeAnimatorController):"";
        var previous=Root.Node.Snapshots.GetValueOrDefault("AvatarPlayback");
        // Only the avatar's own controller belongs in AvatarPlayback. Keep
        // other controllers and legacy clips relative to their own node.
        V LocalAsset(Object asset)=>V.Mapping(("$snapshot",V.Text(AssetKey(asset))));
        foreach(var owner in Root.GetComponentsInChildren<Animator>(true))
        {
            if(!HasContent(owner.runtimeAnimatorController))continue;
            if(owner.Source!=null)owner.Source.SetField("m_Controller",LocalAsset(owner.runtimeAnimatorController));
            else if(snapshots.TryGetValue(owner,out var child))
            {
                var pointer=child["m_Controller"];
                var replacement=F.Reference(pointer.Name,pointer.TypeName,AssetKey(owner.runtimeAnimatorController));
                var fields=child.Data.Fields;
                fields[fields.IndexOf(pointer.Data)]=replacement.Data;
            }
        }
        // A station controls its occupant. Keep this controller separate
        // from the avatar's playable layers and local Animator.
        foreach(var station in Root.GetComponentsInChildren<VRCStation>(true))
            if(station.Source!=null && HasContent(station.animatorController))
                station.Source.SetField("animatorController",LocalAsset(station.animatorController));
        foreach(var legacy in Root.GetComponentsInChildren<Animation>(true))
        {
            if(legacy.Source==null)continue;
            if(legacy.clip)legacy.Source.SetField("m_Animation",LocalAsset(legacy.clip));
            if(legacy.clips.Length>0)
            {
                var originals=Items(legacy.Source.Properties["m_Animations"]);
                legacy.Source.SetField("m_Animations",V.Sequence(legacy.clips.Zip(originals,
                    (clip,original)=>clip?LocalAsset(clip):original).ToArray()));
            }
        }
        if(!updated && controller=="" && previous==null && pendingAssets.Count==0 &&
            playbackAssets.Values.All(a=>a is AudioClip))
        {
            if(playbackInputs.Count!=0)PrunePlaybackInputs();
            return;
        }
        var localFields=previous?.Fields.Where(f=>f.Name!="controller")??[];
        Store(new("AvatarPlayback","PlayableLayers",localFields.Append(Link("controller","RuntimeAnimatorController",controller))));
        while(pendingAssets.TryDequeue(out var value))
        {
            var key=savedAssets[value];
            var asset=value switch
            {
                AnimatorController ac=>WriteController(ac,key),
                AnimationClip clip=>WriteClip(clip,key),
                AvatarMask mask=>WriteMask(mask,key),
                _=>WriteScript(value,key)
            };
            Store(asset);
        }
        PrunePlaybackInputs();
    }
}
