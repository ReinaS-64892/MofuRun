using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor.Animations;
using Unilacrum;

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
namespace MofuRun
{
    // Keep the ordering of the SDK's playable layers without loading SDK assets.
    // Empty-motion states keep the FX slots addressable after MA's layer cleanup.
    internal static class DefaultControllers
    {
        internal static string Name(string layer)=>"vrc_AvatarV3"+(layer switch
        {
            "Base"=>"LocomotionLayer","Additive"=>"IdleLayer","Gesture"=>"HandsLayer","FX"=>"FaceLayer",
            "TPose" or "IKPose"=>"Utility"+layer,_=>layer+"Layer"
        });

        internal static AnimatorController Lookup(string guid)
        {
            string layer=System.IO.Path.GetFileName(guid) switch
            {
                "4e4e1a372a526074884b7311d6fc686b" or "vrc_AvatarV3LocomotionLayer.controller"=>"Base",
                "573a1373059632b4d820876efe2d277f" or "vrc_AvatarV3IdleLayer.controller"=>"Additive",
                "404d228aeae421f4590305bc4cdaba16" or "vrc_AvatarV3HandsLayer.controller"=>"Gesture",
                "3e479eeb9db24704a828bffb15406520" or "vrc_AvatarV3ActionLayer.controller"=>"Action",
                "d40be620cf6c698439a2f0a5144919fe" or "vrc_AvatarV3FaceLayer.controller"=>"FX",
                "1268460c14f873240981bf15aa88b21a" or "vrc_AvatarV3SittingLayer.controller"=>"Sitting",
                "00121b5812372b74f9012473856d8acf" or "vrc_AvatarV3UtilityTPose.controller"=>"TPose",
                "a9b90a833b3486e4b82834c9d1f7c4ee" or "vrc_AvatarV3UtilityIKPose.controller"=>"IKPose",
                _=>null
            };
            if(layer==null) return null;

            AnimatorControllerLayer Slot(string name,bool keep=false)
            {
                var machine=new AnimatorStateMachine();
                if(keep)
                {
                    machine.defaultState=machine.AddState("Idle");
                    machine.defaultState.sdkLayerPlaceholder=true;
                }
                return new(){name=name,stateMachine=machine,defaultWeight=1};
            }
            return new AnimatorController { name=Name(layer),
                layers=layer=="FX" ? [Slot("Base Layer"),Slot("Eyes",true),Slot("FaceMood",true)] : [Slot(layer+"0")] };
        }
    }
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
    }
}
namespace UnityEditorInternal
{
    public static class CurveBindingUtility
    {
        public static object GetCurrentValue(GameObject root,UnityEditor.EditorCurveBinding binding)
        {
            var t=string.IsNullOrEmpty(binding.path)?root.transform:root.transform.Find(binding.path);
            if(!t) return null;
            if(binding.propertyName=="m_IsActive") return t.gameObject.activeSelf ? 1f:0f;
            var component=t.GetComponent(binding.type);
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
        internal void WriteSkeleton()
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
            if(node.HumanoidAvatar==null || transform.parent)return;
            node.HumanoidAvatar=new SceneHumanoidAvatar(input.Data);
            if(!changed && node.Snapshots.ContainsKey("Animator.avatar"))return;
            try
            {
                var snapshot=Unilacrum.AssetBundle.HumanoidRigBuilder.Build(node.Scene);
                if(node.Snapshots.TryGetValue(snapshot.Key,out var previous))node.RemoveSnapshot(previous);
                node.AddSnapshot(snapshot);
            }
            catch(System.IO.InvalidDataException error) when(!node.Snapshots.ContainsKey("Animator.avatar"))
            {
                Debug.LogWarning("Retaining the humanoid description without a compiled rig: "+error.Message);
            }
        }
    }
}
