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
        public void InitTransforms(bool force) {} // Depth is evaluated against the current graph on every read.
        public int maxBoneChainIndex
        {
            get
            {
                int depth = 0;
                var queue = new Queue<(Transform node,int level)>();
                queue.Enqueue((rootTransform ? rootTransform : transform,0));
                while (queue.TryDequeue(out var item))
                {
                    depth = Math.Max(depth,item.level);
                    foreach (var child in item.node)
                        if (!ignoreTransforms.Contains(child)) queue.Enqueue((child,item.level+1));
                }
                return depth;
            }
        }
        public Version version;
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
        public PermissionFilter collisionFilter, grabFilter, poseFilter;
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
        public Transform rootTransform;
        public float radius, height;
        public Vector3 position, size;
        public Quaternion rotation = Quaternion.identity;
        public List<string> collisionTags = new();
        public bool localOnly;
    }
    public class ContactSender : ContactBase { }
    public partial class ContactReceiver : ContactBase
    {
        public enum ReceiverType {Constant,OnEnter,Proximity}
        public ReceiverType receiverType;
        public string parameter = "";
        public bool allowSelf, allowOthers;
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
