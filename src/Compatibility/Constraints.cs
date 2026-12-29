using System.Collections.Generic;

namespace UnityEngine.Animations;

public struct ConstraintSource {public Transform sourceTransform;public float weight;}

public interface IConstraint
{
    int sourceCount {get;}
    ConstraintSource GetSource(int index);
    int AddSource(ConstraintSource source);
    bool constraintActive {get;set;}
    bool locked {get;set;}
    float weight {get;set;}
}

// Native field names match Unilacrum's ConstraintSnapshot projection. No
// live scene evaluation is needed to transfer these components through MA.
public abstract class Constraint:Behaviour,IConstraint
{
    public List<ConstraintSource> m_Sources=new();
    [Serialization.FormerlySerializedAs("m_IsContraintActive")]
    [Serialization.FormerlySerializedAs("m_IsConstraintActive")]
    public bool m_Active=true;
    public bool m_IsLocked=true;
    public float m_Weight=1;
    public int sourceCount=>m_Sources.Count;
    public ConstraintSource GetSource(int index)=>m_Sources[index];
    public int AddSource(ConstraintSource source)
    {
        m_Sources.Add(source);
        if(this is ParentConstraint parent)
        {
            System.Array.Resize(ref parent.m_TranslationOffsets,m_Sources.Count);
            System.Array.Resize(ref parent.m_RotationOffsets,m_Sources.Count);
        }
        return m_Sources.Count-1;
    }
    public bool constraintActive {get=>m_Active;set=>m_Active=value;}
    public bool locked {get=>m_IsLocked;set=>m_IsLocked=value;}
    public float weight {get=>m_Weight;set=>m_Weight=value;}

    // Native constraints capture signed angles to millidegree precision.
    // MA also reads Transform.localEulerAngles directly, which wraps.
    Vector3 CloneRotationAtRest()
    {
        var v=transform.localRotation.SignedEulerAngles();
        return new(System.MathF.Round(v.x,3),System.MathF.Round(v.y,3),System.MathF.Round(v.z,3));
    }

    // Object.Instantiate captures the clone's local pose even for disabled
    // or locked constraints. LookAt keeps its serialized rotation at rest.
    // Source weights, axes and offsets survive the copy unchanged.
    internal void CaptureClonePose()
    {
        switch(this)
        {
            case PositionConstraint position:
                position.m_TranslationAtRest=transform.localPosition;
                break;
            case RotationConstraint rotation:
                rotation.m_RotationAtRest=CloneRotationAtRest();
                break;
            case ScaleConstraint scale:
                scale.m_ScaleAtRest=transform.localScale;
                break;
            case ParentConstraint parent:
                parent.m_TranslationAtRest=transform.localPosition;
                parent.m_RotationAtRest=CloneRotationAtRest();
                break;
            case AimConstraint aim:
                aim.m_RotationAtRest=CloneRotationAtRest();
                break;
        }
    }
}

public class PositionConstraint:Constraint
{
    public void ActivateAndPreserveOffset()
    {
        m_TranslationAtRest=transform.localPosition;
        var sum=Vector3.zero;
        float total=0;
        foreach(var source in m_Sources)
        {
            if(!source.sourceTransform)continue;
            sum+=source.sourceTransform.position*source.weight;
            total+=source.weight;
        }
        var center=total==0 ? transform.position : sum/total;
        m_TranslationOffset=m_TranslationAtRest-(transform.parent ? transform.parent.InverseTransformPoint(center) : center);
        constraintActive=true;
        locked=true;
    }
    public Vector3 m_TranslationAtRest,m_TranslationOffset;
    public bool m_AffectTranslationX=true,m_AffectTranslationY=true,m_AffectTranslationZ=true;
}
public class ScaleConstraint:Constraint
{
    public Vector3 m_ScaleAtRest=Vector3.one,m_ScaleOffset;
    public bool m_AffectScalingX=true,m_AffectScalingY=true,m_AffectScalingZ=true;
}
public class ParentConstraint:Constraint
{
    public Vector3 m_TranslationAtRest,m_RotationAtRest;
    public Vector3[] m_TranslationOffsets=[],m_RotationOffsets=[];
    public bool m_AffectTranslationX=true,m_AffectTranslationY=true,m_AffectTranslationZ=true;
    public bool m_AffectRotationX=true,m_AffectRotationY=true,m_AffectRotationZ=true;
}
public abstract class RotationConstraintBase:Constraint
{
    public Vector3 m_RotationAtRest,m_RotationOffset;
    public bool m_AffectRotationX=true,m_AffectRotationY=true,m_AffectRotationZ=true;
}
public class RotationConstraint:RotationConstraintBase {}
public class AimConstraint:RotationConstraintBase
{
    public Vector3 m_AimVector=Vector3.forward,m_UpVector=Vector3.up,m_WorldUpVector=Vector3.up;
    public int m_UpType;
    public Transform m_WorldUpObject;
    public Transform worldUpObject=>m_WorldUpObject;
}
public class LookAtConstraint:RotationConstraintBase
{
    public float m_Roll;
    public bool m_UseUpObject;
    public Transform m_WorldUpObject;
    public Transform worldUpObject=>m_WorldUpObject;
}
