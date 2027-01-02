using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Diagnostics;
using Unilacrum;
using nadena.dev.ndmf.localization;
using static Unilacrum.ComponentValue;

if (args is ["--shader-survey",var shaders]) { ShaderSurvey.Run(shaders); return; }
if (args is ["--ttce"]) { WgpuTests.Run(); return; }

const string trace = "8ad67726f6714ccbbb27913837ce7b15";
const string filter = "8c8a67d5c01849629fa90c3b2eded93f";
const string move = "4e6bb6a99e499d2489ccf296662fa3cd";
const string children = "e669ae62d2734783847b8ab34e452617";
bool cliSmoke = true;
var dir = Directory.CreateTempSubdirectory();
try
{
    if (args is ["--vqt-android",var project])
    {
        var input = Path.Combine(dir.FullName,"fixture.ulac");
        using (var f=File.Create(input)) ScenePackage.Write(f,QuestToolsTests.LilToonAvatar());
        var output = Path.Combine(dir.FullName,"fixture.android.vrca");
        MofuRun.AvatarBuilder.Build(input,output,new MofuRun.AvatarBuildOptions {
            ProjectDirectory=project,Target=MofuRun.AvatarBuildTarget.Android,AvatarBundle=MofuRun.AvatarBundleOptions.Check() });
        Check(new FileInfo(output).Length>0,"VQT Android bundle with SDK Toon Standard");
        var projection = Path.Combine(dir.FullName,"projected.ulac");
        MofuRun.AvatarBuilder.Build(input,projection,new MofuRun.AvatarBuildOptions {
            ProjectDirectory=project,Target=MofuRun.AvatarBuildTarget.Android,LocalTest=true });
        using var file = File.OpenRead(projection);
        var snapshots = ScenePackage.Read(file).Roots.Single().Snapshots;
        var shader = snapshots["AvatarShader.Android.e765db0afa7ecfc44ade2e4e2491f65a"];
        var material = snapshots.Values.Single(s=>s.TypeName=="Material" && s["shader"].GetValue<string>()==shader.Key);
        Check(shader["m_PropInfo"]["m_Props"].Children.Count==79 &&
            material["m_ValidKeywords"].Children.Any(k=>k.GetValue<string>()=="USE_NORMAL_MAPS"),
            "VQT Android projection retains the SDK schema and normal map feature");
        Console.WriteLine("PASS VQT Android");
        return;
    }
    if (args is ["--batch-local-test"])
    {
        InventoryTests.Verify(Check);
        BatchLocalTestTests.Verify(Check);
        Console.WriteLine("PASS batch Local Test");
        return;
    }
    if (args is ["--vkd3d"])
    {
        NativeShaderTests.Verify(dir,Check);
        Console.WriteLine("PASS native shader cache");
        return;
    }
    if (args is ["--local-test",var package])
    {
        LocalTestTests.Write(dir,package,Check);
        Console.WriteLine("PASS Local Test");
        return;
    }
    if (args is ["--ttt"])
    {
        cliSmoke=false;
        TransferTests.Verify(dir,RunOptions,Check);
        Console.WriteLine("PASS FBX UV Texture Transfer with TexStackEditor and TexTransTool");
        MaterialToolTests.VerifyTexStack(RunOptions,Check);
        ExternalLayerTests.Verify(Check);
        TexTransTests.Verify(RunOptions,Check);
        PsdTests.Verify(dir,RunOptions,Check);
        Console.WriteLine("PASS TexTransTool and TexStackEditor");
        return;
    }
    if (args is ["--service"])
    {
        ServiceTests.Verify(dir,Check);
        Console.WriteLine("PASS service");
        return;
    }
    AssemblyTests.Verify(Check);
    if (args is ["--packages"])
    {
        cliSmoke=false;
        PackageTests.Verify(RunOptions,Check);
        Console.WriteLine("PASS packages");
        return;
    }
    var stdout=Console.Out;
    var stderr=Console.Error;
    try
    {
        using var text=new StringWriter();
        Console.SetOut(text);
        Console.SetError(text);
        Check(MofuRun.CommandLine.Main(["--help"])==0 && text.ToString().Contains("--trace-and-optimize"),"CLI help");
        text.GetStringBuilder().Clear();
        Check(MofuRun.CommandLine.Main(["--list-components"])==0 && text.ToString().Contains(trace+"\tAnatawa12.AvatarOptimizer.TraceAndOptimize") &&
            text.ToString().Contains("ModularAvatarMergeArmature"),"CLI script catalog");
        Check(MofuRun.CommandLine.Main(["in","out","--assets","--project-components"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--allow-unsupported-components"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--local-test"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--avatar-check"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--project",".","--avatar-check","--local-test"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--project",".","--avatar-check","--avatar-build"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--project",".","--avatar-build","--preview-shaders"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--project",".","--avatar-check","--build-target","ios","--surface-shaders"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--preview-shaders"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--project",".","--local-test","--surface-shaders","--no-surface-shaders"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--no-surface-shaders"])==2 &&
            new MofuRun.AvatarBuildOptions { LocalTest=true }.SurfaceShaders &&
            !new MofuRun.AvatarBuildOptions { LocalTest=true,SurfaceShaders=false }.SurfaceShaders &&
            !new MofuRun.AvatarBuildOptions { AvatarBundle=MofuRun.AvatarBundleOptions.Check() }.SurfaceShaders &&
            MofuRun.CommandLine.Main(["in","out","--local-test","--project",".","--build-target","ios"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--local-test","--project",".","--build-target","android","--surface-shaders"])==2 &&
            !new MofuRun.AvatarBuildOptions { LocalTest=true,Target=MofuRun.AvatarBuildTarget.Android }.SurfaceShaders &&
            MofuRun.CommandLine.Main(["in","out","--build-target","quest"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--sync-from"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--trace-settings","--dump-aao"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--aao-trace","TraceAndOptimizeDecision,noSuchArea"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--aao-trace","1"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--progress-jsonl","--dump-reactive"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--progress-jsonl","--dump-aao"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--dump-aao","--dump-reactive"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--dump-aao","--dump-aao"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--dump-reactive","--dump-reactive"])==2 &&
            MofuRun.CommandLine.Main(["in","out","--trace-and-optimize","--trace-and-optimize"])==2,"CLI invalid options");
    }
    finally {Console.SetOut(stdout); Console.SetError(stderr);}
    var language=LanguagePrefs.Language;
    try
    {
        LanguagePrefs.Language="ja-JP";
        Check(NDMFLocales.L.GetLocalizedString("Errors:InternalError").Contains("内部エラー"),"NDMF catalog");
        Check(nadena.dev.modular_avatar.core.editor.Localization.S("error.rename_params.type_conflict")
            .Contains("パラメータの型"),"MA catalog");
        var message=new nadena.dev.ndmf.InlineError(Anatawa12.AvatarOptimizer.AAOL10N.Localizer,
            nadena.dev.ndmf.ErrorSeverity.NonFatal,"TraceAndOptimize:warn:unknown-type","Example");
        Check(message.ToMessage().Contains("未知のコンポーネント'Example'"),"AAO catalog");
        LanguagePrefs.Language="en-US";
        Check(message.ToMessage().Contains("Unknown Component Type 'Example'"),"change language");
        var scene=new SceneDocument();
        scene.CreateGameObject("Avatar");
        using var diagnostics=new StringWriter();
        Console.SetError(diagnostics);
        new MofuRun.Build(scene).Run(null,trace:true);
        Check(diagnostics.ToString().Contains("[Information] [T&O: Load Configuration] [NonVRChatPlatformSupport:genericPlatformMessage]")
            && !diagnostics.ToString().Contains("unknown-type"),"Trace and Optimize diagnostics");
        var perPlatform = new SceneDocument();
        perPlatform.CreateGameObject("Avatar").AddMonoBehaviour("45da21a324e147228aaee066e399bff0");
        diagnostics.GetStringBuilder().Clear();
        new MofuRun.Build(perPlatform).Run(null,trace:true);
        Check(!diagnostics.ToString().Contains("unknown-type") &&
            Anatawa12.AvatarOptimizer.APIInternal.ComponentInfoRegistry.TryGetInformation(
                typeof(VRC.SDK3.Avatars.Components.VRCPerPlatformOverrides),out var info) &&
            info.GetType().Name=="VRCPerPlatformOverridesInformation","AAO resolves component information by SDK MonoScript ID");
        var sdkTypes=VRC.SDKBase.Validation.ValidationUtils.WhitelistedTypes("avatar-sdk3",
            VRC.SDKBase.Validation.AvatarValidation.ComponentTypeWhiteListSdk3);
        Check(sdkTypes.Contains(typeof(VRC.SDK3.Avatars.Components.VRCAvatarDescriptor)) &&
            !sdkTypes.Any(typeof(VRC.SDKBase.IEditorOnly).IsAssignableFrom),"SDK player allowlist excludes build metadata");
        Check(UnityEditor.GlobalObjectId.TryParse($"GlobalObjectId_V1-1-{MofuRun.BuiltinComponents.Contacts}-{unchecked((uint)-802764141)}-0",out var id) &&
            UnityEditor.GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) is UnityEditor.MonoScript script &&
            script.GetClass()==typeof(VRC.SDK3.Dynamics.Contact.Components.VRCContactSender),"signed script ID in global object ID");
        Check(!UnityEditor.GlobalObjectId.TryParse("GlobalObjectId_V1--",out _) &&
            UnityEditor.GlobalObjectId.TryParse("GlobalObjectId_V1-1-00000000000000000000000000000000-46-0",out var other) &&
            UnityEditor.GlobalObjectId.GlobalObjectIdentifierToObjectSlow(other)==null,"unrelated asset IDs do not resolve as built-in shaders");
    }
    finally {LanguagePrefs.Language=language; Console.SetError(stderr);}
    NdmfExecutionTests.Verify(Check);
    foreach (bool early in new[] { true,false })
    {
        var scene = new SceneDocument();
        var root = scene.CreateGameObject("Avatar");
        var mount = root.CreateChild("Mount");
        mount.LocalPosition = Vector3.UnitX;
        mount.LocalScale = new Vector3(2);
        var item = root.CreateChild("Item");
        item.AddBoxCollider(Vector3.One);
        var target = root.CreateChild("Target");
        target.AddBoxCollider(Vector3.One); // Keep the destination live through MA object collection.
        target.LocalPosition = new Vector3(3,4,6);
        target.LocalRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY,1);
        item.AddMonoBehaviour(move,("target",Mapping(("targetObject",target.GameObjectReference))));
        mount.AddMonoBehaviour(children,("executeEarly",Text(early ? "1" : "0")),
            ("children",Mapping(("mainSet",Sequence(item.TransformReference)))));
        var excluded = root.CreateChild("Excluded");
        excluded.CreateChild("Nested");
        excluded.AddMonoBehaviour(filter,("m_platform",Text("nadena.dev.ndmf.generic")));
        target.AddMonoBehaviour(filter,("m_platform",Text("other")));
        root.CreateChild("Temp").Tag = "EditorOnly";
        var output = Run(scene,true);
        var avatar = output.Nodes[0];
        var result = avatar.Find("Mount/Item");
        Check(output.Nodes.Count == 4 && result != null,"hierarchy");
        Check(Vector3.Distance(result.LocalPosition,new Vector3(1,2,3)) < 1e-5,"position");
        Check(Vector3.Distance(result.LocalScale,new Vector3(.5f)) < 1e-5,"scale");
        Check(Math.Abs(Quaternion.Dot(result.LocalRotation,target.LocalRotation)) > .99999,"rotation");
        Check(result.Components.Count == 1 && result.GetComponent("BoxCollider") != null,"preserve collider");
        Check(avatar.Find("Target").Components.Count == 1 && avatar.Find("Mount").Components.Count == 0,"strip");
    }
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        foreach(var name in new[]{"Base","Variant","Instance"})
            root.CreateChild(name).AddBoxCollider(Vector3.One);
        var mount=root.CreateChild("Mount");
        ComponentValue Ref(string name)=>root.Find(name).TransformReference;
        mount.AddMonoBehaviour(children,("children",Mapping(
            ("mainSet",Sequence(Ref("Base"))),
            ("prefabLayers",Sequence(Mapping(("additions",Sequence(Ref("Variant"))),
                ("removes",Sequence(Ref("Base")))))),
            ("usingOnSceneLayer",Text("1")),
            ("onSceneLayer",Mapping(("additions",Sequence(Ref("Instance"))))))));
        var result=Run(scene,true).Roots.Single();
        Check(result.Find("Base")!=null && result.Find("Mount/Variant")!=null && result.Find("Mount/Instance")!=null,
            "AAO inherited transform set overrides");
    }
    const string color = "dc5f8bfae24244aeaedcd6c2bb7264f9";
    var model = new SceneDocument();
    model.AddMaterial("white",Vector3.One);
    model.AddMesh("tri",new[] { Vector3.Zero,Vector3.UnitX,Vector3.UnitY },new[] { 0,1,2 },
        null,colors:new[] { Vector4.One,Vector4.One,Vector4.One });
    var parent = model.CreateGameObject("Model");
    parent.AddMonoBehaviour(color);
    foreach (string name in new[] { "Original","First","Second" })
    {
        var node = parent.CreateChild(name);
        node.MeshId = "tri";
        node.MaterialId = "white";
        if (name == "Original") node.AddMonoBehaviour(color,("Mode",Text("1")));
    }
    var colored = Run(model,true);
    var first = colored.Nodes[0].Find("First").MeshId;
    Check(colored.Meshes[first].Colors.Count == 0 && colored.Nodes[0].Find("Second").MeshId == first,"mesh reuse");
    Check(colored.Nodes[0].Find("Original").MeshId == "tri" && colored.Meshes["tri"].Colors.Count == 3,"color isolation");
    var skin = new SceneDocument();
    skin.AddMaterial("white",Vector3.One);
    skin.AddMesh("faces",new[] { Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.Zero,Vector3.Zero },
        new[] { 0,1,2, 0,0,0, 0,0,3, 0,0,4 });
    var rig = skin.CreateGameObject("Rig");
    var bone = rig.CreateChild("Bone");
    var body = rig.CreateChild("Body");
    body.MeshId = "faces";
    body.MaterialId = "white";
    body.SetDeformation(new[] { new SceneBone(rig.Id,Matrix4x4.Identity),new SceneBone(bone.Id,Matrix4x4.Identity) },
        new SceneInfluence[] { new(0,0,1),new(1,0,1),new(2,0,1),new(3,1,1),new(4,0,1) },
        new[] { new SceneBlendFrame("Open",100,new[] { Vector3.Zero,Vector3.Zero,Vector3.Zero,Vector3.Zero,Vector3.UnitX }) });
    var untouched = rig.CreateChild("ExcludedBody");
    untouched.MeshId = body.MeshId;
    untouched.MaterialId = body.MaterialId;
    untouched.SetDeformation(body.Deformation.Bones,body.Deformation.Influences,body.Deformation.Frames);
    rig.AddMonoBehaviour(trace,("removeZeroSizedPolygons",Text("1")),("removeUnusedObjects",Text("0")),
        ("optimizeBlendShape",Text("0")),("mergeSkinnedMesh",Text("0")),
        ("debugOptions",Mapping(("exclusions",Sequence(untouched.GameObjectReference)))));
    var optimized = Run(skin,true);
    Check(optimized.Nodes[0].Components.Count == 0,"Trace and Optimize configuration consumed");
    Check(optimized.Nodes[0].Find("ExcludedBody").MeshId == "faces" && optimized.Meshes["faces"].Triangles.Count == 12,"exclusions");
    var faces = optimized.Meshes[optimized.Nodes[0].Find("Body").MeshId];
    Check(System.Linq.Enumerable.SequenceEqual(faces.Triangles,new[] { 0,1,2,0,0,3,0,0,4 }),"animated polygons");
    var manual = Run(optimized,true);
    manual.Roots.Single().Find("ExcludedBody").AddMonoBehaviour("b87714a042f7485184e185edd88fec6c");
    var explicitOutput = Run(manual,true);
    Check(explicitOutput.Meshes[explicitOutput.Roots.Single().Find("ExcludedBody").MeshId].Triangles.Count == 9,"manual polygon removal");
    var traced = new SceneDocument();
    var tracedRoot = traced.CreateGameObject("Avatar");
    var unused = tracedRoot.CreateChild("Unused");
    unused.CreateChild("AlsoUnused");
    var referenced = tracedRoot.CreateChild("Anchor");
    var keepExplicitly = tracedRoot.CreateChild("KeepExplicitly");
    tracedRoot.AddMonoBehaviour("000000000000000000000000000000ab",("handle",referenced.TransformReference));
    tracedRoot.AddMonoBehaviour(trace,("preserveEndBone",Text("1")),
        ("debugOptions",Mapping(("exclusions",Sequence(keepExplicitly.GameObjectReference)))));
    tracedRoot.CreateChild("Loose_end");
    var kept = Run(traced,true).Roots.Single();
    Check(kept.Find("Unused") == null && kept.Find("Anchor") != null && kept.Find("KeepExplicitly") != null &&
          kept.Find("Loose_end") != null && kept.Components.Count == 1, "trace dependencies and sweep");
    foreach (bool auto in new[]{true,false})
    {
        var skinned = new SceneDocument();
        skinned.AddMaterial("mat",Vector3.One);
        skinned.AddMesh("weighted",new[]{Vector3.Zero,Vector3.UnitX,Vector3.UnitY},new[]{0,1,2});
        var top = skinned.CreateGameObject("Rig");
        var segment = top.CreateChild("Redundant");
        segment.LocalPosition = new(0,2,0);
        var face = top.CreateChild("Face");
        face.MeshId = "weighted";
        face.MaterialId = "mat";
        face.SetDeformation(new[]{new SceneBone(segment.Id,Matrix4x4.CreateTranslation(0,-2,0))},
            new SceneInfluence[]{ new(0,0,1),new(1,0,1),new(2,0,1) },Array.Empty<SceneBlendFrame>());
        if (auto) top.AddMonoBehaviour(trace);
        else segment.AddMonoBehaviour("1d42113ec3c34311b1548e7f0cbf46f2");
        var baked = Run(skinned,true);
        var bakedFace = baked.Roots.Single().Find("Face");
        var skinResult = bakedFace.Deformation;
        Check(baked.Nodes.Count==2 && skinResult.Bones.Single().NodeId == top.Id && skinResult.Influences.Count==3,
            "merge bone mapping");
        Check(Vector3.Distance(Vector3.Transform(baked.Meshes[bakedFace.MeshId].Vertices[1],skinResult.Bones[0].BindPose),Vector3.UnitX)<1e-5,
            "bind pose compensation");
    }
    const string physics = "2a2c05204084d904aa4945ccff20d8e5";
    const string blocker = "a5bf908a199a4648845ebe2fd3b5a4bd";
    var dynamicRig = new SceneDocument();
    var vr = dynamicRig.CreateGameObject("VRC");
    var hair = vr.CreateChild("Hair");
    var blocked = hair.CreateChild("Decoration");
    blocked.AddMonoBehaviour(blocker);
    var obstacle = vr.CreateChild("Sphere");
    var collider1 = obstacle.AddMonoBehaviour(physics,-1631200402,("radius",Text("0.3")));
    var collider2 = obstacle.AddMonoBehaviour(physics,-1631200402,("radius",Text("0.3")));
    hair.AddMonoBehaviour(physics,1661641543,("isAnimated",Text("1")),("parameter",Text("Hair")),
        ("colliders",Sequence(collider2.Reference)),("extensionField",Text("untouched")));
    vr.AddMonoBehaviour(trace,("removeUnusedObjects",Text("0")));
    vr.AddMonoBehaviour("04802bf95b218724a9f4b97003067857",("configs",Sequence(Mapping(("name",Text("Hand")),("renameTo",Text("Clap"))))));
    var touch = vr.CreateChild("Touch");
    touch.AddMonoBehaviour("80f1b8067b0760e4bb45023bc2e9de66",-802764141,("collisionTags",Sequence(Text("Hand"),Text("Clap"))));
    var dynamicResult = Run(dynamicRig,true).Roots.Single();
    var processedBone = dynamicResult.Find("Hair").Components.Single().Properties;
    Check(processedBone["isAnimated"].Scalar=="0" && processedBone["extensionField"].Scalar=="untouched","PhysBone isAnimated");
    Check(processedBone["ignoreTransforms"][0]["fileID"].Scalar == blocked.TransformReference["fileID"].Scalar,"MA PB blocker");
    Check(processedBone["colliders"][0]["fileID"].Scalar == collider1.FileId.ToString() &&
        dynamicResult.Find("Sphere").Components.Count==1,"collider consolidation");
    Check(dynamicResult.Find("Touch").Components.Single().Properties["collisionTags"].Items.Single().Scalar == "Clap","contact tag rename");
    var snapshotInput = new SceneDocument();
    var snapshotRoot = snapshotInput.CreateGameObject("VR");
    var pony = snapshotRoot.CreateChild("Tail");
    var tip = pony.CreateChild("Tip");
    pony.AddSnapshot(new ObjectSnapshot("AvatarComponent.0","VRCPhysBone",[
        SnapshotField.Scalar("isAnimated","bool",true),
        SnapshotField.Reference("rootTransform","PPtr<$Transform>",pony.Id)]));
    tip.AddMonoBehaviour(blocker);
    snapshotRoot.AddMonoBehaviour(trace,("removeUnusedObjects",Text("0")));
    var resultSnapshot=Run(snapshotInput,true).Roots.Single().Find("Tail").Snapshots["AvatarComponent.0"];
    Check(!resultSnapshot["isAnimated"].GetValue<bool>() &&
        resultSnapshot["ignoreTransforms"].Children.Single().GetValue<string>()==tip.Id,"SDK snapshot writeback");
    var ends = new SceneDocument();
    var hairRoot=ends.CreateGameObject("HairRoot");
    var strand=hairRoot.CreateChild("Strand");
    strand.AddMonoBehaviour(physics,1661641543,("endpointPosition",Mapping(("x",Text("0")),("y",Text("1")),("z",Text("0")))));
    strand.AddMonoBehaviour("63d518a37a53491c80d63a7f46a178af");
    var extended=Run(ends,true);
    var extendedRoot=extended.Roots.Single();
    var extendedStrand=extendedRoot.Find("Strand");
    Check(extendedStrand.Children.Single().LocalPosition==Vector3.UnitY &&
        extendedStrand.Components.Single().Properties["endpointPosition"]["y"].Scalar=="0","clear endpoint");
    extendedStrand.AddMonoBehaviour("9ce1c76e60ae89645b7a36efc489cdba");
    var restored=Run(extended,true).Roots.Single().Find("Strand");
    Check(restored.Components.Single().Properties["endpointPosition"]["y"].Scalar=="1" &&
        restored.Components.Single().Properties["ignoreTransforms"].Items.Count()==1,"endpoint replacement");
    UpstreamTests.Verify(RunOptions,Check);
    AudioTests.Verify(RunOptions,Check);
    try
    {
        var avatar=PlaybackTests.Fixture();
        var logTarget=PlaybackTests.Skin(avatar,"Body","Sleeve");
        avatar.AddMonoBehaviour("a162bb8ec7e24a5abcf457887f1df3fa",("m_objects",Sequence(Mapping(
            ("Object",Mapping(("targetObject",logTarget.GameObjectReference))),("Active",Text("0"))))));
        using var dump=new StringWriter();
        using var log=new StringWriter();
        Console.SetOut(dump);
        Console.SetError(log);
        RunOptions(avatar.Scene,true,"--trace-and-optimize","--dump-reactive","--aao-trace","All");
        using var json=System.Text.Json.JsonDocument.Parse(dump.ToString());
        Check(json.RootElement.GetProperty("formatVersion").GetInt32()==3 &&
            json.RootElement.GetProperty("input").GetProperty("objects").GetArrayLength()>0 &&
            json.RootElement.GetProperty("errors").GetArrayLength()==0,"MA reactive diagnostic JSON");
        Check(log.ToString().Contains("[AAO TRACING:"),"AAO trace area log");
        dump.GetStringBuilder().Clear();
        log.GetStringBuilder().Clear();
        var noOptimizer=new SceneDocument();
        noOptimizer.CreateGameObject("Avatar");
        RunOptions(noOptimizer,true,"--dump-aao");
        using(var disabled=System.Text.Json.JsonDocument.Parse(dump.ToString()))
            Check(!disabled.RootElement.GetProperty("enabled").GetBoolean() &&
                disabled.RootElement.GetProperty("stages").GetArrayLength()==0,"Requesting an AAO report does not enable AAO");
        dump.GetStringBuilder().Clear();
        var withReport=RunOptions(avatar.Scene,true,"--trace-and-optimize","--dump-aao");
        using var report=System.Text.Json.JsonDocument.Parse(dump.ToString());
        var settings=report.RootElement.GetProperty("configuration");
        var metrics=report.RootElement.GetProperty("metrics");
        var counts=metrics.GetProperty("SkinnedMeshCount");
        Check(counts.GetProperty("before").GetString()=="1" && counts.GetProperty("after").GetString()=="0" &&
            !metrics.TryGetProperty("HiddenTextureMegabytes",out _),"AAO metrics at original pass boundaries");
        var stages=report.RootElement.GetProperty("stages");
        Check(report.RootElement.GetProperty("enabled").GetBoolean() &&
            settings.GetProperty("flags").GetProperty("SweepComponents").GetBoolean() &&
            stages.GetArrayLength()==7 && stages[0].GetProperty("stage").GetString()=="AtTheBeginning" &&
            stages[6].GetProperty("stage").GetString()=="AtTheEnd","AAO stage report");
        Check(stages[3].GetProperty("dependencies").GetString().Contains("Body(SkinnedMeshRenderer)") &&
            !stages[4].GetProperty("dependencies").GetString().Contains("Body(SkinnedMeshRenderer)") &&
            withReport.Roots.Single().Find("Body")==null,"AAO dependency sweep report");
        Check(stages[0].GetProperty("renderers")[0].GetProperty("vertices").GetInt32()==3 &&
            stages[0].GetProperty("materials")[0].GetProperty("users")[0].GetString()=="Body" &&
            report.RootElement.GetProperty("animation").GetString().Contains("Body"),"AAO renderer and animation analysis");
        dump.GetStringBuilder().Clear();
        var plain=RunOptions(avatar.Scene,true,"--trace-and-optimize");
        Check(plain.Nodes.Select(n=>n.Name).SequenceEqual(withReport.Nodes.Select(n=>n.Name)) &&
            plain.Meshes.Values.Select(x=>x.Triangles.Count).SequenceEqual(withReport.Meshes.Values.Select(x=>x.Triangles.Count)),
            "AAO diagnostic collection leaves output intact");
        Check(dump.ToString()=="" && !log.ToString().Contains("[AAO TRACING:"),"Diagnostic options are local to a run");
    }
    finally {Console.SetOut(stdout); Console.SetError(stderr);}
    InventoryTests.Verify(Check);
    BatchLocalTestTests.Verify(Check);
    PrefabTests.Verify(RunOptions,Check);
    PackageTests.Verify(RunOptions,Check);
    JobTests.Verify(Check);
    MeshTests.Verify(RunOptions,Check);
    ImportCacheTests.Verify(dir.CreateSubdirectory("imports"),Check);
    TextureSamplingTests.Verify(Check);
    TextureSamplingTests.VerifyImport(RunOptions,Check,dir.CreateSubdirectory("textures").FullName);
    ExtendedUvTests.Verify(RunOptions,Check,dir.CreateSubdirectory("extended-uv").FullName);
    WeightTests.Verify(RunOptions,Check,dir.CreateSubdirectory("weights").FullName);
    PackedMeshTests.Verify(RunOptions,Check,dir.CreateSubdirectory("packed").FullName);
    SerializedAssetTests.Verify(RunOptions,Check,dir.CreateSubdirectory("serialized-assets").FullName);
    ModularAvatarTests.Verify(Run,Check);
    MenuExtractionTests.Verify(Check);
    ReactiveTests.Verify(Run,Check);
    ReactiveTests.Materials(RunOptions,Check);
    PlaybackTests.Verify(Run,Check,scene=>RunOptions(scene,true,"--project-components"));
    DefaultLayerTests.Verify(RunOptions,Check,dir.CreateSubdirectory("defaults").FullName);
    SyncParameterTests.Verify(RunOptions,Check,dir.FullName);
    TraceSettingsTests.Verify(RunOptions,Check,dir.FullName);
    ControllerTests.Verify(Run,Check);
    SerializedPropertyTests.Verify(Check);
    HeadlessEditingTests.Verify(Check);
    DynamicsTests.Verify(Run,Check);
    NativeDependencyTests.Verify(RunOptions,Check);
    DynamicsTests.ExternalInputs(RunOptions,Check);
    DescriptorTests.Verify(Run,Check);
    ProjectionTests.Verify(RunOptions,Check);
    LocalTestTests.Verify(RunOptions,Check);
    ConstraintTests.Verify(Run,Check);
    ConstraintTests.External(RunOptions,Check);
    HumanoidTests.Verify(Run,Check);
    var bad = new SceneDocument();
    bad.CreateGameObject("Unsupported").AddMonoBehaviour("88db121b9ca3f4245a63b3de7c28fa18");
    Run(bad,false);
    var cycle = new SceneDocument();
    var a = cycle.CreateGameObject("root").CreateChild("A");
    a.CreateChild("B").AddMonoBehaviour(children,("children",Mapping(("mainSet",Sequence(a.TransformReference)))));
    Run(cycle,false);
    if(args.Contains("--corpus"))FixtureMatrix.Verify(RunOptions);
    if(args.Contains("--bundle-corpus"))FixtureMatrix.Verify(RunOptions,bundle:true);
    Console.WriteLine("PASS");
}
finally { dir.Delete(true); }

void Check(bool ok,string message)
{
    if (!ok) throw new Exception(message);
}
SceneDocument Run(SceneDocument scene,bool success)=>RunOptions(scene,success);

SceneDocument RunOptions(SceneDocument scene,bool success,params string[] options)
{
    var input = Path.Combine(dir.FullName,Guid.NewGuid().ToString());
    var output = input + ".out";
    using (var stream = File.Create(input)) ScenePackage.Write(stream,scene);
    const string notices=".licenses.txt";
    if(cliSmoke)File.WriteAllText(input+notices,"テスト用の表記\r\n");
    int Execute()
    {
        if (!cliSmoke) return MofuRun.CommandLine.Main([input,output,..options]);
        using var p = Process.Start(new ProcessStartInfo("dotnet") {
            ArgumentList = { typeof(MofuRun.CommandLine).Assembly.Location,input,output,"--progress-jsonl" },
            RedirectStandardOutput = true
        });
        float previous=-1;
        double elapsed=0;
        var tools=new System.Collections.Generic.List<string>();
        var stages=new System.Collections.Generic.List<string>();
        while (p.StandardOutput.ReadLine() is {} line)
        {
            using var record=System.Text.Json.JsonDocument.Parse(line);
            var item=record.RootElement;
            float value=item.GetProperty("progress").GetSingle();
            Check(value>=previous && value is >=0 and <=1 && item.GetProperty("detail").GetString().Length>0,
                "Monotonic CLI progress");
            previous=value;
            Check(item.GetProperty("elapsedMs").GetDouble()>=elapsed,"Monotonic CLI timing");
            elapsed=item.GetProperty("elapsedMs").GetDouble();
            string stage=item.GetProperty("stage").GetString();
            stages.Add(stage);
            if(stage=="NDMF" && item.GetProperty("detail").GetString().Split(" / ",2) is [var tool,_])
                tools.Add(tool);
            if(stage is "Complete" or "Failed")
            {
                var rows=item.GetProperty("tools").EnumerateArray().ToArray();
                Check(tools.Count>0 && rows.Length==tools.Distinct().Count() &&
                    rows.All(row=>row.GetProperty("passes").GetInt32()==tools.Count(t=>t==row.GetProperty("name").GetString()) &&
                        row.GetProperty("milliseconds").GetDouble()>=0),"NDMF timing matches reported plugins");
            }
        }
        p.WaitForExit();
        Check(stages.First()=="Import" && stages.Count(s=>s=="NDMF")>1 && stages.Contains("Write") &&
            (p.ExitCode==0 ? stages.Last()=="Complete" && previous==1 : stages.Last()=="Failed" && previous<1),
            "CLI progress covers passes and terminates with build result");
        return p.ExitCode;
    }
    Check(Execute() == (success ? 0 : 1) && File.Exists(output) == success,"CLI status");
    if (!success) return null;
    if (cliSmoke)
    {
        var bytes = File.ReadAllBytes(output);
        Check(File.ReadAllBytes(input+notices).AsSpan().SequenceEqual(File.ReadAllBytes(output+notices)),"Shader notices");
        Check(Execute() == 1 && bytes.AsSpan().SequenceEqual(File.ReadAllBytes(output)),"overwrite");
        output+=".second";
        File.WriteAllText(output+notices,"existing");
        Check(Execute()==1 && !File.Exists(output) && File.ReadAllText(output+notices)=="existing","Notice collision");
        output=input+".out";
        cliSmoke = false;
    }
    using var file = File.OpenRead(output);
    return ScenePackage.Read(file);
}
