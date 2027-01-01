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

        foreach (var target in new[]{"pc","android"})
        {
            var scene = TexTransTests.Avatar(4,4);
            var root = scene.Roots.Single();
            string original = root.Find("Surface").MaterialId;
            const string mobile = "f22139ff40e24e9e8058388c7c9c1c94";
            const string shader = "affc81f3d164d734d8f13053effb1c5c";
            scene.AddExternalMaterial(mobile,mobile,2100000);
            root.AddSnapshot(new("ShaderProperties."+shader,"Shader",[S("name","VRChat/Mobile/Toon Lit"),S("guid",shader)]));
            root.AddSnapshot(new("AvatarMaterial."+mobile,"Material",[Link("shader","Shader","ShaderProperties."+shader)]));
            root.CreateChild("Settings").AddMonoBehaviour(Script<MaterialSwap>(),("materialMappings",Sequence(Mapping(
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

        // Unimplemented converters must not be silently stripped as editor tags.
        var unsupported = new SceneDocument();
        unsupported.CreateGameObject("Avatar").AddMonoBehaviour("04745580e9f923e4594936c3c4bca9c1");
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
}
