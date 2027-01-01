using System;
using System.Collections.Generic;
using UnityEngine;

namespace VRC.SDKBase
{
    public interface IEditorOnly { }
    public interface INetworkID { }
}
namespace VRC.Dynamics
{
    [Flags]
    public enum DynamicsUsageFlags { None=0, Everything=-1 }
    public abstract class VRCPhysBoneBase : MonoBehaviour, SDKBase.INetworkID
    {
        public enum Version { Version_1_0, Version_1_1 }
        public enum IntegrationType { Simplified, Advanced }
        public enum ImmobileType { AllMotion, World }
        public enum LimitType { None, Angle, Hinge, Polar }
        public enum MultiChildType { Ignore, First, Average }
        public enum AdvancedBool { False, True, Other }
        public struct PermissionFilter
        {
            public bool allowSelf, allowOthers;
            public DynamicsUsageFlags contentTypes;
        }

        public Vector3 CalcLimitRotation(float t)
        {
            float Weight(AnimationCurve c)=>c is {length:>0} ? c.Evaluate(t) : 1;
            return Vector3.Scale(limitRotation,new(Weight(limitRotationXCurve),Weight(limitRotationYCurve),Weight(limitRotationZCurve)));
        }
        // The merged curves in AAO distinguish sample positions along
        // transforms from force samples along the segments between them.
        public readonly record struct Bone(Transform transform,int boneChainIndex,int parentIndex)
        {
            public int childIndex {get;init;}
            public int childCount {get;init;}
            public Vector3 averageChildPos {get;init;}
            public Vector3 restPosition {get;init;}
            public Quaternion restRotation {get;init;}
            public Vector3 restScale {get;init;}
            public bool sphereCollision=>childCount==0;
        }
        public List<Bone> bones {get;}=new();
        public void InitTransforms(bool force)
        {
            if(!force && bones.Count!=0)return;
            bones.Clear();
            var ignored=new HashSet<Transform>(ignoreTransforms);
            // Includes inactive and disabled PhysBones as well as targets
            // on a different GameObject than the PhysBone component.
            if(ignoreOtherPhysBones)
                foreach(var other in transform.root.GetComponentsInChildren<VRCPhysBoneBase>(true))
                    if(other!=this)ignored.Add(other.GetRootTransform());
            bones.Add(new(GetRootTransform(),0,-1));
            for(int i=0;i<bones.Count;i++)
            {
                var item=bones[i];
                var node=item.transform;
                int start=bones.Count;
                var sum=Vector3.zero;
                foreach (var child in node)
                {
                    if(ignored.Contains(child))continue;
                    bones.Add(new(child,item.boneChainIndex+1,i));
                    sum+=child.localPosition;
                }
                int count=bones.Count-start;
                bones[i]=item with {childIndex=count==0?-1:start,childCount=count,
                    averageChildPos=count==0?endpointPosition:sum/count,
                    restPosition=node.localPosition,restRotation=node.localRotation,restScale=node.localScale};
            }
        }
        public int maxBoneChainIndex
        {
            get
            {
                // AAO reparents the original bones under proxies while sampling the
                // initialized chain. Only an explicit refresh should rebuild it.
                InitTransforms(false);
                return bones[^1].boneChainIndex;
            }
        }
        int Length=>maxBoneChainIndex+(endpointPosition==Vector3.zero?0:1);
        static float Ratio(int i,int n)=>n<=0?0:Math.Clamp((float)i/n,0,1);
        public float CalcTransformRatio(int i)=>Ratio(i,Length);
        public float CalcBoneRatio(int i)=>Ratio(i,Length-1);
        static float Sample(float amount,AnimationCurve curve,float t)=>amount*(curve is {length:>0}?curve.Evaluate(t):1);
        public float CalcRadius(float t)=>Sample(radius,radiusCurve,t);
        public float CalcPull(float t)=>Sample(pull,pullCurve,t);
        public float CalcSpring(float t)=>Sample(spring,springCurve,t);
        public float CalcStiffness(float t)=>Sample(stiffness,stiffnessCurve,t);
        public float CalcImmobile(float t)=>Sample(immobile,immobileCurve,t);
        public float CalcGravity(float t)=>Sample(gravity,gravityCurve,t);
        public float CalcGravityFalloff(float t)=>Sample(gravityFalloff,gravityFalloffCurve,t);
        public float CalcMaxSquish(float t)=>Sample(maxSquish,maxSquishCurve,t);
        public float CalcMaxStretch(float t)=>Sample(maxStretch,maxStretchCurve,t);
        public float CalcStretchMotion(float t)=>Sample(stretchMotion,stretchMotionCurve,t);
        public Vector2 CalcMaxAngle(float t)=>new(Sample(maxAngleX,maxAngleXCurve,t),Sample(maxAngleZ,maxAngleZCurve,t));
        public Version version=Version.Version_1_1;
        public IntegrationType integrationType;
        public Transform rootTransform;
        public Transform GetRootTransform()=>rootTransform ? rootTransform : transform;
        public List<Transform> ignoreTransforms = new();
        public bool ignoreOtherPhysBones = true;
        public Vector3 endpointPosition;
        public MultiChildType multiChildType;
        public float pull = .2f, spring = .2f, stiffness = .2f, gravity, gravityFalloff, immobile, radius;
        public float maxAngleX = 45, maxAngleZ = 45, grabMovement = .5f, maxStretch, maxSquish, stretchMotion;
        public Vector3 limitRotation;
        public AnimationCurve pullCurve, springCurve, stiffnessCurve, gravityCurve, gravityFalloffCurve, immobileCurve,
            radiusCurve, maxAngleXCurve, maxAngleZCurve, limitRotationXCurve, limitRotationYCurve,
            limitRotationZCurve, maxStretchCurve, maxSquishCurve, stretchMotionCurve;
        public ImmobileType immobileType;
        public AdvancedBool allowCollision = AdvancedBool.True, allowGrabbing = AdvancedBool.True, allowPosing = AdvancedBool.True;
        // A missing filter (or an older filter missing contentTypes) inherits
        // the component defaults. An explicit zero still means None.
        static PermissionFilter DefaultFilter => new()
            { allowSelf=true, allowOthers=true, contentTypes=DynamicsUsageFlags.Everything };
        public PermissionFilter collisionFilter=DefaultFilter, grabFilter=DefaultFilter, poseFilter=DefaultFilter;
        public List<VRCPhysBoneColliderBase> colliders = new();
        public LimitType limitType;
        public bool snapToHand, isAnimated, resetWhenDisabled;
        public string parameter = "";
    }
    public abstract class VRCPhysBoneColliderBase : MonoBehaviour
    {
        public enum ShapeType { Sphere, Capsule, Plane }
        public Transform rootTransform;
        public Transform GetRootTransform() => rootTransform ? rootTransform : transform;
        public ShapeType shapeType;
        public bool insideBounds, bonesAsSpheres;
        public float radius = .5f, height = 2;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public VRCPhysBoneBase.AdvancedBool globalCollision;
        public bool globalCollisionAllowSelf = true, globalCollisionAllowOthers = true;
        public DynamicsUsageFlags globalCollisionFlags;
        public List<VRCPhysBoneBase> globalIgnoredPhysBones = new();
    }
    public abstract class ContactBase : MonoBehaviour
    {
        public enum ShapeType { Sphere,Capsule,Box }
        public ShapeType shapeType;
        public DynamicsUsageFlags contentTypes=DynamicsUsageFlags.Everything;
        public Transform rootTransform;
        public Transform GetRootTransform()=>rootTransform ? rootTransform : transform;
        public float radius=.5f, height=2;
        public Vector3 position, size=Vector3.one;
        public Quaternion rotation = Quaternion.identity;
        public List<string> collisionTags = new();
        public bool localOnly;
        public bool IsLocalOnly => localOnly;
    }
    public class ContactSender : ContactBase { }
    public partial class ContactReceiver : ContactBase
    {
        public enum ReceiverType {Constant,OnEnter,Proximity}
        public ReceiverType receiverType;
        public string parameter = "";
        public bool allowSelf=true, allowOthers=true,useFaceProximity,writeToMaterialsContactTags;
        public float minVelocity=.05f;
    }
}
namespace VRC.SDK3.Dynamics.PhysBone.Components
{
    public class VRCPhysBone : VRC.Dynamics.VRCPhysBoneBase { }
    public class VRCPhysBoneCollider : VRC.Dynamics.VRCPhysBoneColliderBase { }
}
namespace VRC.SDK3.Dynamics.Contact.Components
{
    public class VRCContactSender : VRC.Dynamics.ContactSender { }
    public class VRCContactReceiver : VRC.Dynamics.ContactReceiver { }
}

namespace VRC.Dynamics
{
    public partial class ContactReceiver
    {
        [System.Flags]
        public enum AdvancedParameter
        {
            None=0, SenderType=1, SenderLocalPosition=2, SenderLossyScale=4, SenderVelocity=8,
            PointSeparation=16,ProximitySpeed=32,CollisionTags=64,All=127
        }
        public AdvancedParameter advancedParameters;
        public const string PARAM_SENDER_TYPE="_SenderType",PARAM_COLLISION_TAG_PREFIX="_CollisionTag_",
            PARAM_SENDER_LOCAL_POSITION_X="_SenderLocalPositionX",PARAM_SENDER_LOCAL_POSITION_Y="_SenderLocalPositionY",
            PARAM_SENDER_LOCAL_POSITION_Z="_SenderLocalPositionZ",PARAM_SENDER_LOSSY_SCALE_X="_SenderLossyScaleX",
            PARAM_SENDER_LOSSY_SCALE_Y="_SenderLossyScaleY",PARAM_SENDER_LOSSY_SCALE_Z="_SenderLossyScaleZ",
            PARAM_SENDER_VELOCITY_X="_SenderVelocityX",PARAM_SENDER_VELOCITY_Y="_SenderVelocityY",PARAM_SENDER_VELOCITY_Z="_SenderVelocityZ",
            PARAM_SENDER_VELOCITY_MAGNITUDE="_SenderVelocityMagnitude",PARAM_POINT_SEPARATION="_PointSeparation",PARAM_PROXIMITY_SPEED="_ProximitySpeed";
        public bool writeToMaterials;
        public string separateShaderParameter="";
        public Renderer[] shaderTargetRenderers=[];
        // https://creators.vrchat.com/common-components/contacts/
        public const int SHADER_MAX_UPDATED_RENDERERS=4;
        string ShaderProperty=>string.IsNullOrEmpty(separateShaderParameter)?parameter:separateShaderParameter;
        public string ShaderPropertyNameTransforms=>"_VRChatContact_Transforms_"+ShaderProperty;
        public string ShaderPropertyNameData=>"_VRChatContact_Data_"+ShaderProperty;
    }
}
