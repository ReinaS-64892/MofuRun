// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Numerics;
using KRT.VRCQuestTools.Components;
using KRT.VRCQuestTools.Ndmf;
using nadena.dev.ndmf.reporting;
using Unilacrum;
using Unilacrum.AssetBundle;
using static PackageTests;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class QuestToolsTests
{
    static void AddSwapClip(SceneNode root,string original)
    {
        root.AddSnapshot(new("AvatarClip.0","AnimationClip",[S("name","Swap"),N("rate",60),N("stop",1),
            Vec("materialCurves","MaterialCurve",[Row("MaterialCurve",S("path","Surface"),S("property","m_Materials.Array.data[0]"),
                SnapshotField.Group("target","Property",[I("class",23)]),
                Vec("frames","MaterialKey",[Row("MaterialKey",N("time",0),Link("material","Material",original))]))])]));
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run, Action<bool,string> check)
    {
        foreach (var (target,setting,mobile) in new[]{
            ("pc",0,false), ("android",0,true), ("ios",0,true), ("android",1,false), ("pc",2,true)})
        {
            var scene = TexTransTests.Avatar(4,4);
            var root = scene.Roots.Single();
            if (setting!=0) root.AddMonoBehaviour(Script<PlatformTargetSettings>(),("buildTarget",Text(setting.ToString())));
            var pc = root.CreateChild("PC");
            pc.Active = false;
            pc.AddMonoBehaviour(Script<PlatformGameObjectRemover>(),("removeOnAndroid",Text("1")));
            // MA can collect empty transforms after upstream VQT removes its markers.
            var phone = root.CreateChild("Mobile");
            foreach (var node in new[]{pc,phone})
            {
                node.MeshId = root.Find("Surface").MeshId;
                node.MaterialId = root.Find("Surface").MaterialId;
            }
            phone.AddMonoBehaviour(Script<PlatformGameObjectRemover>(),("removeOnPC",Text("1")));
            root.Find("Surface").AddMonoBehaviour(Script<MeshFlipper>(),("direction",Text("1")),
                ("enabledOnAndroid",Text("1")),("processingPhase",Text(target=="ios"?"0":"1")));
            var result = run(scene,true,["--build-target",target]);
            var avatar = result.Roots.Single();
            check((avatar.Find("PC")==null)==mobile && (avatar.Find("Mobile")!=null)==mobile,
                $"VQT platform removal on {target}, setting {setting}");
            var mesh=result.Meshes[avatar.Find("Surface").MeshId];
            check(mesh.Triangles.SequenceEqual(mobile ? new[]{0,1,2,2,1,0} : new[]{0,1,2}),"VQT both sides "+target);
            check(!result.Nodes.SelectMany(n=>n.Components).Any(),"VQT cleans editor components");
            NdmfExecutionTests.VerifyPasses(check,nadena.dev.ndmf.vrchat.VRChatPlatform.Instance,false,
                typeof(PlatformGameObjectRemover),typeof(MeshFlipper));
            var passes=BuildEvent.LastBuildEvents.OfType<BuildEvent.PassExecuted>().Select(p=>p.QualifiedName).ToArray();
            Type[] expectedPasses = [typeof(BuildTargetConfigurationPass),typeof(PlatformGameObjectRemoverPass),
                typeof(PlatformComponentRemoverPass),typeof(AvatarConverterResolvingPass),typeof(AssignNetworkIDsPass),
                typeof(AvatarConverterTransformingPass),typeof(MeshFlipperPass),typeof(RemoveVertexColorPass),
                typeof(AvatarConverterOptimizingPass),typeof(MeshFlipperAfterPolygonReductionPass),
                typeof(RemoveUnsupportedComponentsPass),typeof(MenuIconResizerPass),
                typeof(RemoveVRCQuestToolsComponentsPass),typeof(CheckTextureFormatPass)];
            foreach (var type in expectedPasses)
                check(passes.Count(name=>name==type.FullName)==1,"VQT upstream pass runs once: "+type.Name);
            int aao = Array.IndexOf(passes,typeof(Anatawa12.AvatarOptimizer.Processors.OptimizationMetrics.LogOptimizationMetricsAfter).FullName);
            check(aao>=0 && Array.IndexOf(passes,typeof(CheckTextureFormatPass).FullName)>aao,
                "VQT checks texture formats after AAO");
        }

        foreach (var (target,automatic,tree) in new[]{("pc",false,false),("android",false,false),
            ("android",true,false),("android",true,true)})
        {
            var scene = TexTransTests.Avatar(4,4);
            var root = scene.Roots.Single();
            string original = root.Find("Surface").MaterialId;
            const string mobile = "f22139ff40e24e9e8058388c7c9c1c94";
            const string shader = "affc81f3d164d734d8f13053effb1c5c";
            scene.AddExternalMaterial(mobile,mobile,2100000);
            root.AddSnapshot(new("ShaderProperties."+shader,"Shader",[S("name","VRChat/Mobile/Toon Lit"),S("guid",shader)]));
            root.AddSnapshot(new("AvatarMaterial."+mobile,"Material",[Link("shader","Shader","ShaderProperties."+shader)]));
            if (automatic)
                root.AddMonoBehaviour(Script<AvatarConverterSettings>(),
                    ("additionalMaterialConvertSettings",Sequence(Mapping(("targetMaterial",Reference(2100000,original)),
                        ("materialConvertSettings",Mapping(("rid",Text("1"))))))),
                    ("references",Mapping(("version",Text("2")),("RefIds",Sequence(Mapping(("rid",Text("1")),
                        ("type",Mapping(("class",Text("MaterialReplaceSettings")),("ns",Text("KRT.VRCQuestTools.Models")),("asm",Text("VRCQuestTools")))),
                        ("data",Mapping(("material",Reference(2100000,mobile))))))))));
            else root.CreateChild("Settings").AddMonoBehaviour(Script<MaterialSwap>(),("materialMappings",Sequence(Mapping(
                ("originalMaterial",Reference(2100000,original)),("replacementMaterial",Reference(2100000,mobile))))));
            AddSwapClip(root,original);
            const string preferred = "c7ebdf8a79b747da9520e793517fac85";
            if (tree)
            {
                // Explicit Material Swap takes priority over Avatar Converter Settings.
                scene.AddExternalMaterial(preferred,preferred,2100000);
                root.AddSnapshot(new("AvatarMaterial."+preferred,"Material",[Link("shader","Shader","ShaderProperties."+shader)]));
                root.AddMonoBehaviour(Script<MaterialSwap>(),("materialMappings",Sequence(Mapping(
                    ("originalMaterial",Reference(2100000,original)),("replacementMaterial",Reference(2100000,preferred))))));
                root.AddSnapshot(new("AvatarController.1","AnimatorController",[
                    S("name","Swap controller"),Vec("parameters","Parameter",[Row("Parameter",S("name","Ratio"),I("type",1))]),
                    Vec("layers","Layer",[Row("Layer",S("name","Swap layer"),N("weight",1),
                        Vec("machines","Machine",[Row("Machine",I("parent",-1),I("default",0),S("path","Swap layer"))]),
                        Vec("states","State",[Row("State",S("name","Blend"),I("machine",0),
                            Vec("motions","Motion",[
                                Row("Motion",I("type",0),S("x","Ratio"),S("name","Swap tree"),
                                    Vec("children","Child",[Row("Child",I("index",1),N("threshold",0)),
                                        Row("Child",I("index",2),N("threshold",1))])),
                                Row("Motion",I("type",-1),N("speed",1),Link("clip","AnimationClip","AvatarClip.0")),
                                Row("Motion",I("type",-1),N("speed",1.5f),Link("clip","AnimationClip","AvatarClip.0"))]))]))])
                ]));
            }
            else root.AddSnapshot(PlaybackTests.Controller());
            root.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            var output = run(scene,true,["--build-target",target]).Roots.Single();
            var expected = target=="pc" ? original : tree ? preferred : mobile;
            check(output.Find("Surface").MaterialId==expected,"VQT swaps renderer materials on "+target);
            if (tree)
            {
                var fx = output.Snapshots["AvatarDescriptor"].Fields.Rows("baseAnimationLayers").Single(l=>l.Children.IntOf("type")==5);
                var controller = output.Snapshots[fx.Children.TextOf("animatorController")];
                var motions = controller.Fields.Rows("layers").SelectMany(l=>l.Children.Rows("states"))
                    .Single(state=>state.Children.TextOf("name")=="Blend").Children.Rows("motions");
                check(motions.Count==3 && motions[0].Children.TextOf("x")=="Ratio" &&
                    motions[2].Children.FloatOf("speed")==1.5f &&
                    motions.Skip(1).All(m=>output.Snapshots[m.Children.TextOf("clip")].Fields.Rows("materialCurves").Count==1),
                    "VQT cloned FX controller retains the BlendTree and material clips");
            }
            var frames=output.Snapshots.Values.Where(s=>s.TypeName=="AnimationClip").SelectMany(s=>s.Fields.Rows("materialCurves"))
                .SelectMany(c=>c.Children.Rows("frames")).Select(f=>f.Children.TextOf("material")).ToArray();
            check(frames.Length>0 && frames.All(id=>id==expected),"VQT swaps animated materials on "+target);
        }

        var masked = TexTransTests.Avatar(4,4);
        masked.Roots.Single().Find("Surface").AddMonoBehaviour(Script<MeshFlipper>(),
            ("enabledOnAndroid",Text("1")),("useMask",Text("1")));
        run(masked,false,["--build-target","android"]);

        foreach (var (target,phase,kind) in new[]{("pc",2,"ToonStandard"),("android",2,"ToonStandard"),
            ("android",0,"ToonLit"),("android",1,"MatCapLit")})
        {
            var scene = TexTransTests.Avatar(4,4);
            var root = scene.Roots.Single();
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
            root.AddMonoBehaviour(Script<AvatarConverterSettings>(),("ndmfPhase",Text(phase.ToString())),
                ("defaultMaterialConvertSettings",Mapping(("rid",Text("91")))),
                ("references",Mapping(("version",Text("2")),("RefIds",Sequence(Mapping(("rid",Text("91")),
                    ("type",Mapping(("class",Text(kind+"ConvertSettings")),("ns",Text("KRT.VRCQuestTools.Models")),("asm",Text("VRCQuestTools")))),
                    ("data",Mapping(("mainTextureBrightness",Text("0.5")),("generateShadowFromNormalMap",Text("0"))))))))));
            // This second material is reachable only through an animation.
            scene.AddMaterial("animated",Vector3.One);
            AddSwapClip(root,"animated");
            root.AddSnapshot(PlaybackTests.Controller());
            root.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            var result = run(scene,true,["--build-target",target]);
            var output = result.Roots.Single();
            var id = output.Find("Surface").MaterialId;
            if (target=="pc") check(id==root.Find("Surface").MaterialId,"VQT preserves PC materials");
            else
            {
                var mat = output.Snapshots["AvatarMaterial."+id];
                var shader = output.Snapshots[mat.Fields.TextOf("shader")];
                check(shader.Fields.TextOf("name")=="VRChat/Mobile/"+(kind=="ToonStandard" ? "Toon Standard" :
                    kind=="MatCapLit" ? "MatCap Lit" : "Toon Lit"),"VQT generated shader "+kind);
                var animated = output.Snapshots.Values.Where(s=>s.TypeName=="AnimationClip")
                    .SelectMany(s=>s.Fields.Rows("materialCurves")).SelectMany(c=>c.Children.Rows("frames"))
                    .Select(f=>f.Children.TextOf("material")).Distinct().Single();
                check(animated!=id && output.Snapshots["AvatarMaterial."+animated].Fields.TextOf("shader")==shader.Key,
                    "VQT exports the generated material referenced only by an animation "+kind);
                var texture = mat.Fields.Rows("textureSlots").Single(t=>t.Children.TextOf("property")=="_MainTex");
                var image = result.Textures[texture.Children.TextOf("texture")];
                check(image.Width==4 && image.Height==4 && image.Rgba32[0]>0,"VQT baked main texture "+kind);
            }
        }

        var lil = LilToonAvatar();
        var converted = run(lil,true,["--build-target","android"]);
        VerifyToonStandard(converted,check);

        var menuScene = new SceneDocument();
        var menuRoot = menuScene.CreateGameObject("Avatar");
        menuScene.AddTexture("icon","Icon",256,32,new byte[256*32*4]);
        menuRoot.AddSnapshot(new("AvatarPlayback","PlayableLayers",[
            B("customExpressions",true),B("customizeAnimationLayers",false),Link("controller","RuntimeAnimatorController",""),
            Link("expressionsMenu","$VRCExpressionsMenu","AvatarExpressions.Menu"),
            Link("expressionParameters","$VRCExpressionParameters","")]));
        menuRoot.AddSnapshot(new("AvatarExpressions.Menu","VRCExpressionsMenu",[
            S("m_Name","Menu"),Vec("controls","Control",[
                Row("Control",S("name","Nested"),I("type",103),Link("icon","Texture2D","icon"),
                    Link("subMenu","$VRCExpressionsMenu","AvatarExpressions.Menu"))])]));
        menuRoot.AddMonoBehaviour(Script<AvatarConverterSettings>());
        var resized = run(menuScene,true,["--project-components","--build-target","android"]);
        var snapshotsAfter = resized.Roots.Single().Snapshots;
        var menu = snapshotsAfter[snapshotsAfter["AvatarDescriptor"].Fields.TextOf("expressionsMenu")];
        var control = menu.Fields.Rows("controls").Single().Children;
        var icon = resized.Textures[control.TextOf("icon")];
        check(icon.Width==128 && icon.Height==32 && control.TextOf("subMenu")==menu.Key,
            "VQT resizes icons and preserves cyclic expression menus");

        // A converter outside an avatar descriptor must not be silently stripped.
        var unsupported = new SceneDocument();
        unsupported.CreateGameObject("Avatar").CreateChild("Child").AddMonoBehaviour(Script<AvatarConverterSettings>());
        run(unsupported,false,["--build-target","android"]);

        foreach (var (target,children,enabled) in new[]{("pc",false,true),("android",true,true),("ios",true,false)})
        {
            var scene = new SceneDocument();
            scene.AddMaterial("white",Vector3.One);
            var root = scene.CreateGameObject("Avatar");
            var parent = root.CreateChild("Parent");
            var child = parent.CreateChild("Child");
            child.Active = false;
            foreach (var node in new[]{parent,child})
            {
                scene.AddMesh(node.Name,[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2],null,
                    colors:[Vector4.One,Vector4.One,Vector4.One]);
                node.MeshId = node.Name;
                node.MaterialId = "white";
            }
            parent.AddMonoBehaviour(Script<VertexColorRemover>(),("includeChildren",Text(children?"1":"0")))
                .SetField("m_Enabled",Text(enabled?"1":"0"));
            var result = run(scene,true,["--build-target",target]);
            bool Cleared(string path) => result.Meshes[result.Roots.Single().Find(path).MeshId].Colors.Count==0;
            check(Cleared("Parent")==enabled && Cleared("Parent/Child")==(children && enabled) &&
                !result.Nodes.SelectMany(n=>n.Components).Any(),"VQT standalone vertex colors "+target);
        }

        foreach (var (target,hasMarker) in new[]{("pc",true),("android",true),("android",false)})
        {
            var scene = TexTransTests.Avatar(4,4);
            var root = scene.Roots.Single();
            var child = root.Find("Surface");
            child.Active = false;
            child.AddBoxCollider(Vector3.One);
            if (hasMarker) root.AddMonoBehaviour(Script<ConvertedAvatar>());
            else root.AddMonoBehaviour(Script<FallbackAvatar>());
            var avatar = run(scene,true,["--build-target",target]).Roots.Single();
            check((avatar.Find("Surface").GetComponent("BoxCollider")==null)==hasMarker && !avatar.Components.Any(),
                "VQT converted and fallback markers "+target);
        }

        const string physics = "2a2c05204084d904aa4945ccff20d8e5";
        foreach (var (target,mode) in new[]{("pc","assigner"),("android","assigner"),("pc","auto"),("pc","off")})
        {
            var scene = new SceneDocument();
            var root = scene.CreateGameObject("Avatar");
            var a = root.CreateChild("A");
            var b = a.CreateChild("B");
            b.Active = false;
            a.AddMonoBehaviour(physics,1661641543);
            b.AddMonoBehaviour(physics,1661641543);
            // The SDK returns "A/B" for this inactive child. Its VQT candidate is already taken.
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("networkIDs",Sequence(
                Mapping(("gameObject",a.GameObjectReference),("ID",Text("58324"))))));
            if (mode=="assigner") root.AddMonoBehaviour(Script<NetworkIDAssigner>());
            else root.AddMonoBehaviour(Script<AvatarConverterSettings>(),("assignNetworkIds",Text(mode=="off"?"0":"1")));
            var avatar = run(scene,true,["--project-components","--build-target",target]).Roots.Single();
            var ids = avatar.Snapshots["AvatarDescriptor"]["networkIDs"].Children.ToDictionary(
                p=>p["gameObject"].GetValue<string>(),p=>p["ID"].GetValue<long>());
            check(ids.Count==2 && ids[avatar.Find("A").Id]==58324 && ids[avatar.Find("A/B").Id]==(mode=="off"?10:58325),
                $"VQT network ID collision and existing ID on {target} with {mode}");
        }

        {
            var scene = new SceneDocument();
            var root = scene.CreateGameObject("root");
            var child = root.CreateChild("A");
            root.AddSnapshot(new("AvatarDescriptor","VRCAvatarDescriptor",[]));
            root.AddMonoBehaviour(Script<NetworkIDAssigner>());
            foreach (var node in new[]{root,child})
                node.AddSnapshot(AvatarScriptBuilder.Build("AvatarComponent."+node.Name,"VRCPhysBone",
                    Mapping(("rootTransform",Reference(1))),(_,_)=>node.Id));
            var avatar = run(scene,true,["--build-target","ios"]).Roots.Single();
            var ids = avatar.Snapshots["AvatarDescriptor"]["networkIDs"].Children.ToDictionary(
                p=>p["gameObject"].GetValue<string>(),p=>p["ID"].GetValue<long>());
            check(ids[avatar.Id]==19023 && ids[avatar.Find("A").Id]==48940,
                "VQT typed descriptor uses SDK root and child paths");
        }

        foreach (bool legacy in new[]{false,true})
        {
            var source = new SceneDocument();
            var owner = source.CreateGameObject("Avatar");
            var hair = owner.CreateChild("Hair");
            var other = owner.CreateChild("Other");
            var collider = owner.CreateChild("Guard").AddMonoBehaviour(physics,-1631200402,("radius",Text(".2")));
            var kept = hair.AddMonoBehaviour(physics,1661641543,("colliders",Sequence(collider.Reference)));
            var bone = other.AddMonoBehaviour(physics,1661641543);
            owner.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("networkIDs",Sequence(
                Mapping(("gameObject",hair.GameObjectReference),("ID",Text("42"))),
                Mapping(("gameObject",other.GameObjectReference),("ID",Text("43"))))));
            if (legacy) owner.AddMonoBehaviour(Script<AvatarConverterSettings>(),("physBonesToKeep",Sequence(kept.Reference)));
            else owner.AddMonoBehaviour(Script<PlatformComponentRemover>(),("componentSettings",Sequence(
                Mapping(("component",collider.Reference),("removeOnAndroid",Text("1"))),
                Mapping(("component",bone.Reference),("removeOnAndroid",Text("1"))))));
            var projected=run(source,true,["--project-components","--build-target","android"]);
            var snapshots=projected.Nodes.SelectMany(n=>n.Snapshots.Values).ToArray();
            var remaining=snapshots.Single(s=>s.TypeName=="VRCPhysBone");
            check(!snapshots.Any(s=>s.TypeName=="VRCPhysBoneCollider") &&
                remaining["colliders"].Children.All(c=>c.GetValue<string>()=="") &&
                projected.Roots.Single().Snapshots["AvatarDescriptor"]["networkIDs"].Children.Single()["ID"].GetValue<long>()==42,
                "VQT removes components, clears collider references and preserves surviving network IDs");
        }
    }

    internal static SceneDocument LilToonAvatar()
    {
        var root = HumanoidTests.Model();
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("ViewPosition",Mapping(("y",Text("1.5")))));
        root.AddMonoBehaviour(Script<AvatarConverterSettings>());
        var scene = root.Scene;
        scene.AddMesh("triangle",[System.Numerics.Vector3.Zero,System.Numerics.Vector3.UnitX,System.Numerics.Vector3.UnitY],[0,1,2]);
        var surface = root.CreateChild("Surface");
        surface.MeshId = "triangle";
        surface.MaterialId = "cloth";
        var pixels = Enumerable.Range(0,64).SelectMany(_=>new byte[]{128,64,0,255}).ToArray();
        scene.AddTexture("base","Base",8,8,pixels);
        scene.AddTexture("normal","Normal",8,8,Enumerable.Range(0,64).SelectMany(_=>new byte[]{128,128,255,255}).ToArray(),linear:true);
        scene.AddMaterial("cloth",System.Numerics.Vector3.One,[
            new("base","_MainTex","","",System.Numerics.Matrix3x2.Identity,embedded:true),
            new("normal","_BumpMap","","",System.Numerics.Matrix3x2.Identity,embedded:true)]);
        root.AddSnapshot(new("ShaderProperties.lil","Shader",[S("name","lilToon"),B("mofuRunSavedPropertiesOnly",true)]));
        root.AddSnapshot(new("AvatarMaterial.cloth","Material",[Link("shader","Shader","ShaderProperties.lil"),
            Vec("m_Floats","pair",new[]{"_UseShadow","_UseBumpMap","_BumpScale"}.Select(k=>Row("pair",S("first",k),N("second",1))))]));
        return scene;
    }

    internal static void VerifyToonStandard(SceneDocument scene,Action<bool,string> check)
    {
        var root = scene.Roots.Single();
        var mat = root.Snapshots["AvatarMaterial."+root.Find("Surface").MaterialId];
        check(root.Snapshots[mat.Fields.TextOf("shader")].Fields.TextOf("name")=="VRChat/Mobile/Toon Standard",
            "Default VQT output is Toon Standard");
        var slots = mat.Fields.Rows("textureSlots").ToDictionary(t=>t.Children.TextOf("property"),t=>t.Children.TextOf("texture"));
        check(scene.Textures[slots["_Ramp"]].Width==128 && scene.Textures[slots["_BumpMap"]].Linear &&
            mat.Fields.Rows("m_ValidKeywords").Any(k=>k.GetValue<string>()=="USE_NORMAL_MAPS"),"VQT ramp and normal map");
        var image = scene.Textures[slots["_MainTex"]];
        check(image.Width==8 && Math.Abs(image.Rgba32[0]-128)<=1,"lilToon albedo retained");
    }
}
