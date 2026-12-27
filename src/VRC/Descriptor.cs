using UnityEngine;

namespace VRC.SDKBase
{
    public class VRC_AvatarDescriptor : MonoBehaviour
    {
        public enum LipSyncStyle { Default, JawFlapBone, JawFlapBlendShape, VisemeBlendShape, VisemeParameterOnly }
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
        public enum EyelidType { None, Bones, Blendshapes }
        public class CustomEyeLookSettings
        {
            public Transform leftEye, rightEye;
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
    public class VRC_PlayableLayerControl : ScriptableObject
    {
        public enum BlendableLayer { Action, FX, Gesture, Additive }
    }
    public class VRC_AnimatorLayerControl : ScriptableObject
    {
        public enum BlendableLayer { Action, FX, Gesture, Additive }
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
            public RuntimeAnimatorController animatorController;
        }
        public bool customizeAnimationLayers;
        public CustomAnimLayer[] specialAnimationLayers = [], baseAnimationLayers = [];
    }
}
