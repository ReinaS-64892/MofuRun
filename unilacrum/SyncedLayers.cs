using V=Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;

namespace Unilacrum.Prefabs;

internal sealed partial class AvatarPlayback
{
    // Unilacrum normally stores each layer as an independent state table.
    // Stage a synchronized layer by source state index for animator services.
    // MofuRun writes back effective states as well as the sync metadata.
    string ControllerWithOverrides(Entry entry,V[] layers)
    {
        string key="AvatarController."+keys.Count;
        keys.Add(entry.Id,(key,"AnimatorController"));
        string owner=entry.Id.Guid;
        var source=layers.Select(l=>Int(l,"m_SyncedLayerIndex",-1)).ToArray();
        layers=layers.Select(layer=>StageLayer(layer,owner)).ToArray();
        var fields=V.Mapping(entry.Fields.Entries.Select(pair=>(pair.Key.Scalar,
            pair.Key.Scalar=="m_AnimatorLayers"?V.Sequence(layers):pair.Value)).ToArray());
        var projected=Controller(entry with {Fields=fields},key);
        var rows=projected["layers"].Children.Select((layer,i)=>
            EditorLayer(Pointer(layers[i]["m_StateMachine"],owner),layer)).ToArray();
        var clips=projected["clips"].Children.ToList();
        for(int i=0;i<layers.Length;i++)
        {
            int sync=source[i];
            if(sync<0)continue;
            if(sync>=layers.Length || source[sync]>=0)throw new InvalidDataException("Invalid synchronized layer source");
            var states=new Dictionary<Id,int>();
            var seen=new HashSet<Id>();
            void Index(Id machine)
            {
                if(!seen.Add(machine))throw new InvalidDataException("Repeated synchronized state machine");
                var record=Read(machine,"AnimatorStateMachine");
                foreach(var state in List(record.Fields,"m_ChildStates"))
                    states.Add(Pointer(state["m_State"],machine.Guid),states.Count);
                foreach(var child in List(record.Fields,"m_ChildStateMachines"))
                    Index(Pointer(child["m_StateMachine"],machine.Guid));
            }
            Index(Pointer(layers[sync]["m_StateMachine"],owner));
            // Old override rows can refer to a state on another layer.
            // They are not reachable through the current sync source.
            IEnumerable<V> Overrides(string name)=>List(layers[i],name)
                .Where(row=>states.ContainsKey(Pointer(row["m_State"],owner)));
            int State(V row)=>states[Pointer(row["m_State"],owner)];
            var motions=Overrides("m_Motions").ToDictionary(State,field=>
            {
                var motion=MotionTarget(Pointer(field["m_State"],owner),field["m_Motion"]);
                if(motion.Local!=0 && !keys.ContainsKey(motion))Prepare(Read(motion));
                return EditorMotions(motion,Motions(motion,clips,out _));
            });
            F Script(V pointer)
            {
                var id=Pointer(pointer,owner);
                if(id.Local!=0)Prepare(Read(id));
                return Ref("data","StateMachineBehaviour",Asset(id,"StateMachineBehaviour"));
            }
            var behaviours=Overrides("m_Behaviours").ToDictionary(State,field=>
                Items("behaviours","PPtr<StateMachineBehaviour>",List(field,"m_StateMachineBehaviours").Select(Script)));
            var toCopy=rows[sync]["states"].Children.Select((state,index)=>
            {
                var map=state.Children.ToDictionary(f=>f.Name);
                if(motions.TryGetValue(index,out var motion))map["motions"]=motion;
                if(behaviours.TryGetValue(index,out var scripts))map["behaviours"]=scripts;
                return F.Group("data","State",map.Values.Append(Flag("motionOverride",motion!=null))
                    .Append(Flag("behaviourOverride",scripts!=null)));
            });
            var values=rows[i].Children.ToDictionary(f=>f.Name);
            values["states"]=Items("states","State",toCopy);
            values["machines"]=rows[sync]["machines"];
            rows[i]=F.Group("data","Layer",values.Values.Append(Number("syncedLayerIndex",sync))
                .Append(Flag("syncedLayerAffectsTiming",Bool(layers[i],"m_SyncedLayerAffectsTiming"))));
        }
        root.AddSnapshot(new(key,entry.Type,[projected["name"],projected["parameters"],
            Items("layers","Layer",rows),Items("clips","PPtr<AnimationClip>",clips)]));
        return key;
    }
}
