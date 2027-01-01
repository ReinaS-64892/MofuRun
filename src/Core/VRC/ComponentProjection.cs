using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Unilacrum;
using Unilacrum.AssetBundle;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;
using PlayerField=Unilacrum.AssetBundle.TypeTree.PlayerField;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;
using static MofuRun.PlaybackFields;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Project fields to the precise component order, reference types and
    // element types expected by the Unilacrum writer, including empty lists.
    ObjectSnapshot ProjectComponent(Behaviour component,string key)
    {
        var layout=ComponentLayout.ManagedLayout(component.GetType().Name);
        var data=V.Mapping(ScriptMembers(component).ToArray());
        return ProjectLayout(key,layout,data,component.enabled,ptr=>Field(ptr,"$snapshot")?.Scalar??"");
    }

    ObjectSnapshot ProjectLayout(string key,ComponentLayout layout,V data,bool enabled,Func<V,string> resolve,bool fill=false,Renderer renderer=null,string avatarId=null)
    {
        var type=layout.Identity.Name;
        IEnumerable<F> Members(IEnumerable<PlayerField> specs,V mapping,string owner)
        {
            Dictionary<string,V> fields=null;
            if(mapping?.Kind==Kind.Mapping && specs.TryGetNonEnumeratedCount(out var count) && count>=8)
            {
                fields=new(StringComparer.Ordinal);
                foreach(var (k,v) in mapping.Entries)
                    if(k.Kind==Kind.Scalar && !fields.TryAdd(k.Scalar,v))fields[k.Scalar]=null;
            }
            foreach(var spec in specs)
            {
                V value;
                if(fields==null)value=Field(mapping,spec.Name);
                else if(fields.TryGetValue(spec.Name,out value) && value==null)
                    throw new InvalidOperationException("Duplicate field.");
                yield return Project(spec,value,owner);
            }
        }

        F Project(PlayerField spec,V value,string owner)
        {
            var name=spec.Name;
            var source=spec.Source;
            if(value==null && name=="m_Active" && BuiltinComponents.NativeConstraints.ContainsKey(layout.ClassId))
                value=Field(data,"m_IsContraintActive")??Field(data,"m_IsConstraintActive");
            if(value==null && type is "ParticleSystem" or "ParticleSystemRenderer")
                value=ParticleDefault(data,owner,name);
            if(value==null && owner=="Rigidbody" && name=="m_InertiaTensor")
                value=Position(Vector3.one);
            if(value==null && owner=="Camera")
                value=CameraDefault(name);
            if(value==null && owner=="RenderTexture")
                value=RenderTargetDefault(data,name);
            if(value==null && owner is "VRCContactReceiver" or "VRCContactSender")
                value=name switch
                {
                    "contentTypes"=>V.Text("-1"),
                    "size"=>Position(Vector3.one),
                    "radius"=>V.Text("0.5"),
                    "height"=>V.Text("2"),
                    "allowSelf" or "allowOthers"=>V.Text("1"),
                    "minVelocity"=>V.Text("0.05"),
                    _=>null
                };
            if(value==null && name is "cachedExecutionGroupIndex" or "latestValidExecutionGroupIndex" &&
                type.StartsWith("VRC",StringComparison.Ordinal) && type.EndsWith("Constraint",StringComparison.Ordinal))
                value=V.Text("-1");
            if(value==null && owner==nameof(VRCRaycast))
                value=name switch
                {
                    "raycastDirection"=>Position(Vector3.forward),
                    "alignmentAxis"=>Position(Vector3.up),
                    "distance"=>V.Text("10"),
                    _=>null
                };
            // Imported pre-Unity 6 components can have only the AudioClip
            // slot. Player AudioSource uses the AudioResource slot instead.
            if(owner=="AudioSource" && name=="m_audioClip")return F.Reference(name,source,"");
            if(owner=="AudioSource" && name=="m_Resource")
            {
                string id=value==null?"":resolve(value);
                if(id.Length==0 && Field(data,"m_audioClip") is {} legacy)id=resolve(legacy);
                return F.Reference(name,source,id);
            }
            if(renderer && name=="m_Enabled")return B(name,renderer.enabled);
            if(renderer && name=="m_Materials")
                return F.Group(name,source,renderer.sharedMaterials.Select(m=>
                    F.Reference("data",spec.Element.Source,m?ExportMaterial(m):"")),spec.Element.Source);
            if(renderer && value==null && owner==type && ComponentLayout.RendererFields().Any(f=>f.Name==name))
                return RendererField(spec,renderer,null);
            if(type=="Cloth" && spec.Element?.Source=="uint" && value?.Kind==Kind.Scalar)
            {
                var bytes=Convert.FromHexString(value.Scalar);
                if(bytes.Length%4!=0)throw new InvalidDataException($"Invalid Cloth.{name} index data");
                return F.Group(name,source,Enumerable.Range(0,bytes.Length/4).Select(i=>
                    F.Scalar("data","uint",System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i*4)))),"uint");
            }
            if(spec.Element?.Source=="byte" && value?.Kind==Kind.Scalar)
                return F.Group(name,source,Convert.FromHexString(value.Scalar)
                    .Select(b=>F.Scalar("data","byte",(uint)b)),"byte");
            if(spec.Element is {} element)
                return F.Group(name,source,Items(value).Select(item=>Project(element,item,source)),element.Source);
            if(source=="PPtr<Avatar>" && avatarId!=null)return F.Reference(name,source,avatarId);
            if(source=="PPtr<Mesh>" && Field(value,"fileID")!=null &&
                ProjectDefaultMesh(new ResourceReference(value)) is {} mesh)
                return F.Reference(name,source,mesh);
            // A generic trigger pointer has no concrete type at write time. Only
            // Transform may use a node ID here. Colliders use component keys.
            if(source=="PPtr<Component>" && Field(value,"fileID")!=null &&
                new ResourceReference(value) is {IsLocal:true,IsNull:false} trigger &&
                Local.GetValueOrDefault(trigger.FileId) is GameObject or Renderer or MeshFilter)
                throw new InvalidDataException("Expected a particle trigger collider or Transform.");
            if(source.StartsWith("PPtr<",StringComparison.Ordinal))
                return F.Reference(name,source,value==null?"":resolve(value));
            if(source=="LayerMask")
            {
                string bits=(Field(value,"m_Bits")??value)?.Scalar??"0";
                return F.Scalar(name,source,unchecked((int)long.Parse(bits,Invariant)));
            }
            if(spec.Members.Length>0)
                return F.Group(name,source,Members(spec.Members,value,spec.Type));
            // Player-only light baking data and rendering flags are absent
            // from older editor files. Keep authored fields strict.
            if(value==null && type=="Light")
                value=name switch
                {
                    "probeOcclusionLightIndex" or "occlusionMaskChannel"=>V.Text("-1"),
                    "lightmapBakeType"=>Field(data,"m_Lightmapping"),
                    "mixedLightingMode" or "isBaked" or "m_ForceVisible" or "m_LightUnit" or "m_EnableSpotReflector"=>V.Text("0"),
                    "m_LuxAtDistance" or "m_UseViewFrustumForShadowCasterCull"=>V.Text("1"),
                    _=>null
                };
            if(value==null && !fill)throw new InvalidDataException($"Missing {type}.{name} ({source})");
            string text=value?.Scalar ?? (owner,name) switch
            {
                ("Quaternionf","w") or ("Rigidbody","m_Mass" or "m_UseGravity" or "m_ImplicitCom" or "m_ImplicitTensor")=>"1",
                ("SphereCollider" or "CapsuleCollider","m_Radius")=>"0.5",
                ("CapsuleCollider","m_Height" or "m_Direction")=>"1",
                ("Rigidbody","m_AngularDrag")=>"0.05",
                ("AudioSource","m_PlayOnAwake" or "m_Volume" or "m_Pitch" or "DopplerLevel" or "MinDistance")=>"1",
                ("AudioSource","Priority")=>"128",
                ("AudioSource","MaxDistance")=>"500",
                ("AnimationCurve","m_PreInfinity" or "m_PostInfinity")=>"2",
                ("AnimationCurve","m_RotationOrder")=>"4",
                ("SkinnedMeshRenderer","m_SkinnedMotionVectors")=>"1",
                ("Animator","m_HasTransformHierarchy" or "m_AllowConstantClipSamplingOptimization")=>"1",
                (_,"m_Enabled")=>enabled?"1":"0",
                _=>source=="string"?"":"0"
            };
            return source switch
            {
                "bool"=>B(name,ReadBoolText(text)), "string"=>S(name,text),
                "float"=>N(name,text switch { ".inf" or "+.inf"=>float.PositiveInfinity, "-.inf"=>float.NegativeInfinity, _=>float.Parse(text,Invariant) }),
                "int" or "sbyte" or "short" or "Enum"=>F.Scalar(name,source,int.Parse(text,Invariant)),
                "uint" or "ushort" or "unsigned int" or "byte" or "UInt8" or "UInt16"=>F.Scalar(name,source,uint.Parse(text,Invariant)),
                _=>throw new NotSupportedException($"Unsupported {type}.{name} ({source})")
            };
        }
        var fields=Members(layout.Fields,data,type);
        if(layout.Managed)fields=fields.Prepend(B("m_Enabled",enabled));
        return new(key,type,fields,layout.Identity.Namespace,layout.Identity.Assembly);
    }

    void StoreGeneratedComponent(Component component,ObjectSnapshot data)
    {
        component.gameObject.Node.AddSnapshot(data);
        snapshotTargets.Add(data.Key,component);
        snapshots.Add(component,data);
    }

    // AvatarScriptBuilder uses fileID for the null test. Snapshot references
    // carry a key instead. Supply the presence bit only in the temporary copy.
    static V Pointers(V value)
    {
        if(Field(value,"$snapshot") is {} key)
            return V.Mapping(("fileID",V.Text(key.Scalar.Length==0?"0":"1")),("$snapshot",key));
        if(value.Kind==Kind.Mapping)return V.Mapping(value.Entries.Select(p=>(p.Key.Scalar,Pointers(p.Value))).ToArray());
        if(value.Kind==Kind.Sequence)return V.Sequence(value.Items.Select(Pointers).ToArray());
        return value;
    }

    // This optional projection runs last. Raw input can carry SDK fields
    // outside the current player's schema, so the default output retains it.
    internal void ProjectComponents(bool allowPreview=false)
    {
        RequireMenuIcons();
        ProjectRenderers();
        var raw=Scene.Nodes.SelectMany(node=>node.Components.Select(source=>(node,source))).ToList();
        if(allowPreview)
        {
            // Keep dependencies visible to NDMF. The preview writer has no
            // player layout for opaque scripts or the SDK impostor setup.
            int omitted=raw.RemoveAll(pair=>
            {
                if(pair.source.ClassId!=114)return false;
                var component=Local[pair.source.FileId];
                if(component is VRCImpostorEnvironment or VRCImpostorSettings)
                    WarnMissing($"Avatar preview omitted {component.GetType().Name} ({pair.source.FileId}). Impostor setup is unsupported.");
                else if(component is not StoredComponent)return false;
                pair.node.Remove(pair.source);
                return true;
            });
            if(omitted!=0)Console.Error.WriteLine($"Avatar preview omitted {omitted} unsupported MonoBehaviour(s).");
        }
        var keys=new Dictionary<long,string>();
        SceneComponent pipeline=null,rootAnimator=null;
        foreach(var (node,source) in raw)
        {
            var component=Local[source.FileId];
            string key=component switch
            {
                Animator when node==Root.Node=>"Animator.settings", VRCAvatarDescriptor=>"AvatarDescriptor",
                VRC.Core.PipelineManager=>"PipelineManager", _=>NextComponentKey()
            };
            if(node!=Root.Node && !key.StartsWith("AvatarComponent.",StringComparison.Ordinal))
                throw new NotSupportedException($"{key} requires the avatar root ({node.Name})");
            if(key=="Animator.settings")
            {
                if(rootAnimator!=null && !tolerateMissing)
                    throw new InvalidDataException("Duplicate Animator.settings on avatar root");
                rootAnimator??=source;
            }
            if(node.Snapshots.ContainsKey(key))throw new InvalidDataException($"Duplicate {key} on {node.Name}");
            keys.Add(source.FileId,key);
        }

        string Resolve(V value)=>ResolvePointer(value,false);
        string ResolvePointer(V value,bool layerController)
        {
            if(Field(value,"$snapshot") is {} snapshot)return snapshot.Scalar;
            var link=new ResourceReference(value);
            if(link.IsNull)return "";
            if(!link.IsLocal)
            {
                if(assetAliases.TryGetValue(link.Guid+":"+link.FileId,out var asset) && asset.Origin!=null &&
                    Root.Node.Snapshots.ContainsKey(asset.Origin.Key))return asset.Origin.Key;
                if(resourceFiles.TryGetValue(link.Guid,out var path) &&
                    path.EndsWith(".rendertexture",StringComparison.OrdinalIgnoreCase))
                    return ProjectRenderTarget(path,link);
                // Unity retains the custom layer but serializes its missing controller as null.
                // Keep the raw link through NDMF and only clear it for player output.
                if(layerController && link is {FileId:9100000,Type:2} && MissingProjectAsset(link.Guid))
                {
                    WarnMissing($"Missing playable layer AnimatorController {link.Guid}:{link.FileId}. Using a null reference.");
                    return "";
                }
                if(MissingOptionalAsset(link,"player asset"))return "";
                throw new NotSupportedException($"Unresolved player asset {link.Guid}:{link.FileId}");
            }
            if(keys.TryGetValue(link.FileId,out var key))return key;
            if(tolerateMissing && !Local.ContainsKey(link.FileId))
            {
                WarnMissing($"Missing player object {link.FileId}. Using a null reference for Local Test.");
                return "";
            }
            return Local.GetValueOrDefault(link.FileId) switch
            {
                GameObject go=>go.Node.Id,
                Component c when snapshots.TryGetValue(c,out var data)=>data.Key,
                Transform or Renderer or MeshFilter=>((Component)Local[link.FileId]).gameObject.Node.Id,
                _=>throw new InvalidDataException("Unresolved player reference "+link.FileId)
            };
        }

        bool KnownSprite(V entry)
        {
            if(Field(entry,"sprite") is not {} pointer || Field(pointer,"fileID")==null)return false;
            var sprite=new ResourceReference(pointer);
            return sprite.IsNull || (!sprite.IsLocal && sprite.FileId==21300000 &&
                resourceFiles.TryGetValue(sprite.Guid,out var file) && ImagePath(file) && File.Exists(file));
        }
        int unusedSprites=0;
        foreach(var (node,source) in raw)
        {
            var component=(Component)Local[source.FileId];
            var fields=source.Properties;
            string key=keys[source.FileId];
            try
            {
                // Renderer-based shapes read the renderer slot. A stale standalone
                // mesh pointer can survive changing the shape in the editor.
                if(allowPreview && source.ClassId==198 && Field(fields,"ShapeModule") is {} shape &&
                    (ParticleSystemShapeType)(int)Number(shape,"type") is ParticleSystemShapeType.MeshRenderer or ParticleSystemShapeType.SkinnedMeshRenderer &&
                    Field(shape,"m_Mesh") is {} ptr && Field(ptr,"fileID")!=null &&
                    new ResourceReference(ptr) is { IsNull:false, IsLocal:false } stale && MissingProjectAsset(stale.Guid))
                {
                    source.SetField("ShapeModule",V.Mapping(shape.Entries.Select(pair=>
                        (pair.Key.Scalar,pair.Key.Scalar=="m_Mesh"?V.Reference(0):pair.Value)).ToArray()));
                    fields=source.Properties;
                    Console.Error.WriteLine("Avatar preview cleared an unused missing mesh on a renderer-based particle shape.");
                }
                // A disabled grid module never reads the sprite list. In
                // strict projection still reject missing or unknown assets.
                if(source.ClassId==198 && Field(fields,"UVModule") is {} uv &&
                    !Flag(uv,"enabled",true) && Field(uv,"mode")?.Scalar=="0" && Field(uv,"sprites") is {} sprites &&
                    (allowPreview || Items(sprites).All(KnownSprite)))
                {
                    int unused=Items(sprites).Count(item=>Field(item,"sprite") is {} ptr &&
                        Field(ptr,"fileID")!=null && !new ResourceReference(ptr).IsNull);
                    if(unused>0)
                    {
                        unusedSprites+=unused;
                        source.SetField("UVModule",V.Mapping(uv.Entries.Select(pair=>
                            (pair.Key.Scalar,pair.Key.Scalar=="sprites"?V.Sequence():pair.Value)).ToArray()));
                        fields=source.Properties;
                    }
                }
                ObjectSnapshot data;
                if(component is VRC.Core.PipelineManager)
                {
                    // The player has one pipeline slot. Some older prefabs
                    // contain two completely identical editor components.
                    if(pipeline!=null)
                    {
                        if(!source.ToDocument().Nodes.Equals(pipeline.ToDocument().Nodes))
                            throw new InvalidDataException("Conflicting PipelineManager settings on the avatar root");
                        Console.Error.WriteLine("Collapsed identical PipelineManager components for --project-components.");
                        node.Remove(source);
                        continue;
                    }
                    pipeline=source;
                }
                if(component is Animator)
                {
                    if(node==Root.Node && source.FileId!=rootAnimator.FileId)
                    {
                        // WritePlayback uses GetComponent<Animator>() for the root
                        // controller. Keep that same choice in Local Test.
                        bool ignoredController=false;
                        foreach(string name in new[]{"m_Avatar","m_Controller"})
                        {
                            if(Field(fields,name) is not {} value ||
                                Field(value,"fileID")!=null && new ResourceReference(value).IsNull)continue;
                            var first=Field(rootAnimator.Properties,name);
                            if(first==null || !value.Entries.Select(p=>(p.Key.Scalar,p.Value.Scalar))
                                .SequenceEqual(first.Entries.Select(p=>(p.Key.Scalar,p.Value.Scalar))))
                            {
                                if(!allowPreview || name!="m_Controller")
                                    throw new InvalidDataException("Conflicting duplicate Animator.settings: "+name);
                                ignoredController=true;
                            }
                        }
                        WarnMissing(ignoredController
                            ?"Duplicate root Animator with a different controller. Ignoring the extra controller and keeping the first Animator for Local Test."
                            :"Duplicate root Animator. Keeping the first Animator settings for Local Test.");
                        node.Remove(source);
                        continue;
                    }
                    if(Field(fields,"m_Avatar") is {} rig && new ResourceReference(rig) is { IsNull:false } avatarLink &&
                        node.HumanoidAvatar==null && node.GenericAvatar==null)
                    {
                        string rigSource=avatarLink.IsLocal?"local reference":
                            resourceFiles.TryGetValue(avatarLink.Guid,out var path)?Path.GetExtension(path):
                            MissingProjectAsset(avatarLink.Guid)?"missing project asset":"outside the asset index";
                        throw new InvalidDataException("Animator requires an embedded avatar rig " +
                            $"({(node==Root.Node?"root":"child")}, {rigSource}, {avatarLink.Guid}:{avatarLink.FileId}).");
                    }
                    if(Field(fields,"m_Controller") is {} controller && Field(controller,"$snapshot")==null &&
                        new ResourceReference(controller) is { IsNull:false } link)
                    {
                        // Keep opaque controllers through optimization. Only a verified
                        // missing project asset can become null at the preview boundary.
                        if(!allowPreview || link.IsLocal || !MissingProjectAsset(link.Guid))
                            throw new InvalidDataException($"Animator requires an embedded controller ({link.Guid}:{link.FileId})");
                        Console.Error.WriteLine($"Avatar preview resolved missing Animator controller {link.Guid}:{link.FileId} to null.");
                        source.SetField("m_Controller",V.Reference(0));
                        fields=source.Properties;
                    }
                    if(node==Root.Node)data=AnimatorSettings(fields);
                    else
                    {
                        bool hasRig=node.HumanoidAvatar!=null || node.GenericAvatar!=null;
                        if(!hasRig && node.CopiedHumanDescription!=null)
                            throw new NotSupportedException("Child Animator requires its referenced Avatar asset.");
                        data=ProjectLayout(key,ComponentLayout.Native(95),fields,Flag(fields,"m_Enabled",true),Resolve,true,
                            avatarId:hasRig?node.Id:null);
                    }
                }
                else if(component is VRC.Core.PipelineManager)
                {
                    var values=ComponentLayout.PipelineFields().Where(f=>Field(fields,f.Name)!=null).Select(f=>
                    {
                        var v=fields[f.Name];
                        return f.Source switch
                        {
                            "string"=>S(f.Name,v.Scalar), "bool"=>B(f.Name,ReadBool(v)),
                            _=>F.Scalar(f.Name,f.Source,int.Parse(v.Scalar,Invariant))
                        };
                    });
                    data=new(key,"PipelineManager",values,"VRC.Core","VRCCore-Editor.dll");
                }
                else if(component is VRCAvatarDescriptor or VRCPhysBone or VRCPhysBoneCollider or VRCStation)
                    data=AvatarScriptBuilder.Build(key,component.GetType().Name,Pointers(fields),
                        (type,ptr)=>ResolvePointer(ptr,component is VRCAvatarDescriptor && type=="PPtr<$RuntimeAnimatorController>"));
                else
                {
                    var layout=source.ClassId==114 ? ComponentLayout.ManagedLayout(component.GetType().Name) :
                        ComponentLayout.Native(source.ClassId) ?? throw new NotSupportedException("Unknown player class "+source.ClassId);
                    data=ProjectLayout(key,layout,fields,Flag(fields,"m_Enabled",true),Resolve,
                        layout.Managed || source.ClassId is 23 or 54 or 65 or 82 or 135 or 136 or 137,component as Renderer);
                }
                node.AddSnapshot(data);
                node.Remove(source);
            }
            catch(Exception ex)
            {
                throw new InvalidDataException($"Projecting {node.Name} / {component.GetType().Name} ({source.FileId}): {ex.Message}",ex);
            }
        }
        if(unusedSprites>0)Console.Error.WriteLine($"Player projection skipped {unusedSprites} unused sprite reference(s) in disabled grid modules.");
    }

    static ObjectSnapshot AnimatorSettings(V fields)
    {
        var values=new List<F>{I("m_CullingMode",(int)Number(fields,"m_CullingMode")),I("m_UpdateMode",(int)Number(fields,"m_UpdateMode"))};
        foreach(var name in new[]{"m_Enabled","m_ApplyRootMotion","m_LinearVelocityBlending","m_StabilizeFeet","m_AnimatePhysics",
            "m_HasTransformHierarchy","m_AllowConstantClipSamplingOptimization","m_KeepAnimatorStateOnDisable","m_WriteDefaultValuesOnDisable"})
            values.Add(B(name,Flag(fields,name,name is "m_Enabled" or "m_HasTransformHierarchy" or "m_AllowConstantClipSamplingOptimization")));
        return new("Animator.settings","Animator",values);
    }
}
