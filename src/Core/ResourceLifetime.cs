using System;
using System.Collections.Generic;
using System.Linq;
using Unilacrum;
using Wire=Unilacrum.Wire;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // Do not collect arbitrary unused library assets supplied in the package.
    readonly HashSet<string> inputMeshes=new(), inputMaterials=new(), inputTextures=new();
    void CaptureRenderResources()
    {
        foreach(var node in Scene.Nodes)
        {
            inputMeshes.Add(node.MeshId);
            inputMaterials.UnionWith(node.MaterialIds);
            if(node.Snapshots.TryGetValue("Renderer.materials",out var slots))
                inputMaterials.UnionWith(slots["m_Materials"].Children.Select(f=>f.GetValue<string>()));
        }
        foreach(var material in Scene.Materials.Values.Where(m=>inputMaterials.Contains(m.Id)))
            inputTextures.UnionWith(material.Textures.Select(t=>t.Id));
    }

    // Resource IDs are unique within a table. A live material, a mesh, and
    // an unused image can legally have the same ID.
    enum ResourceKind { Raw,Mesh,Material,Texture,Metadata }
    readonly record struct Resource(ResourceKind Kind,string Id);

    internal void PruneReplacedResources()
    {
        // Metadata belongs to a material or an image. Traversal must start at
        // consumers, otherwise a deleted material would retain all its images.
        var metadata=new Dictionary<string,ObjectSnapshot>(StringComparer.Ordinal);
        var links=new Dictionary<Resource,List<Resource>>();
        var root=Root.Node;
        void Connect(Resource from,Resource to)
        {
            if(!links.TryGetValue(from,out var list))links.Add(from,list=new());
            list.Add(to);
        }
        void Attach(Resource owner,string key)
        {
            if(!root.Snapshots.TryGetValue(key,out var data))return;
            Connect(owner,new(ResourceKind.Metadata,key));
            Connect(new(ResourceKind.Metadata,key),owner);
            metadata[key]=data;
            if(data.Fields.FirstOrDefault(f=>f.Name=="shader")?.Value is string shader &&
                (shader.StartsWith("AvatarShader.",StringComparison.Ordinal) ||
                 shader.StartsWith("ShaderProperties.",StringComparison.Ordinal)) &&
                root.Snapshots.TryGetValue(shader,out var declaration) && declaration.TypeName=="Shader")
                metadata[shader]=declaration;
        }
        foreach(var id in inputMeshes)if(id.Length!=0)Attach(new(ResourceKind.Mesh,id),MeshUvPrefix+id);
        foreach(var id in inputMaterials)
        {
            Attach(new(ResourceKind.Material,id),"AvatarMaterial."+id);
            Attach(new(ResourceKind.Material,id),"AvatarMaterialSettings."+id);
        }
        foreach(var id in inputTextures)Attach(new(ResourceKind.Texture,id),"AvatarTexture."+id);
        var queue=new Queue<Resource>();
        var live=new HashSet<Resource>();
        void Keep(Resource key)
        {
            if(!string.IsNullOrEmpty(key.Id) && live.Add(key))queue.Enqueue(key);
        }
        void KeepUnknown(string id)
        {
            if(inputMeshes.Contains(id))Keep(new(ResourceKind.Mesh,id));
            if(inputMaterials.Contains(id))Keep(new(ResourceKind.Material,id));
            if(inputTextures.Contains(id))Keep(new(ResourceKind.Texture,id));
            if(metadata.ContainsKey(id))Keep(new(ResourceKind.Metadata,id));
            if(links.ContainsKey(new(ResourceKind.Raw,id)))Keep(new(ResourceKind.Raw,id));
        }
        void KeepSnapshot(Wire.SnapshotField field)
        {
            if(field.ValueCase==Wire.SnapshotField.ValueOneofCase.Reference)
            {
                var id=field.Reference;
                switch(field.TypeName)
                {
                    case "PPtr<Texture>" or "PPtr<Texture2D>":
                        Keep(new(ResourceKind.Texture,id));
                        break;
                    case "PPtr<Mesh>":
                        Keep(new(ResourceKind.Mesh,id));
                        break;
                    case "PPtr<Material>":
                        Keep(new(ResourceKind.Material,id));
                        break;
                    default:KeepUnknown(id); break;
                }
                if(metadata.ContainsKey(id))Keep(new(ResourceKind.Metadata,id));
            }
            if(field.ValueCase==Wire.SnapshotField.ValueOneofCase.Text)KeepUnknown(field.Text);
            foreach(var child in field.Children)KeepSnapshot(child);
        }
        void KeepField(ComponentValue value)
        {
            switch(value.Kind)
            {
                case Kind.Scalar: KeepUnknown(value.Scalar); break;
                case Kind.Mapping:
                    if(Field(value,"guid") is {} guid && Field(value,"fileID") is {} file)
                    {
                        KeepUnknown(guid.Scalar+":"+file.Scalar);
                        KeepUnknown(guid.Scalar+"-"+file.Scalar);
                    }
                    foreach(var (_,child) in value.Entries)KeepField(child);
                    break;
                case Kind.Sequence:
                    foreach(var item in value.Items)KeepField(item);
                    break;
            }
        }
        foreach(var material in Scene.Data.Materials)
        {
            var owner=new Resource(ResourceKind.Material,material.Id);
            if(!inputMaterials.Contains(material.Id))Keep(owner);
            if(material.External!=null)Connect(new(ResourceKind.Raw,material.External.Guid),owner);
            foreach(var texture in material.Textures)Connect(owner,new(ResourceKind.Texture,texture.Id));
        }
        foreach(var node in Scene.Nodes)
        {
            Keep(new(ResourceKind.Mesh,node.MeshId));
            Keep(new(ResourceKind.Mesh,node.RetainedMeshFilterId));
            foreach(var id in node.MaterialIds)Keep(new(ResourceKind.Material,id));
            foreach(var snapshot in node.Data.Snapshots)
                if(node!=root || !metadata.ContainsKey(snapshot.Key))
                    foreach(var field in snapshot.Fields)KeepSnapshot(field);
            foreach(var component in node.Components)KeepField(component.Properties);
        }
        while(queue.TryDequeue(out var key))
        {
            if(links.TryGetValue(key,out var targets))foreach(var target in targets)Keep(target);
            if(key.Kind==ResourceKind.Metadata && metadata.TryGetValue(key.Id,out var data))
                foreach(var field in data.Data.Fields)KeepSnapshot(field);
        }
        foreach(var (id,data) in metadata)
            if(!live.Contains(new(ResourceKind.Metadata,id)))root.RemoveSnapshot(data);
        Scene.PruneResources(id=>inputMeshes.Contains(id) && !live.Contains(new(ResourceKind.Mesh,id)),
            id=>inputMaterials.Contains(id) && !live.Contains(new(ResourceKind.Material,id)),
            id=>inputTextures.Contains(id) && !live.Contains(new(ResourceKind.Texture,id)));
        // Late material compilation can request a pruned external image again.
        // The binding cache must not outlive the corresponding scene entry.
        foreach(string id in inputTextures)
            if(!Scene.Textures.ContainsKey(id))textures.Remove(id);
    }
}
