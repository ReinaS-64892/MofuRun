using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;

namespace Unilacrum.Prefabs;

internal sealed partial class AvatarPlayback
{
    // Cache hits reserve the owner key first, as PrepareClip does. Resolve
    // the current build's pose key before publishing the owner's snapshot.
    partial void RestoreEditorPose(Wire.ObjectSnapshot clip,Id pose,int level)
    {
        if(!keys.ContainsKey(pose) && !PrepareExternalClip(pose))Prepare(Read(pose,"AnimationClip"),level+1);
        clip.Fields.Single(f=>f.Name=="additiveReferencePoseClip").Reference=keys[pose].Key;
    }

    internal Func<V,bool>? MissingPoseAsset { get; init; }

    // Some editor curves reference components which aren't in Unilacrum's
    // default player subset. Use the regular sampler and retain their typed
    // bindings so MA can convert or retarget them during the build.
    void PrepareClip(Entry entry,int level)
    {
        var original=entry.Fields;
        var standard=new List<V>();
        var extra=new List<F>();
        var weighted=new Dictionary<(string,string,int,string),F>();
        void SaveWeights(V source,string property,Binding binding,string? axis)
        {
            var curve=source["curve"];
            var frames=curve["m_Curve"].Items;
            if(!frames.Any(key=>Int(key,"weightedMode")!=0))return;
            var keys=ReadKeys(curve,axis,null).Zip(frames,(k,v)=>new AnimatorKey(k.Time,k.Value,k.InSlope,k.OutSlope,
                Int(v,"tangentMode"),k.Weights,k.InWeight,k.OutWeight)).ToArray();
            weighted.Add((Str(source,"path"),property,binding.Class,binding.Script),PackWeightedKeys(keys));
        }
        float rate=Num(original,"m_SampleRate");
        foreach(var curve in List(original,"m_FloatCurves"))
        {
            string property=Str(curve,"attribute");
            var type=Int(curve,"classID");
            string script=type==114 && Field(curve,"script") is {} pointer?EditorScript(pointer):"";
            if(type==95 || type==1 && property=="m_IsActive" || type==137 && (property=="m_Enabled" || property.StartsWith("blendShape.",StringComparison.Ordinal))
               || type==114 && script=="")
            {
                standard.Add(curve);
                continue;
            }
            var target=PlayerBinding(type,property,script);
            SaveWeights(curve,property,target,null);
            var samples=ReadKeys(curve["curve"],null,rate);
            extra.Add(Row("Curve",Text("path",Str(curve,"path")),Text("property",property),target.Target(),
                F.Scalar("keys","float4[]",Pack(samples))));
        }
        bool legacy=Bool(original,"m_Legacy");
        var settings=original["m_AnimationClipSettings"];
        var posePointer=Field(settings,"m_AdditiveReferencePoseClip");
        var pose=Pointer(posePointer,entry.Id.Guid);
        bool missing=posePointer!=null && pose.Local!=0 && pose.Guid!=entry.Id.Guid && !files.ContainsKey(pose.Guid) &&
            MissingPoseAsset?.Invoke(posePointer)==true;
        var events=List(original,"m_Events").ToArray();
        var numeric=original.Entries.ToDictionary(p=>p.Key.Scalar,p=>p.Value);
        numeric["m_FloatCurves"]=V.Sequence(standard.ToArray());
        foreach(var (curve,property,target,axis) in NumericCurves(numeric))SaveWeights(curve,property,target,axis);
        if(!legacy && extra.Count==0 && pose.Local==0 && events.Length==0 && weighted.Count==0)
        {
            Asset(entry.Id,"AnimationClip",entry);
            return;
        }
        string key="AvatarClip."+keys.Count;
        keys.Add(entry.Id,(key,"AnimationClip"));
        // The player table stores sampled additive values and omits events.
        // Keep the editor fields separately for NDMF's clip cloning pass.
        var fields=V.Mapping(original.Entries.Select(p=>(p.Key.Scalar,p.Key.Scalar switch
        {
            // Keep authored curves, but do not sample or serialize a missing pose.
            "m_AnimationClipSettings" when missing=>V.Mapping(settings.Entries
                .Where(f=>f.Key.Scalar is not ("m_HasAdditiveReferencePose" or "m_AdditiveReferencePoseClip"))
                .Select(f=>(f.Key.Scalar,f.Value)).ToArray()),
            "m_FloatCurves"=>V.Sequence(standard.ToArray()),"m_Events"=>V.Sequence(),
            // Reuse Unilacrum's numeric track projection for a legacy
            // Animation component. The resulting clip stays legacy-only.
            "m_Legacy"=>V.Text("0"),_=>p.Value
        })).ToArray());
        var clip=Clip(entry with {Fields=fields},key);
        var curves=clip["curves"].Children.Concat(extra).Select(row=>
        {
            if(weighted.Count==0)return row;
            var key=(row["path"].GetValue<string>(),row["property"].GetValue<string>(),
                checked((int)row["target"]["class"].GetValue<long>()),row["target"]["script"].GetValue<string>());
            return weighted.TryGetValue(key,out var keys)?F.Group(row.Name,row.TypeName,row.Children.Append(keys)):row;
        });
        var output=clip.Fields.Select(f=>f.Name=="curves"?Items(f.Name,"Curve",curves):f).ToList();
        if(legacy)output.Add(Flag("legacy",true));
        if(!missing && pose.Local!=0)
        {
            if(!keys.ContainsKey(pose) && !PrepareExternalClip(pose))Prepare(Read(pose,"AnimationClip"),level+1);
            output.Add(Ref("additiveReferencePoseClip","AnimationClip",keys[pose].Key));
            output.Add(Float("additiveReferencePoseTime",Num(settings,"m_AdditiveReferencePoseTime")));
            output.Add(Flag("hasAdditiveReferencePose",Bool(settings,"m_HasAdditiveReferencePose")));
        }
        if(events.Length!=0)
        {
            F Event(V value)
            {
                if(Pointer(Field(value,"objectReferenceParameter"),entry.Id.Guid).Local!=0)
                    throw new NotSupportedException("Animation event with an object reference");
                return Row("AnimationEvent",Float("time",Num(value,"time")),Text("functionName",Str(value,"functionName")),
                    Text("stringParameter",Str(value,"data")),Float("floatParameter",Num(value,"floatParameter")),
                    Number("intParameter",Int(value,"intParameter")),Number("messageOptions",Int(value,"messageOptions")));
            }
            output.Add(Items("events","AnimationEvent",events.Select(Event)));
        }
        var snapshot=new ObjectSnapshot(key,clip.TypeName,output);
        root.AddSnapshot(snapshot);
        if(!missing)SaveClip(entry,snapshot);
    }
}
