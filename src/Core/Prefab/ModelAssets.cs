using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.Prefabs;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    sealed record ModelAsset(SceneDocument Scene,SceneDocument Template,Dictionary<long,SceneNode> Meshes);
    readonly Dictionary<string,ModelAsset> models=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,ModelAsset> meshSources=new(StringComparer.OrdinalIgnoreCase);

    readonly Dictionary<string,FbxObjectIds> modelIds=new(StringComparer.OrdinalIgnoreCase);
    FbxObjectIds ModelIdentities(string path)
    {
        if(!modelIds.TryGetValue(path,out var ids))
            modelIds.Add(path,ids=FbxObjectIds.Read(path,ImportCache.Yaml));
        return ids;
    }

    ModelAsset LoadModel(string guid,bool meshSource=false)
    {
        if(models.TryGetValue(guid,out var loaded))return loaded;
        if(meshSource && meshSources.TryGetValue(guid,out loaded))return loaded;
        var path=resourceFiles[guid];
        SceneDocument model;
        try { model=meshSource?ImportModel(path,true):pendingPrefabs.Remove(path,out var prepared)?prepared():ImportModel(path,false); }
        catch(NotSupportedException e) when(e.InnerException is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new NotSupportedException("FBX or OBJ import requires the Unilacrum ufbx bridge. Run ./build-ufbx.sh and rebuild MofuRun.",e);
        }
        var ids=ModelIdentities(path);
        var template=new SceneDocument();
        var meshes=new Dictionary<long,SceneNode>();
        var objects=new Dictionary<string,(SceneNode Node,string Path)>();
        var root=model.Roots.Single();
        long MeshId(SceneNode node)=>ids.Mesh(model.Meshes[node.MeshId].Name);
        foreach(var source in model.Nodes.Where(n=>n.MeshId!=""))
        {
            long id=MeshId(source);
            if(!meshes.TryAdd(id,source) && meshes[id].MeshId!=source.MeshId)
                throw new InvalidDataException($"Ambiguous model mesh {model.Meshes[source.MeshId].Name} in {path}");
        }
        // Never use a geometry-only projection as the source of prefab,
        // material or animation dependencies later in the same build.
        if(meshSource)return meshSources[guid]=new(model,null,meshes);
        meshSources.Remove(guid);
        foreach(var source in model.Validate())
        {
            var parent=source.ParentId==null?default:objects[source.ParentId];
            string relative=source==root?"":parent.Path+"/"+source.Name;
            long go=ids.GameObject(relative);
            long tr=ids.Component(relative,4,"Transform");
            var n=template.AddNode(NodeId(go,tr),source.Name,parent.Node?.Id);
            n.LocalPosition=source.LocalPosition;
            n.LocalRotation=source.LocalRotation;
            n.LocalScale=source.LocalScale;
            n.Active=source.Active;
            n.Data.Camera=source.Data.Camera?.Clone();
            n.Data.Light=source.Data.Light?.Clone();
            objects.Add(source.Id,(n,relative));
        }

        foreach(var source in model.Nodes)
        {
            var (n,relative)=objects[source.Id];
            long Component(int type,string label)=>ids.Component(relative,type,label);
            if(source.HumanoidAvatar!=null || source.GenericAvatar!=null)
            {
                n.AddComponent(95,Component(95,"Animator"),"Animator",
                    ("m_Enabled",V.Text("1")),("m_Avatar",V.Reference(9000000,guid)),("m_Controller",V.Reference(0)));
            }
            if(source.MeshId=="")continue;
            var mesh=V.Reference(MeshId(source),guid);
            // UfbxBackend applied ModelImporter.externalObjects while loading.
            // Keep remapped slots as GUID/fileID links until the normal asset
            // resolver can unify them with MA references and other instances.
            V MaterialPointer(string id) => model.Materials[id].External is {} link
                ? V.Reference(link.FileId,link.Guid,link.Type??2)
                : V.Mapping(("$snapshot",V.Text(guid+"-"+id)));
            var fields=new List<(string,V)>
            {
                ("m_Enabled",V.Text(source.RendererEnabled?"1":"0")),
                ("m_Materials",V.Sequence(source.MaterialIds.Select(MaterialPointer).ToArray()))
            };
            if(source.Deformation is {StaticMeshBounds:null} skin)
            {
                V Bone(string id)=>V.Reference(string.IsNullOrEmpty(id)?0:objects[id].Node.UnityIds().Value.Transform);
                fields.Add(("m_Mesh",mesh));
                fields.Add(("m_Bones",V.Sequence(skin.Bones.Select(b=>Bone(b.NodeId)).ToArray())));
                fields.Add(("m_RootBone",Bone(skin.RootBoneId)));
                fields.Add(("m_BlendShapeWeights",V.Sequence(skin.Frames.GroupBy(f=>(f.Name,f.NameOccurrence))
                    .Select(f=>V.Text(f.First().Weight.ToString("R",Invariant))).ToArray())));
                if(skin.Renderer is {} settings)
                {
                    fields.Add(("m_AABB",V.Mapping(("m_Center",Position(settings.LocalBounds.Center)),
                        ("m_Extent",Position(settings.LocalBounds.Extents)))));
                    fields.Add(("m_Quality",V.Text(((int)settings.Quality).ToString(Invariant))));
                    fields.Add(("m_SkinnedMotionVectors",V.Text(settings.SkinnedMotionVectors?"1":"0")));
                    fields.Add(("m_UpdateWhenOffscreen",V.Text(settings.UpdateWhenOffscreen?"1":"0")));
                }
                n.AddComponent(137,Component(137,"SkinnedMeshRenderer"),"SkinnedMeshRenderer",fields.ToArray());
            }
            else
            {
                n.AddComponent(33,Component(33,"MeshFilter"),"MeshFilter",("m_Mesh",mesh));
                n.AddComponent(23,Component(23,"MeshRenderer"),"MeshRenderer",fields.ToArray());
            }
        }
        return models[guid]=new(model,template,meshes);
    }

    internal readonly Dictionary<string,SceneDocument> RigSources=new();

    void BindModelRigs(SceneDocument scene)
    {
        foreach(var node in scene.Nodes)
        {
            var animator=node.Components.FirstOrDefault(c=>c.ClassId==95);
            if(node.GenericAvatar!=null || node.HumanoidAvatar!=null ||
                Field(animator?.Properties,"m_Avatar") is not {} pointer || Field(pointer,"guid") is not {} guid ||
                !resourceFiles.TryGetValue(guid.Scalar,out var file))
                continue;
            if(file.EndsWith(".asset",StringComparison.OrdinalIgnoreCase))
            {
                BindAvatarAsset(node,file,new ResourceReference(pointer).FileId,Number(animator.Properties,"m_CullingMode")==1);
                continue;
            }
            if(!file.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))continue;
            var model=LoadModel(guid.Scalar).Scene.Roots.Single();
            var rig=model.HumanoidAvatar;
            if(tolerateMissing && rig!=null)
            {
                var matched=rig.WithoutMissingBranches(model.Scene);
                if(matched.Skeleton.Count!=rig.Skeleton.Count)
                    WarnMissing($"Skipped {rig.Skeleton.Count-matched.Skeleton.Count} stale non-human skeleton entries absent from the FBX hierarchy.");
                rig=matched;
            }
            node.HumanoidAvatar=rig;
            node.GenericAvatar=model.GenericAvatar;
            if(node.HumanoidAvatar!=null)RigSources[node.Id]=model.Scene;
        }
    }
}
