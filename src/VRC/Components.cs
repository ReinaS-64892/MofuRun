using UnityEngine;

namespace VRC.Core
{
    public class PipelineSaver:MonoBehaviour {}
    public class PipelineManager:MonoBehaviour {}
}
namespace VRC.SDKBase
{
    public class VRC_SpatialAudioSource:MonoBehaviour {}
    public class VRCStation:MonoBehaviour
    {
        public Transform stationEnterPlayerLocation,stationExitPlayerLocation;
    }
}
namespace VRC.SDK3
{
    public class VRCSpatialAudioSource:SDKBase.VRC_SpatialAudioSource {}
    public class VRCTestMarker:MonoBehaviour {}
}
namespace VRC.SDK3.Avatars.Components
{
    public class VRCRaycast:MonoBehaviour
    {
        public enum RaycastComponentVersion { Version_1_0,Version_1_1 }
        public RaycastComponentVersion Version;
        public Transform RootTransform,ResultTransform;
        public string Parameter="";
        public bool ApplyRotation;
        public const string PARAM_DISTANCE="_Distance",PARAM_HIT="_Hit",PARAM_RATIO="_Ratio";
    }
}
public class ONSPAudioSource:MonoBehaviour {}
namespace VRC.SDK3.Avatars.Components
{
    public class VRCStation:SDKBase.VRCStation {}
    public class VRCImpostorSettings:MonoBehaviour
    {
        public Transform[] transformsToIgnore=[],reparentHere=[],extraChildTransforms=[];
    }
    public class VRCImpostorEnvironment:MonoBehaviour {}
}
namespace VRC.SDKBase.Validation
{
    public static class AvatarValidation
    {
        // https://creators.vrchat.com/common-components/physbones/
        public const int MAX_AVD_GLOBAL_COLLIDERS_PER_AVATAR=4;
    }
}
