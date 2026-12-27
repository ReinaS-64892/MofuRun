using System.Collections.Generic;
using UnityEngine;
namespace VRC.Dynamics
{
    public struct VRCConstraintSource
    {
        public Transform SourceTransform;
        public VRCConstraintSource(Transform t,float w,Vector3 p,Vector3 r)=>(SourceTransform,Weight,ParentPositionOffset,ParentRotationOffset)=(t,w,p,r);
        public float Weight;
        public Vector3 ParentPositionOffset,ParentRotationOffset;
    }
    public abstract class VRCConstraintBase : Behaviour
    {
        public List<VRCConstraintSource> Sources=new();
        public Transform TargetTransform;
        public bool IsActive,Locked,FreezeToWorld;
        public float GlobalWeight=1;
        public float SmoothingFactor;
        public bool SolveInLocalSpace;
    }
}
namespace VRC.SDK3.Dynamics.Constraint.Components
{
    public class VRCParentConstraint : VRC.Dynamics.VRCConstraintBase {}
}
namespace VRC.SDK3.Dynamics.Constraint.Components
{
    public class VRCPositionConstraint : VRC.Dynamics.VRCConstraintBase
    {
        public Vector3 PositionAtRest,PositionOffset;
        public bool AffectsPositionX=true,AffectsPositionY=true,AffectsPositionZ=true;
    }
    public class VRCRotationConstraint : VRC.Dynamics.VRCConstraintBase
    {
        public Vector3 RotationAtRest,RotationOffset;
        public bool AffectsRotationX=true,AffectsRotationY=true,AffectsRotationZ=true;
    }
    public class VRCScaleConstraint : VRC.Dynamics.VRCConstraintBase
    {
        public Vector3 ScaleAtRest,ScaleOffset=Vector3.one;
        public bool AffectsScaleX=true,AffectsScaleY=true,AffectsScaleZ=true;
    }
}
