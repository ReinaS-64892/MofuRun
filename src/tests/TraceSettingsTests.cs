using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Anatawa12.AvatarOptimizer;
using Unilacrum;
using static Unilacrum.ComponentValue;

internal static class TraceSettingsTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        // Unity 6000.0.67f1 + SDK 3.11.0-beta.3 report -1 for both
        // components. With AAO the root survives without becoming active.
        foreach(UnityEngine.Behaviour component in new UnityEngine.Behaviour[]{
            new VRC.SDK3.Avatars.Components.VRCAvatarDescriptor(),new VRC.Core.PipelineManager()})
        {
            check(UnityEditor.EditorUtility.GetObjectEnabled(component)==-1,"SDK component has no enable checkbox");
            component.enabled=false;
            check(UnityEditor.EditorUtility.GetObjectEnabled(component)==-1,"Disabled field does not create an enable checkbox");
        }
        var inactive=new SceneDocument().CreateGameObject("Avatar");
        inactive.Active=false;
        inactive.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
        inactive.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861);
        inactive.AddMonoBehaviour(Trace);
        inactive.CreateChild("Unused");
        var swept=run(inactive.Scene,true,[]);
        check(swept.Roots.Single().Id==inactive.Id && !swept.Roots.Single().Active && swept.Nodes.Count==1,
            "AAO keeps the inactive descriptor root and removes its unused child");

        var path=Path.Combine(directory,"trace.json");
        using var report=new StringWriter();
        var output=Console.Out;
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        var first=root.CreateChild("First");
        root.CreateChild("Second");
        root.CreateChild("Loose_end");
        root.CreateChild("Unused");
        JsonElement Build(string json,out SceneDocument built)
        {
            File.WriteAllText(path,json);
            report.GetStringBuilder().Clear();
            try
            {
                Console.SetOut(report);
                built=run(scene,true,["--trace-settings",path,"--dump-aao"]);
            }
            finally {Console.SetOut(output);}
            using var doc=JsonDocument.Parse(report.ToString());
            return doc.RootElement.GetProperty("configuration").Clone();
        }

        string defaults;
        try
        {
            Console.SetOut(report);
            check(MofuRun.CommandLine.Main(["--print-trace-settings"])==0,"Print Trace and Optimize component");
            defaults=report.ToString();
        }
        finally {Console.SetOut(output);}
        using(var template=JsonDocument.Parse(defaults))
        {
            var fields=template.RootElement;
            check(fields.GetProperty("optimizeBlendShape").GetBoolean() &&
                !fields.GetProperty("removeZeroSizedPolygons").GetBoolean() &&
                fields.GetProperty("debugOptions").GetProperty("gcDebug").GetString()=="None","AAO component defaults");
        }
        var applied=Build(defaults,out var defaultOutput);
        var plain=Build("{}",out var injected);
        check(JsonElement.DeepEquals(applied,plain) && defaultOutput.Nodes.Count==injected.Nodes.Count,
            "Generated settings reproduce defaults");

        var settings=Build("""
            {"preserveEndBone":true,"debugOptions":{"exclusions":["Second"]}}
            """,out var result);
        var avatar=result.Roots.Single();
        check(avatar.Find("Second")!=null && avatar.Find("Loose_end")!=null && avatar.Find("First")==null &&
            avatar.Find("Unused")==null && !avatar.Components.Any(),"Trace settings inject and consume the upstream component");
        var flags=settings.GetProperty("flags");
        check(flags.GetProperty("OptimizeTexture").GetBoolean() && flags.GetProperty("SweepComponents").GetBoolean() &&
            settings.GetProperty("exclusions")[0].GetString()=="Second","Unspecified AAO defaults");

        root.AddMonoBehaviour(Trace,("optimizeTexture",Text("0")),("preserveEndBone",Text("1")),
            ("debugOptions",Mapping(("exclusions",Sequence(first.GameObjectReference)),("skipMergeMaterials",Text("1")))));
        settings=Build("""
            {"preserveEndBone":false,"debugOptions":{"skipMergePhysBones":true}}
            """,out result);
        flags=settings.GetProperty("flags");
        avatar=result.Roots.Single();
        check(avatar.Find("First")!=null && avatar.Find("Loose_end")==null && avatar.Find("Second")==null &&
            !flags.GetProperty("MergeMaterials").GetBoolean() && !flags.GetProperty("MergePhysBones").GetBoolean() &&
            !flags.GetProperty("OptimizeTexture").GetBoolean(),"Only specified Trace fields are overridden");

        // MA removes unreferenced empty transforms first but keeps *_end.
        // With AAO sweep disabled, Loose_end survives even with preserveEndBone off.
        var duplicate=root.CreateChild("First");
        var debug=typeof(TraceAndOptimize.DebugOptions).GetFields().Where(f=>f.FieldType==typeof(bool))
            .ToDictionary(f=>f.Name,f=>(object)true);
        debug["exclusions"]=new[]{new {nodeId=duplicate.Id}};
        debug["gcDebug"]="AfterGcComponents";
        settings=Build(JsonSerializer.Serialize(new{debugOptions=debug,removeZeroSizedPolygons=true,
            mergeSkinnedMesh=true,optimizeAnimator=true,optimizePhysBone=true,optimizeTexture=true,
            removeUnusedObjects=true,optimizeBlendShape=true,allowShuffleMaterialSlots=false,
            preserveEndBone=false,mmdWorldCompatibility=false}),out result);
        string[] enabled=["OptimizeAnimator","MergeSkinnedMesh","OptimizeTexture","RemoveZeroSizedPolygon"];
        var actual=settings.GetProperty("flags").EnumerateObject().Where(p=>p.Value.ValueKind==JsonValueKind.True);
        check(actual.Select(p=>p.Name).Order().SequenceEqual(enabled.Order()) &&
            settings.GetProperty("flags").GetProperty("GCDebug").GetInt32()==50 &&
            result.Nodes.Any(n=>n.Name=="Loose_end") && result.Nodes.All(n=>n.Name!="Unused"),"Every AAO debug switch reaches the upstream configuration");
        settings=Build(JsonSerializer.Serialize(new{debugOptions=new{exclusions=new[]{new{nodeId=duplicate.Id}}}}),out result);
        check(result.Nodes.Single(n=>n.Name=="First").Id==duplicate.Id,"Unambiguous exclusions by node ID");

        foreach(string invalid in new[]{
            "[]","{ \"optimizeTexture\": 0 }","{ \"typo\": false }",
            "{ \"debugOptions\": { \"exclusions\": [\"First\"] } }",
            "{ \"debugOptions\": { \"exclusions\": [\"Missing\"] } }",
            "{ \"debugOptions\": { \"gcDebug\": \"Unknown\" } }",
            "{ \"removeUnusedObjects\": true, \"removeUnusedObjects\": false }"})
        {
            File.WriteAllText(path,invalid);
            run(scene,false,["--trace-settings",path]);
        }
    }
}
