using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Anatawa12.AvatarOptimizer;
using Unilacrum;
using VRC.SDK3.Avatars;
using Clip=Unilacrum.Wire.Animation;
using Channel=Unilacrum.Wire.Animation.Types.PropertyTrack;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    readonly Dictionary<(string Node,int Index),Type> convertedTracks=new();
    readonly Dictionary<(string Node,string Type),Type> convertedTypes=new();

    // A sampled constraint track indexes SceneNode.Constraints. Once its
    // constraint is converted, the target is an SDK script, addressed by a
    // bound curve. Preserve the source interpolation (linear or Hermite).
    void ConvertTracks(Clip clip)
    {
        if(convertedTypes.Count==0)return;
        foreach(var bound in clip.ImportedCurves)
        {
            if(bound.Curve==null || !oldPaths.TryGetValue(bound.Path,out var go))continue;
            if(convertedTypes.TryGetValue((go.Node.Id,bound.ComponentType),out var native) &&
                AvatarDynamicsSetup.TryGetSubstituteAnimationBinding(native,bound.Curve.Name,out var type,out var prop,out _))
            {
                bound.ComponentType=type.FullName;
                bound.Curve.Name=prop;
            }
        }
        foreach(var track in clip.Properties.ToArray())
        {
            var property=(AnimatedProperty)track.Property;
            if(!track.HasConstraintIndex && property!=AnimatedProperty.LookAtRoll)continue;
            if(!convertedTracks.TryGetValue((track.NodeId,track.HasConstraintIndex?track.ConstraintIndex:-1),out var type))continue;
            string path=Utils.RelativePath(Root.transform,Objects[track.NodeId].transform);
            string prefix=AvatarDynamicsSetup.SourcePath(track.SourceIndex);
            string suffix="."+"xyz"[((int)property-(int)AnimatedProperty.TranslationOffsetX+3)%3];
            string name=property switch
            {
                AnimatedProperty.LookAtRoll=>"Roll",
                AnimatedProperty.ConstraintWeight=>"GlobalWeight",
                AnimatedProperty.ConstraintSourceWeight=>prefix+".Weight",
                <=AnimatedProperty.TranslationOffsetZ=>(track.HasSourceIndex?prefix+".ParentPositionOffset":"PositionOffset")+suffix,
                <=AnimatedProperty.RotationOffsetZ=>(track.HasSourceIndex?prefix+".ParentRotationOffset":"RotationOffset")+suffix,
                <=AnimatedProperty.ScaleOffsetZ=>"ScaleOffset"+suffix,
                <=AnimatedProperty.AimVectorZ=>"AimAxis"+suffix,
                <=AnimatedProperty.UpVectorZ=>"UpAxis"+suffix,
                <=AnimatedProperty.WorldUpVectorZ=>"WorldUpVector"+suffix,
                _=>throw new InvalidDataException("Unknown constraint animation property "+property)
            };
            if(!clip.ImportedCurves.Any(c=>c.ComponentType==type.FullName && c.Path==path && c.Curve?.Name==name))
            {
                var curve=new AnimatorCurve(name,SampleKeys(clip,track));
                clip.ImportedCurves.Add(new BoundCurve(path,type.FullName,curve).ToWire(null));
            }
            clip.EmptyBindings=false;
            clip.Properties.Remove(track);
            Scene.Manifest.Minor=Math.Max(Scene.Manifest.Minor,55u);
        }
    }

    static IEnumerable<AnimatorKey> SampleKeys(Clip clip,Channel track)
    {
        var values=track.Samples;
        double Time(int i)=>i==values.Count-1 ? clip.Duration :
            (track.Frames.Count==0?i:track.Frames[i])/clip.FrameRate;
        float Slope(int i)=>i<0 || i>=values.Count-1 ? 0 :
            (float)((values[i+1]-values[i])/(Time(i+1)-Time(i)));
        for(int i=0;i<values.Count;i++)
            yield return track.Frames.Count==0 ? new(Time(i),values[i],Slope(i-1),Slope(i)) :
                new(Time(i),values[i],track.Slopes[i],track.Slopes[i]);
    }
}
