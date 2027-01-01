// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using MofuRun;
using Unilacrum;
using Unilacrum.Yaml;
using static Unilacrum.ComponentValue;

internal static class InventoryTests
{
    sealed class CrashingImporter : Unilacrum.Importers.IPrefabImporter
    {
        public System.Collections.Generic.IReadOnlyCollection<string> Extensions=>new[]{".psd"};
        public void Import(Unilacrum.Importers.PrefabImportContext context,Stream destination)
        {
            var child=new System.Diagnostics.ProcessStartInfo("/bin/sh");
            child.ArgumentList.Add("-c");
            child.ArgumentList.Add("ulimit -c 0; kill -ABRT $$");
            InventoryImporter.Run(child,destination);
        }
    }

    internal static void Verify(Action<bool,string> check)
    {
        var project=Directory.CreateTempSubdirectory();
        try
        {
            var assets=project.CreateSubdirectory("Assets");
            string Save(string name,SceneDocument scene)
            {
                var asset=SceneYaml.Export(scene,Path.GetFileName(name)).First();
                string file=Path.Combine(assets.FullName,name);
                File.WriteAllText(file,asset.Content.Source);
                File.WriteAllText(file+".meta",asset.Metadata.Source);
                return asset.Guid;
            }
            void Descriptor(SceneNode n)=>n.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
            SceneComponent Pipeline(SceneNode n)=>n.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861);
            var root=new SceneDocument().CreateGameObject("Secret");
            Descriptor(root);
            var pipeline=Pipeline(root);
            string guid=Save("base.prefab",root.Scene);
            var variant=new SceneDocument();
            var instance=variant.AddPrefabInstance(12345,guid);
            Save("variant.prefab",variant);
            var modification=instance.Modification;
            modification.SetEntry("m_RemovedComponents",modification["m_RemovedComponents"],
                Sequence(Reference(pipeline.FileId,guid)));
            Save("removed.prefab",variant);
            var scene=new SceneDocument();
            var parent=scene.CreateGameObject("Container");
            Descriptor(parent);
            Pipeline(parent.CreateChild("Separate"));
            var nested=parent.CreateChild("Duplicate");
            nested.Active=false;
            Descriptor(nested);
            Pipeline(nested);
            nested.CreateChild("Keep");
            var other=scene.CreateGameObject("Duplicate");
            Descriptor(other);
            Pipeline(other);
            scene.AddSetting(SceneSettingKind.RenderSettings,77,Mapping(("m_Fog",Text("1"))));
            Save("avatars.unity",scene);
            var broken=new SceneDocument();
            broken.AddPrefabInstance(45678,"abcdefabcdefabcdefabcdefabcdefab");
            Save("broken.prefab",broken);
            var items=LocalTestInventory.Scan(project.FullName).ToDictionary(i=>Path.GetFileName(i.Path));
            check(items.Count==5 && items["base.prefab"].Avatars.Length==1 &&
                items["variant.prefab"].Avatars.Length==1 && items["removed.prefab"] is {Error:null,Avatars.Length:0}
                && items["broken.prefab"] is {Error:null,Avatars.Length:0},"Keep scanning after a missing prefab dependency");
            if(!OperatingSystem.IsWindows())
            {
                var external=project.CreateSubdirectory(".Shared~");
                string mount=Path.Combine(assets.FullName,"Mounted");
                Directory.CreateSymbolicLink(mount,"../.Shared~");
                foreach(string ignoredName in new[]{".ignored","ignored~","CVS","cvs"})
                    Directory.CreateSymbolicLink(Path.Combine(assets.FullName,ignoredName),"../.Shared~");
                File.CreateSymbolicLink(Path.Combine(assets.FullName,".ignored.prefab"),"Mounted/base.prefab");
                Directory.CreateSymbolicLink(Path.Combine(external.FullName,"back"),assets.FullName);
                File.CreateSymbolicLink(Path.Combine(external.FullName,"broken.prefab"),"missing");
                foreach(string suffix in new[]{"",".meta"})
                    File.Move(Path.Combine(assets.FullName,"base.prefab"+suffix),Path.Combine(mount,"base.prefab"+suffix));
                var linked=LocalTestInventory.Scan(project.FullName).ToArray();
                check(linked.Length==5 && linked.Single(i=>i.Path.EndsWith("variant.prefab")).Avatars.Length==1 &&
                    linked.Single(i=>i.Path.EndsWith("base.prefab")).Path.Contains("Mounted"),
                    "Follow linked asset directories once per branch and preserve logical prefab paths");
                var packages=project.CreateSubdirectory("Packages");
                File.WriteAllText(Path.Combine(packages.FullName,"manifest.json"),"{\"dependencies\":{}}");
                Directory.CreateSymbolicLink(Path.Combine(packages.FullName,"unregistered"),"../.Shared~");
                check(LocalTestInventory.Scan(project.FullName).Count()==5,
                    "Ignore package links without package.json in a Unity project");
                Directory.Delete(mount);
                Directory.Delete(Path.Combine(external.FullName,"back"));
                File.WriteAllText(Path.Combine(external.FullName,"package.json"),
                    "{\"name\":\"com.example.linked\",\"version\":\"1.0.0\"}");
                check(LocalTestInventory.Scan(project.FullName).Single(i=>i.Path.EndsWith("base.prefab")).Avatars.Length==1,
                    "Follow a linked embedded package with a manifest");
                foreach(string suffix in new[]{"",".meta"})
                    File.Move(Path.Combine(external.FullName,"base.prefab"+suffix),Path.Combine(assets.FullName,"base.prefab"+suffix));
            }
            var sdk=project.CreateSubdirectory("Packages/com.vrchat.avatars/Samples");
            File.WriteAllText(Path.Combine(sdk.Parent.FullName,"package.json"),
                "{\"name\":\"com.vrchat.avatars\",\"version\":\"1.0.0\"}");
            foreach(string ext in new[]{".prefab",".prefab.meta"})
                File.Move(Path.Combine(assets.FullName,"base"+ext),Path.Combine(sdk.FullName,"base"+ext));
            foreach(string folder in new[]{"Packages/example/UnitTests~/Nested","Packages/example/Test~",
                "Packages/example/Samples~","Assets/.hidden","Assets/Backup~"})
            {
                var ignored=project.CreateSubdirectory(folder);
                foreach(string ext in new[]{".prefab",".prefab.meta"})
                    File.Copy(Path.Combine(sdk.FullName,"base"+ext),Path.Combine(ignored.FullName,"ignored"+ext));
            }
            var filtered=LocalTestInventory.Scan(project.FullName).ToDictionary(i=>Path.GetFileName(i.Path));
            check(!filtered.ContainsKey("ignored.prefab") && !filtered.ContainsKey("base.prefab") && filtered["variant.prefab"].Avatars.Length==1,
                "Exclude SDK entries but resolve user variants of SDK prefabs");
            check(LocalTestInventory.Scan(project.FullName,includeSdkAvatars:true)
                .Single(i=>Path.GetFileName(i.Path)=="base.prefab").Avatars.Length==1,"Opt into SDK avatars");
            check(!LocalTestInventory.Scan(project.FullName,true,2,fullScan:true)
                .Any(i=>i.Path.EndsWith("ignored.prefab")),"Ignored project folders stay outside full validation and GUID indexing");
            // Each file warms its parent for the next one. Reuse cannot bypass
            // the expansion depth check or mutate a sibling's inherited components.
            var chain=guid;
            for(int depth=1;depth<=129;depth++)
            {
                var layer=new SceneDocument();
                layer.AddPrefabInstance(100000+depth,chain);
                chain=Save($"layer{depth:D3}.prefab",layer);
            }
            assets.CreateSubdirectory("a/deep");
            assets.CreateSubdirectory("z");
            Save("a/deep/early.prefab",variant);
            Save("z/late.prefab",variant);
            var ordered=LocalTestInventory.Scan(project.FullName,false,1).ToArray();
            var parallel=LocalTestInventory.Scan(project.FullName,false,4).ToArray();
            check(ordered.Length==parallel.Length && ordered.Zip(parallel).All(pair=>
                pair.First.Path==pair.Second.Path && pair.First.Avatars.SequenceEqual(pair.Second.Avatars) &&
                (pair.First.Error==null)==(pair.Second.Error==null)),
                "Parallel discovery preserves paths, avatar IDs, ordering and failed entries");
            check(ordered.Select(i=>i.Path).SequenceEqual(ordered.Select(i=>i.Path).OrderBy(p=>p.Count(c=>c==Path.DirectorySeparatorChar)).ThenBy(p=>p,StringComparer.Ordinal)) &&
                ordered.Single(i=>i.Path.EndsWith("layer128.prefab")).Avatars.Length==1 &&
                ordered.Single(i=>i.Path.EndsWith("layer129.prefab")).Error?.Contains("excessively deep")==true &&
                ordered.Single(i=>i.Path.EndsWith("variant.prefab")).Avatars.Length==1,
                "Ordered inventory, depth limit and recovery after cached expansion failures");
            // A non-avatar model override with a nonexistent target needs no
            // geometry during discovery, but full validation must still fail.
            const string model="21b5f945baf778e5338d4cfc6cbbdc12";
            var fbx=Path.Combine(assets.FullName,"Turn.fbx");
            string fixture=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../Fixtures/Turn.fbx"));
            foreach(string suffix in new[]{"",".meta"})File.Copy(fixture+suffix,fbx+suffix);
            var prop=new SceneDocument();
            prop.AddPrefabInstance(123,model,Mapping(("target",Reference(5123456,model)),
                ("propertyPath",Text("m_Name")),("value",Text("Stale")),("objectReference",Reference(0))));
            var propGuid=Save("prop.prefab",prop);
            var inherited=new SceneDocument();
            inherited.AddPrefabInstance(456,propGuid);
            Save("prop-variant.prefab",inherited);

            // Inherited SDK scripts and overrides introducing both SDK scripts
            // must force expansion even when the same hierarchy contains a model.
            long tr=Unilacrum.Prefabs.FbxObjectIds.Read(fbx).Component("",4,"Transform");
            var host=new SceneDocument().CreateGameObject("Host");
            host.Scene.AddNestedPrefab(1101,model,tr,2201,host.UnityIds().Value.Transform,0);
            var first=host.AddMonoBehaviour("11111111111111111111111111111111",11500000);
            var second=host.AddMonoBehaviour("22222222222222222222222222222222",11500000);
            string hostGuid=Save("host.prefab",host.Scene);
            ComponentValue Identifier(SceneComponent c,string name)=>Mapping(
                ("target",Reference(c.FileId,hostGuid)),("propertyPath",Text("m_EditorClassIdentifier")),
                ("value",Text(name)),("objectReference",Reference(0)));
            var changed=new SceneDocument();
            changed.AddPrefabInstance(3456,hostGuid,Identifier(first,"VRCAvatarDescriptor"),Identifier(second,"PipelineManager"));
            var reserved=new SceneDocument();
            reserved.AddPrefabInstance(3457,hostGuid,Mapping(("target",Reference(first.FileId,hostGuid)),
                ("propertyPath",Text("m_Script")),("value",Text("")),
                ("objectReference",Reference(542108242,"67cc4cb7839cd3741b63733d5adf0442"))));
            Save("reserved.prefab",reserved);
            string changedGuid=Save("changed.prefab",changed);
            var derived=new SceneDocument();
            derived.AddPrefabInstance(5678,changedGuid);
            Save("derived.prefab",derived);
            var direct=new SceneDocument().CreateGameObject("Direct");
            direct.Scene.AddNestedPrefab(1102,model,tr,2202,direct.UnityIds().Value.Transform,0);
            Descriptor(direct);
            Pipeline(direct);
            Save("direct.prefab",direct.Scene);
            var brokenWrapper=File.ReadAllText(Path.Combine(assets.FullName,"prop.prefab"))
                .Replace(model,"deadbeefdeadbeefdeadbeefdeadbeef");
            File.WriteAllText(Path.Combine(assets.FullName,"missing-model.prefab"),brokenWrapper);
            var mixed=new SceneDocument().CreateGameObject("StillPresent");
            Descriptor(mixed);
            Pipeline(mixed);
            mixed.Scene.AddNestedPrefab(991,"abcdefabcdefabcdefabcdefabcdefab",42,992,mixed.UnityIds().Value.Transform,0);
            Save("mixed.prefab",mixed.Scene);
            var stale=new SceneDocument();
            var staleInstance=stale.AddPrefabInstance(333,guid);
            var edits=staleInstance.Modification;
            edits.SetEntry("m_RemovedComponents",edits["m_RemovedComponents"],Sequence(
                Reference(1234567,"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")));
            Save("stale.prefab",stale);
            var foreign=new SceneDocument();
            foreign.AddPrefabInstance(334,guid,Mapping(
                ("target",Reference(root.UnityIds().Value.GameObject,"dddddddddddddddddddddddddddddddd")),
                ("propertyPath",Text("m_Name")),("value",Text("Wrong")),("objectReference",Reference(0))));
            Save("foreign.prefab",foreign);
            var stripped=new SceneDocument().CreateGameObject("Kept");
            Descriptor(stripped);
            Pipeline(stripped);
            stripped.Scene.AddNestedPrefab(993,guid,998877,994,stripped.UnityIds().Value.Transform,0);
            Save("stripped.prefab",stripped.Scene);
            var orphan=new SceneDocument();
            var orphanHost=orphan.CreateGameObject("Host");
            var orphanParent=orphan.AddNestedPrefab(881,guid,998877,882,orphanHost.UnityIds().Value.Transform,0);
            orphan.AddNestedPrefab(883,guid,root.UnityIds().Value.Transform,884,882,0);
            var insertion=orphanParent.Modification;
            insertion.SetEntry("m_AddedGameObjects",insertion["m_AddedGameObjects"],Sequence(Mapping(
                ("targetCorrespondingSourceObject",Reference(998877,guid)),
                ("insertIndex",Text("-1")),("addedObject",Reference(884)))));
            string orphanGuid=Save("orphan.prefab",new SceneDocument(orphan.Manifest,orphan.Data));
            var derivedOrphan=new SceneDocument();
            derivedOrphan.AddPrefabInstance(885,orphanGuid);
            string derivedGuid=Save("orphan-variant.prefab",derivedOrphan);
            var outer=new SceneDocument();
            outer.AddPrefabInstance(886,derivedGuid);
            Save("orphan-outer.prefab",outer);
            var managed=new SceneDocument();
            managed.AddPrefabInstance(887,guid,
                Mapping(("target",Reference(pipeline.FileId,guid)),("propertyPath",Text("managedReferences[12].weight")),
                    ("value",Text("1")),("objectReference",Reference(0))),
                Mapping(("target",Reference(root.UnityIds().Value.GameObject,guid)),("propertyPath",Text("m_Name")),
                    ("value",Text("Live")),("objectReference",Reference(0))));
            Save("managed.prefab",managed);
            var ui=new SceneDocument();
            var avatar=ui.CreateGameObject("With UI");
            Descriptor(avatar);
            Pipeline(avatar);
            var panel=avatar.CreateChild("Panel");
            Save("ui.prefab",ui);
            string uiPath=Path.Combine(assets.FullName,"ui.prefab");
            long panelId=panel.UnityIds().Value.Transform;
            File.WriteAllText(uiPath,File.ReadAllText(uiPath).Replace($"--- !u!4 &{panelId}\nTransform:",
                $"--- !u!224 &{panelId}\nRectTransform:\n  m_AnchoredPosition: {{x: 3, y: 7}}"));
            var fast=LocalTestInventory.Scan(project.FullName,false,4).ToDictionary(i=>Path.GetFileName(i.Path));
            var full=LocalTestInventory.Scan(project.FullName,false,4,true).ToDictionary(i=>Path.GetFileName(i.Path));
            check(fast["ui.prefab"].Avatars.Single().Name=="With UI" && full["ui.prefab"].Error?.Contains("RectTransform")==true,
                "Discovery retains avatars with UI children without hiding unsupported layouts from full validation");
            check(fast["missing-model.prefab"].Error==null && full["missing-model.prefab"].Error?.Contains("Missing prefab dependency")==true,
                "Full scan still diagnoses missing dependencies");
            foreach(string file in new[]{"mixed.prefab","stale.prefab"})
                check(fast[file] is {Error:null,Avatars.Length:1} && full[file].Error!=null,
                    "Preserve surviving avatar during discovery: "+file);
            check(fast["foreign.prefab"].Avatars.Single().Name==root.Name && full["foreign.prefab"].Error!=null,
                "Override from a different GUID cannot overwrite a coincident file ID");
            check(fast["stripped.prefab"] is {Error:null,Avatars.Length:2} && full["stripped.prefab"].Error!=null,
                "A stale stripped pointer does not discard the live nested avatar");
            check(fast["orphan.prefab"] is {Error:null,Avatars.Length:2} && full["orphan.prefab"].Error!=null,
                "Missing insertion parent keeps the added prefab available for discovery");
            check(fast["orphan-outer.prefab"] is {Error:null,Avatars.Length:2} && full["orphan-outer.prefab"].Error!=null,
                "A detached child remains discoverable across successive variants");
            check(fast["managed.prefab"].Avatars.Single().Name=="Live" &&
                full["managed.prefab"].Error?.Contains("Missing managed reference 12")==true,
                "Preview skips only the stale managed property and strict expansion rejects it");
            string psd=Path.Combine(assets.FullName,"layer.psd");
            File.WriteAllBytes(psd,PsdFixture.Layers(false));
            var layered=new SceneDocument();
            layered.AddPrefabInstance(458,PsdFixture.Source);
            Save("layer.prefab",layered);
            var isolated=new InventoryImporter();
            LocalTestInventory Layer(string metadata)
            {
                File.WriteAllText(psd+".meta",metadata);
                return LocalTestInventory.Scan(project.FullName,false,2,false,isolated)
                    .Single(item=>Path.GetFileName(item.Path)=="layer.prefab");
            }
            check(Layer(PsdFixture.CanvasMeta).Error==null,"ScriptedImporter selects TTT in the inventory worker");
            string ordinary="guid: "+PsdFixture.Source+"\nTextureImporter: {}\n";
            check(Layer(ordinary).Error==null &&
                LocalTestInventory.Scan(project.FullName,false,2,true,isolated).Single(i=>Path.GetFileName(i.Path)=="layer.prefab")
                    .Error?.Contains("does not select")==true &&
                Layer(PsdFixture.CanvasMeta.Replace("c8ff8c08909365c428b76b2e5a47e7b6","aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")).Error?.Contains("does not select")==true,
                "A prior canvas cache hit cannot override TextureImporter or a different script");
            foreach(string selector in new[]{"importerOverride:", "importerOverride: {}", "importerOverride: TextureImporter",
                "importerOverride: {nativeImporterType: 0, scriptedImporterType: {Hash: 00000000000000000000000000000000}}",
                "importerOverride: {nativeImporterType: 1006, scriptedImporterType: {Hash: 00000000000000000000000000000000}}",
                "ScriptedImporter: {}", "ScriptedImporter: {script: {fileID: 0}}"})
            {
                File.WriteAllText(psd+".meta",ordinary+selector+"\n");
                check(TexTransToolPsdImporter.IsTexture(psd),"Empty or default PSD selection should use TextureImporter: "+selector);
            }
            check(Layer(PsdFixture.CanvasMeta+"importerOverride: {}\n").Error==null && !TexTransToolPsdImporter.IsTexture(psd),
                "An empty override does not mask an explicit TTT script");
            check(Layer(ordinary+"importerOverride: {}\n").Error==null,"A default importer does not create a canvas");
            var textureScene=new SceneDocument();
            textureScene.CreateGameObject("Avatar");
            textureScene.AddPrefabInstance(458,PsdFixture.Source);
            var standard=new SceneBinding(textureScene,project.FullName,project:true,tolerateMissing:true);
            var composite=standard.LoadTexture(PsdFixture.Source);
            check(standard.Scene.Nodes.Count==1 && composite.width==64 &&
                composite.GetPixels32().All(pixel=>pixel.r==0 && pixel.g==0 && pixel.b==0 && pixel.a==255),
                "A stale canvas instance does not hide the saved black composite behind the visible green layer");
            check(Layer(ordinary+"importerOverride: net.rs64.ttt-psd-importer.editor:net.rs64.TexTransTool.PSDImporter:TexTransToolPSDImporter\n").Error==null,
                "An explicit TTT override takes precedence over retained texture settings");
            string legacy=ordinary+"""
                importerOverride:
                  nativeImporterType: 2089858483
                  scriptedImporterType:
                    Hash: 98f16ade8d836d8ce6bf5570ab660d2e
                """;
            check(Layer(legacy).Error==null &&
                Layer(legacy.Replace("98f16ade","98f16adf")).Error?.Contains("does not select")==true &&
                Layer(legacy.Replace("2089858483","28")).Error?.Contains("does not select")==true,
                "Legacy importer override requires both the ScriptedImporter ID and the matching TTT type hash");
            File.WriteAllBytes(psd,PsdFixture.Layers(false,gradient:true));
            var previousError=Console.Error;
            var cacheSetting=Environment.GetEnvironmentVariable("MFR_IMPORT_CACHE");
            using(var assertions=new StringWriter())
            {
                try
                {
                    Environment.SetEnvironmentVariable("MFR_IMPORT_CACHE","0");
                    Console.SetError(assertions);
                    var imported=Layer(PsdFixture.CanvasMeta);
                    check(imported.Error==null && assertions.ToString().Contains("[Assertion]"),
                        "Importer assertion must log and continue: "+imported.Error+" "+assertions);
                }
                finally
                {
                    Console.SetError(previousError);
                    Environment.SetEnvironmentVariable("MFR_IMPORT_CACHE",cacheSetting);
                }
            }
            File.WriteAllBytes(psd,PsdFixture.Layers(false));
            File.WriteAllText(psd+".meta",legacy);
            if(OperatingSystem.IsLinux())
            {
                var rows=LocalTestInventory.Scan(project.FullName,false,2,false,new CrashingImporter()).ToDictionary(i=>Path.GetFileName(i.Path));
                check(rows["layer.prefab"].Error?.Contains("Prefab importer exited with code 134")==true &&
                    rows["variant.prefab"].Avatars.Length==1,"An aborted importer does not terminate later inventory rows");
            }
            const string menuGuid="11111111111111111111111111111111";
            string menuPath=Path.Combine(assets.FullName,"Menu.asset");
            File.WriteAllText(menuPath+".meta","guid: "+menuGuid+"\n");
            File.WriteAllText(menuPath,"""
                %YAML 1.1
                %TAG !u! tag:unity3d.com,2011:
                --- !u!114 &11400000
                MonoBehaviour:
                  m_Script: {fileID: -340790334, guid: 67cc4cb7839cd3741b63733d5adf0442, type: 3}
                  controls:
                  - name: Lost
                    type: 2
                    subMenu: {fileID: 11400000, guid: 22222222222222222222222222222222, type: 2}
                  - name: Kept
                    icon: {fileID: 882}

                """);
            var menuRoot=new SceneDocument().CreateGameObject("Menu");
            menuRoot.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
                ("customExpressions",Text("1")),("expressionsMenu",Reference(11400000,menuGuid,2)),
                ("expressionParameters",Reference(11400000,"44444444444444444444444444444444",2)));
            menuRoot.AddMonoBehaviour("3b29d45007c5493d926d2cd45a489529",("Control",Mapping(
                ("name",Text("Keep item")),("type",Text("2")),("subMenu",Reference(11400000,"22222222222222222222222222222222",2)))));
            menuRoot.AddMonoBehaviour(PackageTests.Script<Aoyon.FaceTune.ExpressionDataComponent>(),
                ("HasFacialBlendShapes",Text("1")),("FacialBlendShapes",Mapping(
                    ("Clip",Reference(7400000,"33333333333333333333333333333333",2)))));
            var menus=new SceneBinding(menuRoot.Scene,project.FullName,project:true,tolerateMissing:true);
            var descriptor=menus.Root.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
            check(descriptor.customExpressions && descriptor.expressionsMenu && !descriptor.expressionParameters,
                "Local Test keeps a valid expressions menu when only the parameters asset is missing");
            var expression=menus.Root.GetComponent<Aoyon.FaceTune.ExpressionDataComponent>();
            check(expression.HasFacialBlendShapes && !expression.FacialBlendShapes.Clip,
                "Local Test keeps FaceTune settings when a referenced animation clip is absent");
            var item=menus.Root.GetComponent<nadena.dev.modular_avatar.core.ModularAvatarMenuItem>().Control;
            check(item.name=="Keep item" && !item.subMenu,"Local Test keeps MA items with a missing external submenu");
            var controls=menus.Scene.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="VRCExpressionsMenu")["controls"].Children;
            check(controls.Count==2 && controls[0]["subMenu"].GetValue<string>()=="" && controls[1]["name"].GetValue<string>()=="Kept" && controls[1]["icon"].GetValue<string>()=="",
                "Local Test clears a missing submenu and local icon but keeps the controls");
            var preview=new SceneBinding(mixed.Scene,project.FullName,project:true,tolerateMissing:true,localTestRoot:mixed.Id);
            check(preview.Scene.Roots.Single().Id==mixed.Id,"Missing nested prefab does not hide the selected avatar");
            foreach(string file in new[]{"prop.prefab","prop-variant.prefab"})
                check(fast[file] is { Error:null,Avatars.Length:0 } &&
                    full[file].Error?.Contains("Unresolved source object")==true,"Full scan validates "+file);
            check(fast["reserved.prefab"].Error?.Contains("Reserved field")==true &&
                full["reserved.prefab"].Error?.Contains("Reserved field")==true,"Do not skip unsupported script overrides");
            foreach(string file in new[]{"changed.prefab","derived.prefab","direct.prefab"})
                check(fast[file].Avatars.Length==1 && fast[file].Avatars.SequenceEqual(full[file].Avatars),
                    $"SDK override {file} fast={fast[file].Avatars.Length} full={full[file].Avatars.Length} {fast[file].Error} {full[file].Error}");
            var avatars=items["avatars.unity"].Avatars;
            check(avatars.Length==2 && avatars.Select(a=>a.Id).Distinct().Count()==2,
                "Include inactive and same-name avatars, require both components on one node");
            var selected=SceneBinding.SelectAvatar(scene,nested.Id);
            check(selected.Settings.Count==0 && selected.Nodes.Count==2 && selected.Roots.Single().Find("Keep")!=null,"Isolate a nested scene avatar");
            root.Scene.AddSetting(SceneSettingKind.NavMeshSettings,78,Mapping());
            var single=SceneBinding.SelectAvatar(root.Scene,root.Id);
            check(single.Settings.Count==0 && single.Roots.Single().Id==root.Id,
                "Exclude scene settings even when the avatar is the only root");
        }
        finally { project.Delete(true); }
    }
}
