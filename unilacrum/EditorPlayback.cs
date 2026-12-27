using Unilacrum.Yaml;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace Unilacrum.Prefabs;

internal sealed partial class AvatarPlayback
{
    internal IReadOnlyDictionary<string,Type> ExtraBehaviours {get;init;}=new Dictionary<string,Type>();
    internal Action<string,long,string,long>? MissingMotion {get;init;}
    readonly HashSet<Id> visited=new();
    readonly HashSet<Id> buildingOverrides=new();

    // Resolve editor-only assets before Unilacrum writes its playback tables.
    // Traverse only reachable states. Detached documents may contain stale references.
    void Prepare(Entry entry,int level=0)
    {
        if(!visited.Add(entry.Id))return;
        if(level>256)throw new InvalidDataException("Editor asset graph is too deep");
        var fields=entry.Fields;
        void Visit(V? pointer,bool motion=false)
        {
            if(pointer==null)return;
            var id=Pointer(pointer,entry.Id.Guid);
            if(id.Local==0 || visited.Contains(id) || PrepareExternalClip(id))return;
            // A missing standalone .anim behaves like an empty motion. Never
            // treat a failed import, an unknown subasset or a local link this way.
            if(motion && MissingMotion!=null && id.Local==7400000 && !files.ContainsKey(id.Guid) &&
                Guid.TryParseExact(id.Guid,"N",out var guid) && guid!=Guid.Empty)
            {
                MissingMotion(entry.Id.Guid,entry.Id.Local,id.Guid,id.Local);
                pointer["fileID"].Scalar="0";
                return;
            }
            Prepare(Read(id),level+1);
        }
        switch(entry.Type)
        {
            case "AnimatorController":
                foreach(var layer in List(fields,"m_AnimatorLayers"))
                {
                    PrepareMask(Pointer(Field(layer,"m_Mask"),entry.Id.Guid));
                    Visit(Field(layer,"m_StateMachine"));
                }
                break;
            case "AnimatorStateMachine":
                foreach(var child in List(fields,"m_ChildStateMachines"))Visit(child["m_StateMachine"]);
                foreach(var state in List(fields,"m_ChildStates"))Visit(state["m_State"]);
                foreach(var behaviour in List(fields,"m_StateMachineBehaviours"))Visit(behaviour);
                break;
            case "AnimatorState":
                Visit(Field(fields,"m_Motion"),motion:true);
                foreach(var behaviour in List(fields,"m_StateMachineBehaviours"))Visit(behaviour);
                break;
            case "BlendTree":
                foreach(var child in List(fields,"m_Childs"))Visit(child["m_Motion"],motion:true);
                break;
            case "AnimationClip":
                PrepareClip(entry,level);
                break;
            case "MonoBehaviour":
                var script=Target(entry,"m_Script");
                string key="AvatarBehaviour."+keys.Count;
                if(script.Local==11500000 && ExtraBehaviours.TryGetValue(script.Guid,out var extraType))
                {
                    keys.Add(entry.Id,(key,"StateMachineBehaviour"));
                    root.AddSnapshot(new(key,extraType.Name,fields.Entries
                        .Where(p=>!p.Key.Scalar.StartsWith("m_",StringComparison.Ordinal))
                        .Select(p=>Captured(p.Key.Scalar,p.Value)),extraType.Namespace??"",extraType.Assembly.GetName().Name??""));
                    break;
                }
                if(script==new Id("d1d979d3cedd4ddd969f414e2ea04fb8",11500000))
                {
                    keys.Add(entry.Id,(key,"StateMachineBehaviour"));
                    root.AddSnapshot(new(key,"ModularAvatarMMDLayerControl",
                        [Flag("m_DisableInMMDMode",Bool(fields,"m_DisableInMMDMode"))]));
                }
                if(script==new Id("67cc4cb7839cd3741b63733d5adf0442",1859411423))
                {
                    keys.Add(entry.Id,(key,"StateMachineBehaviour"));
                    root.AddSnapshot(new(key,"VRCAnimatorPlayAudio",fields.Entries
                        .Where(p=>!p.Key.Scalar.StartsWith("m_",StringComparison.Ordinal))
                        .Select(p=>Captured(p.Key.Scalar,p.Value)),"VRC.SDK3.Avatars.Components","VRCSDK3A"));
                }
                break;
        }
    }

    static F Captured(string name,V value)=>value.Kind switch
    {
        Kind.Scalar=>Text(name,value.Scalar),
        Kind.Sequence=>Items(name,"Record",value.Items.Select(i=>Captured("data",i))),
        Kind.Mapping=>F.Group(name,"Record",value.Entries.Select(p=>Captured(p.Key.Scalar,p.Value))),
        _=>throw new InvalidDataException("Invalid script field "+name)
    };

    // AnimatorOverrideController has no player record of its own. Resolve
    // the override list into a second immutable controller with its own key.
    string ImportController(Id id)
    {
        if(keys.TryGetValue(id,out var known))
            return known.Type=="AnimatorController"?known.Key:throw new InvalidDataException("Expected an animator controller");
        string path=resolve(id.Guid);
        if(Path.GetExtension(path).ToLowerInvariant()!=".overridecontroller")
        {
            var controller=Read(id,"AnimatorController");
            Prepare(controller);
            var layers=List(controller.Fields,"m_AnimatorLayers").ToArray();
            return ControllerWithOverrides(controller,layers);
        }
        if(buildingOverrides.Count>=128 || !buildingOverrides.Add(id))throw new InvalidDataException("Invalid override controller chain");
        using var input=File.OpenRead(path);
        var document=UnityYamlFile.Read(input).Documents.Single(d=>d.FileId==id.Local);
        var fields=V.FromDocument(YamlProtobuf.ToDocument(document))["AnimatorOverrideController"];
        var original=ImportController(Pointer(fields["m_Controller"],id.Guid));
        var data=root.Snapshots[original].Data.Clone();
        var replacements=new Dictionary<string,string>();
        foreach(var row in List(fields,"m_Clips"))
        {
            var source=Pointer(row["m_OriginalClip"],id.Guid);
            var target=Pointer(row["m_OverrideClip"],id.Guid);
            if(target.Local==0 || !keys.TryGetValue(source,out var asset))continue;
            if(!keys.ContainsKey(target) && !PrepareExternalClip(target))Prepare(Read(target,"AnimationClip"));
            replacements[asset.Key]=Asset(target,"AnimationClip");
        }
        void Replace(Wire.SnapshotField field)
        {
            if(field.ValueCase==Wire.SnapshotField.ValueOneofCase.Reference && replacements.TryGetValue(field.Reference,out var updated))
                field.Reference=updated;
            foreach(var child in field.Children)Replace(child);
        }
        foreach(var field in data.Fields)Replace(field);
        data.Fields.Single(f=>f.Name=="name").Text=Str(fields,"m_Name");
        data.Key="AvatarController."+keys.Count;
        keys.Add(id,(data.Key,"AnimatorController"));
        root.AddSnapshot(new(data));
        buildingOverrides.Remove(id);
        return data.Key;
    }
}
