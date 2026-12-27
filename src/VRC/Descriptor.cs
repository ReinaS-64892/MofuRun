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
