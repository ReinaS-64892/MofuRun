// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using KRT.VRCQuestTools.Components;
using KRT.VRCQuestTools.Ndmf;
using nadena.dev.ndmf.reporting;
using Unilacrum;
using static PackageTests;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class QuestToolsTests
{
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
            root.CreateChild("Mobile").AddMonoBehaviour(Script<PlatformGameObjectRemover>(),("removeOnPC",Text("1")));
            root.Find("Surface").AddMonoBehaviour(Script<MeshFlipper>(),("direction",Text("1")),
                ("enabledOnAndroid",Text("1")),("processingPhase",Text(target=="ios"?"0":"1")));
            var result = run(scene,true,["--build-target",target]);
            var avatar = result.Roots.Single();
            check((avatar.Find("PC")==null)==mobile && (avatar.Find("Mobile")!=null)==mobile,
                $"VQT platform removal on {target}, setting {setting}");
            var mesh=result.Meshes[avatar.Find("Surface").MeshId];
            check(mesh.Triangles.SequenceEqual(mobile ? new[]{0,1,2,2,1,0} : new[]{0,1,2}),"VQT both sides "+target);
            check(!result.Nodes.SelectMany(n=>n.Components).Any(),"VQT cleans editor components");
            var passes=BuildEvent.LastBuildEvents.OfType<BuildEvent.PassExecuted>().Select(p=>p.QualifiedName).ToArray();
            check(passes.Contains(typeof(PlatformGameObjectRemoverPass).FullName) &&
                passes.Contains(typeof(RemoveVRCQuestToolsComponentsPass).FullName),"VQT runs upstream NDMF passes");
        }

        foreach (var (target,automatic) in new[]{("pc",false),("android",false),("android",true)})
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
            root.AddSnapshot(new("AvatarClip.0","AnimationClip",[S("name","Swap"),N("rate",60),N("stop",1),
                Vec("materialCurves","MaterialCurve",[Row("MaterialCurve",S("path","Surface"),S("property","m_Materials.Array.data[0]"),
                    SnapshotField.Group("target","Property",[I("class",23)]),
                    Vec("frames","MaterialKey",[Row("MaterialKey",N("time",0),Link("material","Material",original))]))])]));
            root.AddSnapshot(PlaybackTests.Controller());
            root.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            var output = run(scene,true,["--build-target",target]).Roots.Single();
            var expected = target=="pc" ? original : mobile;
            check(output.Find("Surface").MaterialId==expected,"VQT swaps renderer materials on "+target);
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

        const string physics = "2a2c05204084d904aa4945ccff20d8e5";
        var source = new SceneDocument();
        var owner = source.CreateGameObject("Avatar");
        var hair = owner.CreateChild("Hair");
        var other = owner.CreateChild("Other");
        var collider = owner.CreateChild("Guard").AddMonoBehaviour(physics,-1631200402,("radius",Text(".2")));
        hair.AddMonoBehaviour(physics,1661641543,("colliders",Sequence(collider.Reference)));
        var bone = other.AddMonoBehaviour(physics,1661641543);
        owner.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,("networkIDs",Sequence(
            Mapping(("gameObject",hair.GameObjectReference),("ID",Text("42"))),
            Mapping(("gameObject",other.GameObjectReference),("ID",Text("43"))))));
        owner.AddMonoBehaviour(Script<PlatformComponentRemover>(),("componentSettings",Sequence(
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
