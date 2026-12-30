using System;
using System.Linq;
using System.IO;
using Unilacrum;
using Unilacrum.AssetBundle;
using static Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;

static class DynamicsTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    const string Merge="2650884bd6834672915418cf56ffbfde";
    const string Physics="2a2c05204084d904aa4945ccff20d8e5";
    public static void ExternalInputs(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var path=Path.Combine(dir.FullName,"osc.asset");
            File.WriteAllText(path+".meta","guid: 11223344556677881122334455667788\n");
            File.WriteAllText(path,"""
                %YAML 1.1
                %TAG !u! tag:unity3d.com,2011:
                --- !u!114 &11400000
                MonoBehaviour:
                  m_Script: {fileID: 11500000, guid: 672cf279ebc041f5b87addc7c6c980bb, type: 3}
                  m_Name: External
                  parametersReadByExternalTools:
                  - name: MyAccessory
                    matchMode: 0
                  - name: Custom[0-9]+
                    matchMode: 1
                """);
            var options=Path.Combine(dir.FullName,"settings.asset");
            File.WriteAllText(options+".meta","guid: f88c024a2bc746bab58d053be7cf641a\n");
            File.WriteAllText(options,"""
                %YAML 1.1
                %TAG !u! tag:unity3d.com,2011:
                --- !u!114 &11400000
                MonoBehaviour:
                  m_Script: {fileID: 11500000, guid: 5b939ba61a614579a09f92f8eec938cd, type: 3}
                  platformQualifiedName: org.example.fixture
                  experimentalPlatformSettingsVersion: 1
                  removeUnusedObjects: 0
                """);
            foreach(var target in new[]{"org.example.fixture","org.example.other","nadena.dev.ndmf.generic"})
            {
                var scene=new SceneDocument();
                var root=scene.CreateGameObject("Avatar");
                root.CreateChild("Unused").AddMonoBehaviour("80f1b8067b0760e4bb45023bc2e9de66",-1450912254,("parameter",Text("Unused")));
                var output=run(scene,true,[target,"--trace-and-optimize","--assets",dir.FullName]);
                check((output.Roots.Single().Find("Unused")!=null)==(target=="org.example.fixture"),
                    "T&O platform settings "+target);
            }
            var project=Path.Combine(dir.FullName,"AvatarOptimizerSettings.asset");
            File.WriteAllText(project,"""
                %YAML 1.1
                %TAG !u! tag:unity3d.com,2011:
                --- !u!114 &1
                MonoBehaviour:
                  m_Script: {fileID: 11500000, guid: a34c50150bcef4c5483293e67cdcd48d, type: 3}
                  ignoredComponents:
                  - {fileID: -12345, guid: aaccbbddddbbbbccaa00009999444333, type: 3}
                  - {fileID: 0}
                """);
            foreach(bool ignored in new[]{false,true,false})
            {
                var input=new SceneDocument();
                var root=input.CreateGameObject("Avatar");
                var used=root.CreateChild("Referenced");
                var optional=root.CreateChild("Optional");
                const string extension="aaccbbddddbbbbccaa00009999444333";
                root.AddMonoBehaviour(Trace);
                root.CreateChild("Ignored").AddMonoBehaviour(extension,-12345,("link",optional.TransformReference));
                root.CreateChild("SameAssembly").AddMonoBehaviour(extension,12345,("link",used.TransformReference));
                root.CreateChild("OtherAssembly").AddMonoBehaviour("aaccbbddddbbbbccaa00009999444334",-12345);
                var result=run(input,true,ignored?["--aao-settings",project]:[]).Roots.Single();
                check((result.Find("Ignored")==null)==ignored && (result.Find("Optional")==null)==ignored &&
                    result.Find("Referenced")!=null && result.Find("SameAssembly")!=null && result.Find("OtherAssembly")!=null,
                    "T&O project ignore list only matches exact script IDs in this build");
                if(ignored)run(input,false,["--aao-settings",path]);
            }
            foreach(bool external in new[]{false,true,false})
            {
                var input=new SceneDocument();
                var root=input.CreateGameObject("Avatar");
                root.AddMonoBehaviour(Trace);
                foreach(var name in new[]{"Custom01","MyAccessory","CustomXY","Unused","bOSC_v1_Signal","output01"})
                    root.CreateChild(name).AddMonoBehaviour("80f1b8067b0760e4bb45023bc2e9de66",-1450912254,("parameter",Text(name)));
                root.CreateChild("BuildHelper").AddMonoBehaviour("2efed2fd1a16dec49b4612e16363e973");
                root.CreateChild("UserScript").AddMonoBehaviour("2efed2fd1a16dec49b4612e16363e974");
                var result=run(input,true,external?["--assets",dir.FullName]:[]).Roots.Single();
                check(result.Find("Unused")==null && result.Find("CustomXY")==null &&
                    (result.Find("MyAccessory")!=null)==external && (result.Find("Custom01")!=null)==external,
                    "T&O project OSC parameter rules and build isolation");
                check(result.Find("bOSC_v1_Signal")!=null && result.Find("output01")!=null,
                    "T&O bundled regex and exact OSC rules");
                check(result.Find("BuildHelper")==null && result.Find("UserScript")!=null,
                    "AAO meaningless components are scoped to a single GUID");
            }
        }
        finally {dir.Delete(true);}
    }
    public static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            var strand=root.CreateChild("Strand");
            strand.CreateChild("Tip");
            strand.AddMonoBehaviour(Physics,1661641543,
                ("grabFilter",Mapping(("allowOthers",Text("0")))),
                ("poseFilter",Mapping(("contentTypes",Text("0")))));
            var result=run(scene,true);
            var binding=new MofuRun.SceneBinding(result);
            var pb=binding.Root.GetComponentsInChildren<VRC.Dynamics.VRCPhysBoneBase>(true).Single();
            check(pb.collisionFilter.allowSelf && pb.collisionFilter.allowOthers &&
                (int)pb.collisionFilter.contentTypes==-1 && (int)pb.grabFilter.contentTypes==-1 &&
                !pb.grabFilter.allowOthers && pb.grabFilter.allowSelf && (int)pb.poseFilter.contentTypes==0,
                "PhysBone missing and explicit permission fields survive build and reload");
        }
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            // The only reader of the advanced contact parameter is the
            // expression generated by MA. There is no animator to inspect yet.
            root.AddMonoBehaviour(Trace);
            root.AddMonoBehaviour("71a96d4ea0c344f39e277d82035bf9bd",("parameters",Sequence(
                Mapping(("nameOrPrefix",Text("Touch_SenderLocalPositionY")),("syncType",Text("2"))),
                Mapping(("nameOrPrefix",Text("Hair_Angle")),("syncType",Text("2"))))));
            foreach(var name in new[]{"Touch","UnusedContact"})
                root.CreateChild(name).AddMonoBehaviour("80f1b8067b0760e4bb45023bc2e9de66",-1450912254,
                    ("parameter",Text(name)),("advancedParameters",Text("2")));
            foreach(var name in new[]{"Hair","UnusedBone"})
            {
                var bone=root.CreateChild(name);
                bone.CreateChild("Tip").LocalPosition=System.Numerics.Vector3.UnitY;
                bone.AddMonoBehaviour(Physics,1661641543,("parameter",Text(name)));
            }
            var built=run(scene,true).Roots.Single();
            check(built.Find("Touch")?.Components.Count==1 && built.Find("UnusedContact")==null,
                "T&O advanced contact parameter reachability");
            check(built.Find("Hair")?.Components.Count==1 && built.Find("UnusedBone")==null &&
                (built.Find("Hair/Tip")!=null || built.Find("Hair").Components.Single().Properties["endpointPosition"]["y"].Scalar=="1"),
                "T&O PhysBone parameter reachability");
        }
        foreach(bool raw in new[]{false,true})
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            root.AddMonoBehaviour(Trace);
            root.AddMonoBehaviour("71a96d4ea0c344f39e277d82035bf9bd",("parameters",Sequence(
                Mapping(("nameOrPrefix",Text("Hair_Angle")),("syncType",Text("2"))))));
            var hair=root.CreateChild("Hair");
            var unused=root.CreateChild("Unused");
            var owners=new[]{hair,unused};
            foreach(var node in owners)
            {
                node.CreateChild("Tip").LocalPosition=System.Numerics.Vector3.UnitY;
                if(raw)node.AddMonoBehaviour(Physics,1661641543,("parameter",Text(node.Name)));
                else node.AddSnapshot(AvatarScriptBuilder.Build("AvatarComponent."+node.Name,"VRCPhysBone",
                    Mapping(("parameter",Text(node.Name)),("rootTransform",Reference(1))),(_,_)=>node.Id));
            }
            if(raw)
                root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("networkIDs",Sequence(
                    owners.Select((n,i)=>Mapping(("gameObject",n.GameObjectReference),("ID",Text((25+i).ToString())))).ToArray())));
            else
                root.AddSnapshot(new("AvatarDescriptor","VRCAvatarDescriptor",[
                    F.Group("networkIDs","NetworkIDPair",owners.Select((n,i)=>F.Group("data","NetworkIDPair",[
                        F.Reference("gameObject","PPtr<$GameObject>",n.Id),F.Scalar("ID","int",25+i),
                        F.Group("SerializedTypeNames","vector",[],"string")])),"NetworkIDPair")]));
            var result=run(scene,true);
            var built=result.Roots.Single();
            check(built.Find("Unused")==null && built.Find("Hair")!=null,"Network IDs must not keep an unused PhysBone alive");
            if(raw)check(built.Components.Single().Properties["networkIDs"].Items.Single()["ID"].Scalar=="25","Retain raw network ID");
            else
            {
                var pair=built.Snapshots["AvatarDescriptor"]["networkIDs"].Children.Single();
                check(pair["gameObject"].GetValue<string>()==hair.Id && pair["ID"].GetValue<long>()==25,"Retain typed network ID");
                PlaybackTests.Bundle(result);
            }
            run(result,true);
        }
        foreach(bool external in new[]{false,true})
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            root.AddMonoBehaviour(Trace);
            var strand=root.CreateChild("Strand");
            strand.AddMonoBehaviour(Physics,1661641543,("maxStretch",Text("1")),
                ("ignoreOtherPhysBones",Text("1")));
            var stop=strand.CreateChild("Bend").CreateChild("Stop");
            var owner=external ? root.CreateChild("Driver") : stop;
            owner.AddMonoBehaviour(Physics,1661641543,("rootTransform",stop.TransformReference)).SetField("m_Enabled",Text("0"));
            var mesh=stop.CreateChild("Tip");
            scene.AddMaterial("base",System.Numerics.Vector3.One);
            scene.AddMesh("tri",[new(0,0,0),new(1,0,0),new(0,1,0)],[0,1,2],null);
            mesh.MeshId="tri";
            mesh.MaterialId="base";
            mesh.SetDeformation([new(mesh.Id,System.Numerics.Matrix4x4.Identity)],
                [new(0,0,1),new(1,0,1),new(2,0,1)],[],mesh.Id);
            var result=run(scene,true);
            // AAO may merge Stop into the renderer. Verify the remapped
            // reference by reloading it and walking the resulting chain.
            var binding=new MofuRun.SceneBinding(result);
            var pb=binding.Root.GetComponentsInChildren<VRC.Dynamics.VRCPhysBoneBase>(true).Single();
            pb.InitTransforms(true);
            check(pb.bones.Select(b=>b.transform.name).SequenceEqual(["Strand","Bend"]) &&
                pb.ignoreTransforms.Single().parent==pb.bones.Last().transform,
                "T&O preserves the end of a chain when removing a disabled child PhysBone");
            run(result,true);
        }
        foreach(var mode in new[]{"same","differentRadius","inactive","skipMerge","disabled"})
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            root.AddMonoBehaviour(Trace,("removeUnusedObjects",Text("0")),("optimizePhysBone",Text(mode=="disabled"?"0":"1")),
                ("debugOptions",Mapping(("skipMergePhysBones",Text("1")),
                    ("skipMergePhysBoneCollider",Text(mode=="skipMerge"?"1":"0")))));
            for(int i=0;i<2;i++)
            {
                var c=root.CreateChild("Bounds"+i).AddMonoBehaviour(Physics,-1631200402,
                    ("radius",Text(mode=="differentRadius" && i==1?"0.5":"0.2")));
                if(mode=="inactive" && i==1)c.SetField("m_Enabled",Text("0"));
                var hair=root.CreateChild("Hair"+i);
                hair.CreateChild("End").LocalPosition=System.Numerics.Vector3.UnitY;
                hair.AddMonoBehaviour(Physics,1661641543,("colliders",Sequence(c.Reference)),("allowCollision",Text("1")));
            }
            var built=run(scene,true);
            for(int i=0;i<2;i++)
            {
                if(i==1)built=run(built,true);
                var colliders=built.Nodes.Where(n=>n.Name.StartsWith("Bounds")).SelectMany(n=>n.Components)
                    .Select(c=>c.Reference["fileID"].Scalar).ToHashSet();
                var links=built.Nodes.Where(n=>n.Name.StartsWith("Hair")).SelectMany(n=>n.Components)
                    .Select(c=>c.Properties["colliders"].Items.Single()["fileID"].Scalar).ToArray();
                check(links.Length==2 && colliders.Count==(mode=="same"?1:2) && colliders.SetEquals(links),
                    "Trace PhysBone collider sharing and reference rewrite "+mode);
            }
        }
        {
            var scene=new SceneDocument();
            var avatar=scene.CreateGameObject("Avatar");
            var hair=avatar.CreateChild("Hair");
            var refs=Enumerable.Range(0,2).Select(i=>
            {
                var strand=hair.CreateChild("Strand"+i);
                strand.CreateChild("Bend").CreateChild("Tip");
                return strand.AddMonoBehaviour(Physics,1661641543,("limitType",Text("1")),
                    ("limitRotation",Mapping(("x",Text("10")),("y",Text("5")),("z",Text("0"))))).Reference;
            }).ToArray();
            avatar.CreateChild("Merged").AddMonoBehaviour(Merge,
                ("limitRotationConfig",Mapping(("override",Text("2")))),
                ("componentsSet",Mapping(("mainSet",Sequence(refs)))));
            var result=run(scene,true);
            check(result.Nodes.Count(n=>n.Name.EndsWith(" (AAO Merge Proxy)"))==6,
                "AAO uses the initialized PhysBone chain length after reparenting both strands");
        }
        foreach(var test in new[]{"same","different-pull","different-list","different-parent","single"})
        {
            var scene=new SceneDocument();
            var avatar=scene.CreateGameObject("Avatar");
            var hair=avatar.CreateChild("Hair");
            var collider=avatar.CreateChild("Collider").AddMonoBehaviour(Physics,-1631200402);
            var refs=Enumerable.Range(0,test=="single"?1:2).Select(i=>
            {
                var parent=i==1 && test=="different-parent"?avatar:hair;
                var strand=parent.CreateChild("Strand"+i);
                strand.CreateChild("Tip");
                return strand.AddMonoBehaviour(Physics,1661641543,("pull",Text(i==1 && test=="different-pull"?".9":".5")),
                    ("colliders",i==1 && test=="different-list"?Sequence():Sequence(collider.Reference))).Reference;
            }).ToArray();
            avatar.CreateChild("Merged").AddMonoBehaviour(Merge,("componentsSet",Mapping(("mainSet",Sequence(refs)))));
            var output=run(scene,test=="same");
            if(output!=null)
                check(output.Nodes.SelectMany(n=>n.Components).Any(c=>c.Properties.Values("colliders").Any(f=>f.Items.Count()==1)),
                    "AAO accepts identical PhysBone collider lists");
        }
        foreach(bool typedBone in new[]{false,true})
        {
            var scene=new SceneDocument();
            var avatar=scene.CreateGameObject("Avatar");
            var hair=avatar.CreateChild("Hair");
            var left=hair.CreateChild("Left");
            var right=hair.CreateChild("Right");
            left.CreateChild("Tip");
            right.CreateChild("Tip");
            var collider=avatar.CreateChild("Collider");
            const string colliderKey="AvatarComponent.8";
            const string rightKey="AvatarComponent.9";
            collider.AddSnapshot(new ObjectSnapshot(colliderKey,"VRCPhysBoneCollider",[]));
            ComponentValue Key(string id)=>Mapping(("$snapshot",Text(id)));
            ComponentValue Bone(SceneNode node)=>node.AddMonoBehaviour(Physics,1661641543,
                ("spring",Text(".3")),("colliders",Sequence(Key(colliderKey)))).Reference;
            var a=Bone(left);
            var b=typedBone?Key(rightKey):Bone(right);
            if(typedBone)right.AddSnapshot(new ObjectSnapshot(rightKey,"VRCPhysBone",[
                F.Scalar("spring","float",.3f),
                F.Group("colliders","vector",[F.Reference("data","PPtr<$VRCPhysBoneColliderBase>",colliderKey)],"PPtr<$VRCPhysBoneColliderBase>")]));
            avatar.CreateChild("Merged").AddMonoBehaviour(Merge,("componentsSet",Mapping(("mainSet",Sequence(a,b)))));
            avatar.AddMonoBehaviour("25ae99b4e0fa4588bb8961d5ca7921ba",("inputs",Sequence(a,b)));
            var result=run(run(scene,true),true);
            var root=result.Roots.Single();
            var links=root.Components.Single().Properties["inputs"].Items.ToArray();
            var merged=root.Find("Merged");
            if(typedBone)
            {
                var snapshot=merged.Snapshots.Values.Single(s=>s.TypeName=="VRCPhysBone");
                check(snapshot["colliders"].Children.Single().GetValue<string>()==colliderKey &&
                    links.All(ptr=>ptr["$snapshot"].Scalar==snapshot.Key),"mixed PhysBone merge preserves references to snapshots");
            }
            else
            {
                var raw=merged.Components.Single();
                check(raw.Properties["colliders"].Items.Single()["$snapshot"].Scalar==colliderKey &&
                    links.All(ptr=>ptr["fileID"].Scalar==raw.Reference["fileID"].Scalar),"raw PhysBone merge preserves snapshot colliders");
            }
        }
        {
            // A typed PhysBone and a file-ID PhysBone merge their collider
            // lists. Two different collider components share the same owner.
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            var hair=root.CreateChild("Hair");
            var left=hair.CreateChild("Left");
            var right=hair.CreateChild("Right");
            left.CreateChild("Tip");
            right.CreateChild("Tip");
            var owner=root.CreateChild("Bounds");
            var near=owner.AddMonoBehaviour(Physics,-1631200402,("radius",Text("0.1")));
            var far=owner.AddMonoBehaviour(Physics,-1631200402,("radius",Text("0.2")));
            var raw=left.AddMonoBehaviour(Physics,1661641543,("colliders",Sequence(far.Reference,near.Reference)));
            const string typed="AvatarComponent.7";
            right.AddSnapshot(new ObjectSnapshot(typed,"VRCPhysBone",[]));
            var merged=root.CreateChild("Merged");
            merged.AddMonoBehaviour(Merge,
                ("componentsSet",Mapping(("mainSet",Sequence(raw.Reference,Mapping(("$snapshot",Text(typed))))))),
                ("collidersConfig",Mapping(("override",Text("2")))));
            near.SetField("globalIgnoredPhysBones",Sequence(raw.Reference));
            root.AddMonoBehaviour("25ae99b4e0fa4588bb8961d5ca7921ba",("input",far.Reference));
            var result=run(run(scene,true),true);
            var bounds=result.Roots.Single().Find("Bounds");
            var pb=result.Roots.Single().Find("Merged").Snapshots.Values.Single(s=>s.TypeName=="VRCPhysBone");
            var keys=pb["colliders"].Children.Select(r=>r.GetValue<string>()).ToArray();
            check(keys.Distinct().Count()==2 && bounds.Snapshots[keys[0]]["radius"].GetValue<float>()==.2f &&
                bounds.Snapshots[keys[1]]["radius"].GetValue<float>()==.1f &&
                bounds.Snapshots[keys[1]]["globalIgnoredPhysBones"].Children.Single().GetValue<string>()==pb.Key &&
                result.Roots.Single().Components.Single().Properties["input"]["$snapshot"].Scalar==keys[0],
                "mixed SDK links preserve component identity and cycles");
            result.Roots.Single().Remove(result.Roots.Single().Components.Single());
            PlaybackTests.Bundle(result);
        }
        foreach(string mode in new[]{"auto","manual","disabled","skipMerge"})
        {
            bool auto=mode!="manual";
            var scene=new SceneDocument();
            var avatar=scene.CreateGameObject("Avatar");
            var hair=avatar.CreateChild("Hair");
            var refs=new[]{ "Left","Right" }.Select(name=>
            {
                var strand=hair.CreateChild(name);
                strand.CreateChild("Tip");
                return strand.AddMonoBehaviour(Physics,1661641543,("allowGrabbing",Text("0")),("pull",Text("0.45")),
                    ("spring",Text("0.3")),("radius",Text("0.01"))).Reference;
            }).ToArray();
            if(auto) avatar.AddMonoBehaviour(Trace,("removeUnusedObjects",Text("0")),
                ("optimizePhysBone",Text(mode=="disabled"?"0":"1")),
                ("debugOptions",Mapping(("skipMergePhysBones",Text(mode=="skipMerge"?"1":"0")))));
            else avatar.CreateChild("Combined").AddMonoBehaviour(Merge,("componentsSet",Mapping(("mainSet",Sequence(refs)))),
                ("pullConfig",Mapping(("override",Text("1")),("value",Text("0.85")))),
                ("allowCollisionConfig",Mapping(("override",Text("1")),("value",Text("2")),
                    ("filter",Mapping(("allowSelf",Text("1")),("allowOthers",Text("0")),("contentTypes",Text("-1")))))));
            var result=run(scene,true);
            if(mode is "disabled" or "skipMerge")
            {
                check(result.Nodes.SelectMany(n=>n.Components).Count()==2 &&
                    result.Roots.Single().Find("Hair/Left").Components.Single().Properties["pull"].Scalar=="0.45" &&
                    result.Roots.Single().Find("Hair/Right").Components.Single().Properties["spring"].Scalar=="0.3",
                    "Trace keeps compatible PhysBones independent with "+mode);
                continue;
            }
            var merged=result.Nodes.SelectMany(n=>n.Components).Single().Properties;
            check(merged["rootTransform"]["fileID"].Scalar==hair.TransformReference["fileID"].Scalar &&
                merged["spring"].Scalar=="0.3" && merged["pull"].Scalar==(auto?"0.45":"0.85"),"merged PhysBone properties");
            if(!auto)
                check(merged["allowCollision"].Scalar=="2" && merged["collisionFilter"]["allowSelf"].Scalar=="1" &&
                    merged["collisionFilter"]["allowOthers"].Scalar=="0" && merged["collisionFilter"]["contentTypes"].Scalar=="-1",
                    "AAO recursive copy of PhysBone permission filter");
            check(run(result,true).Nodes.Count==result.Nodes.Count,"import generated PhysBone");
        }
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            var ears=root.CreateChild("Ears");
            for(int i=0;i<2;i++)
            {
                var ear=ears.CreateChild("Ear"+i);
                ear.CreateChild("Tip");
                ear.AddSnapshot(new ObjectSnapshot("AvatarComponent."+i,"VRCPhysBone",[
                    F.Scalar("allowGrabbing","int",0),F.Scalar("spring","float",.8f)]));
            }
            root.AddSnapshot(new ObjectSnapshot("AvatarDescriptor","VRCAvatarDescriptor",[]));
            root.AddMonoBehaviour(Trace,("removeUnusedObjects",Text("0")));
            var result=run(scene,true);
            var owner=result.Nodes.Single(n=>n.Snapshots.Values.Any(s=>s.TypeName=="VRCPhysBone"));
            var merged=owner.Snapshots.Values.Single();
            check(merged["rootTransform"].GetValue<string>()==ears.Id && merged["spring"].GetValue<float>()==.8f &&
                result.Roots.Single().Snapshots["AvatarDescriptor"]["networkIDs"].Children.Single()["gameObject"].GetValue<string>()==owner.Id,
                "merged snapshot and network ID");
            PlaybackTests.Bundle(result);
            run(result,true);
        }
    }
}
