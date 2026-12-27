using System;
using UnityEditor.Animations;
using V=System.Numerics.Vector2;

namespace UnityEngine;

// CPU preview interpolation only. Player snapshots keep the original blend
// type, positions, thresholds and parameters and do not bake these weights.
internal static class BlendSpace
{
    static float Cross(V a,V b)=>a.X*b.Y-a.Y*b.X;
    static float Angle(V a,V b)=>MathF.Atan2(Cross(a,b),V.Dot(a,b));

    internal static void Evaluate(BlendTreeType kind,ReadOnlySpan<ChildMotion> children,V input,Span<float> weights)
    {
        weights.Clear();
        if(children.Length==0)return;
        for(int i=0;i<children.Length;i++)
            if(input==(V)children[i].position)
            {
                weights[i]=1;
                return;
            }
        if(kind==BlendTreeType.SimpleDirectional2D)
            Directional(children,input,weights);
        else if(kind is BlendTreeType.FreeformCartesian2D or BlendTreeType.FreeformDirectional2D)
            Freeform(children,input,weights,kind==BlendTreeType.FreeformDirectional2D);
        else throw new ArgumentOutOfRangeException(nameof(kind));
    }

    // With one sample per direction the sector containing the input has
    // two boundary vectors. Use barycentric coordinates with a third
    // vertex at idle, clamping onto the outer edge beyond full speed.
    static void Directional(ReadOnlySpan<ChildMotion> children,V input,Span<float> weights)
    {
        int idle=-1,left=-1,right=-1;
        float lo=-MathF.PI,hi=MathF.PI;
        for(int i=0;i<children.Length;i++)
        {
            V p=children[i].position;
            if(p==V.Zero){idle=i;continue;}
            if(input==V.Zero)continue;
            float angle=Angle(input,p);
            if(angle<=0 && angle>lo){left=i;lo=angle;}
            if(angle>=0 && angle<hi){right=i;hi=angle;}
        }
        float remainder=1;
        if(left>=0 && right>=0 && hi-lo<MathF.PI)
        {
            V a=children[left].position,b=children[right].position;
            float area=Cross(a,b);
            if(left==right || area==0)
            {
                float amount=Math.Clamp(V.Dot(input,a)/a.LengthSquared(),0,1);
                weights[left]=amount;
                remainder-=amount;
            }
            else
            {
                float x=Math.Max(0,Cross(input,b)/area),y=Math.Max(0,Cross(a,input)/area);
                float scale=Math.Max(1,x+y);
                weights[left]=x/scale;
                weights[right]=y/scale;
                remainder=Math.Max(0,1-x-y);
            }
        }
        else if(left>=0 || right>=0)
        {
            int i=lo > -hi ? left : right;
            V a=children[i].position;
            weights[i]=Math.Clamp(V.Dot(input,a)/a.LengthSquared(),0,1);
            remainder-=weights[i];
        }

        if(idle>=0)weights[idle]=remainder;
        else for(int i=0;i<weights.Length;i++)weights[i]+=remainder/weights.Length;
    }

    // Gradient band interpolation. Each other sample bounds the weight
    // of the current sample by a linear falloff along their connecting
    // vector. The directional version compares relative speed and angle.
    // R. S. Johansen, Automated Semi-Procedural Animation for Character
    // Locomotion, chapter 6. https://runevision.com/thesis/rune_skovbo_johansen_thesis.pdf
    static void Freeform(ReadOnlySpan<ChildMotion> children,V input,Span<float> weights,bool polar)
    {
        float sum=0,closest=float.PositiveInfinity;
        int nearest=0;
        for(int i=0;i<children.Length;i++)
        {
            V a=children[i].position;
            float distance=V.DistanceSquared(input,a);
            if(distance<closest){nearest=i;closest=distance;}
            float influence=1;
            for(int j=0;j<children.Length && influence>0;j++)
            {
                V b=children[j].position;
                if(a==b)continue;
                V axis=b-a,offset=input-a;
                if(polar)
                {
                    float from=a.Length(),to=b.Length(),mean=(from+to)*.5f;
                    float arc=from==0 || to==0 ? 0 : Angle(a,b);
                    float travel=from==0 || input==V.Zero ? 0 : Angle(a,input);
                    axis=new((to-from)/mean,2*arc);
                    offset=new((input.Length()-from)/mean,2*travel);
                }
                if(axis.LengthSquared()>0)
                    influence=Math.Min(influence,1-V.Dot(offset,axis)/axis.LengthSquared());
            }
            weights[i]=Math.Max(0,influence);
            sum+=weights[i];
        }
        if(sum>0)
            for(int i=0;i<weights.Length;i++)weights[i]/=sum;
        else weights[nearest]=1;
    }
}
