using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly HashSet<GameObject> originalOwners=new();

    void CaptureNetworkOwners()
    {
        foreach(var bone in Root.GetComponentsInChildren<VRCPhysBone>(true))originalOwners.Add(bone.gameObject);
    }

    internal override IEnumerable<(GameObject Owner,int Id)> SourceNetworkIds()
    {
        var raw=Root.GetComponent<VRCAvatarDescriptor>().Source;
        if(raw!=null)
        {
            foreach(var pair in Items(Field(raw.Properties,"networkIDs")))
                yield return ReadNetworkId(pair);
        }
        else if(Root.Node.Snapshots.TryGetValue("AvatarDescriptor",out var snapshot))
        {
            foreach(var pair in snapshot.Fields.SingleOrDefault(f=>f.Name=="networkIDs")?.Children ?? [])
                yield return ReadNetworkId(pair);
        }
    }

    (GameObject Owner,int Id) ReadNetworkId(V pair) =>
        (Local.GetValueOrDefault(LocalId(pair["gameObject"])) as GameObject,int.Parse(pair["ID"].Scalar,Invariant));

    (GameObject Owner,int Id) ReadNetworkId(F pair) =>
        (Objects.GetValueOrDefault(pair["gameObject"].GetValue<string>()),checked((int)pair["ID"].GetValue<long>()));

    // One ID per PhysBone owner. Follow Unilacrum's assignment order when
    // creating IDs and preserve existing IDs, type lists and unknown fields.
    void UpdateNetworkIds()
    {
        var descriptor=Root.GetComponent<VRCAvatarDescriptor>();
        if(!descriptor)return;
        var raw=descriptor.Source;
        var bones=Root.GetComponentsInChildren<VRCPhysBone>(true);
        bool typed=Root.Node.Snapshots.TryGetValue("AvatarDescriptor",out var snapshot);
        if(!typed && raw==null && !bones.Any(snapshots.ContainsKey))return;
        var owners=bones.Select(c=>c.gameObject).ToHashSet();
        var used=new HashSet<int>();
        var assigned=new HashSet<GameObject>();
        bool Keep(GameObject owner,int id)
        {
            if(!owner || (originalOwners.Contains(owner) && !owners.Contains(owner)))return false;
            if(!used.Add(id) || !assigned.Add(owner))
                throw new InvalidDataException("Duplicate avatar network ID or owner");
            return true;
        }
        var rawPairs=new List<V>();
        var pairs=new List<F>();
        F existing=null;
        if(raw!=null)
        {
            var values=Field(raw.Properties,"networkIDs");
            if(values==null && owners.Count==0)return;
            foreach(var pair in Items(values))
            {
                var (go,id)=ReadNetworkId(pair);
                if(Keep(go,id))rawPairs.Add(pair);
            }
        }
        else if(typed)
        {
            existing=snapshot.Fields.SingleOrDefault(f=>f.Name=="networkIDs");
            if(existing==null && owners.Count==0)return;
            foreach(var pair in existing?.Children ?? [])
            {
                var (go,id)=ReadNetworkId(pair);
                if(Keep(go,id))pairs.Add(pair);
            }
        }
        void Append(GameObject owner,int id)
        {
            if(raw!=null)
                rawPairs.Add(V.Mapping(("gameObject",owner.Node.GameObjectReference),("ID",V.Text(id.ToString(Invariant))),
                    ("SerializedTypeNames",V.Sequence())));
            else
                pairs.Add(F.Group("data","NetworkIDPair",[
                    F.Reference("gameObject","PPtr<$GameObject>",owner.Node.Id),F.Scalar("ID","int",id),
                    F.Group("SerializedTypeNames","vector",[],"string")]));
        }
        // Preserve assignments made in Generating through renames and optimization.
        foreach(var (owner,id) in GeneratedNetworkIds)
            if(owners.Contains(owner) && Keep(owner,id))Append(owner,id);
        int next=10;
        foreach(var owner in Unilacrum.Prefabs.AvatarPlayback.OrderNetworkOwners(
            bones.Select(c=>c.gameObject).Distinct().Where(go=>!assigned.Contains(go)),
            go=>Anatawa12.AvatarOptimizer.Utils.RelativePath(Root.transform,go.transform)))
        {
            while(!used.Add(next))next++;
            Append(owner,next++);
        }
        if(raw!=null)raw.SetField("networkIDs",V.Sequence(rawPairs.ToArray()));
        else
        {
            var ids=F.Group("networkIDs","NetworkIDPair",pairs,"NetworkIDPair");
            if(existing?.Data.Equals(ids.Data)==true)return;
            if(!typed)snapshot=ScriptData("AvatarDescriptor",nameof(VRCAvatarDescriptor),[]);
            Store(new(snapshot.Key,snapshot.TypeName,snapshot.Fields.Where(f=>f.Name!="networkIDs").Append(ids),
                snapshot.TypeNamespace,snapshot.AssemblyName,snapshot.MonoScriptAssemblyName));
        }
    }

    // GameObject.components is optional. A captured list, however, must
    // account for exactly the paths that PrefabBundleWriter will allocate.
    internal void RefreshComponentOrder()
    {
        int index=0;
        if(!Scene.Nodes.Any(n=>n.Snapshots.ContainsKey("GameObject.components")))return;
        foreach(var node in Scene.Validate())
        {
            int start=index;
            index+=node.Constraints.Count+(node.LookAt!=null?1:0);
            int stop=index;
            var components=node.Snapshots.Keys.Where(k=>k.StartsWith("AvatarComponent.",StringComparison.Ordinal)).ToList();
            index+=components.Count;
            if(!node.Snapshots.TryGetValue("GameObject.components",out var order)) continue;
            var keys=new List<string>{"Transform"};
            bool skin=node.Deformation is {StaticMeshBounds:null};
            if(skin && node.RetainedMeshFilterId.Length!=0)keys.Add("MeshFilter");
            if(!skin && node.MeshId.Length!=0)keys.AddRange(["MeshFilter","MeshRenderer"]);
            if(node.MeshCollider)keys.Add("MeshCollider");
            if(skin)keys.Add("SkinnedMeshRenderer");
            if(node.Camera!=null)keys.Add("Camera");
            if(node.Light!=null)keys.Add("Light");
            if(node.ParentId==null)keys.AddRange(["Animator","PipelineManager","AvatarDescriptor"]);
            for(int i=start;i<stop;i++)keys.Add("Constraint."+i);
            keys.AddRange(components);
            var current=order["m_Component"];
            var remaining=keys.ToHashSet();
            var result=new List<F>();
            foreach(var field in current.Children)
                if(remaining.Remove(field.GetValue<string>()))result.Add(field);
            foreach(var key in keys.Where(remaining.Contains))
                result.Add(F.Reference("data","PPtr<Component>",key));
            if(result.Count==0 || result[0].Value as string!="Transform")
                throw new InvalidDataException($"Expected Transform first on {node.Name}");
            if(current.Children.SequenceEqual(result))continue;
            node.RemoveSnapshot(order);
            node.AddSnapshot(new(order.Key,order.TypeName,[F.Group(current.Name,current.TypeName,result,current.ElementType)]));
        }
    }
}
