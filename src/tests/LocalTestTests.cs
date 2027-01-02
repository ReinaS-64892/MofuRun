using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class LocalTestTests
{
    const string Texture="059b3049f42e452bb3dd650734f72d27";
    const string Material="9488e01959524d16a728cad0a8e357a0";
    const string Script="38f29898bf584444933379d2d191fc45";
    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var root=HumanoidTests.Model();
        root.AddMonoBehaviour(Script,("joint",root.Find("Pelvis").TransformReference));
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("ViewPosition",Mapping(("y",Text("1.5")))));
        check(run(root.Scene,true,[]).Roots.Single().Components.Any(c=>c.ScriptReference?["guid"].Scalar==Script),
            "Normal build retains unrecognized scripts");
        run(root.Scene,false,["--project-components"]);
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",306702890);
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",798808286);
        var test=new MofuRun.Build(root.Scene);
        test.Run(null,localTest:true);
        check(!test.Output.Nodes.SelectMany(n=>n.Components).Any() &&
            test.Output.Roots.Single().Snapshots.ContainsKey("AvatarDescriptor"),"Local Test keeps the descriptor and omits unsupported scripts and impostor setup");
        var projected=test.Output.Roots.Single();
        string assigned="avtr_"+Guid.NewGuid().ToString("D");
        var upload=MofuRun.AvatarBundleOptions.Assigned(assigned);
        try {upload.Prepare(projected);check(false,"missing PipelineManager must fail");}
        catch(InvalidDataException) {}
        projected.AddSnapshot(new ObjectSnapshot("PipelineManager","PipelineManager",[
            S("blueprintId",assigned),B("completedSDKPipeline",true)],"VRC.Core","VRCCore-Editor.dll"));
        check(upload.Prepare(projected).BlueprintId==assigned && projected.Snapshots["PipelineManager"]
            .Fields.FlagOf("completedSDKPipeline"),"explicit destination preserves matching pipeline");
        var anonymous=MofuRun.AvatarBundleOptions.Check().Prepare(projected);
        check(anonymous.TestMarker==null && anonymous.BlueprintId=="" &&
            projected.Snapshots["PipelineManager"].Fields.TextOf("blueprintId")=="" &&
            !projected.Snapshots["PipelineManager"].Fields.FlagOf("completedSDKPipeline"),
            "anonymous avatar export omits test markers, assignment and pipeline claims");
        try {upload.Prepare(projected);check(false,"an anonymous check cannot be reassigned by export");}
        catch(InvalidDataException) {}
        check(MofuRun.SceneBinding.BindingName("TTT:Image/1\\A")=="TTT_Image_1_A","generated texture label");
        MobileTargets(check);
        MobileShaders(check);
        MissingController(check);
        MissingLayerController(check);
        VerifyUnilacrumDirectory(check);
        VerifyGridSprites(run,check);
        VerifySurface(check);
    }

    static void UnsupportedComponents(DirectoryInfo project,SceneNode root,Action<bool,string> check)
    {
        var id="avtr_"+Guid.NewGuid().ToString("D");
        root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861,("blueprintId",Text(id)));
        root.AddMonoBehaviour(Script,("joint",root.Find("Pelvis").TransformReference));
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",798808286);
        root.AddComponent(99999,"UnknownNative");
        root.AddComponent(111,"Animation"); // Bound for dependency tracking, no player layout.
        root.AddMonoBehaviour("88db121b9ca3f4245a63b3de7c28fa18"); // Unsupported MA script
        var input=Path.Combine(project.FullName,"unsupported.ulac");
        using(var stream=File.Create(input))ScenePackage.Write(stream,root.Scene);
        var options=new MofuRun.AvatarBuildOptions { ProjectDirectory=project.FullName,
            Target=MofuRun.AvatarBuildTarget.Android, AvatarBundle=MofuRun.AvatarBundleOptions.Assigned(id) };
        var output=Path.Combine(project.FullName,"assigned.ulac");
        try { MofuRun.AvatarBuilder.Build(input,output,options);check(false,"Unsupported scripts fail by default"); }
        catch(NotSupportedException e) when(e.Message.Contains("Unsupported script")) {}
        foreach(bool trace in new[]{false,true})
        {
            var path=Path.Combine(project.FullName,$"assigned-{trace}.ulac");
            MofuRun.AvatarBuilder.Build(input,path,options with { AllowUnsupportedComponents=true,TraceAndOptimize=trace });
            using var stream=File.OpenRead(path);
            var avatar=ScenePackage.Read(stream).Roots.Single();
            check(!avatar.Scene.Nodes.SelectMany(n=>n.Components).Any() && avatar.Find("Pelvis")!=null &&
                avatar.Snapshots.ContainsKey("AvatarDescriptor") &&
                avatar.Snapshots["PipelineManager"].Fields.TextOf("blueprintId")==id,
                "Missing components removed without losing the assigned avatar or humanoid");
        }
        check(MofuRun.CommandLine.Main([input,output,"--project",project.FullName,"--local-test",
            "--build-target","android","--allow-unsupported-components"])==0,"Local Test accepts unsupported components on request");
        var bundle=Path.Combine(project.FullName,"unsupported.vrca");
        MofuRun.AvatarBuilder.Build(input,bundle,options with { AllowUnsupportedComponents=true });
        check(new FileInfo(bundle).Length>0,"Assigned export accepts missing components");
        using var local=File.OpenRead(output);
        check(ScenePackage.Read(local).Roots.Single().Snapshots.ContainsKey("AvatarDescriptor"),"Local Test descriptor");
    }

    static void MobileTargets(Action<bool,string> check)
    {
        var project=Directory.CreateTempSubdirectory();
        try
        {
            project.CreateSubdirectory("Assets");
            var root=new SceneDocument().CreateGameObject("Mobile");
            root.AddComponent(95,"Animator");
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("ViewPosition",Mapping(("y",Text("1.5")))));
            string id="avtr_"+Guid.NewGuid().ToString("D");
            root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861,("blueprintId",Text(id)));
            var input=Path.Combine(project.FullName,"input.ulac");
            using(var stream=File.Create(input))ScenePackage.Write(stream,root.Scene);
            foreach(string target in new[]{"android","ios"})
            {
                var output=Path.Combine(project.FullName,target);
                int Run(string extension)=>MofuRun.CommandLine.Main([input,output+extension,"--project",project.FullName,
                    "--avatar-check","--build-target",target]);
                check(Run(".ulac")==0,"Mobile projection "+target);
                using var stream=File.OpenRead(output+".ulac");
                var projected=ScenePackage.Read(stream).Roots.Single();
                check(projected.Snapshots.ContainsKey("AvatarDescriptor") &&
                    projected.Snapshots.ContainsKey("Animator.settings") &&
                    projected.Snapshots["PipelineManager"].Fields.TextOf("blueprintId")=="","Mobile snapshots "+target);
                check(Run(".vrca")==0 && new FileInfo(output+".vrca").Length>0,"Mobile bundle "+target);
            }
            var options=new MofuRun.AvatarBuildOptions {ProjectDirectory=project.FullName,
                Target=MofuRun.AvatarBuildTarget.IOS,AvatarBundle=MofuRun.AvatarBundleOptions.Assigned(id)};
            var assigned=Path.Combine(project.FullName,"assigned.vrca");
            MofuRun.AvatarBuilder.Build(input,assigned,options);
            check(new FileInfo(assigned).Length>0,"Assigned iOS export");

            var body=root.CreateChild("Body");
            body.MeshId=root.Scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]).Id;
            body.MaterialId=root.Scene.AddMaterial("paint",Vector3.One).Id;
            var source=Path.Combine(project.FullName,"mesh.ulac");
            using(var stream=File.Create(source))ScenePackage.Write(stream,root.Scene);
            var outputScene=Path.Combine(project.FullName,"mesh-output.ulac");
            MofuRun.AvatarBuilder.Build(source,outputScene,options);
            using(var stream=File.OpenRead(outputScene))
            {
                var result=ScenePackage.Read(stream);
                check(result.Materials.ContainsKey(result.Nodes.Single(n=>n.Name=="Body").MaterialId),
                    "Mobile projection retains the material");
            }
            var unsupported=Path.Combine(project.FullName,"mesh.vrca");
            try { MofuRun.AvatarBuilder.Build(source,unsupported,options);check(false,"Expected mobile shader diagnostic"); }
            catch(NotSupportedException e) when(e.Message.Contains("mobile avatar shader GUID")) {}
            check(!File.Exists(unsupported),"No partial mobile bundle");
        }
        finally {project.Delete(true);}
    }

    static void MobileShaders(Action<bool,string> check)
    {
        var project=Directory.CreateTempSubdirectory();
        try
        {
            var assets=project.CreateSubdirectory("Assets");
            var folder=project.CreateSubdirectory("Packages/com.vrchat.base/Runtime/VRCSDK/Sample Assets/Shaders/Mobile");
            const string toon="affc81f3d164d734d8f13053effb1c5c", diffuse="2dcd9e0568e0a6f45b92c60ba2eb16a0";
            // Metadata-only fixtures. No SDK scripts, includes or shader programs.
            void Declare(string file,string guid,string name,string fallback)
            {
                string path=Path.Combine(folder.FullName,"VRChat-Mobile-"+file+".shader");
                File.WriteAllText(path+".meta","guid: "+guid+"\n");
                File.WriteAllText(path,$$"""
                    Shader "VRChat/Mobile/{{name}}" {
                        Properties { _MainTex ("Sample", 2D) = "white" {} }
                        SubShader { Tags { "RenderType"="Opaque" } }
                        FallBack "{{fallback}}"
                    }
                    """);
            }
            Declare("ToonLit",toon,"Toon Lit","VRChat/Mobile/Diffuse");
            var root=HumanoidTests.Model();
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("ViewPosition",Mapping(("y",Text("1.5")))));
            var scene=root.Scene;
            scene.AddMesh("tri",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
            var path=Path.Combine(assets.FullName,"test.mat");
            File.WriteAllText(path+".meta","guid: "+Material+"\n");
            File.WriteAllText(path,$$"""
                --- !u!21 &2100000
                Material:
                  m_Name: Test
                  m_Shader: {fileID: 4800000, guid: {{toon}}, type: 3}
                  m_SavedProperties:
                    m_TexEnvs: []
                """);
            scene.AddExternalMaterial("paint",Material,2100000);
            var body=root.CreateChild("Body");
            body.MeshId="tri";
            body.MaterialId="paint";
            string input=Path.Combine(project.FullName,"test.ulac"),output=Path.Combine(project.FullName,"test.vrca");
            using(var stream=File.Create(input))ScenePackage.Write(stream,scene);
            var options=new MofuRun.AvatarBuildOptions {ProjectDirectory=project.FullName,
                Target=MofuRun.AvatarBuildTarget.Android,AvatarBundle=MofuRun.AvatarBundleOptions.Check()};
            try { MofuRun.AvatarBuilder.Build(input,output,options);check(false,"Missing SDK fallback must fail"); }
            catch(InvalidDataException e) when(e.Message.Contains("Mobile/Diffuse")) {}
            check(!File.Exists(output),"Missing fallback leaves no bundle");
            Declare("Diffuse",diffuse,"Diffuse","Diffuse");
            MofuRun.AvatarBuilder.Build(input,output,options);
            check(new FileInfo(output).Length>0 && !File.Exists(output+".licenses.txt"),"Android bundle without D3D compilation");
            string ios=Path.Combine(project.FullName,"ios.vrca");
            var iosOptions=options with {Target=MofuRun.AvatarBuildTarget.IOS};
            try { MofuRun.AvatarBuilder.Build(input,ios,iosOptions);check(false,"iOS needs source programs"); }
            catch(InvalidDataException e) when(e.Message.Contains("CGPROGRAM")) {}
            check(!File.Exists(ios),"No fabricated iOS shader for metadata-only materials");
            var local=options with {LocalTest=true,AvatarBundle=null};
            string preview=Path.Combine(project.FullName,"Preview");
            try { MofuRun.AvatarBuilder.Build(input,preview+".vrca",local);check(false,"Android Local Test needs platform suffix"); }
            catch(ArgumentException e) when(e.Message.Contains(".android.vrca")) {}
            int Run(string ext)=>MofuRun.CommandLine.Main([input,preview+ext,"--project",project.FullName,
                "--local-test","--build-target","android"]);
            check(Run(".ulac")==0,"Android Local Test projection");
            using(var file=File.OpenRead(preview+".ulac"))
            {
                var snapshots=ScenePackage.Read(file).Roots.Single().Snapshots;
                check(!snapshots.ContainsKey("PipelineManager") && snapshots.ContainsKey("AvatarShader.Android."+toon),
                    "Android Local Test keeps mobile shaders without an assigned pipeline");
            }
            check(Run(".android.vrca")==0 && new FileInfo(preview+".android.vrca").Length>0,
                "Android Local Test bundle");

            using(var file=File.OpenRead(input))
                UnsupportedComponents(project,ScenePackage.Read(file).Roots.Single(),check);

            // Change only the shader of the existing Toon Lit material. Diffuse
            // has no Toon Lit dependency, so its presence would reveal a stale link.
            string edited=Path.Combine(project.FullName,"edited.ulac");
            using(var file=File.OpenRead(input))
            {
                var avatar=ScenePackage.Read(file).Roots.Single();
                avatar.AddMonoBehaviour(PackageTests.Script<Aoyon.MaterialEditor.MaterialEditorComponent>(),("DataVersion",Text("1")),
                    ("TargetSettings",Mapping(("SingleMaterial",Mapping(("TargetMaterial",Reference(2100000,Material)))))),
                    ("OverrideSettings",Mapping(("OverrideShader",Text("1")),("TargetShader",Reference(4800000,diffuse,3)))));
                using var stream=File.Create(edited);
                ScenePackage.Write(stream,avatar.Scene);
            }
            var projection=Path.Combine(project.FullName,"edited.android.ulac");
            MofuRun.AvatarBuilder.Build(edited,projection,local);
            using(var file=File.OpenRead(projection))
            {
                var avatar=ScenePackage.Read(file).Roots.Single();
                var mat=avatar.Snapshots["AvatarMaterial."+avatar.Find("Body").MaterialId];
                check(mat.Fields.TextOf("shader")=="AvatarShader.Android."+diffuse &&
                    !avatar.Snapshots.ContainsKey("AvatarShader.Android."+toon),"AO switches Android to SDK Diffuse");
            }
            var android=Path.Combine(project.FullName,"edited.android.vrca");
            MofuRun.AvatarBuilder.Build(edited,android,options);
            check(new FileInfo(android).Length>0,"AO Android shader override bundle");

            // Only VQT references the mobile .mat. The original desktop material
            // must be gone from the player bundle, including its shader dependency.
            const string desktop="19a23ad64a924aed813705783f8345e6";
            scene.AddMaterial(desktop,Vector3.One);
            body.MaterialId=desktop;
            root.AddMonoBehaviour(PackageTests.Script<KRT.VRCQuestTools.Components.MaterialSwap>(),
                ("materialMappings",Sequence(Mapping(("originalMaterial",Reference(2100000,desktop)),
                    ("replacementMaterial",Reference(2100000,Material))))));
            using(var stream=File.Create(input))ScenePackage.Write(stream,scene);
            var swapped=Path.Combine(project.FullName,"swapped.vrca");
            MofuRun.AvatarBuilder.Build(input,swapped,options);
            check(new FileInfo(swapped).Length>0,"VQT Material Swap produces an Android avatar bundle");
            if(Environment.GetEnvironmentVariable("MOFURUN_TEST_MOBILE_SHADERS") is {Length:>0} sdk)
            {
                foreach(var file in new[]{"VRChat-Mobile-ToonLit.shader","VRChat-Mobile-Diffuse.shader","VRChat.cginc"})
                    File.Copy(Path.Combine(sdk,file),Path.Combine(folder.FullName,file),true);
                MofuRun.AvatarBuilder.Build(input,ios,iosOptions);
                check(new FileInfo(ios).Length>0 && File.Exists(ios+".licenses.txt"),
                    "VQT Material Swap compiles SDK Toon Lit and Diffuse for iOS");
                var editedIos=Path.Combine(project.FullName,"edited.ios.vrca");
                MofuRun.AvatarBuilder.Build(edited,editedIos,iosOptions);
                check(new FileInfo(editedIos).Length>0 && File.Exists(editedIos+".licenses.txt"),
                    "AO iOS shader override compiles SDK Diffuse for Metal");
            }
        }
        finally {project.Delete(true);}
    }

    static void MissingLayerController(Action<bool,string> check)
    {
        var project=Directory.CreateTempSubdirectory();
        try
        {
            var assets=project.CreateSubdirectory("Assets");
            const string guid="112233445566778899aabbccddeeff00";
            var root=new SceneDocument().CreateGameObject("Avatar");
            root.AddComponent(95,"Animator");
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
                ("ViewPosition",Mapping(("y",Text("1.5")))),
                ("customizeAnimationLayers",Text("1")),("baseAnimationLayers",Sequence(
                    Mapping(("type",Text("4")),("isDefault",Text("0")),("animatorController",Reference(9100000,guid,2))))));
            var input=Path.Combine(project.FullName,"input.ulac");
            using(var stream=File.Create(input))ScenePackage.Write(stream,root.Scene);
            var options=new MofuRun.AvatarBuildOptions {ProjectDirectory=project.FullName,
                Target=MofuRun.AvatarBuildTarget.Android,AvatarBundle=MofuRun.AvatarBundleOptions.Check()};
            var output=Path.Combine(project.FullName,"output.ulac");
            MofuRun.AvatarBuilder.Build(input,output,options);
            using(var stream=File.OpenRead(output))
            {
                var fields=ScenePackage.Read(stream).Roots.Single().Snapshots["AvatarDescriptor"].Fields;
                var action=fields.Rows("baseAnimationLayers").Single(l=>l.Children.IntOf("type")==4).Children;
                check(fields.FlagOf("customizeAnimationLayers") && !action.FlagOf("isDefault") &&
                    action.TextOf("animatorController")=="","Missing Action controller stays custom with a null reference");
            }
            File.WriteAllText(Path.Combine(assets.FullName,"unsupported.custom.meta"),"guid: "+guid+"\n");
            try { MofuRun.AvatarBuilder.Build(input,output,options);check(false,"Do not discard an existing layer controller"); }
            catch(InvalidDataException ex) when(ex.Message.Contains("Unresolved player asset "+guid)) {}
        }
        finally {project.Delete(true);}
    }

    static void MissingController(Action<bool,string> check)
    {
        var project=Directory.CreateTempSubdirectory();
        try
        {
            const string guid="112233445566778899aabbccddeeff00";
            var assets=project.CreateSubdirectory("Assets");
            MofuRun.Build Build()
            {
                var root=HumanoidTests.Model();
                root.AddComponent(95,"Animator",("m_Controller",Reference(9100000,guid,2)));
                root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
                return new MofuRun.Build(root.Scene,project.FullName,project:true);
            }
            var preview=Build();
            preview.Run(null,localTest:true);
            using var buffer=new MemoryStream();
            ScenePackage.Write(buffer,preview.Output);
            buffer.Position=0;
            var node=ScenePackage.Read(buffer).Roots.Single();
            check(node.Snapshots.ContainsKey("Animator.settings") && !node.Components.Any(),
                "Local Test can project a missing project controller as null");
            void Reject(bool localTest)
            {
                try { Build().Run(null,projectComponents:true,localTest:localTest); }
                catch(InvalidDataException ex) when(ex.Message.Contains("Animator requires an embedded controller")) {return;}
                check(false,"Never discard an unverified Animator controller");
            }
            Reject(false);
            var unresolved=new SceneDocument().CreateGameObject("Avatar");
            unresolved.AddComponent(95,"Animator",("m_Avatar",Reference(9000000,guid,3)));
            try
            {
                new MofuRun.SceneBinding(unresolved.Scene,project.FullName,project:true).ProjectComponents(true);
                check(false,"An unresolved root Avatar must not be silently removed");
            }
            catch(InvalidDataException ex) when(ex.Message.Contains("root, missing project asset")) {}
            File.WriteAllText(Path.Combine(assets.FullName,"unsupported.custom.meta"),"guid: "+guid+"\n");
            Reject(true);
        }
        finally {project.Delete(true);}
    }

    static void VerifyUnilacrumDirectory(Action<bool,string> check)
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var home=dir.CreateSubdirectory("home");
            var fallback=home.CreateSubdirectory("Unilacrum");
            var workspace=dir.CreateSubdirectory("workspace");
            var repo=workspace.CreateSubdirectory("MofuRun");
            var bin=repo.CreateSubdirectory("src/cli/bin/Release/net11.0");
            File.WriteAllText(Path.Combine(repo.FullName,"MofuRun.slnx"),"<Solution/>");
            string Locate(string configured=null)=>
                MofuRun.SceneBinding.UnilacrumDirectory(configured,bin.FullName,home.FullName);
            workspace.CreateSubdirectory("Unilacrum");
            var module=Path.Combine(repo.FullName,"Unilacrum");
            check(Locate()==module,"Do not switch checkouts before submodule initialization");
            Directory.CreateDirectory(module);
            check(Locate("")==module,"Use the pinned submodule by default");
            var metadata=bin.CreateSubdirectory("checks/LocalAvatar");
            File.WriteAllText(Path.Combine(metadata.FullName,"local-test.json"),"{}");
            check(Locate()==bin.FullName,"Use bundled metadata for the published CLI");
            check(Locate(fallback.FullName)==fallback.FullName,"An explicit Uni overrides the submodule");
            check(MofuRun.SceneBinding.UnilacrumDirectory(null,workspace.FullName,home.FullName)==fallback.FullName,
                "Use the home checkout for a standalone CLI");
        }
        finally {dir.Delete(true);}
    }

    static void VerifyGridSprites(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var source=Path.Combine(UpstreamTests.Source,"ndmf/UnitTests~/MipStreamingChecks/BuiltinResourceTest.prefab");
        {
            var scene=UpstreamTests.Read(source);
            var target=scene.Roots.Single().CreateChild("Target");
            var collider=target.AddBoxCollider(Vector3.One);
            var emitter=scene.Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==198);
            emitter.SetField("TriggerModule",Mapping(emitter.Properties["TriggerModule"].Entries.Select(p=>
                (p.Key.Scalar,p.Key.Scalar=="primitives"
                    ?Sequence(target.TransformReference,collider.Reference,Reference(0)):p.Value)).ToArray()));
            var result=run(scene,true,["--project-components"]);
            var owner=result.Roots.Single().Find("Target");
            var slots=result.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="ParticleSystem")
                ["TriggerModule"]["primitives"].Children;
            check(slots.Select(f=>f.GetValue<string>()).SequenceEqual([owner.Id,
                owner.Snapshots.Values.Single(s=>s.TypeName=="BoxCollider").Key,""]),
                "Particle trigger projection keeps Transform, collider and empty slots distinct");
        }
        foreach(var (enabled,mode) in new[]{("0","0"),("0","1"),("1","0")})
        {
            var scene=UpstreamTests.Read(source);
            var emitter=scene.Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==198);
            var sprite=Reference(21300000,Texture,3);
            emitter.SetField("UVModule",Mapping(emitter.Properties["UVModule"].Entries.Select(p=>
                (p.Key.Scalar,p.Key.Scalar switch
                {
                    "enabled"=>Text(enabled),"mode"=>Text(mode),
                    "sprites"=>Sequence(Mapping(("sprite",sprite))),_=>p.Value
                })).ToArray()));
            var raw=run(scene,true,[]);
            check(raw.Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==198)
                .Properties["UVModule"]["sprites"].Items.Single()["sprite"]["guid"].Scalar==Texture,
                "Raw builds preserve particle sprite dependencies");
            run(raw,false,["--project-components"]);
            bool inactive=enabled=="0" && mode=="0";
            var dir=Directory.CreateTempSubdirectory();
            try
            {
                var image=Path.Combine(dir.FullName,"atlas.tga");
                File.WriteAllBytes(image,[0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,32,8,255,255,255,255]);
                File.WriteAllText(image+".meta","guid: "+Texture+"\nTextureImporter:\n  spriteMode: 1\n");
                var projected=run(raw,inactive,["--assets",dir.FullName,"--project-components"]);
                if(inactive)
                    check(projected.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="ParticleSystem")
                        ["UVModule"]["sprites"].Children.Count==0,"Projection accepts known sprites in disabled grid modules");
            }
            finally {dir.Delete(true);}
            var build=new MofuRun.Build(raw);
            try
            {
                build.Run(null,localTest:true);
                check(inactive && build.Output.Nodes.SelectMany(n=>n.Snapshots.Values)
                    .Single(s=>s.TypeName=="ParticleSystem")["UVModule"]["sprites"].Children.Count==0,
                    "Local Test omits unused sprites only on disabled grid modules");
            }
            catch(InvalidDataException e) when(!inactive && e.Message.Contains("Unresolved player asset")) { }
        }
    }

    static void VerifySurface(Action<bool,string> check)
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Preview");
        scene.AddTexture("pixel","Sample",1,1,[0,255,0,255]);
        var importer=new Unilacrum.Prefabs.ShaderLabCompiler(scene,_=>throw new Exception("No source expected"),
            _=>"pixel",(_,_)=>throw new Exception("No compile expected"));
        var slot=Mapping(("m_Texture",Reference(2800000,Texture,3)),
            ("m_Scale",Mapping(("x",Text("2")),("y",Text("1")))),
            ("m_Offset",Mapping(("x",Text("0")),("y",Text("0.25")))));
        var tint=Mapping(("r",Text("0.5")),("g",Text("1")),("b",Text("0")),("a",Text("0.75")));
        string Shader(string id,string mode)
        {
            importer.PreviewSurfaceMaterial(id,Mapping(("m_Name",Text(id)),("m_SavedProperties",Mapping(
                ("m_TexEnvs",Sequence(Mapping(("_BaseMap",slot)))),
                ("m_Floats",Sequence(Mapping(("_Mode",Text(mode))))),
                ("m_Colors",Sequence(Mapping(("_BaseColor",tint))))))));
            return root.Snapshots["AvatarMaterial."+id].Fields.TextOf("shader");
        }
        var opaque=Shader("surface","0");
        var material=scene.Materials["surface"];
        check(material.BaseColor==new Vector3(.5f,1,0) && material.Opacity==.75f &&
            material.Textures.Single().Property=="_BaseMap" &&
            material.Textures.Single().MaterialUVTransform==new Matrix3x2(2,0,0,1,0,.25f) &&
            opaque==Shader("same","0") && opaque!=Shader("cutout","1") && opaque!=Shader("alpha","2"),
            "Surface previews preserve base color, UVs and opacity and separate render modes");
    }

    internal static void VerifyMobile(DirectoryInfo dir,Action<bool,string> check)
    {
        var project=dir.CreateSubdirectory("Mobile");
        var assets=project.CreateSubdirectory("Assets");
        var root=HumanoidTests.Model();
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("ViewPosition",Mapping(("y",Text("1.5")))));
        root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861);
        root.Scene.AddMesh("tri",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        foreach(var (name,shader,guid) in new[]{
            ("lit","0b7113dea2069fc4e8943843eff19f70",Material),
            ("add","9200bec112b65ec4fbbbd33fa89c20f4",Texture)})
        {
            var file=Path.Combine(assets.FullName,name+".mat");
            File.WriteAllText(file+".meta","guid: "+guid+"\n");
            File.WriteAllText(file,$$"""
                --- !u!21 &2100000
                Material:
                  m_Name: {{name}}
                  m_Shader: {fileID: 4800000, guid: {{shader}}, type: 3}
                  m_SavedProperties:
                    m_Colors:
                    - _Color: {r: 1, g: 1, b: 1, a: 1}
                """);
            root.Scene.AddExternalMaterial(name,guid,2100000);
            var child=root.CreateChild(name);
            child.MeshId="tri";
            child.MaterialId=name;
        }
        string input=Path.Combine(dir.FullName,"robot.ulac"),output=Path.Combine(dir.FullName,"robot.vrca");
        using(var stream=File.Create(input))ScenePackage.Write(stream,root.Scene);
        MofuRun.AvatarBuilder.Build(input,output,new MofuRun.AvatarBuildOptions{ProjectDirectory=project.FullName,LocalTest=true});
        check(new FileInfo(output).Length>0 && new FileInfo(output+".licenses.txt").Length>0,
            "Build mobile shader materials without lilToon, preview flags or project shader source");
    }

    // Optional end-to-end check. Use only the shader sources and notices from
    // the specified OSS package. The avatar, material and pixels are synthetic.
    internal static void Write(DirectoryInfo dir,string package,Action<bool,string> check)
    {
        string shader=Path.Combine(package,"Shader");
        VerifyMulti(shader,check);
        VerifyPackagePasses(shader,check);
        var project=dir.CreateSubdirectory("Test Project");
        var assets=project.CreateSubdirectory("Assets");
        var target=assets.CreateSubdirectory("Third Party/Renamed");
        void Copy(string relative)
        {
            string to=Path.Combine(target.FullName,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(Path.Combine(package,relative),to);
        }
        Copy("LICENSE");
        if(File.Exists(Path.Combine(package,"Third Party Notices.md")))Copy("Third Party Notices.md");
        foreach(var name in new[]{"lts","ltsmulti_o","lts_fur_two","lts_gem","ltsmulti_gem","lts_ref","lts_tess"})
        {
            Copy($"Shader/{name}.shader");
            Copy($"Shader/{name}.shader.meta");
        }
        Copy("Shader/ltspass_opaque.shader");
        Copy("Shader/ltspass_tess_opaque.shader");
        foreach(var file in Directory.EnumerateFiles(Path.Combine(shader,"Includes"),"*",SearchOption.AllDirectories))
            Copy(Path.GetRelativePath(package,file));

        var root=HumanoidTests.Model();
        var scene=root.Scene;
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("ViewPosition",Mapping(("y",Text("1.5")))));
        string assigned="avtr_"+Guid.NewGuid().ToString("D");
        root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861,("blueprintId",Text(assigned)));
        var tri=root.CreateChild("Triangle");
        scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2],null,null,null,
            [Vector2.Zero,Vector2.UnitX,Vector2.UnitY],[3],null);
        scene.AddTexture(Texture,"Pixel",64,64,new byte[64*64*4]);
        scene.AddExternalMaterial("cloth",Material,2100000);
        tri.MeshId="mesh";
        tri.MaterialId="cloth";
        tri.SetDeformation([new(root.Id,Matrix4x4.Identity)],[new(0,0,1),new(1,0,1),new(2,0,1)],[],root.Id);
        root.CreateChild("Blend").AddMonoBehaviour("7b5e27557115fba48af3b6f21c474f1c",
            ("TargetTexture",Mapping(("SelectTexture",Reference(2800000,Texture,3)))),
            ("Color",Mapping(("g",Text("1")))));
        var guid=File.ReadLines(Path.Combine(shader,"lts.shader.meta")).Single(s=>s.StartsWith("guid: "))[6..].Trim();
        string mat=Path.Combine(assets.FullName,"cloth.mat");
        File.WriteAllText(mat+".meta","guid: "+Material+"\n");
        File.WriteAllText(mat,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!21 &2100000
            Material:
              m_Name: Cloth
              m_Shader: {fileID: 4800000, guid: {{guid}}, type: 3}
              m_SavedProperties:
                m_TexEnvs:
                - _MainTex:
                    m_Texture: {fileID: 2800000, guid: {{Texture}}, type: 3}
                    m_Scale: {x: 1, y: 1}
                    m_Offset: {x: 0, y: 0}
                m_Colors:
                - _Color: {r: 1, g: 1, b: 1, a: 1}
            """);
        var offline=dir.CreateSubdirectory("offline");
        string strictInput=Path.Combine(offline.FullName,"source.ulac");
        using(var f=File.Create(strictInput))ScenePackage.Write(f,scene);
        string strictOutput=Path.Combine(offline.FullName,"assigned.vrca");
        var previous=Console.Error;
        using var diagnostics=new StringWriter();
        try
        {
            Console.SetError(diagnostics);
            MofuRun.AvatarBuilder.Build(strictInput,strictOutput,new MofuRun.AvatarBuildOptions{
                ProjectDirectory=project.FullName,AvatarBundle=MofuRun.AvatarBundleOptions.Assigned(assigned)});
        }
        finally { Console.SetError(previous); }
        check(diagnostics.ToString().Contains("lilToon: regenerated 2 shader container(s)") &&
            diagnostics.ToString().Contains("lilToon: optimized 1 material(s), 2 constant definition(s)") &&
            new[]{"lts.shader","ltspass_opaque.shader","Includes/lil_common_input.hlsl","Includes/lil_common_input_opt.hlsl"}.All(name=>
                File.ReadAllBytes(Path.Combine(shader,name)).SequenceEqual(
                    File.ReadAllBytes(Path.Combine(target.FullName,"Shader",name)))),
            "Assigned PC builds regenerate lilToon without editing the project");
        check(new FileInfo(strictOutput).Length>0,"matching assigned ID with a supported shader");
        string baseMaterial=File.ReadAllText(mat);
        string variantSource=baseMaterial.Replace("  m_SavedProperties:",
            "  m_Parent: {fileID: -21}\n  m_ModifiedSerializedProperties: 16\n  m_CustomRenderQueue: 2601\n  m_SavedProperties:")+
            "\n"+baseMaterial[baseMaterial.IndexOf("--- !u!",StringComparison.Ordinal)..].Replace("&2100000","&-21");
        var assignedOptions=new MofuRun.AvatarBuildOptions{
            ProjectDirectory=project.FullName,AvatarBundle=MofuRun.AvatarBundleOptions.Assigned(assigned)};
        File.WriteAllText(mat,variantSource);
        string variantOutput=Path.Combine(offline.FullName,"variant.vrca");
        MofuRun.AvatarBuilder.Build(strictInput,variantOutput,assignedOptions);
        check(new FileInfo(variantOutput).Length>0,"Export a lilToon material variant with an overridden render queue");
        File.WriteAllText(mat,variantSource.Replace("Properties: 16","Properties: 17"));
        try
        {
            MofuRun.AvatarBuilder.Build(strictInput,Path.Combine(offline.FullName,"unsupported.vrca"),assignedOptions);
            throw new Exception("Unsupported material variant flags were silently ignored");
        }
        catch(NotSupportedException e) when(e.Message.Contains("m_ModifiedSerializedProperties=17") &&
            e.Message.Contains("unresolved bits 0x1")) {}
        File.WriteAllText(mat,baseMaterial);
        if(!OperatingSystem.IsWindows())
        {
            string external=Path.Combine(dir.FullName,"External shaders");
            Directory.Move(target.FullName,external);
            Directory.CreateSymbolicLink(target.FullName,external);
            foreach(string suffix in new[]{"",".meta"})
            {
                string file=Path.Combine(external,"Shader","lts.shader"+suffix);
                File.Move(file,file+".original");
                File.CreateSymbolicLink(file,Path.GetFileName(file)+".original");
            }
            MofuRun.AvatarBuilder.Build(strictInput,Path.Combine(offline.FullName,"linked.vrca"),
                new MofuRun.AvatarBuildOptions{ProjectDirectory=project.FullName,
                    AvatarBundle=MofuRun.AvatarBundleOptions.Assigned(assigned)});
        }
        // An explicit opt-in can compile actual project passes without
        // accepting a preview fallback or relaxing the blueprint check.
        var trusted=new MofuRun.AvatarBuildOptions{
            ProjectDirectory=project.FullName,AvatarBundle=MofuRun.AvatarBundleOptions.Assigned(assigned),SurfaceShaders=true};
        const string sourceGuid="ae1afea79afa4605b590e8a0206be399";
        var shaderFile=Path.Combine(assets.FullName,"Lit.shader");
        File.WriteAllText(shaderFile+".meta","guid: "+sourceGuid+"\n");
        string original=File.ReadAllText(mat);
        File.WriteAllText(mat,original.Replace(guid,sourceGuid));
        string compiled=Path.Combine(offline.FullName,"compiled.vrca");
        File.WriteAllText(shaderFile,"""
            Shader "Test/Lit" {
            Properties {
                _MainTex ("Map", 2D) = "white" {}
                _Color ("Color", Color) = (1,1,1,1)
            }
            SubShader {
                CGPROGRAM
                #pragma surface Paint Standard fullforwardshadows
                struct Input { float2 uv_MainTex; };
                sampler2D _MainTex;
                float4 _Color;
                void Paint(Input i, inout SurfaceOutputStandard s) {
                    s.Albedo = tex2D(_MainTex, i.uv_MainTex).rgb * _Color.rgb;
                }
                ENDCG
            }
            }
            """);
        MofuRun.AvatarBuilder.Build(strictInput,compiled,trusted);
        check(new FileInfo(compiled).Length>0,"Assigned export with a trusted Surface shader");
        File.WriteAllText(shaderFile,File.ReadAllText(shaderFile).Replace("Paint Standard","Paint Unsupported"));
        string rejected=Path.Combine(offline.FullName,"rejected.vrca");
        try
        {
            MofuRun.AvatarBuilder.Build(strictInput,rejected,trusted);
            throw new Exception("Assigned export fell back to a preview");
        }
        catch(NotSupportedException e) when(e.Message.Contains("Unlit previews are disabled")) {}
        check(!File.Exists(rejected),"Unsupported project shader must not be published");
        File.WriteAllText(mat,original);
        // Exercise a second, particle-only shader alongside the skinned
        // lilToon renderer. The referenced image is an original 2x2 TGA.
        const string particleMat="adc965028df84ec998f6a5ee079e7469";
        const string particleImage="a98a60915acd4e96888bdc46caeb2198";
        string sprite=Path.Combine(assets.FullName,"sprite.tga");
        File.WriteAllBytes(sprite,[0,0,2,0,0,0,0,0,0,0,0,0,2,0,2,0,32,8,
            255,255,255,255,255,255,255,0,255,255,255,0,255,255,255,255]);
        File.WriteAllText(sprite+".meta","guid: "+particleImage+"\n");
        File.WriteAllText(mat,original.Replace("    - _MainTex:",$$"""
                - _ReflectionCubeTex:
                    m_Texture: {fileID: 8900000, guid: {{particleImage}}, type: 3}
                    m_Scale: {x: 1, y: 1}
                    m_Offset: {x: 0, y: 0}
                - _MainTex:
            """));
        try
        {
            MofuRun.AvatarBuilder.Build(strictInput,rejected,trusted);
            throw new Exception("Assigned export lost an unsupported cubemap");
        }
        catch(InvalidDataException e) when(e.Message.Contains("1 unsupported cubemap")) {}
        check(!File.Exists(rejected),"Unresolved cubemaps must block assigned export");
        const string panorama="32b96e20c91a41e7b0faf33e86e29b66";
        string sky=Path.Combine(assets.FullName,"sky.tga");
        File.WriteAllBytes(sky,[0,0,2,0,0,0,0,0,0,0,0,0,8,0,4,0,32,8,
            ..Enumerable.Repeat((byte)255,8*4*4)]);
        File.WriteAllText(sky+".meta","guid: "+panorama+"\nTextureImporter:\n  textureShape: 2\n  generateCubemap: 6\n");
        File.WriteAllText(mat,File.ReadAllText(mat).Replace(particleImage,panorama));
        string withCube=Path.Combine(offline.FullName,"cube.vrca");
        MofuRun.AvatarBuilder.Build(strictInput,withCube,trusted);
        check(new FileInfo(withCube).Length>0,"Compile a supported panorama as a cubemap");
        const string hdr="33333333333333333333333333333333";
        TextureSamplingTests.WriteHdr(Path.Combine(assets.FullName,"radiance.hdr"),hdr);
        File.WriteAllText(mat,File.ReadAllText(mat).Replace(panorama,hdr));
        string withHdr=Path.Combine(offline.FullName,"radiance.vrca");
        MofuRun.AvatarBuilder.Build(strictInput,withHdr,trusted);
        check(new FileInfo(withHdr).Length>0,"Compile a Radiance panorama as a linear cubemap");

        string skyMaterial=File.ReadAllText(mat);
        foreach(string variant in new[]{"lts_gem","ltsmulti_gem","lts_ref","lts_tess"})
        {
            string variantGuid=File.ReadLines(Path.Combine(shader,variant+".shader.meta")).Single(s=>s.StartsWith("guid: "))[6..].Trim();
            File.WriteAllText(mat,skyMaterial.Replace(guid,variantGuid));
            string result=Path.Combine(offline.FullName,variant+".vrca");
            MofuRun.AvatarBuilder.Build(strictInput,result,trusted);
            check(new FileInfo(result).Length>0,"Compile "+variant+" with an HDR material");
        }

        const string unavailable="10126b7ea6e54fee9c764e7227fdacb8";
        File.WriteAllText(mat,original.Replace(Texture,unavailable));
        string absent=Path.Combine(offline.FullName,"absent.vrca");
        MofuRun.AvatarBuilder.Build(strictInput,absent,trusted);
        check(new FileInfo(absent).Length>0,"A deleted image is a null project reference");
        File.WriteAllText(Path.Combine(assets.FullName,"other.exr.meta"),"guid: "+unavailable+"\n");
        try
        {
            MofuRun.AvatarBuilder.Build(strictInput,rejected,trusted);
            throw new Exception("Assigned export ignored an existing image GUID");
        }
        catch(InvalidDataException e) when(e.Message.Contains("1 missing Texture2D")) {}
        check(!File.Exists(rejected),"Unknown texture importers must still block export");
        File.WriteAllText(mat,original);
        string particlePath=Path.Combine(assets.FullName,"particle.mat");
        File.WriteAllText(particlePath+".meta","guid: "+particleMat+"\n");
        File.WriteAllText(particlePath,File.ReadAllText(mat)
            .Replace("4800000, guid: "+guid,"200, guid: 0000000000000000f000000000000000")
            .Replace(Texture,particleImage));
        foreach(var (variant,id) in new[]{
            ("ltsmulti_o","20b4fd4713194544be185ffb7b2d874b"),
            ("lts_fur_two","a1097fd2bb0044efa291ba6c0f930880")})
        {
            string variantFile=Path.Combine(assets.FullName,variant+".mat");
            string source=Path.Combine(shader,variant+".shader.meta");
            string shaderId=File.ReadLines(source).Single(s=>s.StartsWith("guid: "))[6..].Trim();
            File.WriteAllText(variantFile+".meta","guid: "+id+"\n");
            var values=File.ReadAllText(mat).Replace(guid,shaderId)
                .Replace("  m_Name: Cloth","  m_Name: "+variant+"\n  m_ValidKeywords: [UNITY_UI_ALPHACLIP, _EMISSION]");
            if(variant=="ltsmulti_o")
            {
                values=values.Replace("    - _MainTex:",$$"""
                        - _ReflectionCubeTex:
                            m_Texture: {fileID: 8900000, guid: {{particleImage}}, type: 3}
                            m_Scale: {x: 1, y: 1}
                            m_Offset: {x: 0, y: 0}
                        - _EmissionMap:
                            m_Texture: {fileID: 2800000, guid: 2bde5f16a53e44c6870d664b5514969b, type: 3}
                            m_Scale: {x: 1, y: 1}
                            m_Offset: {x: 0, y: 0}
                        - _MainTex:
                    """);
            }
            File.WriteAllText(variantFile,values);
            scene.AddExternalMaterial(variant,id,2100000);
            var instance=root.CreateChild(variant);
            instance.MeshId="mesh";
            instance.MaterialId=variant;
        }
        var template=UpstreamTests.Read(Path.Combine(UpstreamTests.Source,"ndmf/UnitTests~/MipStreamingChecks/BuiltinResourceTest.prefab"));
        var effect=root.CreateChild("Particles");
        foreach(var source in template.Nodes.SelectMany(n=>n.Components).Where(c=>c.ClassId is 198 or 199))
            effect.AddComponent(source.ClassId,source.TypeName,source.Properties.Entries
                .Where(p=>p.Key.Scalar!="m_GameObject").Select(p=>(p.Key.Scalar,p.Key.Scalar=="m_Materials"
                    ? Sequence(Reference(2100000,particleMat,2)) : p.Value)).ToArray());
        string input=Path.Combine(dir.FullName,"input.ulac");
        using(var f=File.Create(input))ScenePackage.Write(f,scene);
        File.WriteAllText(input+".licenses.txt","test notice");
        var anonymous=Path.Combine(offline.FullName,"anonymous.vrca");
        MofuRun.AvatarBuilder.Build(input,anonymous,new MofuRun.AvatarBuildOptions{
            ProjectDirectory=project.FullName,AvatarBundle=MofuRun.AvatarBundleOptions.Check(),PreviewShaders=true});
        check(new FileInfo(anonymous).Length>0 && File.ReadAllText(anonymous+".licenses.txt").StartsWith("test notice"),
            "anonymous marker-free avatar writer and notices");
        string output=Path.Combine(dir.FullName,"Local Test.vrca");
        const string glow="3d8491fed0774fb493085c236347ca10";
        int Build(bool replace=false,string source=null,string destination=null,bool preview=false,string compression=null,string shader=null,bool effects=false,bool standardParticles=false,string expectedWarning=null,bool? surfaceShaders=null)
        {
            var script=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../write-local-test.sh"));
            var info=new ProcessStartInfo(script){UseShellExecute=false,RedirectStandardError=true};
            if(compression==null)info.Environment.Remove("ULAC_LOCAL_LZMA");
            else info.Environment["ULAC_LOCAL_LZMA"]=compression;
            if(shader==null)info.Environment.Remove("ULAC_LOCAL_SHADER");
            else info.Environment["ULAC_LOCAL_SHADER"]=shader;
            if(replace)info.ArgumentList.Add("--replace");
            foreach(string option in new[]{project.FullName,source??input,destination??output,"--trace-and-optimize"})
                info.ArgumentList.Add(option);
            if(preview)info.ArgumentList.Add("--preview-shaders");
            if(surfaceShaders is bool enabled)info.ArgumentList.Add(enabled?"--surface-shaders":"--no-surface-shaders");
            using var p=Process.Start(info);
            string log=p.StandardError.ReadToEnd();
            Console.Error.Write(log);
            p.WaitForExit();
            if(p.ExitCode==0)
                check(!log.Contains("lilToon: optimized") && !log.Contains("lilToon: regenerated") && (expectedWarning==null || log.Contains(expectedWarning)) &&
                    log.Contains("0 missing Texture2D, 1 unsupported cubemap") && log.Contains("resolved 1 Texture2D slot(s) to null") &&
                    log.Contains("geometry passes for 1 Fur material") && log.Contains(standardParticles ?
                        "compiled Particles/Standard Unlit for 1 material" : "particle preview for 1 material") &&
                    (!preview || log.Contains("compiled Standard for 1 material") &&
                        (effects ? !log.Contains("unlit surface preview") : log.Contains("surface preview for 1 material"))) &&
                    log.Contains("compiled authored shader effects for 1 material")==effects &&
                    (!preview || log.Contains("Local Test shader preview surface GUID "+glow+" material alt")!=effects),
                    "Local Test reports unresolved preview slots, fur and particle approximations");
            return p.ExitCode;
        }
        check(Build(compression:"fast")==0 && new FileInfo(output).Length>0 && File.ReadAllText(output+".licenses.txt").StartsWith("test notice"),
            "Local Test writer and notices");
        var particleRenderer=effect.Components.Single(c=>c.ClassId==199);
        particleRenderer.SetField("m_Materials",Sequence(Reference(10308,"0000000000000000f000000000000000",0)));
        string builtinInput=Path.Combine(dir.FullName,"builtin-particles.ulac");
        using(var f=File.Create(builtinInput))ScenePackage.Write(f,scene);
        check(Build(source:builtinInput,destination:Path.Combine(offline.FullName,"builtin-particles.vrca"),standardParticles:true)==0,
            "Default particles compile without preview shaders or a project material");
        particleRenderer.SetField("m_Materials",Sequence(Reference(2100000,particleMat,2)));
        check(Build()!=0,"Local Test must not overwrite a previous avatar");
        byte[] first=File.ReadAllBytes(output);
        string notices=File.ReadAllText(output+".licenses.txt");
        string link=Path.Combine(dir.FullName,"link.vrca");
        File.CreateSymbolicLink(link,output);
        File.CreateSymbolicLink(link+".licenses.txt",output+".licenses.txt");
        check(Build(true,destination:link)!=0 && new FileInfo(link).LinkTarget==output,"Protect linked outputs");
        File.Delete(link);
        File.Delete(link+".licenses.txt");
        string broken=Path.Combine(dir.FullName,"bad.ulac");
        File.WriteAllText(broken,"invalid");
        check(Build(true,broken)!=0 && first.SequenceEqual(File.ReadAllBytes(output)) &&
            File.ReadAllText(output+".licenses.txt")==notices,"Failed replacement retains previous avatar and notices");
        check(Build(true,shader:"cache")==0,"Explicit LZ4HC shader compression");
        long compressedShaders=new FileInfo(output).Length;
        check(Build(true)==0 && new FileInfo(output).Length>compressedShaders,
            "Default Local Test shaders use literal LZ4 blocks");
        check(new FileInfo(output).Length>first.Length,
            "Default Local Test output is larger than fast LZMA for the same scene");
        first=File.ReadAllBytes(output);
        File.WriteAllText(input+".licenses.txt","updated notice");
        const string surface="adc965028df84ec998f6a5ee079e7398";
        string extra=Path.Combine(assets.FullName,"surface.mat");
        File.WriteAllText(extra+".meta","guid: "+surface+"\n");
        var effectFile=Path.Combine(assets.FullName,"Pulse.shader");
        File.WriteAllText(effectFile+".meta","guid: "+glow+"\n");
        File.WriteAllText(effectFile,"""
            Shader "Test/Pulse" {
            Properties {
                _BaseMap ("Map", 2D) = "white" {}
                _BaseColor ("Tint", Color) = (1,1,1,1)
            }
            SubShader {
                CGPROGRAM
                #pragma surface Paint Unlit vertex:Pulse keepalpha
                #pragma multi_compile PULSE_A PULSE_B
                #pragma skip_variants PULSE_A PULSE_B
                struct Input { float2 uv_BaseMap; };
                sampler2D _BaseMap;
                float4 _BaseColor;
                #if !defined(PULSE_A) && !defined(PULSE_B)
                void Pulse(inout appdata_full v, out Input o) {
                    UNITY_INITIALIZE_OUTPUT(Input,o);
                    v.vertex.y += cos(_Time.y) * v.texcoord.x;
                }
                #endif
                half4 LightingUnlit(SurfaceOutput s, half3 l, half a) { return 0; }
                void Paint(Input i, inout SurfaceOutput s) {
                    float4 c = tex2D(_BaseMap, i.uv_BaseMap) * _BaseColor;
                    s.Emission = c.rgb;
                    s.Alpha = c.a;
                }
                ENDCG
            }}
            """);
        File.WriteAllText(extra,File.ReadAllText(particlePath)
            .Replace("200, guid: 0000000000000000f000000000000000","4800000, guid: "+glow)
            .Replace("_MainTex","_BaseMap")
            .Replace("_Color","_BaseColor").Replace("  m_Name: Cloth","  m_Name: Cutout\n  m_CustomRenderQueue: 2450"));
        scene.AddExternalMaterial("alt",surface,2100000);
        // The FBX still links Ink.tga, but the image is neither embedded nor in Assets.
        string swatch=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../Fixtures/Swatch.fbx"));
        string model=Path.Combine(assets.FullName,"MissingImage.fbx");
        File.WriteAllLines(model,File.ReadLines(swatch).Where(line=>!line.TrimStart().StartsWith("Content:")));
        File.Copy(swatch+".meta",model+".meta");
        const string modelGuid="deb0147504bf4598aca1da921646225e";
        scene.AddExternalMaterial("simple",modelGuid,2100004);
        foreach(string id in new[]{"alt","simple"})
        {
            var child=root.CreateChild(id);
            child.MeshId="mesh";
            child.MaterialId=id;
        }
        using(var f=File.Create(input))ScenePackage.Write(f,scene);
        check(Build(true,surfaceShaders:false)!=0 && first.SequenceEqual(File.ReadAllBytes(output)),
            "Surface approximation is opt-in");
        check(Build(true,preview:true,surfaceShaders:false,compression:"none",expectedWarning:"Missing external texture "+modelGuid+"-texture-")==0 &&
            new FileInfo(output).Length>first.Length &&
            File.ReadAllText(output+".licenses.txt").StartsWith("updated notice") &&
            dir.EnumerateFiles("*.vrca").Single().FullName==output && !dir.EnumerateDirectories(".mofurun.*").Any(),
            "Replace the same Local Test slot and clean up staging");
        File.Move(effectFile+".meta",effectFile+".disabled");
        check(Build(true,preview:true,expectedWarning:"Missing project shader "+glow)==0,
            "Use the error shader preview when the project shader GUID is absent");
        File.Move(effectFile+".disabled",effectFile+".meta");
        check(Build(true,effects:true)==0,"Compile a project surface shader by default");
        var headers=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(effectFile),"CG"));
        File.WriteAllText(Path.Combine(headers.FullName,"Overlay.cginc"),
            "float4 ApplyTint(float4 c) { return USE_TINT ? c * _BaseColor : c; }");
        File.WriteAllText(effectFile,"""
            Shader "Test/Overlay" {
            Properties {
                _BaseMap ("Map", 2D) = "white" {}
                _BaseColor ("Tint", Color) = (1,1,1)
            }
            SubShader {
                Tags { "Queue"="Transparent" }
                Blend SrcAlpha OneMinusSrcAlpha
                Stencil { Ref 1 Comp Always Pass Replace }
                CGINCLUDE
                #include "UnityCG.cginc"
                struct InputData { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
                InputData ProjectVertex(appdata_full v) {
                    UNITY_SETUP_INSTANCE_ID(v);
                    InputData o;
                    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                    o.pos = UnityObjectToClipPos(v.vertex);
                    o.uv = v.texcoord.xy;
                    return o;
                }
                sampler2D _BaseMap;
                #if defined(USE_SRP)
                #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
                #endif
                #define OPTIONAL_FIELD(name)
                cbuffer OverlayProperties {
                    OPTIONAL_FIELD(unused);
                    float4 _BaseColor;
                    OPTIONAL_FIELD(another);
                };
                #pragma dynamic_branch_local_fragment _ USE_TINT
                #include "./CG/Overlay.cginc"
                float4 Shade(InputData i) : SV_Target { return ApplyTint(tex2D(_BaseMap,i.uv)); }
                ENDCG
                Pass { Name "Mask" ColorMask 0
                    CGPROGRAM
                    #pragma geometry OverlayStream
                    [maxvertexcount(3)]
                    void OverlayStream(triangle InputData input[3], inout TriangleStream<InputData> stream) {
                        stream.Append(input[0]);
                        stream.Append(input[1]);
                        stream.Append(input[2]);
                    }
                    #pragma vertex ProjectVertex
                    #pragma fragment Shade
                    ENDCG
                }
                Pass { Stencil { Comp Equal Pass Keep } ZWrite Off
                    CGPROGRAM
                    #pragma vertex ProjectVertex
                    #pragma fragment Shade
                    ENDCG
                }
            }}
            """);
        check(Build(true,preview:true,effects:true,surfaceShaders:true)==0,"Compile explicit geometry and shared buffers with empty declarations");
        File.Copy(Path.Combine(AppContext.BaseDirectory,"../../../Fixtures/InvalidForwardAdd.shader"),effectFile,true);
        check(Build(true,preview:true,effects:true,expectedWarning:"ForwardAdd pass kept 0/15 variants.")==0,
            "Keep the base pass and empty ForwardAdd stage tables after invalid lvalue diagnostics");
        File.Copy(Path.Combine(AppContext.BaseDirectory,"../../../Fixtures/Triangle.shader"),effectFile,true);
        check(Build(true,preview:true,effects:true)==0,"Compile authored hull and domain stages with custom entry points");
        File.WriteAllText(particlePath,File.ReadAllText(particlePath)
            .Replace("fileID: 200,", "fileID: 211,")
            .Replace("2800000, guid: "+particleImage+", type: 3","10300, guid: 0000000000000000f000000000000000, type: 0")
            .Replace("  m_SavedProperties:", "  m_ValidKeywords: [_ALPHABLEND_ON, _FADING_ON, _EMISSION]\n  m_SavedProperties:"));
        check(Build(true,preview:true,effects:true,standardParticles:true)==0,
            "Use the built-in particle program with emission and camera fading");
        var particleSource=File.ReadAllText(particlePath);
        File.WriteAllText(particlePath,particleSource.Replace("  m_SavedProperties:",
            "  m_Parent: {fileID: 2100000, guid: 22222222222222222222222222222222, type: 2}\n  m_SavedProperties:"));
        check(Build(true,preview:true,effects:true,standardParticles:true,expectedWarning:"Missing parent material")==0,
            "A missing parent preserves the variant's particle shader");
        File.WriteAllText(particlePath,File.ReadAllText(particlePath).Replace("fileID: 211,", "fileID: 0,"));
        check(Build(true,preview:true,effects:true,expectedWarning:"InternalErrorShader")==0,
            "A missing parent and missing shader use the error preview");
        File.WriteAllText(particlePath,particleSource.Replace("  m_SavedProperties:",
            "  m_Parent: {fileID: -21}\n  m_ModifiedSerializedProperties: 1\n  m_SavedProperties:")+
            "\n"+particleSource[particleSource.IndexOf("--- !u!",StringComparison.Ordinal)..].Replace("&2100000","&-21"));
        check(Build(true,preview:true,effects:true,standardParticles:true,expectedWarning:"Inheriting parent render settings")==0,
            "Local Test keeps the inherited particle shader when a serialized override is unsupported");
    }

    static void VerifyPackagePasses(string package,Action<bool,string> check)
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        var importer=new Unilacrum.Prefabs.ShaderLabCompiler(scene,id=>Path.Combine(package,id+".shader"),
            _=>throw new Exception("No image expected"),(folder,count)=>
            {
                for(int i=0;i<count;i++)
                {
                    var job=Path.Combine(folder,i.ToString());
                    bool geometry=File.ReadLines(job+".hlsl").First()=="// ULAC_GEOMETRY";
                    foreach(string ext in geometry?new[]{".vert",".frag",".geom"}:new[]{".vert",".frag"})
                    {
                        File.WriteAllText(job+ext,"");
                        File.WriteAllBytes(job+ext+".dxbc","DXBC"u8.ToArray());
                    }
                }
            });
        string[] families=["lts_fur","lts_fur_cutout","lts_fur_two","ltsmulti_fur",
            "lts_furonly","lts_furonly_cutout","lts_furonly_two"];
        foreach(var id in families)
            check(importer.TryAuthoredMaterial(id,Mapping(("m_SavedProperties",Mapping())),id,out bool hasGeometry)
                && hasGeometry,"Fur shader includes geometry");
        check(importer.TryAuthoredMaterial("blur",Mapping(("m_SavedProperties",Mapping())),"lts_ref_blur"),
            "Read refraction passes from ShaderLab");
        importer.Build();
        var blur=root.Snapshots[root.Snapshots["AvatarMaterial.blur"].Fields.TextOf("shader")]["passes"].Children;
        check(blur.Select(p=>p.Children.Find("m_TextureName") is {} grab ? "Grab:"+grab.GetValue<string>()
                : p["m_State"]["m_Name"].GetValue<string>()).SequenceEqual(
                ["Grab:_lilBackgroundTexture","FORWARD_BLUR","Grab:","FORWARD","FORWARD_ADD","SHADOW_CASTER"]),
            "Keep both refraction captures in source order around the blur pass");
        foreach(var id in families)
        {
            var shader=root.Snapshots["AvatarMaterial."+id].Fields.TextOf("shader");
            var passes=root.Snapshots[shader]["passes"].Children;
            var geometry=passes.Where(p=>p.Children.Find("Geometry")!=null).ToArray();
            check(geometry.Length==(id.EndsWith("_two")?4:2) &&
                passes.Count==geometry.Length+(id.Contains("only")?0:3) &&
                geometry.All(p=>p["Geometry"]["variants"].Children.Count==p["Vertex"]["variants"].Children.Count),
                "Keep Fur base, additional and depth passes with matching stereo variants");
        }
    }

    static void VerifyMulti(string package,Action<bool,string> check)
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        var importer=new Unilacrum.Prefabs.ShaderLabCompiler(scene,_=>Path.Combine(package,"ltsmulti_o.shader"),
            _=>throw new Exception("No image expected"),(_,_)=>throw new Exception("No compile expected"));
        string Variant(string id,params string[] keywords)
        {
            check(importer.TryAuthoredMaterial(id,Mapping(("m_SavedProperties",Mapping()),
                ("m_ValidKeywords",Sequence(keywords.Select(Text).ToArray()))),"ed703b982e414bb3a6202cf36e8585dd"),
                "Import Multi through ShaderLab");
            return root.Snapshots["AvatarMaterial."+id].Fields.TextOf("shader");
        }
        string both=Variant("both","UNITY_UI_ALPHACLIP","_EMISSION");
        check(both==Variant("same","_EMISSION","UNKNOWN_FEATURE","UNITY_UI_ALPHACLIP") &&
            both==Variant("emissionOff","UNITY_UI_ALPHACLIP") &&
            both!=Variant("different","_EMISSION") && Variant("default")==Variant("unknown","UNKNOWN_FEATURE"),
            "Multi shader specialization uses the set of declared local keywords");
    }
}
