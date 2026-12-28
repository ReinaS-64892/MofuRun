using UnityEngine;

namespace VRC.SDKBase
{
    public class VRC_AvatarDescriptor : MonoBehaviour
    {
        public enum LipSyncStyle { Default, JawFlapBone, JawFlapBlendShape, VisemeBlendShape, VisemeParameterOnly,VisemeBlendShapeFaceTracking }
        public enum Viseme { sil,PP,FF,TH,DD,kk,CH,SS,nn,RR,aa,E,ih,oh,ou,Count }
        public Vector3 ViewPosition;
        public LipSyncStyle lipSync;
        public Transform lipSyncJawBone;
        public SkinnedMeshRenderer VisemeSkinnedMesh;
        public string MouthOpenBlendShapeName;
        public string[] VisemeBlendShapes = [];
    }
}
namespace VRC.SDK3.Avatars.Components
{
    public partial class VRCAvatarDescriptor : SDKBase.VRC_AvatarDescriptor
    {
        public enum EyelidType { None, Bones, Blendshapes, FaceTracking }
        public class CustomEyeLookSettings
        {
            public enum EyeGazeMode { BoneRotation, FaceTracking, Both }
            public EyeGazeMode eyeGazeMode;
            public Transform leftEye, rightEye, upperLeftEyelid, upperRightEyelid, lowerLeftEyelid, lowerRightEyelid;
            public EyelidType eyelidType;
            public SkinnedMeshRenderer eyelidsSkinnedMesh;
            public int[] eyelidsBlendshapes = [];
        }
        public bool enableEyeLook;
        public CustomEyeLookSettings customEyeLookSettings = new();
    }
}
namespace VRC.SDKBase
{
    public class VRC_PlayableLayerControl : StateMachineBehaviour
    {
        public enum BlendableLayer { Action, FX, Gesture, Additive }
        public BlendableLayer layer; public float goalWeight,blendDuration;
    }
    public class VRC_AnimatorLayerControl : StateMachineBehaviour
    {
        public enum BlendableLayer { Action, FX, Gesture, Additive }
        public BlendableLayer playable; public int layer; public float goalWeight,blendDuration;
    }
}
namespace VRC.SDK3.Avatars.Components
{
    public partial class VRCAvatarDescriptor
    {
        public enum AnimLayerType { Base, Deprecated0, Additive, Gesture, Action, FX, Sitting, TPose, IKPose }
        public struct CustomAnimLayer
        {
            public AnimLayerType type;
            public bool isDefault, isEnabled;
            public AvatarMask mask;
            public RuntimeAnimatorController animatorController;
        }
        public bool customizeAnimationLayers;
        public CustomAnimLayer[] specialAnimationLayers = [], baseAnimationLayers = [];
    }
}
namespace VRC.SDKBase
{
    public class VRC_AvatarParameterDriver : StateMachineBehaviour
    {
        public enum ChangeType { Set,Add,Random,Copy }
        public class Parameter
        {
            public string name,source;
            public string destParam,sourceParam;
            public float value,valueMin,valueMax,chance,sourceMin,sourceMax,destMin,destMax;
            public ChangeType type;
            public bool preventRepeats,convertRange;
        }
        public System.Collections.Generic.List<Parameter> parameters=new();
        public bool localOnly;
    }
}
namespace VRC.SDK3.Avatars.Components
{
    public class VRCAvatarParameterDriver:VRC.SDKBase.VRC_AvatarParameterDriver {}
    public class VRCAnimatorLayerControl:VRC.SDKBase.VRC_AnimatorLayerControl {}
    public class VRCPlayableLayerControl:VRC.SDKBase.VRC_PlayableLayerControl {}
}
namespace VRC.SDK3.Avatars.Components
{
    public class VRCHeadChop : MonoBehaviour
    {
        public class HeadChopBone
        {
            public enum ApplyCondition {AlwaysApply,VRModeOnly,NonVRModeOnly}
            public ApplyCondition applyCondition;
            public Transform transform;
            public float scaleFactor;
        }
        public float globalScaleFactor;
        public HeadChopBone[] targetBones=[];
    }
}
namespace VRC.SDKBase
{
    public class VRC_AnimatorTrackingControl : StateMachineBehaviour
    {
        public enum TrackingType { NoChange, Tracking, Animation }
        public TrackingType trackingHead,trackingLeftHand,trackingRightHand,trackingHip,trackingLeftFoot,trackingRightFoot,
            trackingLeftFingers,trackingRightFingers,trackingEyes,trackingMouth;
    }
}
namespace VRC.SDK3.Avatars.Components
{
    public class VRCAnimatorTrackingControl : SDKBase.VRC_AnimatorTrackingControl {}
    public class VRCAnimatorLocomotionControl : StateMachineBehaviour {public bool disableLocomotion;}
    public class VRCAnimatorTemporaryPoseSpace : StateMachineBehaviour {public bool enterPoseSpace,fixedDelay;public float delayTime;}
}
