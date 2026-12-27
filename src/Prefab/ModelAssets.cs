using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.Prefabs;
using V=Unilacrum.ComponentValue;
using YamlDotNet.RepresentationModel;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    sealed record ModelAsset(SceneDocument Scene,SceneDocument Template,Dictionary<long,SceneNode> Meshes);
    readonly Dictionary<string,ModelAsset> models=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,ModelAsset> meshSources=new(StringComparer.OrdinalIgnoreCase);

    // Older importers assign names to file IDs in the sidecar. Newer ones
    // use the path-based identity convention already supported by Unilacrum.
    readonly Dictionary<string,Dictionary<(int,string),long>> modelIds=new(StringComparer.OrdinalIgnoreCase);
    Dictionary<(int,string),long> NamedIds(string path)
    {
        if(modelIds.TryGetValue(path,out var cached))return cached;
        var yaml=new YamlStream();
        using var reader=File.OpenText(path+".meta");
        yaml.Load(reader);
        var entries=new Dictionary<(int,string),long>();
        var root=(YamlMappingNode)yaml.Documents.Single().RootNode;
        var importer=(YamlMappingNode)root["ModelImporter"];
        if(importer.Children.TryGetValue("internalIDToNameTable",out var table))
            foreach(var row in (YamlSequenceNode)table)
            {
                var pair=((YamlMappingNode)row["first"]).Children.Single();
                int type=int.Parse(pair.Key.ToString(),Invariant);
                var name=((YamlScalarNode)row["second"]).Value;
                if(!entries.TryAdd((type,name),long.Parse(pair.Value.ToString(),Invariant)))
                    throw new InvalidDataException($"Ambiguous model identity {type}/{name} in {path}");
            }
        if(importer.Children.TryGetValue("fileIDToRecycleName",out var oldIds))
            foreach(var pair in ((YamlMappingNode)oldIds).Children)
            {
                long id=long.Parse(pair.Key.ToString(),Invariant);
                entries.TryAdd(((int)(id/100000),((YamlScalarNode)pair.Value).Value),id);
            }
        if(importer.Children.TryGetValue("animations",out var animations) &&
            ((YamlMappingNode)animations).Children.TryGetValue("clipAnimations",out var clips))
            foreach(var clip in ((YamlSequenceNode)clips).OfType<YamlMappingNode>())
                if(clip.Children.TryGetValue("internalID",out var value) && long.TryParse(value.ToString(),out long local) &&
                    local!=0 && clip.Children.TryGetValue("name",out var name))
                    entries.TryAdd((74,((YamlScalarNode)name).Value),local);
        return modelIds[path]=entries;
    }

    (SceneDocument, SceneAnimation)? LoadModelClip(string guid,long local)
    {
        var path=resourceFiles[guid];
        var ids=NamedIds(path).Where(p=>p.Key.Item1==74).ToArray();
        var name=ids.SingleOrDefault(p=>p.Value==local).Key.Item2;
        var model=LoadModel(guid).Scene;
        if(name==null && (ids.Length!=0 || local!=7400000))
        {
            // The ID table can describe an earlier take. New clip names use
            // the same generated local IDs as other imported subassets.
            var occurrences=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var clip in model.Animations)
            {
                int index=occurrences.GetValueOrDefault(clip.Name);
                occurrences[clip.Name]=index+1;
                if(ModelIds.AnimationClip(clip.Name,index)==local)return (model,clip);
            }
            return null;
        }
        var clips=model.Animations.Where(clip=>name==null || clip.Name==name).ToArray();
        if(clips.Length!=1)
            throw new InvalidDataException($"Expected one FBX animation {name??local.ToString(Invariant)} in {path}, found {clips.Length}");
        return (model,clips[0]);
    }

    ModelAsset LoadModel(string guid,bool meshSource=false)
    {
        if(models.TryGetValue(guid,out var loaded))return loaded;
        if(meshSource && meshSources.TryGetValue(guid,out loaded))return loaded;
        var path=resourceFiles[guid];
        SceneDocument model;
        var backend=new UfbxBackend();
        try { model=meshSource?backend.ImportMeshSource(path):backend.Import(path); }
        catch(NotSupportedException e) when(e.InnerException is DllNotFoundException or EntryPointNotFoundException)
        {
            throw new NotSupportedException("FBX import requires the Unilacrum ufbx bridge. Run ./build-ufbx.sh and rebuild MofuRun.",e);
        }
        var named=NamedIds(path);
        var template=new SceneDocument();
        var meshes=new Dictionary<long,SceneNode>();
        var objects=new Dictionary<string,(SceneNode Node,string Path,string Name)>();
        var root=model.Roots.Single();
        long Id(int type,string name,long fallback)=>named.GetValueOrDefault((type,name),fallback);
        long MeshId(SceneNode node)
        {
            var name=model.Meshes[node.MeshId].Name;
            return Id(43,name,ModelIds.Mesh(name));
        }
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
            string name=source==root?"//RootNode":source.Name;
            long go=Id(1,name,ModelIds.GameObject(relative));
            long tr=Id(4,name,ModelIds.Component(relative,"Transform"));
            var n=template.AddNode(NodeId(go,tr),source.Name,parent.Node?.Id);
            n.LocalPosition=source.LocalPosition;
            n.LocalRotation=source.LocalRotation;
            n.LocalScale=source.LocalScale;
            n.Active=source.Active;
            n.Data.Camera=source.Data.Camera?.Clone();
            n.Data.Light=source.Data.Light?.Clone();
            objects.Add(source.Id,(n,relative,name));
        }

        foreach(var source in model.Nodes)
        {
            var (n,relative,name)=objects[source.Id];
            long Component(int type,string label)=>Id(type,name,ModelIds.Component(relative,label));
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
                V Bone(string id)=>V.Reference(id==null?0:objects[id].Node.UnityIds().Value.Transform);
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

    internal SceneDocument RigSource { get; private set; }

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
            node.HumanoidAvatar=model.HumanoidAvatar;
            node.GenericAvatar=model.GenericAvatar;
            if(node.Parent==null && node.HumanoidAvatar!=null)RigSource=model.Scene;
        }
    }
}
