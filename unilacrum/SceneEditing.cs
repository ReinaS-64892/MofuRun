namespace Unilacrum
{
    public sealed partial class SceneDocument
    {
        internal void DetachExternalMaterial(string id)
        {
            if(materials[id].External==null)throw new InvalidOperationException("Expected an external material.");
            materials.Remove(id);
            Data.Materials.Remove(Data.Materials.Single(m=>m.Id==id));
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
    public sealed partial class SceneDocument { public bool IsValid() => true; }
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
