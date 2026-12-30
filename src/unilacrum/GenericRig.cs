using F=Unilacrum.SnapshotField;

namespace Unilacrum.AssetBundle;

// Use the same Unilacrum layout and path IDs as the experimental humanoid
// projector. A generic skeleton has neither a human mapping nor muscle axes.
public static partial class HumanoidRigBuilder
{
    // The extra snapshot field distinguishes derived data from a rig supplied
    // by the user. Unilacrum writes only the declared fields of AvatarRig.
    internal static void UpdateGeneric(SceneDocument scene,bool project)
    {
        IReadOnlyList<SceneNode>? ordered=null;
        foreach(var root in scene.Nodes)
        {
            if(root.GenericAvatar==null && !root.Snapshots.ContainsKey("Animator.avatar"))continue;
            Update(root);
        }

        void Update(SceneNode root)
        {
            root.Snapshots.TryGetValue("Animator.avatar",out var existing);
            if(existing!=null && !existing.Fields.Any(f=>f.Name=="mofuRunGenericRig" && f.Value is true))return;
            if(existing==null && (!project || root.GenericAvatar==null))return;
            var generated=root.GenericAvatar==null?null:BuildGeneric(ordered??=scene.Validate(),root);
            if(existing!=null)root.RemoveSnapshot(existing);
            if(generated!=null)root.AddSnapshot(generated);
        }
    }

    static ObjectSnapshot BuildGeneric(IReadOnlyList<SceneNode> ordered,SceneNode root)
    {
        // Validation gives parent-before-child order. Exclude siblings and
        // ancestors so the Animator sees only its own relative bone paths.
        var subtree=new HashSet<string>{root.Id};
        var nodes=ordered.Where(n=>n.Id==root.Id ||
            n.ParentId!=null && subtree.Contains(n.ParentId) && subtree.Add(n.Id)).ToList();
        var rig=nodes[0].GenericAvatar??throw new InvalidDataException("Expected a generic root avatar");
        if(rig.RootMotionTransform.Length!=0)
            throw new NotSupportedException("Generic root motion requires an existing Animator.avatar");
        var indices=new Dictionary<string,int>();
        int[] parents=new int[nodes.Count];
        string[] paths=new string[nodes.Count];
        for(int i=0;i<nodes.Count;i++)
        {
            var node=nodes[i];
            indices.Add(node.Id,i);
            int parent=parents[i]=i==0?-1:indices[node.ParentId!];
            paths[i]=parent<0?"":parent==0?node.Name:paths[parent]+"/"+node.Name;
        }
        var ids=paths.Select(AnimationWriter.Id).ToArray();
        if(ids.Distinct().Count()!=ids.Length)
            throw new InvalidDataException("Duplicate or ambiguous generic rig paths");
        F[] settings=[
            Float("m_ArmTwist",.5f),Float("m_ForeArmTwist",.5f),Float("m_UpperLegTwist",.5f),
            Float("m_LegTwist",.5f),Float("m_ArmStretch",.05f),Float("m_LegStretch",.05f),Float("m_FeetSpacing",0)];
        var human=Offset("m_Human","Human",[Identity("m_RootX"),
            Skeleton("m_Skeleton",[],[],[]),Pose("m_SkeletonPose",[]),
            Offset("m_LeftHand","Hand",Indices("m_HandBoneIndex",[],true)),
            Offset("m_RightHand","Hand",Indices("m_HandBoneIndex",[],true)),
            Indices("m_HumanBoneIndex",[],true),List("m_HumanBoneMass","float",[],"staticvector"),
            Float("m_Scale",1),..settings,Flag("m_HasLeftHand",false),Flag("m_HasRightHand",false),Flag("m_HasTDoF",false)]);
        var pose=nodes.Select(n=>X("data",n.LocalPosition,n.LocalRotation,n.LocalScale)).ToArray();
        var avatar=Group("m_Avatar","AvatarConstant",
            Skeleton("m_AvatarSkeleton",parents,ids,[]),Pose("m_AvatarSkeletonPose",pose),Pose("m_DefaultPose",pose),
            List("m_SkeletonNameIDArray","uint",paths.Select(path=>UInt("data",AnimationWriter.Id(path[(path.LastIndexOf('/')+1)..])))),
            human,Indices("m_HumanSkeletonIndexArray",[]),Indices("m_HumanSkeletonReverseIndexArray",Enumerable.Repeat(-1,nodes.Count)),
            Int("m_RootMotionBoneIndex",-1),Identity("m_RootMotionBoneX"),Skeleton("m_RootMotionSkeleton",[],[],[]),
            Pose("m_RootMotionSkeletonPose",[]),Indices("m_RootMotionSkeletonIndexArray",[]));
        var names=List("m_TOS","pair",paths.Select((path,i)=>
            Group("data","pair",UInt("first",ids[i]),Text("second",path))),"map");
        var skeleton=List("m_Skeleton","SkeletonBone",nodes.Select((node,i)=>Group("data","SkeletonBone",
            Text("m_Name",node.Name),Text("m_ParentName",parents[i]<0?"":nodes[parents[i]].Name),
            Vec("m_Position",node.LocalPosition,"Vector3"),Rot("m_Rotation",node.LocalRotation,"Quaternion"),
            Vec("m_Scale",node.LocalScale,"Vector3"))));
        var description=Group("m_HumanDescription","HumanDescription",[List("m_Human","HumanBone",[]),skeleton,
            ..settings,Float("m_GlobalScale",1),Text("m_RootMotionBoneName",""),Flag("m_HasTranslationDoF",false),
            Flag("m_HasExtraRoot",false),Flag("m_SkeletonHasParents",true)]);
        return new("Animator.avatar","Avatar",[Text("m_Name",rig.Name),
            UInt("m_AvatarSize",AvatarSize(nodes.Count,0,0,0)),avatar,names,description,Flag("mofuRunGenericRig",true)]);
    }
}
