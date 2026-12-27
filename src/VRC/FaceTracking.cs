using System.Collections.Generic;
using UnityEngine;
namespace VRC.SDK3.Avatars.Components;
public partial class VRCAvatarDescriptor
{
    // Key order follows the AAO public enum compatibility tests.
    public enum FaceTrackingKey
    {
        EyeLookOutRight,EyeLookInRight,EyeLookUpRight,EyeLookDownRight,EyeLookOutLeft,
        EyeLookInLeft,EyeLookUpLeft,EyeLookDownLeft,EyeClosedRight,EyeClosedLeft,
        EyeDilationRight,EyeDilationLeft,EyeConstrictRight,EyeConstrictLeft,EyeSquintRight,
        EyeSquintLeft,EyeWideRight,EyeWideLeft,BrowPinchRight,BrowPinchLeft,
        BrowLowererRight,BrowLowererLeft,BrowInnerUpRight,BrowInnerUpLeft,BrowOuterUpRight,
        BrowOuterUpLeft,NasalDilationRight,NasalDilationLeft,NasalConstrictRight,NasalConstrictLeft,
        CheekSquintRight,CheekSquintLeft,CheekPuffRight,CheekPuffLeft,CheekSuckRight,
        CheekSuckLeft,JawOpen,JawRight,JawLeft,JawForward,
        JawBackward,JawClench,JawMandibleRaise,MouthClosed,LipSuckUpperRight,
        LipSuckUpperLeft,LipSuckLowerRight,LipSuckLowerLeft,LipSuckCornerRight,LipSuckCornerLeft,
        LipFunnelUpperRight,LipFunnelUpperLeft,LipFunnelLowerRight,LipFunnelLowerLeft,LipPuckerUpperRight,
        LipPuckerUpperLeft,LipPuckerLowerRight,LipPuckerLowerLeft,MouthUpperUpRight,MouthUpperUpLeft,
        MouthUpperDeepenRight,MouthUpperDeepenLeft,NoseSneerRight,NoseSneerLeft,MouthLowerDownRight,
        MouthLowerDownLeft,MouthUpperRight,MouthUpperLeft,MouthLowerRight,MouthLowerLeft,
        MouthCornerPullRight,MouthCornerPullLeft,MouthCornerSlantRight,MouthCornerSlantLeft,MouthFrownRight,
        MouthFrownLeft,MouthStretchRight,MouthStretchLeft,MouthDimpleRight,MouthDimpleLeft,
        MouthRaiserUpper,MouthRaiserLower,MouthPressRight,MouthPressLeft,MouthTightenerRight,
        MouthTightenerLeft,TongueOut,TongueUp,TongueDown,TongueRight,
        TongueLeft,TongueRoll,TongueBendDown,TongueCurlUp,TongueSquish,
        TongueFlat,TongueTwistRight,TongueTwistLeft,SoftPalateClose,ThroatSwallow,
        NeckFlexRight,NeckFlexLeft,Max,
    }
    // Conservatively preserve all configured keys during dependency analysis.
    public static bool IsBasicFaceTrackingKey(FaceTrackingKey key)=>key>=0 && key<FaceTrackingKey.Max;
    public enum ParameterBehaviorCombineMode { Add, Multiply, Max, Min, Custom }
    public enum ParameterBehaviorTargetMode { ForwardToAnimator, ApplyToBlendshape, ApplyBlendSetWeight, LimitBlendshapeMin, LimitBlendshapeMax }
    public enum VisemeDampenMode { None,DampenVisemes,DampenTracking }
    public class FaceTrackingBlendshapesSet
    {
        public string setName;
        public float setWeight;
        public string[] faceTrackingBlendshapeNames=[], visemeBlendshapeNames=[];
        public float[] faceTrackingBlendshapeMultipliers=[],visemeBlendshapeMultipliers=[];
    }
    public class FaceTrackingParameterBehavior
    {
        public ParameterBehaviorTargetMode targetMode;
        public string outputParameterName,targetBlendSetName,targetBlendshapeName,weightBlendSetName;
        public int[] inputTrackingKeys=[];
        public string[] inputTrackingKeyNames=[];
        public bool[] inputInverted=[];
        public ParameterBehaviorCombineMode combineMode;
        public string customExpression;
    }
    public bool useAllTrackingKeys;
    public bool enableFaceTracking;
    public const int FaceTrackingVisemeInputStart=(int)FaceTrackingKey.Max;
    public static string GetFaceTrackingVisemeInputName(Viseme index)=>((Viseme)index).ToString();
    public VisemeDampenMode visemeDampenMode;
    public float visemeDampenAmount;
    public List<SkinnedMeshRenderer> faceTrackingMeshes=new();
    public List<FaceTrackingBlendshapesSet> faceTrackingBlendshapesSetList=new();
    public List<FaceTrackingParameterBehavior> faceTrackingParameterBehaviors=new();
}
