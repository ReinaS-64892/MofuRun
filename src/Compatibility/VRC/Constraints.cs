using System.Collections.Generic;
using UnityEngine;
namespace VRC.Dynamics
{
    public struct VRCConstraintSource
    {
        public Transform SourceTransform;
        public VRCConstraintSource(Transform t,float w,Vector3 p=default,Vector3 r=default)=>(SourceTransform,Weight,ParentPositionOffset,ParentRotationOffset)=(t,w,p,r);
        public float Weight;
        public Vector3 ParentPositionOffset,ParentRotationOffset;
    }
    public abstract class VRCConstraintBase : MonoBehaviour
    {
        public List<VRCConstraintSource> Sources=new();
        public Transform TargetTransform;
        public bool IsActive,Locked,FreezeToWorld,RebakeOffsetsWhenUnfrozen;
        public int cachedExecutionGroupIndex=-1,latestValidExecutionGroupIndex=-1;
        public float GlobalWeight=1;
        public float SmoothingFactor;
        public bool SolveInLocalSpace;
    }
}
namespace VRC.Dynamics.ManagedTypes
{
    public abstract class VRCWorldUpConstraintBase:VRCConstraintBase
    {
        public Transform WorldUpTransform;
        public Vector3 RotationAtRest,RotationOffset;
    }
    public abstract class VRCAimConstraintBase:VRCWorldUpConstraintBase
    {
        public bool AffectsRotationX=true,AffectsRotationY=true,AffectsRotationZ=true;
        public Vector3 AimAxis=Vector3.forward,UpAxis=Vector3.up,WorldUpVector=Vector3.up;
        public int WorldUp;
    }
    public abstract class VRCLookAtConstraintBase:VRCWorldUpConstraintBase {public float Roll; public bool UseUpTransform;}
    public abstract class VRCParentConstraintBase:VRCConstraintBase
    {
        public Vector3 PositionAtRest,RotationAtRest;
        public bool AffectsPositionX=true,AffectsPositionY=true,AffectsPositionZ=true;
        public bool AffectsRotationX=true,AffectsRotationY=true,AffectsRotationZ=true;
    }
    public abstract class VRCPositionConstraintBase : VRCConstraintBase
    {
        public Vector3 PositionAtRest,PositionOffset;
        public bool AffectsPositionX=true,AffectsPositionY=true,AffectsPositionZ=true;
    }
    public abstract class VRCRotationConstraintBase : VRCConstraintBase
    {
        public Vector3 RotationAtRest,RotationOffset;
        public bool AffectsRotationX=true,AffectsRotationY=true,AffectsRotationZ=true;
    }
    public abstract class VRCScaleConstraintBase : VRCConstraintBase
    {
        public Vector3 ScaleAtRest=Vector3.one,ScaleOffset=Vector3.one;
        public bool AffectsScaleX=true,AffectsScaleY=true,AffectsScaleZ=true;
    }
}

namespace VRC.SDK3.Dynamics.Constraint.Components
{
    using VRC.Dynamics.ManagedTypes;
    public class VRCPositionConstraint:VRCPositionConstraintBase {}
    public class VRCRotationConstraint:VRCRotationConstraintBase {}
    public class VRCScaleConstraint:VRCScaleConstraintBase {}
    public class VRCParentConstraint:VRCParentConstraintBase {}
    public class VRCAimConstraint:VRCAimConstraintBase {}
    public class VRCLookAtConstraint:VRCLookAtConstraintBase {}
}
