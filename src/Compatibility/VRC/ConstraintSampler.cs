using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VRC.Dynamics;
using VRC.Dynamics.ManagedTypes;
using N=System.Numerics;
using WorldUp=Unilacrum.ConstraintWorldUp;

namespace MofuRun;

// This is only used for explicit Animator.Update playback. Build passes
// must see the authored pose and the original constraint components.
internal sealed class ConstraintSampler
{
    readonly State[] ordered;
    internal ConstraintSampler(Transform root)
    {
        var constraints=root.GetComponentsInChildren<VRCConstraintBase>(true);
        var byTarget=constraints.ToLookup(Target);
        var seen=new HashSet<VRCConstraintBase>();
        var result=new List<State>();
        foreach(var constraint in constraints)Visit(constraint);
        ordered=result.ToArray();

        void Visit(VRCConstraintBase constraint)
        {
            // A legacy MA smoothing rig reads its own last pose. Break
            // cycles at the first visit and run each component once.
            if(!seen.Add(constraint))return;
            VisitChain(Target(constraint).parent);
            if(constraint is VRCWorldUpConstraintBase aim && aim.WorldUpTransform!=Target(constraint))
                VisitChain(aim.WorldUpTransform);
            foreach(var source in constraint.Sources)
                if(source.SourceTransform!=Target(constraint))VisitChain(source.SourceTransform);
            result.Add(new State(constraint));
        }
        void VisitChain(Transform source)
        {
            for(var t=source;t;t=t.parent)
                foreach(var dependency in byTarget[t])Visit(dependency);
        }
    }

    static Transform Target(VRCConstraintBase c)=>c.TargetTransform?c.TargetTransform:c.transform;
    internal void Evaluate(float dt)
    {
        foreach(var state in ordered)state.Apply(dt);
    }

    readonly record struct Pose(Vector3 Position,Quaternion Rotation,Vector3 Scale)
    {
        public static Pose Local(Transform t)=>new(t.localPosition,t.localRotation,t.localScale);
        public static Pose World(Transform t)=>new(t.position,t.rotation,t.lossyScale);
        public Pose ToLocal(Transform t,bool rotates)
        {
            if(!t.parent)return this;
            var rotation=Quaternion.Inverse(t.parent.rotation)*Rotation;
            var basis=(t.parent.localToWorldMatrix*Matrix4x4.TRS(Vector3.zero,rotates ? rotation : t.localRotation,Vector3.one)).lossyScale;
            static float Divide(float v,float scale)=>scale==0 ? 0 : v/scale;
            return new(t.parent.worldToLocalMatrix.MultiplyPoint3x4(Position),rotation,
                new(Divide(Scale.x,basis.x),Divide(Scale.y,basis.y),Divide(Scale.z,basis.z)));
        }
        public static Pose Blend(Pose a,Pose b,float weight)
        {
            if(weight<=0)return a;
            if(weight>=1)return b;
            return new(N.Vector3.Lerp(a.Position,b.Position,weight),N.Quaternion.Slerp(a.Rotation,b.Rotation,weight),
                N.Vector3.Lerp(a.Scale,b.Scale,weight));
        }
    }

    sealed class State(VRCConstraintBase constraint)
    {
        Pose? frozen;
        Pose previous=Pose.Local(Target(constraint));
        Pose baseline=Pose.Local(Target(constraint));

        internal void Apply(float dt)
        {
            if(!constraint)return;
            var t=Target(constraint);
            var current=Pose.Local(t);
            // Preserve authored edits and unrelated channels without feeding
            // last frame's constrained result back into the global weight.
            if(current.Position!=previous.Position)baseline=baseline with { Position=current.Position };
            if(current.Rotation!=previous.Rotation)baseline=baseline with { Rotation=current.Rotation };
            if(current.Scale!=previous.Scale)baseline=baseline with { Scale=current.Scale };
            if(!constraint.isActiveAndEnabled || !constraint.IsActive || !constraint.Locked)
            {
                frozen=null;
                previous=baseline=current;
                return;
            }
            if(!constraint.FreezeToWorld)frozen=null;
            var desired=constraint.FreezeToWorld ?
                (frozen??=Pose.World(t)).ToLocal(t,constraint is not VRCScaleConstraintBase) : Resolve(t);
            var origin=constraint is VRCWorldUpConstraintBase aim?
                baseline with {Rotation=Quaternion.Euler(aim.RotationAtRest)}:baseline;
            var goal=Pose.Blend(origin,desired,constraint.GlobalWeight);
            if(constraint.SmoothingFactor>0)
                goal=Pose.Blend(current,goal,1-MathF.Exp(-dt/constraint.SmoothingFactor));
            static Vector3 Mask(Vector3 a,Vector3 b,bool x,bool y,bool z)=>new(x?b.x:a.x,y?b.y:a.y,z?b.z:a.z);
            void Rotate(bool x,bool y,bool z)=>t.localRotation=x&&y&&z ? goal.Rotation :
                Quaternion.Euler(Mask(current.Rotation.eulerAngles,goal.Rotation.eulerAngles,x,y,z));

            switch(constraint)
            {
                case VRCPositionConstraintBase p:
                    t.localPosition=Mask(current.Position,goal.Position,p.AffectsPositionX,p.AffectsPositionY,p.AffectsPositionZ);
                    break;
                case VRCRotationConstraintBase r:
                    Rotate(r.AffectsRotationX,r.AffectsRotationY,r.AffectsRotationZ);
                    break;
                case VRCAimConstraintBase a:
                    Rotate(a.AffectsRotationX,a.AffectsRotationY,a.AffectsRotationZ);
                    break;
                case VRCLookAtConstraintBase:
                    t.localRotation=goal.Rotation;
                    break;
                case VRCScaleConstraintBase s:
                    t.localScale=Mask(current.Scale,goal.Scale,s.AffectsScaleX,s.AffectsScaleY,s.AffectsScaleZ);
                    break;
                case VRCParentConstraintBase p:
                    t.localPosition=Mask(current.Position,goal.Position,p.AffectsPositionX,p.AffectsPositionY,p.AffectsPositionZ);
                    Rotate(p.AffectsRotationX,p.AffectsRotationY,p.AffectsRotationZ);
                    break;
            }
            previous=Pose.Local(t);
        }

        // Align one local axis with the weighted source position. A twist
        // about it then matches the two up directions in the normal plane.
        static Quaternion Aim(VRCWorldUpConstraintBase constraint,Transform t,Vector3 point)
        {
            bool local=constraint.SolveInLocalSpace;
            Vector3 Position(Transform node)=>local?node.localPosition:node.position;
            Quaternion Rotation(Transform node)=>local?node.localRotation:node.rotation;
            var toLocal=local || !t.parent?Quaternion.identity:Quaternion.Inverse(t.parent.rotation);
            var direction=(point-Position(t)).normalized;
            var aim=constraint as VRCAimConstraintBase;
            var axis=aim?.AimAxis??Vector3.forward;
            if(direction==Vector3.zero || axis.normalized==Vector3.zero)return t.localRotation;
            var up=aim?.UpAxis??Vector3.up;
            var reference=constraint.WorldUpTransform;
            var look=constraint as VRCLookAtConstraintBase;
            var mode=aim?(WorldUp)aim.WorldUp:look.UseUpTransform?WorldUp.ObjectUp:WorldUp.SceneUp;
            var worldUp=mode switch
            {
                WorldUp.ObjectUp when reference=>Position(reference)-Position(t),
                WorldUp.ObjectRotationUp when reference=>Rotation(reference)*aim.WorldUpVector,
                WorldUp.Vector=>aim.WorldUpVector,
                WorldUp.None=>Vector3.zero,
                _=>Vector3.up
            };
            var start=Rotation(t);
            var result=Quaternion.FromToRotation(start*axis,direction)*start;
            Vector3 Projected(Vector3 v)=>(v-Vector3.Project(v,direction)).normalized;
            var from=Projected(result*up);
            var to=Projected(worldUp);
            float roll=look && !look.UseUpTransform?look.Roll:0;
            if(from!=Vector3.zero && to!=Vector3.zero)
                roll+=MathF.Atan2(Vector3.Dot(direction,Vector3.Cross(from,to)),Vector3.Dot(from,to))*Mathf.Rad2Deg;
            return N.Quaternion.Normalize(toLocal*Quaternion.AngleAxis(roll,direction)*result*
                Quaternion.Euler(constraint.RotationOffset));
        }

        Pose Resolve(Transform t)
        {
            float total=0;
            var value=baseline;
            foreach(var source in constraint.Sources)
            {
                if(!source.SourceTransform || !(source.Weight>0))continue;
                var pose=constraint.SolveInLocalSpace ? Pose.Local(source.SourceTransform) : Pose.World(source.SourceTransform);
                if(constraint is VRCParentConstraintBase)
                    pose=pose with
                    {
                        Position=pose.Position+pose.Rotation*source.ParentPositionOffset,
                        Rotation=pose.Rotation*Quaternion.Euler(source.ParentRotationOffset)
                    };
                total+=source.Weight;
                value=Pose.Blend(value,pose,source.Weight/total);
            }
            if(total==0)return constraint switch
            {
                VRCPositionConstraintBase p=>baseline with { Position=p.PositionAtRest },
                VRCRotationConstraintBase r=>baseline with { Rotation=Quaternion.Euler(r.RotationAtRest) },
                VRCWorldUpConstraintBase a=>baseline with { Rotation=Quaternion.Euler(a.RotationAtRest) },
                VRCScaleConstraintBase s=>baseline with { Scale=s.ScaleAtRest },
                VRCParentConstraintBase p=>baseline with { Position=p.PositionAtRest,Rotation=Quaternion.Euler(p.RotationAtRest) },
                _=>baseline
            };
            if(constraint is VRCWorldUpConstraintBase aim)
                return baseline with {Rotation=Aim(aim,t,value.Position)};
            if(!constraint.SolveInLocalSpace)value=value.ToLocal(t,constraint is not VRCScaleConstraintBase);
            return constraint switch
            {
                VRCPositionConstraintBase p=>value with { Position=value.Position+p.PositionOffset },
                VRCRotationConstraintBase r=>value with { Rotation=value.Rotation*Quaternion.Euler(r.RotationOffset) },
                VRCScaleConstraintBase s=>value with { Scale=Vector3.Scale(value.Scale,s.ScaleOffset) },
                _=>value
            };
        }
    }
}
