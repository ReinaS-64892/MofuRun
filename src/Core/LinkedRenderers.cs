using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unilacrum;
using UnityEngine;
using V=Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    const string BuiltinResources="0000000000000000e000000000000000";
    const string BuiltinExtra="0000000000000000f000000000000000";
    readonly Dictionary<string,V> linkedMaterials=new();

    Material RendererMaterial(V pointer)=>LinkedMaterial(pointer,rendererSlot:true);

    Material LinkedMaterial(V pointer,bool rendererSlot=false)
    {
        if(Field(pointer,"$snapshot")!=null)return (Material)Read(typeof(Material),pointer);
        var link=new ResourceReference(pointer);
        if(link.IsNull)return null;
        if(link.IsLocal)throw new InvalidDataException("Unresolved local material "+link.FileId);
        var id=link.Guid+"-"+link.FileId;
        Material result;
        if(link is { Guid:BuiltinExtra, FileId:10303 })
        {
            id="builtin-material-10303";
            if(!Materials.TryGetValue(id,out result))
            {
                inputMaterials.Add(id);
                result=BindMaterial(Scene.AddStandardMaterial(id,System.Numerics.Vector3.One,.5f));
            }
        }
        else if(HasMaterialFile(link) || externalMaterials.ContainsKey((link.Guid,link.FileId)) ||
            Materials.ContainsKey(id) || Materials.ContainsKey(link.Guid) || Materials.ContainsKey(link.Guid+":"+link.FileId) ||
            ModelMaterial(link)!=null)
            result=(Material)ResolveRenderingAsset(typeof(Material),link);
        else
        {
            // Unity preserves the slot but clears the reference, including prefab overrides.
            // Keep unsupported assets with metadata and unresolved non-renderer selectors intact.
            if(rendererSlot && MissingOptionalAsset(link,"renderer material"))return null;
            // An unresolved shader or embedded FBX material remains opaque to AAO.
            inputMaterials.Add(id);
            result=BindMaterial(Scene.AddExternalMaterial(id,link.Guid,link.FileId,link.Type??2));
        }
        linkedMaterials.TryAdd(result.Id,pointer);
        return result;
    }

    void TrackRawRenderer(Renderer renderer,V fields)
    {
        if(renderer is SkinnedMeshRenderer skin && renderer.gameObject.Node.MeshId.Length==0)
            TrackRawSkin(skin);
        var source=renderer.Source;
        bool enabled=renderer.enabled;
        var anchor=renderer.probeAnchor;
        var volume=renderer.lightProbeProxyVolumeOverride;
        var links=Field(fields,"m_Materials");
        bool linked=links!=null && (renderer is not (MeshRenderer or SkinnedMeshRenderer) || renderer.gameObject.Node.MeshId.Length==0);
        if(linked)renderer.sharedMaterials=Items(links).Select(RendererMaterial).ToArray();
        var ids=renderer.sharedMaterials.Select(m=>m?.Id).ToArray();
        bool cleared=linked && Items(links).Where((ptr,i)=>ids[i]==null && Field(ptr,"$snapshot")==null &&
            !new ResourceReference(ptr).IsNull).Any();
        saveSdkChanges.Add(()=>
        {
            if(!renderer || renderer.Source!=source)return;
            if(enabled!=renderer.enabled)source.SetField("m_Enabled",V.Text(renderer.enabled?"1":"0"));
            if(!ReferenceEquals(anchor,renderer.probeAnchor))
                source.SetField("m_ProbeAnchor",V.Reference(LocalFileId(renderer.probeAnchor)));
            if(!ReferenceEquals(volume,renderer.lightProbeProxyVolumeOverride))
                source.SetField("m_LightProbeVolumeOverride",V.Reference(LocalFileId(renderer.lightProbeProxyVolumeOverride)));
            if(linked && (cleared || !ids.SequenceEqual(renderer.sharedMaterials.Select(m=>m?.Id))))
            {
                V Pointer(Material material)
                {
                    if(!material)return V.Reference(0);
                    var id=ExportMaterial(material);
                    if(linkedMaterials.TryGetValue(id,out var existing))return existing;
                    if(Scene.Materials[id].External is {} ext)return V.Reference(ext.FileId,ext.Guid,ext.Type??2);
                    if(id.Length>33 && id[32]=='-' && Guid.TryParseExact(id[..32],"N",out _) && long.TryParse(id[33..],out long local))
                        return V.Reference(local,id[..32],2);
                    return V.Mapping(("$snapshot",V.Text(id)));
                }
                source.SetField("m_Materials",V.Sequence(renderer.sharedMaterials.Select(Pointer).ToArray()));
            }
        });
    }

    void TrackRawSkin(SkinnedMeshRenderer renderer)
    {
        var quality=renderer.quality;
        var update=renderer.updateWhenOffscreen;
        var motion=renderer.skinnedMotionVectors;
        var initialRoot=renderer.rootBone;
        var initialBounds=renderer.localBounds;
        var initialBones=renderer.bones.ToArray();
        saveSdkChanges.Add(()=>
        {
            if(!renderer || renderer.gameObject.Node.MeshId.Length!=0)return;
            if(quality!=renderer.quality)renderer.Source.SetField("m_Quality",V.Text(((int)renderer.quality).ToString(Invariant)));
            if(update!=renderer.updateWhenOffscreen)renderer.Source.SetField("m_UpdateWhenOffscreen",V.Text(renderer.updateWhenOffscreen?"1":"0"));
            if(motion!=renderer.skinnedMotionVectors)renderer.Source.SetField("m_SkinnedMotionVectors",V.Text(renderer.skinnedMotionVectors?"1":"0"));
            if(!ReferenceEquals(initialRoot,renderer.rootBone))
                renderer.Source.SetField("m_RootBone",V.Reference(LocalFileId(renderer.rootBone)));
            if(!renderer.localBounds.Equals(initialBounds))
                renderer.Source.SetField("m_AABB",V.Mapping(("m_Center",Position(renderer.localBounds.center)),
                    ("m_Extent",Position(renderer.localBounds.extents))));
            if(!renderer.bones.SequenceEqual(initialBones))
                renderer.Source.SetField("m_Bones",V.Sequence(renderer.bones.Select(b=>V.Reference(LocalFileId(b))).ToArray()));
        });
    }

    // Default meshes are identified by their resource number in a snapshot.
    // No vertex or index data is read from an engine installation.
    string ProjectDefaultMesh(ResourceReference mesh)
    {
        if(mesh is not {Guid:BuiltinResources,FileId:10202 or 10206 or 10207 or 10208 or 10209 or 10210})
            return null;
        string id="builtin-mesh-"+mesh.FileId;
        string key="AvatarMesh."+id;
        if(Scene.Meshes.ContainsKey(id))
        {
            if(!Root.Node.Snapshots.TryGetValue(key,out var prior) ||
                prior.Fields.SingleOrDefault(f=>f.Name=="defaultResourceId")?.Value is not long fileId ||
                fileId!=mesh.FileId)throw new InvalidDataException("Conflicting built-in mesh reference "+id);
        }
        else
        {
            Scene.AddMesh(id,[],[]);
            Root.Node.AddSnapshot(new(key,"Mesh",[F.Scalar("defaultResourceId","long",mesh.FileId)]));
        }
        return id;
    }

    void ProjectRenderers()
    {
        foreach(var node in Scene.Nodes)
        {
            if(node.MeshId.Length!=0)
            {
                foreach(var source in node.Components.Where(c=>c.ClassId==137).ToList())
                    node.Remove(source);
                continue;
            }
            var link=node.LinkedRendering;
            if(link?.Renderer==null || ProjectDefaultMesh(link.Mesh) is not {} id)continue;
            var renderer=(MeshRenderer)Local[link.Renderer.FileId];
            node.Remove(link.Renderer);
            node.Remove(link.Filter);
            node.Data.MeshRendererFileId=link.Renderer.FileId;
            node.Data.MeshFilterFileId=link.Filter.FileId;
            node.MeshId=id;
            node.RendererEnabled=renderer.OutputEnabled;
            WriteMaterialSlots(node,renderer,1);
            WriteRendererSettings(node,renderer);
        }
    }
}
