using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Unilacrum;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object=UnityEngine.Object;
using V=Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;

namespace MofuRun
{
    internal sealed partial class SceneBinding
    {
        readonly Dictionary<string,Object> playbackAssets=new(StringComparer.Ordinal);
        readonly Dictionary<string,Object> assetAliases=new(StringComparer.OrdinalIgnoreCase);

        T PlaybackAsset<T>(string key) where T:Object
        {
            if(string.IsNullOrEmpty(key))return null;
            if(playbackAssets.TryGetValue(key,out var found) && found is T result) return result;
            throw new InvalidDataException($"Unknown playback {typeof(T).Name} '{key}'");
        }

        // Older Unilacrum packages placed SDK playback fields next to the
        // local animator. Normalize them before resolving any asset references.
        void NormalizeLegacyPlayback()
        {
            var snapshots=Root.Node.Snapshots;
            if(!snapshots.TryGetValue("AvatarPlayback",out var playback))return;
            var settings=playback.Fields.Where(f=>f.Name is "customExpressions" or "expressionsMenu"
                or "expressionParameters" or "customizeAnimationLayers" or "baseAnimationLayers" or "specialAnimationLayers").ToArray();
            if(settings.Length==0)return;
            if(Root.GetComponent<VRCAvatarDescriptor>())
                throw new InvalidDataException("Conflicting raw descriptor and legacy playback settings");
            if(!snapshots.TryGetValue("AvatarDescriptor",out var descriptor))
                descriptor=ScriptData("AvatarDescriptor",nameof(VRCAvatarDescriptor),[]);
            var fields=descriptor.Fields.ToDictionary(f=>f.Name);
            foreach(var field in settings)
                if(!fields.TryAdd(field.Name,field))throw new InvalidDataException($"Duplicate descriptor field {field.Name}");
            Store(new(descriptor.Key,descriptor.TypeName,fields.Values,descriptor.TypeNamespace,descriptor.AssemblyName,descriptor.MonoScriptAssemblyName));
            Store(new(playback.Key,playback.TypeName,playback.Fields.Except(settings)));
        }

        void ReadPlayback()
        {
            if(Root.Node.Snapshots.TryGetValue("Animator.settings",out var settings))
            {
                var animator=Root.GetComponent<Animator>() ?? Root.AddComponent<Animator>();
                animator.enabled=settings.Fields.FlagOf("m_Enabled",true);
            }
            // Create all objects before binding fields. Menus may point back to a parent.
            foreach(var source in Root.Node.Snapshots.Values)
            {
                if(ProxyIdentity(source) is {} proxy)
                {
                    playbackAssets.Add(source.Key,proxy);
                    assetAliases.TryAdd(source.Key["AvatarClip.".Length..],proxy);
                    continue;
                }
                Object asset=source.TypeName switch
                {
                    "AnimatorController"=>new AnimatorController(),
                    "AvatarMask"=>new AvatarMask(),
                    "AnimationClip"=>new AnimationClip(),
                    "AudioClip" when source.Key.StartsWith("AvatarAudio.",StringComparison.Ordinal)=>ReadAudio(source),
                    "VRCExpressionParameters"=>new VRCExpressionParameters(),
                    "VRCExpressionsMenu"=>new VRCExpressionsMenu(),
                    "VRCAvatarParameterDriver"=>new VRCAvatarParameterDriver(),
                    "VRCAnimatorLayerControl"=>new VRCAnimatorLayerControl(),
                    "VRCPlayableLayerControl"=>new VRCPlayableLayerControl(),
                    "VRCAnimatorTrackingControl"=>new VRCAnimatorTrackingControl(),
                    "VRCAnimatorLocomotionControl"=>new VRCAnimatorLocomotionControl(),
                    "VRCAnimatorTemporaryPoseSpace"=>new VRCAnimatorTemporaryPoseSpace(),
                    "VRCAnimatorPlayAudio"=>new VRCAnimatorPlayAudio(),
                    "ModularAvatarMMDLayerControl"=>new nadena.dev.modular_avatar.core.ModularAvatarMMDLayerControl(),
                    _=>null
                };
                if(!asset && extraBehaviours.Values.FirstOrDefault(t=>source.TypeName==t.Name &&
                    source.TypeNamespace==t.Namespace && source.AssemblyName==t.Assembly.GetName().Name) is {} type)
                    asset=(StateMachineBehaviour)Activator.CreateInstance(type);
                if(!asset)continue;
                asset.Imported=true;
                asset.Origin=source;
                asset.name=source.Fields.TextOf("name",source.Fields.TextOf("m_Name"));
                playbackAssets.Add(source.Key,asset);
                // Optional identity for GUID/fileID references in raw MonoBehaviours.
                var guid=source.Fields.TextOf("guid");
                if(guid.Length!=0)
                {
                    var file=source.Fields.Find("fileID");
                    assetAliases.Add(file==null ? guid : guid+":"+Convert.ToString(file.Value,Invariant),asset);
                }
                var dot=source.Key.IndexOf('.');
                if(dot>=0 && source.Key.Length-dot>=33)
                {
                    string alias=source.Key[(dot+1)..];
                    assetAliases.TryAdd(alias,asset);
                    // Make the imported mask available to NDMF by its Unity
                    // path as well as to raw descriptors by GUID and file ID.
                    if(asset is AvatarMask && alias.Length>32 && alias[32]==':' &&
                        resourceFiles.TryGetValue(alias[..32],out var maskPath) &&
                        maskPath.EndsWith(".mask",StringComparison.OrdinalIgnoreCase))
                        RegisterAssetPath(alias[..32],LogicalAssetPath(maskPath),asset);
                }
            }
            foreach(var asset in playbackAssets.Values)
            {
                if(asset is AnimationClip sample && proxyMotions.ContainsValue(sample))continue;
                var f=asset.Origin.Fields;
                switch(asset)
                {
                    case AudioClip: break;
                    case AnimationClip clip:
                        ReadClip(clip,f);
                        RegisterSdkClip(clip);
                        break;
                    case AvatarMask mask:
                        mask.body=f.Rows("body").Select(x=>x.GetValue<bool>()).ToArray();
                        if(mask.body.Length!=13)throw new InvalidDataException("Expected 13 avatar mask body parts");
                        mask.m_Elements=f.Rows("transforms").Select(r=>new AvatarMask.Element
                            {m_Path=r.Children.TextOf("path"),m_Weight=r.Children.FlagOf("active")?1:0}).ToArray();
                        break;
                    case AnimatorController controller: ReadController(controller,f);break;
                    default: Populate(asset,V.Mapping(f.Select(v=>(v.Name,SnapshotValue(v))).ToArray()));break;
                }
            }
            if(assetAliases.TryGetValue(DefaultExpressionParameters+":11400000",out var defaults) &&
                defaults is VRCExpressionParameters && resourceFiles.TryGetValue(DefaultExpressionParameters,out var path))
                RegisterAssetPath(DefaultExpressionParameters,path,defaults);
            foreach(var source in Root.Node.Snapshots.Values.Where(s=>s.TypeName=="BlendTree"))
            {
                var tree=ReadMotion(source.Fields.Rows("motions")) as BlendTree ?? throw new InvalidDataException("Expected a blend tree");
                tree.Imported=true;
                tree.Origin=source;
                playbackAssets.Add(source.Key,tree);
                if(source.Key.StartsWith("BlendTree.",StringComparison.Ordinal))assetAliases.TryAdd(source.Key[10..],tree);
            }
            if(Root.Node.Snapshots.TryGetValue("AvatarPlayback",out var playback))
            {
                var controller=PlaybackAsset<AnimatorController>(playback.Fields.TextOf("controller"));
                if(controller) (Root.GetComponent<Animator>() ?? Root.AddComponent<Animator>()).runtimeAnimatorController=controller;
            }
        }

        static Type AnimationType(IReadOnlyList<F> fields)
        {
            return fields.IntOf("class") switch
            {
                1=>typeof(GameObject), 4=>typeof(Transform), 23=>typeof(MeshRenderer),25=>typeof(Renderer),
                95=>typeof(Animator), 137=>typeof(SkinnedMeshRenderer), 82=>typeof(AudioSource),
                114=>AnimationScript(fields.TextOf("script")),
                var id when BuiltinComponents.NativeComponents.TryGetValue(id,out var builtin)=>builtin,
                var id when BuiltinComponents.NativeConstraints.TryGetValue(id,out var type)=>type,
                var type=>throw new NotSupportedException($"Unsupported animation class {type}")
            };
        }

        // These upstream passes consume curves on build-only components,
        // replacing them with blend shape weights and animator parameters.
        static Type AnimationScript(string name)
        {
            if(name==typeof(net.nekobako.BlendShapeModifier.Runtime.BlendShapeModifier).FullName)
                return typeof(net.nekobako.BlendShapeModifier.Runtime.BlendShapeModifier);
            if(name==typeof(net.nekobako.BlinkSuppressor.Runtime.BlinkSuppressor).FullName)
                return typeof(net.nekobako.BlinkSuppressor.Runtime.BlinkSuppressor);
            return BuiltinComponents.SdkType(name) ?? throw new NotSupportedException("Unsupported animation script "+name);
        }

        void ReadClip(AnimationClip clip,IReadOnlyList<F> data)
        {
            clip.legacy=data.FlagOf("legacy");
            clip.frameRate=data.FloatOf("rate",60);
            if(clip.frameRate<=0 || !float.IsFinite(clip.frameRate))throw new InvalidDataException("Invalid clip frame rate");
            clip.wrapMode=(WrapMode)data.IntOf("wrap");
            clip.m_UseHighQualityCurve=data.FlagOf("m_UseHighQualityCurve",true);
            clip.settings.loopTime=data.FlagOf("loop");
            clip.settings.additiveReferencePoseClip=PlaybackAsset<AnimationClip>(data.TextOf("additiveReferencePoseClip"));
            clip.settings.additiveReferencePoseTime=data.FloatOf("additiveReferencePoseTime");
            clip.settings.hasAdditiveReferencePose=data.FlagOf("hasAdditiveReferencePose");
            clip.events=data.Rows("events").Select(item=>new AnimationEvent
            {
                time=item.Children.FloatOf("time"),functionName=item.Children.TextOf("functionName"),
                stringParameter=item.Children.TextOf("stringParameter"),floatParameter=item.Children.FloatOf("floatParameter"),
                intParameter=item.Children.IntOf("intParameter"),messageOptions=item.Children.IntOf("messageOptions")
            }).ToArray();
            var bounds=data.Rows("bounds").Select(f=>f.GetValue<float>()).ToArray();
            if(bounds.Length==6)clip.localBounds=new(new(bounds[0],bounds[1],bounds[2]),new Vector3(bounds[3],bounds[4],bounds[5])*2);
            foreach(var row in data.Rows("curves"))
            {
                var path=row.Children.TextOf("path");
                var property=row.Children.TextOf("property");
                var key=EditorCurveBinding.FloatCurve(path,AnimationType(row["target"].Children),property);
                if(property.StartsWith("managedReferences[",StringComparison.Ordinal))key.isSerializeReferenceCurve=true;
                if(row.Children.Find(Unilacrum.Prefabs.AvatarPlayback.WeightedKeys) is {} weighted)
                {
                    var original=Unilacrum.Prefabs.AvatarPlayback.UnpackWeightedKeys(weighted).Select(k=>
                        new Keyframe((float)k.Time,k.Value,k.InSlope,k.OutSlope,k.InWeight,k.OutWeight)
                        {
                            tangentMode=k.TangentMode,weightedMode=(WeightedMode)k.Weights
                        });
                    clip.curves.Add(key,new AnimationCurve(original.ToArray()){Track=row});
                    continue;
                }
                var bytes=row["keys"].GetValue<ReadOnlyMemory<byte>>();
                if(bytes.Length==0 || bytes.Length%16!=0) throw new InvalidDataException($"Invalid {path}.{property} keys");
                using var reader=new BinaryReader(new MemoryStream(bytes.ToArray()));
                var keys=new Keyframe[bytes.Length/16];
                for(int i=0;i<keys.Length;i++)
                {
                    var k=keys[i]=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    if(!float.IsFinite(k.time) || i>0 && k.time<keys[i-1].time)
                        throw new InvalidDataException($"Invalid key time for {path}.{property}");
                }
                clip.curves.Add(key,new AnimationCurve(keys){Track=row});
            }
            foreach(var row in data.Rows("materialCurves"))
            {
                var key=EditorCurveBinding.PPtrCurve(row.Children.TextOf("path"),AnimationType(row["target"].Children),row.Children.TextOf("property"));
                clip.objectCurves.Add(key,row.Children.Rows("frames").Select(frame=>
                {
                    string id=frame.Children.TextOf("material");
                    return new ObjectReferenceKeyframe{time=frame.Children.FloatOf("time"),value=id.Length==0?null:Materials[id]};
                }).ToArray());
            }
        }
    }
}
