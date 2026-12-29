using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;

namespace Unilacrum.Prefabs;

internal sealed partial class AvatarPlayback
{
    // Playback needs only the effective weights. Animation passes also read
    // names and threshold authoring settings, including on nested trees.
    F EditorMotions(Id rootId,F motions)
    {
        if(rootId.Local==0 || keys.ContainsKey(rootId))return motions;
        var rows=motions.Children.ToArray();
        void Visit(Id id,int index)
        {
            if(id.Local==0 || keys.ContainsKey(id))return;
            var tree=Read(id,"BlendTree").Fields;
            var row=rows[index];
            rows[index]=F.Group(row.Name,row.TypeName,row.Children.Concat([
                Text("name",Str(tree,"m_Name")),Flag("automaticThresholds",Bool(tree,"m_UseAutomaticThresholds",true)),
                Float("minThreshold",Num(tree,"m_MinThreshold")),Float("maxThreshold",Num(tree,"m_MaxThreshold",1))]));
            foreach(var (node,child) in List(tree,"m_Childs").Zip(row["children"].Children))
                Visit(Pointer(node["m_Motion"],id.Guid),checked((int)child["index"].GetValue<long>()));
        }
        Visit(rootId,0);
        return Items("motions","Motion",rows);
    }

    // Walk the same state table order as AvatarPlayback.Layer.
    F EditorLayer(Id rootId,F layer)
    {
        var states=layer["states"].Children.ToArray();
        int index=0;
        void Visit(Id machine)
        {
            var record=Read(machine,"AnimatorStateMachine");
            foreach(var child in List(record.Fields,"m_ChildStates"))
            {
                var state=Read(Pointer(child["m_State"],machine.Guid),"AnimatorState");
                var motion=Target(state,"m_Motion");
                var row=states[index];
                if(motion.Local!=0 && !keys.ContainsKey(motion))
                    states[index]=F.Group(row.Name,row.TypeName,row.Children.Select(field=>
                        field.Name=="motions"?EditorMotions(motion,field):field));
                index++;
            }
            foreach(var child in List(record.Fields,"m_ChildStateMachines"))
                Visit(Pointer(child["m_StateMachine"],machine.Guid));
        }
        Visit(rootId);
        return F.Group(layer.Name,layer.TypeName,layer.Children.Select(field=>
            field.Name=="states"?Items("states","State",states):field));
    }

    // Empty and synchronized layers can have a null machine in editor YAML.
    // Project a private, empty machine without inventing states or motions.
    V StageLayer(V layer,string owner)
    {
        var fields=layer.Entries.Where(pair=>pair.Key.Scalar!="m_SyncedLayerIndex")
            .ToDictionary(pair=>pair.Key.Scalar,pair=>pair.Value);
        if(Pointer(Field(layer,"m_StateMachine"),owner).Local==0)
        {
            var objects=documents[owner];
            long local=-1;
            while(objects.ContainsKey(local))local--;
            objects.Add(local,new(new(owner,local),"AnimatorStateMachine",V.Mapping()));
            fields["m_StateMachine"]=V.Reference(local);
        }
        return V.Mapping(fields.Select(pair=>(pair.Key,pair.Value)).ToArray());
    }
}
