using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace UnityEngine
{
    public partial class AnimationClip
    {
        internal readonly Dictionary<EditorCurveBinding,AnimationCurve> curves=new();
    }
    public partial class AnimationCurve
    {
        Keyframe[] points;
        public Keyframe[] keys
        {
            get=>(Keyframe[])points.Clone();
            set=>points=value.OrderBy(k=>k.time).ToArray();
        }
        public override bool Equals(object obj)=>obj is AnimationCurve c && points.AsSpan().SequenceEqual(c.points);
        public override int GetHashCode()
        {
            var hash=new HashCode();
            foreach(var key in points) hash.Add(key);
            return hash.ToHashCode();
        }
        public AnimationCurve(params Keyframe[] frames) => keys=frames;
        public static AnimationCurve EaseInOut(float t0,float v0,float t1,float v1)=>new(new Keyframe(t0,v0),new Keyframe(t1,v1));
        // MA uses NaN for hidden mesh sections. Computing a linear slope
        // from two such values would also turn the tangents into NaN.
        public static AnimationCurve Constant(float start,float end,float value)=>
            start==end ? new(new Keyframe(start,value)) : new(new Keyframe(start,value),new Keyframe(end,value));
        public WrapMode preWrapMode,postWrapMode;
        public static AnimationCurve Linear(float t0,float v0,float t1,float v1)
        {
            if(t0==t1)return new(new Keyframe(t0,v0));
            float slope=(v1-v0)/(t1-t0);
            return new(new(t0,v0,slope,slope),new(t1,v1,slope,slope));
        }
        public int AddKey(Keyframe key)
        {
            int index=AddKey(key.time,key.value);
            if(index>=0)points[index]=key;
            return index;
        }
        public int AddKey(float time,float value)
        {
            int index=Array.FindIndex(points,k=>k.time>=time);
            if(index<0) index=points.Length;
            if(index<points.Length && points[index].time==time) return -1;
            Array.Resize(ref points,points.Length+1);
            Array.Copy(points,index,points,index+1,points.Length-index-1);
            points[index]=new(time,value);
            return index;
        }
        public void RemoveKey(int index) { Array.Copy(points,index+1,points,index,points.Length-index-1); Array.Resize(ref points,points.Length-1); }
        internal ReadOnlySpan<Keyframe> Points=>points;
        // Unilacrum packs the two editor modes after the broken-tangent bit.
        internal void SetTangentMode(int index,int shift,AnimationUtility.TangentMode mode)
        {
            ref int flags=ref points[index].tangentMode;
            flags=(flags & ~(255<<shift)) | ((int)mode<<shift);
        }
        internal AnimationCurve Copy()
        {
            // A stored curve is already ordered. Avoid sorting all keys whenever
            // NDMF requests an independent editor copy.
            var copy=(AnimationCurve)MemberwiseClone();
            copy.points=(Keyframe[])points.Clone();
            return copy;
        }
        public int length => points.Length;
        public Keyframe this[int index] => points[index];

        public float Evaluate(float time)
        {
            if(length==0) return 0;
            if(time<=points[0].time) return points[0].value;
            int i=Array.FindIndex(points,k=>k.time>time);
            if(i<0) return points[^1].value;
            var a=points[i-1];
            var b=points[i];
            if(a.value==b.value && a.outTangent==0 && b.inTangent==0)return a.value;
            if(!float.IsFinite(a.outTangent) || !float.IsFinite(b.inTangent)) return a.value;
            float dt=b.time-a.time;
            float pos=(time-a.time)/dt;
            float right=(a.weightedMode&WeightedMode.Out)!=0 ? a.outWeight : 1f/3;
            float left=(b.weightedMode&WeightedMode.In)!=0 ? b.inWeight : 1f/3;
            static float Bezier(float a,float b,float c,float d,float t)
            {
                float s=1-t;
                return s*s*s*a+3*s*s*t*b+3*s*t*t*c+t*t*t*d;
            }
            float t=pos;
            if(right!=1f/3 || left!=1f/3)
            {
                float lo=0,hi=1;
                for(int step=0;step<24;step++)
                {
                    t=(lo+hi)*.5f;
                    if(Bezier(0,right,1-left,1,t)<pos) lo=t; else hi=t;
                }
            }
            return Bezier(a.value,a.value+dt*right*a.outTangent,b.value-dt*left*b.inTangent,b.value,t);
        }
    }
}
namespace UnityEditor
{
    public static partial class AnimationUtility
    {
        public static AnimationCurve GetEditorCurve(AnimationClip clip,EditorCurveBinding binding) =>
            clip.curves.TryGetValue(binding,out var curve) ? curve.Copy() : null;
        // Keys are held as independent numerical tangents throughout the build.
        public enum TangentMode {Free,Auto,Linear,Constant,ClampedAuto}
        public static void SetKeyBroken(AnimationCurve curve,int index,bool broken)
        {
            if(!broken) throw new NotSupportedException("Linked tangents");
        }
        public static TangentMode GetKeyLeftTangentMode(AnimationCurve curve,int index)=>
            (TangentMode)((curve[index].tangentMode>>1)&255);
        public static void SetKeyLeftTangentMode(AnimationCurve curve,int index,TangentMode mode)=>
            curve.SetTangentMode(index,1,mode);
        public static void SetKeyRightTangentMode(AnimationCurve curve,int index,TangentMode mode)=>
            curve.SetTangentMode(index,9,mode);
    }
}
namespace UnityEngine
{
    public partial class Animator
    {
        // CRC-32 of the UTF-8 property name, as stored in Unilacrum clip targets.
        public static int StringToHash(string name)
        {
            uint value=uint.MaxValue;
            foreach(byte octet in System.Text.Encoding.UTF8.GetBytes(name))
            {
                value^=octet;
                for(int i=0;i<8;i++) value=(value>>1)^((value&1)==0?0:0xedb88320u);
            }
            return unchecked((int)~value);
        }
    }
}
