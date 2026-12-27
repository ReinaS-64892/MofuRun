using System.Collections.Generic;
using UnityEngine;
namespace VRC.SDK3.Avatars.Components;
public partial class VRCAvatarDescriptor
{
    public enum FaceTrackingKey { Max }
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
