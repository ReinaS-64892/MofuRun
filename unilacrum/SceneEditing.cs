using System.Collections.Generic;

namespace Unilacrum
{
    public sealed partial class SceneDocument
    {
        internal void DetachExternalMaterial(string id)
        {
            if(materials[id].External==null)throw new InvalidOperationException("Expected an external material.");
            DetachMaterial(materials[id]);
        }

        internal void DetachMaterial(SceneMaterial material)
        {
            var id=material.Id;
            if(materials[id]!=material)throw new InvalidOperationException("Expected the original material.");
            materials.Remove(id);
            Data.Materials.Remove(Data.Materials.Single(m=>m.Id==id));
        }

        internal void PruneResources(Predicate<string> mesh,Predicate<string> material,Predicate<string> texture)
        {
            // Keep the public resource indexes in sync with the serialized lists.
            static void Prune<T,U>(Google.Protobuf.Collections.RepeatedField<T> rows,
                Dictionary<string,U> index,Func<T,string> id,Predicate<string> remove)
            {
                int count=0;
                for(int i=0;i<rows.Count;i++)
                {
                    var row=rows[i];
                    string key=id(row);
                    if(remove(key))index.Remove(key);
                    else rows[count++]=row;
                }
                while(rows.Count>count)rows.RemoveAt(rows.Count-1);
            }
            Prune(Data.Meshes,meshes,m=>m.Id,mesh);
            Prune(Data.Materials,materials,m=>m.Id,material);
            Prune(Data.Textures,textures,t=>t.Id,texture);
        }

        internal void Remove(SceneNode node)
        {
            Data.Nodes.Remove(node.Data);
            nodes.Remove(node);
        }
    }
    public sealed partial class SceneNode
    {
        internal void Remove(SceneComponent component)
        {
            int index = components.IndexOf(component);
            Data.Components.RemoveAt(index);
            Data.ComponentOrder.Remove(component.FileId);
            components.RemoveAt(index);
        }
    }
}
namespace Unilacrum
{
    public sealed partial class SceneDocument
    {
        internal void OrderSiblings(System.Collections.Generic.List<SceneNode> siblings)
        {
            var parent=siblings[0].ParentId;
            int j=0;
            for(int i=0;i<nodes.Count;i++)
            {
                if(nodes[i].ParentId!=parent) continue;
                nodes[i]=siblings[j++];
                Data.Nodes[i]=nodes[i].Data;
            }
        }
    }
}
namespace Unilacrum
{
    public sealed partial class SceneNode
    {
        internal void RemoveSnapshot(ObjectSnapshot snapshot)
        {
            snapshots.Remove(snapshot.Key);
            Data.Snapshots.Remove(snapshot.Data);
        }
    }
}
