using UnityEngine;

namespace VRC.Core
{
    public static class GameObjectExtensions
    {
        public static T GetOrAddComponent<T>(this GameObject obj) where T:Component =>
            obj.GetComponent<T>() ?? obj.AddComponent<T>();
    }
    public class PipelineSaver:MonoBehaviour {}
    public class PipelineManager:MonoBehaviour {public string blueprintId;}
}
namespace VRC.SDKBase
{
    public class VRC_SpatialAudioSource:MonoBehaviour
    {
        public float Gain,Far,Near,VolumetricRadius;
        public bool EnableSpatialization,UseAudioSourceVolumeCurve;
    }
    public class VRCStation:MonoBehaviour
    {
        // https://creators.vrchat.com/worlds/components/vrc_station/
        public enum Mobility { Mobile, Immobilize, ImmobilizeForVehicle }
        public Mobility PlayerMobility;
        public bool canUseStationFromStation,disableStationExit,seated;
        public RuntimeAnimatorController animatorController;
        public Transform stationEnterPlayerLocation,stationExitPlayerLocation;
    }
}
namespace VRC.SDK3
{
    public class VRCTestMarker:MonoBehaviour {}
}
namespace VRC.SDK3.Avatars.Components
{
    // The selected input is already the avatar to build. The SDK's cross-platform
    // upload selection is authoring metadata and has no player layout.
    public sealed class VRCPerPlatformOverrides:MonoBehaviour,SDKBase.IEditorOnly {}
    public class VRCRaycast:MonoBehaviour
    {
        public enum RaycastComponentVersion { Version_1_0,Version_1_1 }
        public RaycastComponentVersion version;
        public Transform rootTransform,resultTransform;
        public Vector3 raycastDirection=Vector3.forward,alignmentAxis=Vector3.up;
        public float distance=10;
        public bool applyTransformScale;
        public int collisionMode,behaviorOnMiss;
        public LayerMask customCollisionLayers;
        public string parameter="";
        public bool applyRotation,param_HitValue;
        public float param_RatioValue,param_DistanceValue;
        public RaycastComponentVersion Version=>version;
        public Transform RootTransform=>rootTransform;
        public Transform ResultTransform=>resultTransform;
        public string Parameter {get=>parameter;set=>parameter=value;}
        public bool ApplyRotation=>applyRotation;
        public const string PARAM_DISTANCE="_Distance",PARAM_HIT="_Hit",PARAM_RATIO="_Ratio";
    }
}
public class ONSPAudioSource:MonoBehaviour {}
namespace VRC.SDK3.Avatars.Components
{
    public class VRCStation:SDKBase.VRCStation {}
    public class VRCSpatialAudioSource:SDKBase.VRC_SpatialAudioSource {}
    public class VRCImpostorSettings:MonoBehaviour
    {
        public Transform[] transformsToIgnore=[],reparentHere=[],extraChildTransforms=[];
    }
    public class VRCImpostorEnvironment:MonoBehaviour {}
}
namespace VRC.SDKBase.Validation
{
    public static partial class AvatarValidation
    {
        // https://creators.vrchat.com/common-components/physbones/
        public const int MAX_AVD_GLOBAL_COLLIDERS_PER_AVATAR=4;
    }
}

// The headless platform never offers the SDK control panel.
public class VRCSdkControlPanel {}
