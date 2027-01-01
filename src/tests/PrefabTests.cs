using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Unilacrum;
using Unilacrum.Yaml;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class PrefabTests
{
    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run, Action<bool,string> check)
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            string Save(string name, SceneDocument document)
            {
                var asset=SceneYaml.Export(document,name+".prefab").Single();
                string path=Path.Combine(folder.FullName,asset.Path);
                File.WriteAllText(path,asset.Content.Source);
                File.WriteAllText(path+".meta",asset.Metadata.Source);
                return asset.Guid;
            }

            {
                // A saved GameObject can occupy the ID projected for a nested
                // prefab. Unity preserves it and assigns the instance a new ID.
                const long instance=457801222;
                var inner=new SceneDocument().CreateGameObject("Inner");
                var source=inner.UnityIds().Value;
                const string probeScript="ec63d6267eea44079dcba13e919cc40b";
                inner.AddMonoBehaviour(probeScript,("self",inner.GameObjectReference));
                string innerGuid=Save("collision-inner",inner.Scene);
                long occupied=Unilacrum.Importers.ImportedObjectIds.Instance(source.GameObject,instance);
                var host=new SceneDocument().CreateGameObject("Host");
                var local=host.Scene.AddNode($"unity:{occupied}:772123456","Local",host.Id);
                const long stripped=991234567;
                host.AddMonoBehaviour(probeScript,("local",local.GameObjectReference),("nested",Reference(stripped)));
                var nestedLink=host.Scene.AddNestedPrefab(instance,innerGuid,source.Transform,stripped,host.UnityIds().Value.Transform,1,
                    Mapping(("target",Reference(source.GameObject,innerGuid)),("propertyPath",Text("m_Name")),
                        ("value",Text("Nested")),("objectReference",Reference(0))));
                string hostGuid=Save("collision-host",host.Scene);
                var wrapper=new SceneDocument();
                wrapper.AddPrefabInstance(89277123,hostGuid,Mapping(("target",Reference(occupied,hostGuid)),
                    ("propertyPath",Text("m_Name")),("value",Text("Edited")),("objectReference",Reference(0))));
                var collisionResult=run(wrapper,true,["--assets",folder.FullName]);
                var outerRoot=collisionResult.Roots.Single();
                var edited=outerRoot.Find("Edited");
                var innerRoot=outerRoot.Find("Nested");
                var links=outerRoot.Components.Single().Properties;
                check(edited!=null && innerRoot!=null && collisionResult.Nodes.Select(n=>n.UnityIds().Value.GameObject).Distinct().Count()==3 &&
                    links["local"]["fileID"].Scalar==edited.GameObjectReference["fileID"].Scalar &&
                    links["nested"]["fileID"].Scalar==innerRoot.TransformReference["fileID"].Scalar &&
                    innerRoot.Components.Single().Properties["self"]["fileID"].Scalar==innerRoot.GameObjectReference["fileID"].Scalar,
                    "Colliding projected GameObject preserves authored overrides, stripped Transform and nested self-reference");

                const long savedId=-331234567;
                var saved=Mapping(("m_CorrespondingSourceObject",Reference(source.GameObject,innerGuid)),
                    ("m_PrefabInstance",Reference(instance)),("m_PrefabAsset",Reference(0))).AsComponent(1,savedId,"GameObject");
                saved.Stripped=true;
                nestedLink.Data.Stripped.Add(saved);
                string savedGuid=Save("saved-collision",new SceneDocument(host.Scene.Manifest,host.Scene.Data));
                var savedWrapper=new SceneDocument();
                savedWrapper.AddPrefabInstance(89277123,savedGuid,Mapping(("target",Reference(savedId,savedGuid)),
                    ("propertyPath",Text("m_Name")),("value",Text("Renamed")),("objectReference",Reference(0))));
                var savedRoot=run(savedWrapper,true,["--assets",folder.FullName]).Roots.Single();
                check(savedRoot.Find("Renamed")!=null && savedRoot.Find("Local")!=null,
                    "A variant can override the nested GameObject through its saved replacement ID");
            }
            var edits=new SceneDocument().CreateGameObject("Edits");
            var target=edits.AddComponent(114,12345,"MonoBehaviour",
                ("slots",Sequence(Text("a"),Text("b"),Text("c"))),("tail",Text("kept")));
            check(target.TrySetArrayItem("slots",1,_=>Mapping(("nested",Text("ok")))) &&
                target.Properties["slots"].Items.ElementAt(1)["nested"].Scalar=="ok" &&
                target.TrySetArrayItem("slots",1,_=>Text("x")) &&
                !target.TrySetArrayItem("slots",3,_=>Text("unused")) &&
                target.Properties["slots"].Items.Select(v=>v.Scalar).SequenceEqual(new[]{"a","x","c"}) &&
                target.Properties["tail"].Scalar=="kept","Variable-size overrides preserve neighboring wire entries");
            {
                var particle=new SceneDocument().CreateGameObject("Particle");
                var renderer=particle.AddComponent(199,"ParticleSystemRenderer");
                renderer.SetField("m_VertexStreams",Text("00010304"));
                renderer.SetField("m_TrailVertexStreams",Text("00010304"));
                string source=Save("streams",particle.Scene);
                ComponentValue StreamEdit(string path,string value)=>Mapping(
                    ("target",Reference(renderer.FileId,source)),("propertyPath",Text(path)),
                    ("value",Text(value)),("objectReference",Reference(0)));
                var instanceDoc=new SceneDocument();
                instanceDoc.AddPrefabInstance(9911,source,StreamEdit("m_VertexStreams.Array.size","5"),
                    StreamEdit("m_VertexStreams.Array.data[4]","10"),StreamEdit("m_TrailVertexStreams.Array.size","2"));
                var streams=run(instanceDoc,true,["--assets",folder.FullName]).Roots.Single().Components
                    .Single(c=>c.ClassId==199).Properties;
                check(streams["m_VertexStreams"].Scalar=="000103040A" && streams["m_TrailVertexStreams"].Scalar=="0001",
                    "Particle stream overrides resize and edit packed bytes");
            }
            {
                // AAO compares the serialized keyframes of both PhysBones.
                var rig=new SceneDocument().CreateGameObject("Rig");
                var strands=rig.CreateChild("Strands");
                SceneComponent Bone(string name,ComponentValue keys)
                {
                    var strand=strands.CreateChild(name);
                    strand.CreateChild("Tip");
                    return strand.AddMonoBehaviour("2a2c05204084d904aa4945ccff20d8e5",1661641543,
                        ("stretchMotionCurve",Mapping(("m_Curve",keys))));
                }
                ComponentValue Frame(string time,string value)=>Mapping(("time",Text(time)),("value",Text(value)),
                    ("inWeight",Text("0")),("outWeight",Text("0")));
                var left=Bone("Left",Sequence(Frame("0","0.25"),Frame("1","0.75")));
                var right=Bone("Right",Sequence());
                rig.CreateChild("Combined").AddMonoBehaviour("2650884bd6834672915418cf56ffbfde",
                    ("componentsSet",Mapping(("mainSet",Sequence(left.Reference,right.Reference)))));
                string source=Save("curves",rig.Scene);
                ComponentValue KeyEdit(string path,string value)=>Mapping(("target",Reference(right.FileId,source)),
                    ("propertyPath",Text("stretchMotionCurve.m_Curve.Array."+path)),
                    ("value",Text(value)),("objectReference",Reference(0)));
                foreach(bool same in new[]{true,false})
                {
                    var variantDoc=new SceneDocument();
                    variantDoc.AddPrefabInstance(9991,source,KeyEdit("size","2"),KeyEdit("data[1].time","1"),
                        KeyEdit("data[0].value","0.25"),KeyEdit("data[1].value",same?"0.75":"0.5"));
                    var merged=run(variantDoc,same,["--assets",folder.FullName]);
                    if(same)check(merged.Roots.Single().Find("Combined").Components.Any(c=>c.ClassId==114),
                        "MergePhysBone accepts equivalent direct and overridden curves");
                }
            }
            VerifyObj(check);
            VerifyModelMaterials(run,check);
            VerifyModelAnimation(folder.FullName,run,check);
            var template=new SceneDocument();
            var parent=template.CreateGameObject("Prefab");
            var child=parent.CreateChild("Child");
            var leaf=child.CreateChild("Leaf");
            var collider=parent.AddBoxCollider(Vector3.One);
            var extra=leaf.AddBoxCollider(Vector3.UnitX);
            parent.AddMonoBehaviour("ec63d6267eea44079dcba13e919cc40b",
                ("target",leaf.TransformReference),("other",Reference(extra.FileId)),
                ("setting",Mapping(("rid",Text("9")))),
                ("references",Mapping(("version",Text("2")),("RefIds",Sequence(Mapping(
                    ("rid",Text("9")),("data",Mapping(("weight",Text("1"))))))))),
                ("customEyeLookSettings",Mapping(("eyelidsBlendshapes",Text("01000000ffffffff00010000")))),
                ("values",Sequence(Text("first"),Text("second"))),("items",Sequence()));
            string guid=Save("part",template);
            var owner=parent.UnityIds().Value;
            var outer=new SceneDocument();
            var avatar=outer.CreateGameObject("Avatar");
            ComponentValue Change(long id,string name,string value,ComponentValue pointer=null)=>Mapping(
                ("target",Reference(id,guid)),("propertyPath",Text(name)),("value",Text(value)),("objectReference",pointer??Reference(0)));
            var nested=outer.AddNestedPrefab(1234,guid,owner.Transform,3456,avatar.UnityIds().Value.Transform,0,
                Change(owner.GameObject,"m_Name","Instance"),Change(owner.Transform,"m_LocalPosition.y","3.5"),
                Change(owner.Transform,"m_LocalRotation.x","0.3"),Change(owner.Transform,"m_LocalRotation.y","0.6"),
                Change(-87654321,"m_LocalPosition.x","7"),
                Change(parent.Components.Last().FileId,"setting","9007199254740993"),
                Change(parent.Components.Last().FileId,"managedReferences[9007199254740993].mask","",avatar.GameObjectReference),
                Change(parent.Components.Last().FileId,"managedReferences[9007199254740993]","Fake.Package Editor.Settings.Mask"),
                Change(parent.Components.Last().FileId,"managedReferences[9].weight","2"),
                Change(parent.Components.Last().FileId,"customEyeLookSettings.eyelidsBlendshapes.Array.data[0]","5"),
                Change(parent.Components.Last().FileId,"values.Array.data[1]","edited"),
                Change(parent.Components.Last().FileId,"shapeKeysSet.prefabLayers.Array.size","2"),
                Change(parent.Components.Last().FileId,"shapeKeysSet.prefabLayers.Array.data[1].additions.Array.data[0]","Blink"),
                Change(parent.Components.Last().FileId,"items.Array.size","1"),
                Change(parent.Components.Last().FileId,"items.Array.data[0].nested.value","5"));
            var removed=nested.Modification;
            removed.SetEntry("m_RemovedGameObjects",removed["m_RemovedGameObjects"],Sequence(
                Reference(child.UnityIds().Value.GameObject,guid),Reference(-87654322,guid)));
            // Access the field again after modifying the serialized tree.
            removed=new ScenePrefabInstance(nested.Data).Modification;
            removed.SetEntry("m_RemovedComponents",removed["m_RemovedComponents"],Sequence(Reference(collider.FileId,guid),Reference(-87654323,guid)));
            outer.AddNestedPrefab(5678,guid,owner.Transform,7654,avatar.UnityIds().Value.Transform,1);
            string container=Save("container",new SceneDocument(outer.Manifest,outer.Data));
            var input=new SceneDocument();
            input.AddPrefabInstance(9012,container);
            run(input,false,[]);
            var built=run(input,true,["--assets",folder.FullName]);
            var root=built.Roots.Single();
            var changed=root.Find("Instance");
            var unmodified=root.Find("Prefab");
            var rotation=Quaternion.Normalize(new Quaternion(.3f,.6f,0,1));
            check(Quaternion.Dot(rotation,changed.LocalRotation)>.999999f &&
                Math.Abs(changed.LocalRotation.LengthSquared()-1)<1e-6f && unmodified.LocalRotation==Quaternion.Identity,
                "partial prefab rotation is normalized once per instance");
            var script=changed.Components.Single().Properties;
            check(script["customEyeLookSettings"]["eyelidsBlendshapes"].Items.Select(v=>v.Scalar).SequenceEqual(["5","-1","256"]),
                "Eyelid overrides preserve adjacent signed little-endian indices");
            var layers=script["shapeKeysSet"]["prefabLayers"];
            check(layers[0].Kind==Unilacrum.Yaml.Wire.Node.KindOneofCase.Mapping && !layers[0].Entries.Any() &&
                layers[1]["additions"][0].Scalar=="Blink","AAO prefab layers include empty intermediate objects");
            var registry=script["references"]["RefIds"];
            check(script["setting"]["rid"].Scalar=="9007199254740993" &&
                registry[0]["data"]["weight"].Scalar=="2" && registry[1]["rid"].Scalar=="9007199254740993" &&
                registry[1]["type"]["class"].Scalar=="Mask" && registry[1]["type"]["ns"].Scalar=="Editor.Settings" &&
                registry[1]["type"]["asm"].Scalar=="Fake.Package" &&
                registry[1]["data"]["mask"]["fileID"].Scalar==root.GameObjectReference["fileID"].Scalar &&
                unmodified.Components.Last().Properties["references"]["RefIds"].Items.Single()["data"]["weight"].Scalar=="1",
                "Host-local managed references, declarations, late target remapping and isolated variants");
            check(!built.PrefabInstances.Any() && !changed.Children.Any() && changed.LocalPosition.Y==3.5f &&
                script["target"]["fileID"].Scalar=="0" && script["other"]["fileID"].Scalar=="0" &&
                script["values"].Items.Last().Scalar=="edited" && script["items"].Items.Single()["nested"]["value"].Scalar=="5","nested prefab removals, overrides and null references");
            check(unmodified.Find("Child/Leaf").TransformReference["fileID"].Scalar==
                unmodified.Components.Last().Properties["target"]["fileID"].Scalar &&
                unmodified.Components.Count==2 && unmodified.Components.Last().Properties["values"].Items.Last().Scalar=="second",
                "nested prefab instance isolation");

            // A stripped parent has no local m_Children. Its additions can
            // refer to stripped roots whose documents appear in another order.
            var variant=new SceneDocument();
            var hostRoot=variant.CreateGameObject("Host");
            var baseInstance=variant.AddNestedPrefab(1001,guid,owner.Transform,2001,hostRoot.UnityIds().Value.Transform,0);
            void AddChild(long id,string name)
            {
                var instance=variant.AddNestedPrefab(id,guid,owner.Transform,id+1000,2001,0,
                    Change(owner.GameObject,"m_Name",name));
                instance.Data.ClearSiblingIndex();
            }
            AddChild(30000,"Last");
            AddChild(50000,"First");
            AddChild(70000,"Middle");
            ComponentValue Added(long transform,string index)=>Mapping(
                ("targetCorrespondingSourceObject",Reference(owner.Transform,guid)),
                ("insertIndex",Text(index)),("addedObject",Reference(transform)));
            var modification=baseInstance.Modification;
            modification.SetEntry("m_AddedGameObjects",modification["m_AddedGameObjects"],
                Sequence(Added(71000,"-1"),Added(31000,"-1"),Added(51000,"0")));
            var expanded=run(new SceneDocument(variant.Manifest,variant.Data),true,["--assets",folder.FullName]);
            check(expanded.Roots.Single().Find("Prefab").Children.Select(n=>n.Name)
                .SequenceEqual(["First","Child","Middle","Last"]),"nested prefab insertion and append order");

            // Both variants authored a removal. The parent's edit is now
            // applied before the child's, and the child has no root overrides.
            SceneDocument Removing(string source,long instanceId,long gameObject,long component,string target)
            {
                var doc=new SceneDocument();
                var link=doc.AddPrefabInstance(instanceId,source);
                var mods=link.Modification;
                mods.SetEntry("m_RemovedGameObjects",mods["m_RemovedGameObjects"],Sequence(Reference(gameObject,target)));
                mods=new ScenePrefabInstance(link.Data).Modification;
                mods.SetEntry("m_RemovedComponents",mods["m_RemovedComponents"],Sequence(Reference(component,target)));
                return new SceneDocument(doc.Manifest,doc.Data);
            }
            {
                const long instance=6819344;
                var variantWithCollision=new SceneDocument();
                var inheritedRoot=variantWithCollision.AddPrefabInstance(instance,guid);
                var parentLink=Mapping(("m_CorrespondingSourceObject",Reference(owner.Transform,guid)),
                    ("m_PrefabInstance",Reference(instance)),("m_PrefabAsset",Reference(0))).AsComponent(4,873644,"Transform");
                parentLink.Stripped=true;
                inheritedRoot.Data.Stripped.Add(parentLink);
                long childId=child.UnityIds().Value.GameObject;
                long occupied=Unilacrum.Importers.ImportedObjectIds.Instance(childId,instance);
                var localChild=variantWithCollision.AddNode($"unity:{occupied}:6789000","Added");
                localChild.AddBoxCollider(Vector3.One);
                localChild.Data.PrefabParentFileId=parentLink.FileId;
                string variantGuid=Save("colliding-variant",new SceneDocument(variantWithCollision.Manifest,variantWithCollision.Data));
                var removal=Removing(variantGuid,27182,childId,collider.FileId,guid);
                var remaining=run(removal,true,["--assets",folder.FullName]).Roots.Single();
                check(remaining.Children.Single().Name=="Added","Ancestor removal preserves the local object with a colliding ID");
            }
            string middle=Save("middle",Removing(guid,31415,child.UnityIds().Value.GameObject,collider.FileId,guid));
            long InMiddle(long id)=>Unilacrum.Importers.ImportedObjectIds.Instance(id,31415);
            var twice=Removing(middle,27182,InMiddle(child.UnityIds().Value.GameObject),InMiddle(collider.FileId),middle);
            var result=run(twice,true,["--assets",folder.FullName]).Roots.Single();
            check(!result.Children.Any() && result.Components.Single().ClassId==114,
                "A repeated GameObject and component removal in a child variant is a no-op");
            var ancestor=Removing(middle,27182,child.UnityIds().Value.GameObject,collider.FileId,guid);
            var repeated=run(ancestor,true,["--assets",folder.FullName]).Roots.Single();
            check(!repeated.Children.Any() && repeated.Components.Single().ClassId==114,
                "A removal referring to an already removed ancestor object is harmless");
            var inherited=new SceneDocument();
            inherited.AddPrefabInstance(12346,guid);
            string direct=Save("direct",inherited);
            var deeper=new SceneDocument();
            deeper.AddPrefabInstance(12347,direct);
            string indirect=Save("indirect",deeper);
            var live=Removing(indirect,27182,child.UnityIds().Value.GameObject,collider.FileId,guid);
            var translated=run(live,true,["--assets",folder.FullName]).Roots.Single();
            check(!translated.Children.Any() && translated.Components.Single().ClassId==114,
                "Live ancestor removals cross two layers of variant file IDs");
            run(Removing(middle,27182,InMiddle(child.UnityIds().Value.GameObject),InMiddle(collider.FileId),guid),
                false,["--assets",folder.FullName]);

            // A component document can be attached to a stripped owner without
            // an entry in m_AddedComponents. Resolve the selected child, not the root.
            var legacy=SceneYaml.Import(UnityYamlFile.Parse($$"""
                --- !u!1001 &100
                PrefabInstance:
                  m_Modification:
                    m_TransformParent: {fileID: 0}
                    m_Modifications: []
                    m_RemovedComponents: []
                    m_RemovedGameObjects:
                    - {fileID: -8888, guid: {{guid}}, type: 3}
                  m_SourcePrefab: {fileID: 100100000, guid: {{guid}}, type: 3}
                --- !u!4 &101 stripped
                Transform:
                  m_CorrespondingSourceObject: {fileID: {{owner.Transform}}, guid: {{guid}}, type: 3}
                  m_PrefabInstance: {fileID: 100}
                --- !u!1 &102 stripped
                GameObject:
                  m_CorrespondingSourceObject: {fileID: {{child.UnityIds().Value.GameObject}}, guid: {{guid}}, type: 3}
                  m_PrefabInstance: {fileID: 100}
                --- !u!114 &103
                MonoBehaviour:
                  m_GameObject: {fileID: 102}
                  m_Script: {fileID: 11500000, guid: ec63d6267eea44079dcba13e919cc40b, type: 3}
                  custom: legacy
                """)).Document;
            var restored=run(legacy,true,["--assets",folder.FullName]).Roots.Single().Find("Child");
            var added=restored.Components.Single();
            check(added.Properties["custom"].Scalar=="legacy" &&
                added.Properties["m_GameObject"]["fileID"].Scalar==restored.GameObjectReference["fileID"].Scalar,
                "Restore unlisted prefab component and remap stripped owner");

            // Unity 6000.0.67f1 retains both edits with null targets when
            // the original MeshFilter child is deleted after saving the variant.
            var deleted=new SceneDocument();
            var meshEdit=Change(-87654321,"m_Mesh","",Reference(4300000,"c7615525a21744fb936303dd8f4c6e27"));
            deleted.AddPrefabInstance(1234,guid,meshEdit,Change(-87654322,"m_LocalPosition.x","5"),
                Change(owner.GameObject,"m_Name","VariantMesh"));
            var stderr=Console.Error;
            using var warnings=new StringWriter();
            try
            {
                Console.SetError(warnings);
                var editedRoot=run(deleted,true,["--assets",folder.FullName]).Roots.Single();
                check(editedRoot.Name=="VariantMesh" && editedRoot.LocalPosition.X==0 && editedRoot.Find("Child/Leaf")!=null,
                    "Apply live edits while skipping orphaned mesh and transform overrides");
            }
            finally { Console.SetError(stderr); }
            check(warnings.ToString().Contains("Skipped 2 prefab property overrides") &&
                warnings.ToString().Contains(guid+":-87654321, property m_Mesh (missing source object)"),"Diagnose orphaned override targets");
            foreach(var edit in new[]{meshEdit,Change(-87654321,"m_LocalPosition.x","5")})
            {
                var invalid=new SceneDocument();
                invalid.AddPrefabInstance(1234,guid,Change(collider.FileId,"m_Enabled","1"),edit);
                run(invalid,false,["--assets",folder.FullName]);
            }
            var unknownReference=new SceneDocument();
            unknownReference.AddPrefabInstance(12345,guid,Change(parent.Components.Last().FileId,"managedReferences[8].value","1"));
            run(unknownReference,false,["--assets",folder.FullName]);

            // A project has two dependency trees. A cached copy of the same
            // package in Library must not be indexed as a duplicate GUID.
            var project=Directory.CreateTempSubdirectory();
            try
            {
                var assets=project.CreateSubdirectory("Assets");
                var packages=project.CreateSubdirectory("Packages/tools");
                var cache=project.CreateSubdirectory("Library/PackageCache/tools");
                foreach(var suffix in new[]{".prefab",".prefab.meta"})
                {
                    File.Copy(Path.Combine(folder.FullName,"container"+suffix),Path.Combine(assets.FullName,"container"+suffix));
                    foreach(var dir in new[]{packages,cache})
                        File.Copy(Path.Combine(folder.FullName,"part"+suffix),Path.Combine(dir.FullName,"part"+suffix));
                }
                var fromPackage=run(input,true,["--project",project.FullName]);
                check(fromPackage.Roots.Single().Find("Instance")?.LocalPosition.Y==3.5f,"project cross-directory dependencies");
                var prefab=Path.Combine(assets.FullName,"container.prefab");
                var output=Path.Combine(folder.FullName,"result.ulac");
                check(MofuRun.CommandLine.Main([prefab,output,"--project",project.FullName])==0,"prefab CLI");
                using var file=File.OpenRead(output);
                var package=ScenePackage.Read(file,ScenePackage.AvatarSceneLimit);
                check(!package.PrefabInstances.Any() && package.Roots.Single().Find("Instance")?.LocalPosition.Y==3.5f,
                    "prefab CLI roundtrip");
                check(MofuRun.CommandLine.Main([prefab,output,"--project",project.FullName,"--assets",folder.FullName])==2,
                    "project and assets are mutually exclusive");
            }
            finally { project.Delete(true); }

            var cyclic=new SceneDocument();
            cyclic.AddPrefabInstance(82345,container);
            var replacement=SceneYaml.Export(cyclic,"container.prefab").Single();
            File.WriteAllText(Path.Combine(folder.FullName,"container.prefab"),replacement.Content.Source);
            run(input,false,["--assets",folder.FullName]);
        }
        finally { folder.Delete(true); }
    }

    static void VerifyDeformedModels(string fixtures,Action<bool,string> check)
    {
        var backend=new Unilacrum.Prefabs.UfbxBackend();
        // Unity 6000.0.67f1 uses +X tangents
        // on the collapsed face. Keep the original deltas through tangent generation.
        var folded=backend.Import(Path.Combine(fixtures,"Fold.fbx"));
        var mesh=folded.Meshes.Values.Single();
        var frame=folded.Nodes.Single(n=>n.Deformation!=null).Deformation.Frames.Single();
        check(mesh.Vertices.Count==66 && frame.DeltaVertices.Any(d=>d.Y==-1 && d.X!=0) &&
            frame.DeltaTangents.All(t=>float.IsFinite(t.LengthSquared())),"Retain finite sparse blend shape data");
        for(int i=0;i<mesh.Vertices.Count;i++)
        {
            var t=mesh.Tangents[i];
            if(mesh.Vertices[i].X>=-1)
                check(Vector3.Distance(new Vector3(t.X,t.Y,t.Z)+frame.DeltaTangents[i],Vector3.UnitX)<1e-5f,
                    "Collapsed face uses the Unity fallback tangent");
            else if(frame.DeltaVertices[i]==Vector3.UnitZ)
                check(Vector3.Distance(frame.DeltaTangents[i],new(.1297565f,.1297565f,-.5773503f))<1e-5f,
                    "The adjacent shape keeps its calculated tangent delta");
            else check(frame.DeltaTangents[i]==Vector3.Zero,"Unaffected tangent stays unchanged");
        }
        check(frame.DeltaVertices.Contains(Vector3.UnitZ),"Preserve the second triangle's deformation");

        // The description still places SignalLamp under the root. The actual
        // model moved it and its child under Spine while retaining a Hips clip.
        var moved=backend.Import(Path.Combine(fixtures,"Reparented.fbx"));
        var rig=Unilacrum.AssetBundle.HumanoidRigBuilder.Build(moved);
        check(moved.Animations.Single().HumanMotion!=null &&
            rig["m_TOS"].Children.Any(pair=>pair["second"].GetValue<string>()=="Hips/Spine/SignalLamp/Tip") &&
            moved.Roots.Single().HumanoidAvatar.Skeleton.Single(b=>b.Name=="SignalLamp").ParentName=="Reparented",
            "Keep the authored human description and use the moved accessory path for the runtime rig");
    }

    static void VerifyAccessoryCase(string fixtures, Action<bool,string> check)
    {
        // Unity 6000.0.67f1 imports this synthetic FBX as a valid Humanoid.
        // The imported description and the runtime path have distinct spellings.
        var fixture=Path.Combine(fixtures,"CaseLeaf.fbx");
        var model=new Unilacrum.Prefabs.UfbxBackend().Import(fixture);
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            string file=Path.Combine(folder.FullName,"Legacy.fbx");
            File.Copy(fixture,file);
            foreach(string setup in new[]{"","avatarSetup: 0"})
            {
                File.WriteAllText(file+".meta",File.ReadAllText(fixture+".meta").Replace("avatarSetup: 1",setup));
                var imported=new Unilacrum.Prefabs.UfbxBackend().Import(file);
                check(imported.Roots.Single().HumanoidAvatar!=null &&
                    Unilacrum.AssetBundle.HumanoidRigBuilder.Build(imported).TypeName=="Avatar",
                    "Unity creates the Humanoid Avatar for an omitted or zero setup");
            }
        }
        finally {folder.Delete(true);}
        var root=model.Roots.Single();
        root.HumanoidAvatar=root.HumanoidAvatar.WithModelPose(model);
        using var stream=new MemoryStream();
        ScenePackage.Write(stream,model);
        stream.Position=0;
        var rig=Unilacrum.AssetBundle.HumanoidRigBuilder.Build(ScenePackage.Read(stream));
        check(rig["m_HumanDescription"]["m_Skeleton"].Children.Last()["m_Name"].GetValue<string>()=="Signallamp" &&
            rig["m_TOS"].Children.Last()["second"].GetValue<string>()=="SignalLamp",
            "Preserve the metadata spelling and compile the actual FBX accessory path");
    }

    static void VerifyPelvisAxes(string fixtures,Action<bool,string> check)
    {
        // Express the synthetic Turn skeleton in a rotated parent frame.
        // Only the second FBX already accounts for that frame at the pelvis.
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            var source=Path.Combine(fixtures,"Turn.fbx");
            var path=Path.Combine(temp.FullName,"Tilt.fbx");
            File.Copy(source+".meta",path+".meta");
            static string Rotation(int x)=>"\n            P: \"RotationActive\", \"bool\", \"\", \"\",1"+
                $"\n            P: \"Lcl Rotation\", \"Lcl Rotation\", \"\", \"A\",{x},0,0";
            var text=File.ReadAllText(source);
            var tilted=text.Replace("\"A\",0,0,0","\"A\",0,0,0"+Rotation(90));
            var upright=tilted.Replace("\"A\",0,98,0","\"A\",0,0,98"+Rotation(90));
            check(tilted!=text && upright!=tilted,"Generate both FBX axis variants");
            foreach(var variant in new[]{tilted,upright})
            {
                File.WriteAllText(path,variant);
                var model=new Unilacrum.Prefabs.UfbxBackend().Import(path);
                var rig=Unilacrum.AssetBundle.HumanoidRigBuilder.Build(model)["m_Avatar"]["m_Human"]["data"];
                var hip=rig["m_SkeletonPose"]["data"]["m_X"].Children[1];
                // The FBX axis conversion can include yaw. Check the vertical axis independently.
                var q=hip["q"].Children;
                check(MathF.Abs(q.FloatOf("x"))<.0001f && MathF.Abs(q.FloatOf("z"))<.0001f &&
                    MathF.Abs(hip["t"].Children.FloatOf("y")-.98f)<.0001f,
                    "FBX auto-mapped pelvis remains upright and at rest height");
            }
        }
        finally { temp.Delete(true); }
    }

    static void VerifyHumanMotion(string fixtures,string template,Func<SceneDocument,bool,string[],SceneDocument> run,
        Action<bool,string> check)
    {
        var assets=Directory.CreateTempSubdirectory();
        try
        {
            // The source has a single keyed head and no Transform path in
            // common with the target avatar. Only human bindings can drive it.
            foreach(string file in new[]{"Turn.fbx","Turn.fbx.meta"})
                File.Copy(Path.Combine(fixtures,file),Path.Combine(assets.FullName,file));
            const string guid="21b5f945baf778e5338d4cfc6cbbdc12";
            var controller=Path.Combine(assets.FullName,"action.controller");
            File.Copy(template+".meta",controller+".meta");
            File.WriteAllText(controller,File.ReadAllText(template)
                .Replace("7400000, guid: 72c58dde7ac8c6741b333a51e1aff2c4, type: 2",$"7400000, guid: {guid}, type: 3"));
            var root=HumanoidTests.Model();
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
                ("customizeAnimationLayers",Text("1")),("baseAnimationLayers",Sequence(
                    Mapping(("type",Text("4")),("isDefault",Text("0")),
                        ("animatorController",Reference(9100000,"19d8bfd755e0f6b4581b4da4cfd2cc70",2))))));
            var output=run(root.Scene,true,["--assets",assets.FullName,"--project-components"]);
            for(int pass=0;pass<2;pass++)
            {
                if(pass==1)output=run(output,true,["--trace-and-optimize"]);
                var snapshots=output.Roots.Single().Snapshots;
                var action=snapshots["AvatarDescriptor"].Fields.Rows("baseAnimationLayers").Single(l=>l.Children.IntOf("type")==4);
                var ac=snapshots[action.Children.TextOf("animatorController")];
                var clip=snapshots[ac.Fields.Rows("clips").First().GetValue<string>()];
                var curves=clip.Fields.Rows("curves");
                check(clip.Fields.FlagOf("humanMotion") && curves.Count==130 && curves.All(c=>
                    c.Children.TextOf("path")=="" && c["target"].Children.IntOf("class")==95 &&
                    c["target"].Children.IntOf("custom")==8),"FBX Action clip retains body, goals and muscles");
                var head=curves.Single(c=>c.Children.TextOf("property")=="Head Turn Left-Right");
                var keys=head["keys"].GetValue<ReadOnlyMemory<byte>>().Span;
                check(head["target"].Children.IntOf("attribute")==56 && head["muscle"].Children.IntOf("index")==14 &&
                    Math.Abs(BitConverter.ToSingle(keys[(15*16+4)..])+.5f)<.0001f,
                    "FBX muscle keys survive an optimized rebuild without the model");
                PlaybackTests.Bundle(output);
            }
        }
        finally { assets.Delete(true); }
    }

    static void VerifyModelAnimation(string directory,Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        string fixtures=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../Fixtures"));
        foreach(string file in new[]{"Bounce.fbx","Bounce.fbx.meta"})
            File.Copy(Path.Combine(fixtures,file),Path.Combine(directory,file));
        var template=Path.Combine(UpstreamTests.Source,
            "modular-avatar/UnitTests~/GenericTests/MergeArmatureTests/TransformLookthrough/ac.controller");
        VerifyPelvisAxes(fixtures,check);
        VerifyDeformedModels(fixtures,check);
        VerifyAccessoryCase(fixtures,check);
        VerifyHumanMotion(fixtures,template,run,check);
        const string guid="ef33d8b94f49e3bb0c31f55881e03125";
        const long id=-5378281657593939422;
        var controller=Path.Combine(directory,"bounce.controller");
        File.Copy(template+".meta",controller+".meta");
        File.WriteAllText(controller,File.ReadAllText(template)
            .Replace("7400000, guid: 72c58dde7ac8c6741b333a51e1aff2c4, type: 2",$"{id}, guid: {guid}, type: 3"));
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        root.CreateChild("Ball").AddBoxCollider(Vector3.One);
        root.AddComponent(95,"Animator",("m_Controller",Reference(9100000,"19d8bfd755e0f6b4581b4da4cfd2cc70",2)));
        var result=run(scene,true,["--assets",directory]);
        for(int i=0;i<2;i++)
        {
            if(i==1)result=run(result,true,["--trace-and-optimize"]);
            VerifyCurve(result,"Ball");
        }
        void VerifyCurve(SceneDocument result,string expectedPath,long clipId=id)
        {
            var asset=result.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="AnimationClip" && s.Key=="AvatarClip."+guid+":"+clipId);
            var curve=asset.Fields.Rows("curves").Single(c=>c.Children.TextOf("path")==expectedPath &&
                c.Children.TextOf("property")=="m_LocalPosition.y");
            var samples=curve["keys"].GetValue<ReadOnlyMemory<byte>>().Span;
            float peak=BitConverter.ToSingle(samples[(samples.Length/32*16+4)..]);
            check(MathF.Abs(peak-1)<1e-5 && BitConverter.ToSingle(samples[^16..])==1 &&
                BitConverter.ToSingle(samples[^12..])==0,"FBX controller sample times and values");
        }
        foreach(bool legacy in new[]{false,true})
        {
            var childScene=new SceneDocument();
            var child=childScene.CreateGameObject("Avatar").CreateChild("Nested");
            child.CreateChild("Ball").AddBoxCollider(Vector3.One);
            if(legacy)
                child.AddComponent(111,"Animation",("m_PlayAutomatically",Text("1")),
                    ("m_Animation",Reference(id,guid,3)),("m_Animations",Sequence(Reference(id,guid,3),Reference(0))));
            else
                child.AddComponent(95,"Animator",("m_Controller",Reference(9100000,"19d8bfd755e0f6b4581b4da4cfd2cc70",2)));
            var resultChild=run(childScene,true,["--assets",directory,"--trace-and-optimize"]);
            for(int i=0;i<2;i++)
            {
                if(i==1)resultChild=run(resultChild,true,["--trace-and-optimize"]);
                var fields=resultChild.Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==(legacy?111:95)).Properties;
                var key=fields[legacy?"m_Animation":"m_Controller"]["$snapshot"].Scalar;
                var snapshots=resultChild.Roots.Single().Snapshots;
                check(snapshots[key].TypeName==(legacy?"AnimationClip":"AnimatorController") &&
                    snapshots["AvatarPlayback"].Fields.TextOf("controller")=="","Nested playback owner");
                if(legacy)check(fields["m_Animations"].Items.First()["$snapshot"].Scalar==key &&
                    fields["m_Animations"].Items.Last()["fileID"].Scalar=="0","Shared legacy clip pointer");
                VerifyCurve(resultChild,"Ball");
            }
        }
        var composed=new SceneDocument();
        var avatar=composed.CreateGameObject("Avatar");
        avatar.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
        var outfit=avatar.CreateChild("Outfit");
        outfit.CreateChild("Ball").AddBoxCollider(Vector3.One);
        outfit.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",
            ("animator",Reference(9100000,"19d8bfd755e0f6b4581b4da4cfd2cc70",2)));
        var merged=run(composed,true,["--assets",directory,"--project-components"]);
        VerifyCurve(merged,"Outfit/Ball");
        PlaybackTests.Bundle(merged);
        var optimized=run(merged,true,["--trace-and-optimize"]);
        // AAO can merge Outfit into the root and rename the animated child.
        var ball=optimized.Nodes.Single(n=>n.Snapshots.Values.Any(s=>s.TypeName=="BoxCollider"));
        check(ball.ParentId==optimized.Roots.Single().Id,"AAO flattened the static parent");
        VerifyCurve(optimized,ball.Name);
        PlaybackTests.Bundle(optimized);
        File.AppendAllText(Path.Combine(directory,"Bounce.fbx.meta"),"""
          animations:
            clipAnimations:
            - name: Bounce
              takeName: Bounce
              firstFrame: 0
              lastFrame: 30
              loopTime: 1
              hasAdditiveReferencePose: 1
              additiveReferencePoseFrame: 15
        """);
        var additive=run(composed,true,["--assets",directory,"--project-components"]);
        VerifyCurve(additive,"Outfit/Ball");
        var clip=additive.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="AnimationClip");
        var y=clip.Fields.Rows("curves").Single(c=>c.Children.TextOf("property")=="m_LocalPosition.y");
        check(clip.Fields.FlagOf("loop") && MathF.Abs(y.Children.FloatOf("reference")-1)<1e-5,"FBX additive reference pose");
        PlaybackTests.Bundle(additive);
        string meta=Path.Combine(directory,"Bounce.fbx.meta"),original=File.ReadAllText(controller);
        File.WriteAllText(meta,File.ReadAllText(meta).Replace("second: Bounce","second: OldTake")
            .Replace(id.ToString(),"7400001"));
        var generated=Unilacrum.Prefabs.ModelIds.AnimationClip("Bounce");
        File.WriteAllText(controller,original.Replace(id.ToString(),generated.ToString()));
        var newTake=run(scene,true,["--assets",directory]);
        check(newTake.Roots.Single().Snapshots.ContainsKey($"AvatarClip.{guid}:{generated}"),
            "FBX clip generated ID when a different take is registered");
        File.WriteAllText(controller,original.Replace(id.ToString(),"-1123456789012345678"));
        run(scene,false,["--assets",directory]);

        var project=Directory.CreateTempSubdirectory();
        try
        {
            var assets=project.CreateSubdirectory("Assets");
            var motionController=Path.Combine(assets.FullName,"motion.controller");
            File.Copy(template+".meta",motionController+".meta");
            const string nativeGuid="72c58dde7ac8c6741b333a51e1aff2c4";
            var native=File.ReadAllText(template);
            var modelRef=native.Replace(nativeGuid,guid);
            string Imported(string text,string asset)=>text.Replace($"guid: {asset}, type: 2",$"guid: {asset}, type: 3");
            void CheckMissing(SceneDocument output,string asset,int type,string reason)
            {
                var bindings=output.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="MissingMotion");
                check(bindings.Fields.TextOf("asset")==asset && bindings.Fields.TextOf("fileID")=="7400000" &&
                    bindings.Fields.TextOf("reason")==reason &&
                    bindings.Fields.Rows("sources").Single().Children.IntOf("type")==type &&
                    !output.Roots.Single().Snapshots.Values.Any(s=>s.TypeName=="AnimationClip"),
                    "preserve missing motion source and pointer type without creating a clip");
            }
            File.WriteAllText(motionController,modelRef);
            run(scene,false,["--assets",assets.FullName]);
            root.CreateChild("Spare");
            var missing=run(scene,true,["--project",project.FullName]);
            CheckMissing(missing,guid,2,"MissingAsset");
            CheckMissing(run(missing,true,["--trace-and-optimize"]),guid,2,"MissingAsset");
            SceneDocument Optimize(bool player)=>run(scene,true,player
                ? ["--project",project.FullName,"--trace-and-optimize","--project-components"]
                : ["--project",project.FullName,"--trace-and-optimize"]);
            bool Retained(SceneDocument result)=>result.Roots.Single().Find("Spare")!=null;
            var projected=Optimize(true);
            CheckMissing(projected,guid,2,"MissingAsset");
            var editable=Optimize(false);
            check(!Retained(projected) && Retained(editable),
                "a confirmed null clip leaves unrelated nodes eligible only in the projected player");
            var opaque=Path.Combine(assets.FullName,"unknown.custom.meta");
            File.WriteAllText(opaque,"guid: "+guid+"\n");
            check(Retained(Optimize(true)),"an unindexed importer keeps broad protection");
            File.Delete(opaque);

            // An imported clip and a native .anim can share fileID 7400000.
            // Verify the PPtr type separately from GUID and importer ID resolution.
            var package=project.CreateSubdirectory("Packages").CreateSubdirectory("example.motion");
            var model=Path.Combine(package.FullName,"Bounce.fbx");
            File.Copy(Path.Combine(fixtures,"Bounce.fbx"),model);
            string metadata=File.ReadAllText(Path.Combine(fixtures,"Bounce.fbx.meta"));
            File.WriteAllText(model+".meta",metadata.Replace(id.ToString(),"7400000"));
            CheckMissing(run(scene,true,["--project",project.FullName]),guid,2,"ReferenceTypeMismatch");
            check(Retained(Optimize(true)),"mismatched motion pointer types keep broad protection");
            File.WriteAllText(motionController,Imported(modelRef,guid));
            var restored=run(scene,true,["--project",project.FullName]);
            VerifyCurve(restored,"Ball",7400000);
            check(restored.Roots.Single().Snapshots[$"AvatarClip.{guid}:7400000"].Fields.TextOf("assetPath")==
                "Packages/example.motion/Bounce.fbx","model motion retains its project-relative package path");
            check(!restored.Roots.Single().Snapshots.Values.Any(s=>s.TypeName=="MissingMotion"),
                "resolve an imported clip in Packages before missing motion fallback");
            VerifyCurve(run(restored,true,["--trace-and-optimize"]),"Ball",7400000);
            File.WriteAllText(model+".meta",metadata);
            run(scene,false,["--project",project.FullName]);

            foreach(var file in new[]{"test.anim","test.anim.meta"})
                File.Copy(Path.Combine(Path.GetDirectoryName(template),file),Path.Combine(assets.FullName,file));
            File.WriteAllText(motionController,Imported(native,nativeGuid));
            run(scene,false,["--assets",assets.FullName]);
            CheckMissing(run(scene,true,["--project",project.FullName]),nativeGuid,3,"ReferenceTypeMismatch");
            File.WriteAllText(motionController,native);
            var standalone=run(scene,true,["--project",project.FullName]);
            check(standalone.Roots.Single().Snapshots[$"AvatarClip.{nativeGuid}:7400000"].Fields.TextOf("assetPath")==
                "Assets/test.anim",
                "resolve a native animation with the native pointer type");
        }
        finally { project.Delete(true); }

        var weightedFile=Path.Combine(UpstreamTests.Source,"AvatarOptimizer/Test~/AnimatorOptimizer/EntryExitToBlendTree/Animation7.curve.anim");
        foreach(var path in new[]{weightedFile,weightedFile+".meta"})File.Copy(path,Path.Combine(directory,Path.GetFileName(path)));
        File.WriteAllText(controller,File.ReadAllText(template)
            .Replace("72c58dde7ac8c6741b333a51e1aff2c4","5e861dc6afe634e75a41edd3e0b8efd1"));
        var animated=new SceneDocument();
        var top=animated.CreateGameObject("Avatar");
        top.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
        var mount=top.CreateChild("Outfit");
        mount.CreateChild("Body").AddBoxCollider(Vector3.One);
        mount.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",
            ("animator",Reference(9100000,"19d8bfd755e0f6b4581b4da4cfd2cc70",2)));
        var built=run(animated,true,["--assets",directory,"--project-components"]);
        byte[] first=null;
        for(int pass=0;pass<3;pass++)
        {
            if(pass==1)built=run(animated,true,["--assets",directory,"--project-components"]);
            if(pass==2)built=run(built,true,["--trace-and-optimize"]);
            var avatarRoot=built.Roots.Single();
            var curve=avatarRoot.Snapshots.Values.Where(s=>s.TypeName=="AnimationClip")
                .SelectMany(s=>s.Fields.Rows("curves")).Single(row=>row.Children.TextOf("property")=="m_IsActive");
            var path=curve.Children.TextOf("path");
            check(avatarRoot.Find(path)?.Snapshots.Values.Any(s=>s.TypeName=="BoxCollider")==true,
                "MA and AAO remap the weighted track path");
            var keys=Unilacrum.Prefabs.AvatarPlayback.UnpackWeightedKeys(curve["mofuRunWeightedKeys"]).ToArray();
            var samples=curve["keys"].GetValue<ReadOnlyMemory<byte>>().Span;
            check(keys.Length==2 && keys[0].Weights==CurveWeights.Out && keys[1].Weights==CurveWeights.In &&
                keys[0].OutWeight==.06708715f && keys[1].InWeight==.33084863f &&
                samples.Length==21*16 && BitConverter.ToSingle(samples[(10*16+4)..])<0,
                "Weighted .anim editor keys and sampled player values");
            if(first!=null)check(samples.SequenceEqual(first),"Weighted curve stable across builds");
            first=samples.ToArray();
            PlaybackTests.Bundle(built);
        }
        var legacyFile=Path.Combine(directory,Path.GetFileName(weightedFile));
        File.WriteAllText(legacyFile,File.ReadAllText(legacyFile).Replace("m_Legacy: 0","m_Legacy: 1"));
        var legacyScene=new SceneDocument();
        var legacyRoot=legacyScene.CreateGameObject("Avatar");
        var pointer=Reference(7400000,"5e861dc6afe634e75a41edd3e0b8efd1",2);
        foreach(var ownerName in new[]{"Left","Right"})
        {
            var owner=legacyRoot.CreateChild(ownerName);
            owner.AddComponent(111,"Animation",("m_Animation",pointer),("m_Animations",Sequence(pointer)));
            var body=owner.CreateChild("Body");
            if(ownerName=="Left")
            {
                owner.CreateChild("Mount").AddBoxCollider(Vector3.One);
                body.AddMonoBehaviour("42581d8044b64899834d3d515ab3a144",("subPath",Text("Left/Mount")),("attachmentMode",Text("1")));
            }
        }
        var remapped=run(legacyScene,true,["--assets",directory]);
        for(int pass=0;pass<2;pass++)
        {
            if(pass==1)remapped=run(remapped,true,["--trace-and-optimize"]);
            var output=remapped.Roots.Single();
            check(output.Children.Select(c=>c.Name).Order().SequenceEqual(["Left","Right"]),"Legacy clip owners retained");
            foreach(var owner in output.Children)
            {
                var animation=owner.Components.Single(c=>c.ClassId==111).Properties;
                var key=animation["m_Animation"]["$snapshot"].Scalar;
                var legacy=output.Snapshots[key];
                var path=legacy.Fields.Rows("curves").Single().Children.TextOf("path");
                check(legacy.Fields.FlagOf("legacy") && animation["m_Animations"].Items.Single()["$snapshot"].Scalar==key &&
                    path==(owner.Name=="Left"?"Mount/Body":"Body") && owner.Find(path)!=null,
                    "Shared legacy clip resolves relative to "+owner.Name);
            }
        }
    }

    static void VerifyObj(Action<bool,string> check)
    {
        var folder=Path.Combine(UpstreamTests.Source,"TexTransTool","TestCode","AtlasTexture");
        var backend=new Unilacrum.Prefabs.UfbxBackend();
        var project=Directory.CreateTempSubdirectory();
        try
        {
            var assets=project.CreateSubdirectory("Assets");
            foreach(var path in Directory.EnumerateFiles(folder))
                if(Path.GetExtension(path) is ".obj" or ".prefab" or ".meta")
                    File.Copy(path,Path.Combine(assets.FullName,Path.GetFileName(path)));
            var items=MofuRun.LocalTestInventory.Scan(project.FullName,false,4,fullScan:true).ToArray();
            check(items.Length>=10 && items.All(i=>i.Error==null),"Expand TexTransTool AtlasTexture prefab variants with OBJ overrides");
            const string guid="11111111111111111111111111111111";
            string obj=Path.Combine(assets.FullName,"Triangle.obj");
            File.WriteAllText(obj,"o Triangle\nv 0 0 0\nv 0 1 0\nv 1 0 0\nf 1 2 3\n");
            File.WriteAllText(obj+".meta","guid: "+guid+"\nModelImporter:\n  serializedVersion: 22102\n");
            SceneDocument MissingMesh()
            {
                var root=new SceneDocument().CreateGameObject("Avatar");
                var mesh=Reference(4300999,guid,3);
                var child=root.CreateChild("Static");
                child.AddComponent(33,"MeshFilter",("m_Mesh",mesh));
                child.AddComponent(23,"MeshRenderer",("m_Materials",Sequence()));
                root.CreateChild("Skin").AddComponent(137,"SkinnedMeshRenderer",("m_Mesh",mesh),("m_Materials",Sequence()));
                return root.Scene;
            }
            try {new MofuRun.SceneBinding(MissingMesh(),project.FullName,project:true);check(false,"Missing mesh must fail strict import");}
            catch(InvalidDataException e) when(e.Message.Contains("Missing model mesh subasset")) {}
            var preview=new MofuRun.Build(MissingMesh(),project.FullName,project:true,tolerateMissing:true);
            preview.Run(null,localTest:true);
            var slots=preview.Output.Nodes.SelectMany(n=>n.Snapshots.Values)
                .Where(s=>s.TypeName is "MeshFilter" or "SkinnedMeshRenderer").ToArray();
            check(slots.Length==2 && slots.All(s=>s["m_Mesh"].GetValue<string>()==""),
                "An unresolved model mesh leaves empty static and skinned slots without substituting a different mesh");
            PlaybackTests.Bundle(preview.Output);
        }
        finally {project.Delete(true);}
        foreach(var (name,count) in new[]{("OverCrossIslandMesh",8),("SomeVerTexCrossSubMeshUseIslandMesh",6)})
        {
            var path=Path.Combine(folder,name+".obj");
            var model=backend.Import(path);
            var child=model.Roots.Single().Children.Single();
            var mesh=model.Meshes[child.MeshId];
            check(child.Name=="default" && mesh.Name=="default" && mesh.Vertices.Count==count &&
                mesh.UV0.Count==count && mesh.SubMeshIndexCounts.SequenceEqual(new[]{6,6}) &&
                child.MaterialIds.Select(id=>model.Materials[id].External?.Guid).SequenceEqual(
                    new[]{"1aa661405586ebfcbb8a2bb26e7bd679","2316f38ee0bacd4d3b1ed8be0c66c0b7"}),
                "OBJ hierarchy, UV seams, quad triangulation and material remaps: "+name);
        }
    }

    static void VerifyModelMaterials(Func<SceneDocument,bool,string[],SceneDocument> run, Action<bool,string> check)
    {
        {
            var fixture=new SceneDocument();
            fixture.AddPrefabInstance(62312,"deb0147504bf4598aca1da921646225e");
            string fixtures=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../Fixtures"));
            var decoded=run(fixture,true,["--assets",fixtures]);
            var material=decoded.Materials.Values.Single();
            var slot=material.Textures.Single();
            var image=decoded.Textures[slot.Id];
            check(slot.Embedded && slot.FileName=="Ink.tga" && image.Width==2 && image.Height==2 &&
                image.Rgba32.SequenceEqual(new byte[]{255,0,0,255,0,255,0,255,0,0,255,255,255,255,255,255}),
                "Inline FBX texture bytes and orientation");
            PlaybackTests.Bundle(decoded);
            PlaybackTests.Bundle(run(decoded,true,["--trace-and-optimize"]));

            // A mesh reference must not import the model's unrelated texture
            // remaps. A prefab reference still requests a full model import.
            var directory=Directory.CreateTempSubdirectory();
            try
            {
                const string guid="deb0147504bf4598aca1da921646225e";
                string sourceFile=Path.Combine(fixtures,"Swatch.fbx");
                string copy=Path.Combine(directory.FullName,"Swatch.fbx");
                File.Copy(sourceFile,copy);
                const string second="f56a861ac160483a8cde259c94c5e925";
                var other=Path.Combine(directory.FullName,"Other.fbx");
                File.Copy(sourceFile,other);
                File.Copy(sourceFile+".meta",copy+".meta");
                File.WriteAllText(other+".meta",File.ReadAllText(sourceFile+".meta").Replace(guid,second));
                long transform=Unilacrum.Prefabs.FbxObjectIds.Read(copy).Component("",4,"Transform");
                var pair=new SceneDocument();
                var parent=pair.CreateGameObject("Pair").UnityIds().Value.Transform;
                pair.AddNestedPrefab(1234,guid,transform,3456,parent,0);
                pair.AddNestedPrefab(5678,second,transform,7654,parent,1);
                var first=run(pair,true,["--assets",directory.FullName]);
                var cachedPair=run(pair,true,["--assets",directory.FullName]);
                check(first.Roots.Single().Children.Select(c=>c.Name).SequenceEqual(["Swatch","Other"]) &&
                    first.Data.Equals(cachedPair.Data),"parallel sibling FBX order and cache round trip");
                File.WriteAllText(copy+".meta",File.ReadAllText(sourceFile+".meta")+"""

                      externalObjects:
                      - first:
                          type: UnityEngine:Texture2D
                          name: Ink
                        second: {fileID: 2800000, guid: 864760022f5447dbac16cb60af8f5efd, type: 3}
                    """);
                var modelMesh=decoded.Meshes.Values.Single();
                var scene=new SceneDocument();
                const string materialGuid="bbf89351860547b5bb3df4c3a73e2a5a";
                string materialFile=Path.Combine(directory.FullName,"override.mat");
                File.WriteAllText(materialFile+".meta","guid: "+materialGuid+"\n");
                File.WriteAllText(materialFile,"""
                    %YAML 1.1
                    %TAG !u! tag:unity3d.com,2011:
                    --- !u!21 &2100000
                    Material:
                      m_Name: Test
                      m_Shader: {fileID: 46, guid: 0000000000000000f000000000000000, type: 0}
                      m_SavedProperties:
                        m_Colors:
                        - _Color: {r: 0.25, g: 0.5, b: 1, a: 1}
                    """);
                var item=scene.CreateGameObject("Avatar").CreateChild("Mesh");
                item.AddComponent(33,"MeshFilter",("m_Mesh",
                    Reference(Unilacrum.Prefabs.ModelIds.Mesh(modelMesh.Name),guid)));
                item.AddComponent(23,"MeshRenderer",("m_Materials",Sequence(Reference(2100000,materialGuid,2))));
                var isolated=run(scene,true,["--assets",directory.FullName]);
                check(isolated.Meshes.Count==1 && isolated.Textures.Count==0 &&
                    isolated.Nodes.Single(n=>n.MeshId.Length!=0).MaterialIds.Count==1 &&
                    isolated.Materials.Values.Single().BaseColor.X==.25f,"FBX mesh subasset keeps prefab material slots");
                PlaybackTests.Bundle(isolated);
                run(fixture,false,["--assets",directory.FullName]);
            }
            finally { directory.Delete(true); }
        }
        const string model="f82f1fb9ae1cd4a4f8e26246871a90d4";
        var source=Path.Combine(UpstreamTests.Source,"modular-avatar/UnitTests~");
        var avatar=new SceneDocument();
        avatar.AddPrefabInstance(4891,model);
        var built=run(avatar,true,["--assets",source,"--project-components"]);
        var rig=built.Roots.Single().Snapshots["Animator.avatar"];
        check(rig["m_HumanDescription"]["m_Human"].Children.Count==0 &&
            rig["m_Avatar"]["m_AvatarSkeleton"]["data"]["m_Node"].Children.Count==built.Nodes.Count &&
            rig["m_TOS"].Children.Any(p=>p.Children.TextOf("second")=="Body"),"Project the generic FBX hierarchy");
        PlaybackTests.Bundle(built);
        var mesh=built.Nodes.Single(n=>n.MeshId!="");
        check(mesh.MaterialIds.Count>=5 && mesh.MaterialIds.Distinct().Count()==1 &&
            built.Materials[mesh.MaterialIds[0]].External==null,"Share FBX material remaps across all slots");
        var again=run(built,true,["--trace-and-optimize"]);
        check(again.Roots.Single().Snapshots["Animator.avatar"]["m_TOS"].Children.Count==again.Nodes.Count &&
            again.Nodes.Count<built.Nodes.Count,"Rebuild the generated rig after removing unused bones");
        PlaybackTests.Bundle(again);
        check(again.Materials.Count==1 && again.Nodes.Single(n=>n.MeshId!="").MaterialIds.Distinct().Count()==1,
            "Keep material identity after optimizing without the FBX");
    }

    // Validate values in the serialized result, independently of the
    // in-memory passes and independently of whether re-import succeeds.
    internal static void CheckModel(string name,SceneDocument output,bool trace)
    {
        var root=output.Roots.Single();
        void Require(bool ok)
        {
            if(!ok)throw new InvalidDataException("Unexpected result for "+name);
        }
        IEnumerable<(string path,string property,float value)> Curves()=>
            root.Snapshots.Values.Where(s=>s.TypeName=="AnimationClip").SelectMany(s=>s.Fields.Rows("curves"))
                .Where(c=>c.Children.Any(f=>f.Name=="keys"))
                .Select(c=>(c.Children.TextOf("path"),c.Children.TextOf("property"),BitConverter.ToSingle(c["keys"].GetValue<ReadOnlyMemory<byte>>().Span[4..])));
        switch(name)
        {
            case "ScaleAdjuster_FixesHumanAvatarDescription":
                var avatar=root.HumanoidAvatar;
                var head=avatar.Human.Single(b=>b.HumanName=="Head").BoneName;
                var position=output.Nodes.First(n=>n.Name==head).LocalPosition;
                Require(Vector3.Distance(position,avatar.Skeleton.First(b=>b.Name==head).Position)<.001f);
                break;
            case "BlendshapeSyncIntegrationTest" or "BlendshapeSyncReplaceObjectTest" when !trace:
                var values=Curves().ToHashSet();
                Require(values.Contains(("SyncedMesh","blendShape.shape_0_local",.1f)) &&
                    values.Contains(("SyncedMesh","blendShape.shape_1",.2f)) &&
                    values.Contains(("BaseMesh","blendShape.shape_0_local",.3f)));
                break;
            case "StaticOverrideTest" when !trace:
                Require(Curves().Contains(("mesh","blendShape.bottom",50f)));
                break;
            case "DeletionTest" or "DeletionTest_WithAnimation" or "DeletionTest_UnderParent":
                var vertices=output.Meshes.Values.SelectMany(m=>m.Vertices).ToArray();
                Require(vertices.Length>0 && vertices.All(v=>v.Z>=0));
                break;
            case "NaNimationTest" or "NaNimationTest_no_bones" or "PreventMergingNaNimationBuffers":
                // AAO may merge the identity buffer into the generated bone
                // and rewrite both the mesh and the animation to the new path.
                var bones=output.Nodes.Where(n=>n.Name.Contains("NaNimatedBone for ",StringComparison.Ordinal)).ToArray();
                var skin=output.Nodes.Where(n=>n.Deformation!=null).SelectMany(n=>n.Deformation.Bones).Select(b=>b.NodeId).ToHashSet();
                var targets=Curves().Where(c=>c.property=="m_LocalScale.x" && float.IsNaN(c.value))
                    .Select(c=>root.Find(c.path)?.Id).ToHashSet();
                Require(bones.Length>0 && bones.All(b=>b.LocalScale==Vector3.One && skin.Contains(b.Id) && targets.Contains(b.Id) &&
                    (trace || b.Parent.Name.StartsWith("NaNimatedBuffer",StringComparison.Ordinal))));
                break;
        }
    }
}
