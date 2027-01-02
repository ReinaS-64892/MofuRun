using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor.Animations;
using Unilacrum;
using F=Unilacrum.SnapshotField;

namespace UnityEngine
{
    public enum HumanBodyBones
    {
        Hips,LeftUpperLeg,RightUpperLeg,LeftLowerLeg,RightLowerLeg,LeftFoot,RightFoot,Spine,Chest,Neck,Head,
        LeftShoulder,RightShoulder,LeftUpperArm,RightUpperArm,LeftLowerArm,RightLowerArm,LeftHand,RightHand,
        LeftToes,RightToes,LeftEye,RightEye,Jaw,
        LeftThumbProximal,LeftThumbIntermediate,LeftThumbDistal,LeftIndexProximal,LeftIndexIntermediate,LeftIndexDistal,
        LeftMiddleProximal,LeftMiddleIntermediate,LeftMiddleDistal,LeftRingProximal,LeftRingIntermediate,LeftRingDistal,
        LeftLittleProximal,LeftLittleIntermediate,LeftLittleDistal,RightThumbProximal,RightThumbIntermediate,RightThumbDistal,
        RightIndexProximal,RightIndexIntermediate,RightIndexDistal,RightMiddleProximal,RightMiddleIntermediate,RightMiddleDistal,
        RightRingProximal,RightRingIntermediate,RightRingDistal,RightLittleProximal,RightLittleIntermediate,RightLittleDistal,
        UpperChest,LastBone
    }
    public partial class Animator
    {
        readonly Dictionary<HumanBodyBones,Transform> boneMap=new();
        public bool isHuman=>boneMap.Count>0;
        public Transform GetBoneTransform(HumanBodyBones bone)=>boneMap.GetValueOrDefault(bone);
        internal void BindSkeleton(SceneHumanDescription description)
        {
            avatar=new Avatar {name=name,humanDescription=new HumanDescription {
                upperArmTwist=description.ArmTwist,lowerArmTwist=description.ForeArmTwist,
                upperLegTwist=description.UpperLegTwist,lowerLegTwist=description.LegTwist,
                armStretch=description.ArmStretch,legStretch=description.LegStretch,
                feetSpacing=description.FeetSpacing,hasTranslationDoF=description.TranslationDoF,
                human=description.Human.Select(h=>new HumanBone{
                    boneName=h.BoneName,humanName=h.HumanName,
                    limit=new HumanLimit{useDefaultValues=h.UseDefaultValues,min=h.Min,max=h.Max,center=h.Center,axisLength=h.AxisLength}
                }).ToArray(),
                skeleton=description.Skeleton.Select(s=>new SkeletonBone{name=s.Name,parentName=s.ParentName,position=s.Position,rotation=s.Rotation,scale=s.Scale}).ToArray()
            }};
        }
    }
    public static partial class Mathf { public static int RoundToInt(float value)=>(int)MathF.Round(value); }
}
namespace UnityEditor
{
    public class AnimationWindow {}
    public partial class AnimationClipSettings
    {
        public bool loopTime;
        internal AnimationClipSettings Copy()=>(AnimationClipSettings)MemberwiseClone();
        public bool hasAdditiveReferencePose;
        public AnimationClip additiveReferencePoseClip;
        public float additiveReferencePoseTime;
    }
    public static partial class AnimationUtility
    {
        public static AnimationClipSettings GetAnimationClipSettings(AnimationClip clip)=>clip.settings.Copy();
    }
}
namespace UnityEngine
{
    public partial class AnimationClip
    {
        internal UnityEditor.AnimationClipSettings settings=new();
        public bool isLooping=>settings.loopTime;
    }
}
namespace UnityEditorInternal
{
    public static class CurveBindingUtility
    {
        public static object GetCurrentValue(GameObject root,UnityEditor.EditorCurveBinding binding)
        {
            var target=UnityEditor.AnimationUtility.GetAnimatedObject(root,binding);
            if(target is GameObject obj && binding.propertyName=="m_IsActive")return obj.activeSelf?1f:0f;
            if(target is not Component component)return null;
            if(component is SkinnedMeshRenderer skin && skin.sharedMesh && binding.propertyName.StartsWith("blendShape."))
            {
                int index=skin.sharedMesh.GetBlendShapeIndex(binding.propertyName["blendShape.".Length..]);
                return index>=0?skin.GetBlendShapeWeight(index):null;
            }
            if(component is Renderer renderer && binding.propertyName=="m_Enabled") return renderer.enabled ? 1f:0f;
            return component ? new UnityEditor.SerializedObject(component).FindProperty(binding.propertyName)?.boxedValue : null;
        }
    }
}
namespace UnityEngine
{
    public struct SkeletonBone
    {
        public string name, parentName;
        public Vector3 position, scale;
        public Quaternion rotation;
    }
    public struct HumanLimit
    {
        public bool useDefaultValues;
        public Vector3 min,max,center;
        public float axisLength;
    }
    public static class HumanTrait
    {
        public static int GetParentBone(int bone) => bone switch
        {
            1 or 2 or 7 => 0, 3 or 4 or 5 or 6 or 13 or 14 or 15 or 16 or 17 or 18 => bone-2,
            8 => 7, 9 or 11 or 12 => 54, 10 => 9, 19 or 20 => bone-14, 21 or 22 or 23 => 10,
            >=24 and <=53 => bone%3 == 0 ? (bone < 39 ? 17 : 18) : bone-1, 54 => 8, _ => -1
        };
        public static string[] BoneName=>Enum.GetNames<HumanBodyBones>()[..(int)HumanBodyBones.LastBone];
    }
    public struct HumanBone { public string humanName, boneName; public HumanLimit limit; }
    public struct HumanDescription
    {
        public float upperArmTwist,lowerArmTwist,upperLegTwist,lowerLegTwist,armStretch,legStretch,feetSpacing;
        public bool hasTranslationDoF;
        public HumanBone[] human;
        public SkeletonBone[] skeleton;
    }
    public class Avatar : Object
    {
        public HumanDescription humanDescription=new(){human=[],skeleton=[]};
        internal bool generic;
        internal GameObject sourceRoot;
        internal string[] rootChildren=[];
        internal string rootMotionTransformName;
        public bool isValid => generic || isHuman;
        public bool isHuman=>humanDescription.human?.Length>0;
        // Skeletal Floor Adjuster edits the compiled scale on a private copy
        // of the root avatar. It does not change any bone in the T-pose.
        [SerializeField] internal float? scaleOverride;
        internal float HumanScale
        {
            get
            {
                if(scaleOverride is {} adjusted)return adjusted;
                var root=MofuRun.EditorContext.Current.Root.Node;
                var rig=root.Snapshots.TryGetValue("Animator.avatar",out var source)
                    ? source : Unilacrum.AssetBundle.HumanoidRigBuilder.Build(root.Scene);
                return rig["m_Avatar"]["m_Human"]["data"]["m_Scale"].GetValue<float>();
            }
            set
            {
                if(!float.IsFinite(value) || value<=0)throw new ArgumentOutOfRangeException(nameof(value));
                scaleOverride=value;
            }
        }

        internal ObjectSnapshot ApplyScale(ObjectSnapshot rig)
        {
            if(scaleOverride is not {} scale)return rig;
            static F Replace(F group,F child)=>F.Group(group.Name,group.TypeName,
                group.Children.Select(f=>f.Name==child.Name ? child : f));
            var constant=rig["m_Avatar"];
            var human=constant["m_Human"];
            var data=human["data"];
            var field=F.Scalar("m_Scale",data["m_Scale"].TypeName,scale);
            var updated=Replace(constant,Replace(human,Replace(data,field)));
            return new(rig.Key,rig.TypeName,rig.Fields.Select(f=>f==constant ? updated : f),
                rig.TypeNamespace,rig.AssemblyName,rig.MonoScriptAssemblyName);
        }
    }
    public static class AvatarBuilder
    {
        public static Avatar BuildGenericAvatar(GameObject root,string rootMotionTransformName)=>new()
        {
            name=root.name,generic=true,sourceRoot=root,rootMotionTransformName=rootMotionTransformName,
            rootChildren=root.Children.Select(child=>child.name).Distinct().ToArray()
        };
        public static Avatar BuildHumanAvatar(GameObject root,HumanDescription description)=>new(){name=root.name,sourceRoot=root,humanDescription=description};
    }
    public partial class Animator
    {
        Avatar boundAvatar;
        Transform boundRoot;
        public Transform avatarRoot=>boundRoot ? boundRoot : transform;

        internal void BindAvatarRoot()
        {
            boundRoot=null;
            if(!avatar || !gameObject)return;
            var source=avatar.sourceRoot;
            if(source)
                boundRoot=source.transform.IsChildOf(transform) ? source.transform : transform.Find(source.name);
            // A generic rig is built relative to its model. Moving its
            // armature below a new wrapper changes the binding base when
            // the animator next rebinds, including on a cloned avatar.
            if(!avatar.generic || avatar.rootChildren.Length==0)return;
            var children=avatar.rootChildren.ToHashSet(StringComparer.Ordinal);
            int Score(Transform node)=>node.gameObject.Children.Count(c=>children.Contains(c.name));
            int best=Score(avatarRoot);
            if(best>=children.Count)return;
            foreach(var candidate in GetComponentsInChildren<Transform>(true))
            {
                int score=Score(candidate);
                if(score<=best)continue;
                best=score;
                boundRoot=candidate;
                if(best>=children.Count)break;
            }
        }
        bool rebind;
        // A manual rebind can encounter two copies of the same armature
        // under different parents. Rank them by matching skeleton edges and
        // use the authored hierarchy for ties.
        static Transform MatchArmature(Transform preferred,IEnumerable<Transform> candidates,SkeletonBone[] skeleton)
        {
            var expected=skeleton.Select(b=>(b.parentName,b.name)).ToHashSet();
            int Score(Transform root)=>root.GetComponentsInChildren<Transform>(true).Skip(1)
                .Select(t=>(t.parent.name,t.name)).Distinct().Count(expected.Contains);
            int best=preferred ? Score(preferred) : -1;
            foreach(var candidate in candidates)
            {
                if(candidate==preferred)continue;
                int score=Score(candidate);
                if(score<=best)continue;
                preferred=candidate;
                best=score;
            }
            return preferred;
        }
        public Avatar avatar
        {
            get=>boundAvatar;
            set
            {
                bool refresh=rebind && value;
                rebind=!value && boundAvatar;
                boundAvatar=value;
                BindAvatarRoot();
                boneMap.Clear();
                if(!value || !value.isHuman || !gameObject)return;
                // MA unbinds and reassigns the avatar after replacing bones.
                // Resolve the new hierarchy each time, including renamed nodes.
                var nodes=GetComponentsInChildren<Transform>(true).ToLookup(t=>t.name);
                var mapped=new Dictionary<string,Transform>(StringComparer.Ordinal);
                var skeleton=value.humanDescription.skeleton;
                for(int i=0;i<skeleton.Length;i++)
                {
                    var bone=skeleton[i];
                    // An outfit may contain another Hips/Spine/... subtree.
                    // Use the parent recorded in the model whenever possible.
                    Transform resolved;
                    if(i==0)resolved=transform;
                    else if(!string.IsNullOrEmpty(bone.parentName) && mapped.TryGetValue(bone.parentName,out var parent))
                        resolved=parent?.gameObject.Children.FirstOrDefault(c=>c.name==bone.name)?.transform;
                    else resolved=nodes[bone.name].FirstOrDefault();
                    if(refresh && bone.parentName==skeleton[0].name && nodes[bone.name].Skip(1).Any())
                        resolved=MatchArmature(resolved,nodes[bone.name],skeleton);
                    mapped.TryAdd(bone.name,resolved);
                }
                foreach(var human in value.humanDescription.human)
                    if(Enum.TryParse<HumanBodyBones>(human.humanName.Replace(" ",""),true,out var id) &&
                        mapped.GetValueOrDefault(human.boneName,nodes[human.boneName].FirstOrDefault()) is {} node)boneMap[id]=node;
            }
        }
        internal void WriteSkeleton(SceneDocument model=null)
        {
            if(!avatar) return;
            var input=gameObject.Node.HumanoidAvatar ?? gameObject.Node.CopiedHumanDescription;
            if(input==null) return;
            var output=avatar.humanDescription;
            bool changed=false;
            var bones=output.human.Select(b=>(b.humanName,b.boneName)).ToHashSet();
            for(int i=input.Data.Human.Count-1;i>=0;i--)
            {
                var b=input.Data.Human[i];
                if(!bones.Contains((b.HumanName,b.BoneName)))
                {
                    input.Data.Human.RemoveAt(i);
                    changed=true;
                }
            }
            for(int i=0;i<output.skeleton.Length;i++)
            {
                var b=output.skeleton[i];
                var source=input.Skeleton[i];
                if(b.position!=(Vector3)source.Position || b.rotation!=(Quaternion)source.Rotation || b.scale!=(Vector3)source.Scale)
                {
                    var pose=new SceneSkeletonBone(b.name,b.position,b.rotation,b.scale,b.parentName).Data;
                    input.Data.Skeleton[i]=pose;
                    if(input.Data.DefaultPose.Count>0)input.Data.DefaultPose[i]=pose.Clone();
                    changed=true;
                }
            }
            var node=gameObject.Node;
            if(node.HumanoidAvatar==null)return;
            node.HumanoidAvatar=new SceneHumanoidAvatar(input.Data);
            if(!changed && node.Snapshots.TryGetValue("Animator.avatar",out var existing))
            {
                if(avatar.scaleOverride!=null)
                {
                    node.RemoveSnapshot(existing);
                    node.AddSnapshot(avatar.ApplyScale(existing));
                }
                return;
            }
            try
            {
                ObjectSnapshot snapshot;
                try { snapshot=Unilacrum.AssetBundle.HumanoidRigBuilder.BuildForAnimator(node,node.HumanoidAvatar); }
                catch(System.IO.InvalidDataException) when(model!=null)
                {
                    // AAO can remove accessory nodes present in the FBX rig.
                    // Resolve the updated pose on the original hierarchy while
                    // keeping those nodes out of the optimized avatar.
                    snapshot=Unilacrum.AssetBundle.HumanoidRigBuilder.Build(model,node.HumanoidAvatar);
                }
                if(node.Snapshots.TryGetValue(snapshot.Key,out var previous))node.RemoveSnapshot(previous);
                node.AddSnapshot(avatar.ApplyScale(snapshot));
            }
            catch(System.IO.InvalidDataException error) when(!node.Snapshots.ContainsKey("Animator.avatar"))
            {
                Debug.LogWarning("Retaining the humanoid description without a compiled rig: "+error.Message);
            }
        }
    }
}
