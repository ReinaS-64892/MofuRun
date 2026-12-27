using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;

namespace Unilacrum.Prefabs;

internal sealed partial class AvatarPlayback
{
    // Some editor curves reference components which aren't in Unilacrum's
    // default player subset. Use the regular sampler and retain their typed
    // bindings so MA can convert or retarget them during the build.
    void PrepareClip(Entry entry,int level)
    {
        var original=entry.Fields;
        var standard=new List<V>();
        var extra=new List<F>();
        float rate=Num(original,"m_SampleRate");
        foreach(var curve in List(original,"m_FloatCurves"))
        {
            string property=Str(curve,"attribute");
            var type=Int(curve,"classID");
            string script="";
            if(type==114)
            {
                var identity=Pointer(Field(curve,"script"));
                script=(identity.Guid,identity.Local) switch
                {
                    ("4ecd63eff847044b68db9453ce219299",-1427037861)=>"VRC.Core.PipelineManager",
                    ("67cc4cb7839cd3741b63733d5adf0442",542108242)=>"VRC.SDK3.Avatars.Components.VRCAvatarDescriptor",
                    ("67cc4cb7839cd3741b63733d5adf0442",1472509199)=>"VRC.SDK3.Avatars.Components.VRCRaycast",
                    ("80f1b8067b0760e4bb45023bc2e9de66",-802764141)=>"VRC.SDK3.Dynamics.Contact.Components.VRCContactSender",
                    ("80f1b8067b0760e4bb45023bc2e9de66",-1450912254)=>"VRC.SDK3.Dynamics.Contact.Components.VRCContactReceiver",
                    _=>""
                };
            }
            if(type==95 || type==1 && property=="m_IsActive" || type==137 && (property=="m_Enabled" || property.StartsWith("blendShape.",StringComparison.Ordinal))
               || type==114 && script=="")
            {
                standard.Add(curve);
                continue;
            }
            var target=new Binding(type,Hash(property),type==114 && property=="m_Enabled"?24:0,script);
            var samples=ReadKeys(curve["curve"],null,rate);
            extra.Add(Row("Curve",Text("path",Str(curve,"path")),Text("property",property),target.Target(),
                F.Scalar("keys","float4[]",Pack(samples))));
        }
        var settings=original["m_AnimationClipSettings"];
        var pose=Pointer(Field(settings,"m_AdditiveReferencePoseClip"),entry.Id.Guid);
        var events=List(original,"m_Events").ToArray();
        if(extra.Count==0 && pose.Local==0 && events.Length==0)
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
            "m_FloatCurves"=>V.Sequence(standard.ToArray()),"m_Events"=>V.Sequence(),_=>p.Value
        })).ToArray());
        var clip=Clip(entry with {Fields=fields},key);
        var curves=clip["curves"].Children.Concat(extra);
        var output=clip.Fields.Select(f=>f.Name=="curves"?Items(f.Name,"Curve",curves):f).ToList();
        if(pose.Local!=0)
        {
            if(!keys.ContainsKey(pose) && !PrepareProxy(pose))Prepare(Read(pose,"AnimationClip"),level+1);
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
        root.AddSnapshot(new(key,clip.TypeName,output));
    }
}
