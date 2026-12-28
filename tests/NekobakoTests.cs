// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Numerics;
using MofuRun;
using nadena.dev.ndmf.platform;
using nadena.dev.ndmf.vrchat;
using net.nekobako.BlendShapeModifier.Runtime;
using net.nekobako.BlinkSuppressor.Runtime;
using net.nekobako.BoneWeightModifier.Runtime;
using net.nekobako.GestureWeightSmoothing.Runtime;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static PackageTests;
using static Unilacrum.ComponentValue;
using F = Unilacrum.SnapshotField;

internal static class NekobakoTests
{
    static ComponentValue Rid(string id) => Mapping(("rid", Text(id)));
    static ComponentValue Record<T>(string id, params (string, ComponentValue)[] fields) =>
        Mapping(("rid", Text(id)), ("type", Mapping(("class", Text(typeof(T).Name)),
            ("ns", Text(typeof(T).Namespace)), ("asm", Text(typeof(T).Namespace)))), ("data", Mapping(fields)));
    static ComponentValue References(params ComponentValue[] entries) =>
        Mapping(("version", Text("2")), ("RefIds", Sequence(entries)));
    static ComponentValue Renderer(SceneNode node) => Mapping(("$snapshot", Text(node.Id)));

    static void Animate<T>(SceneNode root, string property)
    {
        root.AddSnapshot(PlaybackTests.Controller());
        root.AddSnapshot(new("AvatarClip.0", "AnimationClip", [
            S("name", "Drive"), N("rate", 60), N("stop", 1), Vec("curves", "Curve", [
                Row("Curve", S("path", ""), S("property", property),
                    F.Group("target", "Property", [I("class", 114), I("attribute", 0), I("custom", 0), S("script", typeof(T).FullName)]),
                    PlaybackTests.Clip("").Fields.Rows("curves")[0]["keys"])])]));
        root.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",
            ("animator", Mapping(("$snapshot", Text("AvatarController.1")))));
    }

    internal static void Verify(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var shapes = TexTransTests.Avatar(2, 2);
        var root = shapes.Roots.Single();
        var face = root.Find("Surface");
        face.SetDeformation([new(root.Id, Matrix4x4.Identity)],
            [new(0, 0, 1), new(1, 0, 1), new(2, 0, 1)],
            [new("Smile", 100, [Vector3.Zero, Vector3.UnitY, Vector3.Zero])], root.Id);
        root.AddMonoBehaviour(Script<BlendShapeModifier>(), ("Renderer", Renderer(face)),
            ("Shapes", Sequence(Rid("1"), Rid("5"))), ("references", References(
                Record<BlendShape>("1", ("Name", Text("笑顔")), ("Frames", Sequence(Rid("2")))),
                Record<BlendShapeFrame>("2", ("Weight", Text("100")), ("Expression", Rid("3"))),
                Record<BlendShapeMergeExpression>("3", ("Expressions", Sequence(Rid("4"), Rid("4")))),
                Record<BlendShapeSampleExpression>("4", ("Name", Text("Smile")), ("Weight", Text("25"))),
                Record<BlendShape>("5", ("Name", Text("Masked")), ("Frames", Sequence(Rid("6")))),
                Record<BlendShapeFrame>("6", ("Weight", Text("100")), ("Expression", Rid("7"))),
                Record<BlendShapeFilterByAxisExpression>("7", ("Expression", Rid("8")),
                    ("Direction", Mapping(("x", Text("1"))))),
                Record<BlendShapeFilterByMaskExpression>("8", ("Expression", Rid("4")),
                    ("Mask", Reference(2800000, TexTransTests.Target))))));
        var output = run(shapes, true, []);
        NdmfExecutionTests.VerifyPasses(check, GenericPlatform.Instance, false, typeof(BlendShapeModifier));
        var frames = output.Roots.Single().Find("Surface").Deformation.Frames;
        check(frames.Count == 3 && frames.Single(f => f.Name == "笑顔").DeltaVertices[1] == Vector3.UnitY * .5f,
            "Blend Shape Modifier combines shared managed operands");
        check(Math.Abs(frames.Single(f => f.Name == "Masked").DeltaVertices[1].Y - 32f / 255) < .00001f,
            "Blend Shape Modifier filters by axis, submesh and texture");
        Animate<BlendShapeModifier>(root, "managedReferences[1].Weight");
        var animated = run(shapes, true, ["--project-components"]);
        check(animated.Roots.Single().Snapshots.Values.Where(a => a.TypeName == "AnimationClip")
            .SelectMany(a => a.Fields.Rows("curves")).Any(c => c.Children.TextOf("property") == "blendShape.笑顔" &&
                c.Children.TextOf("path") == "Surface" && c["target"].Children.IntOf("class") == 137),
            "Blend Shape Modifier redirects animated managed weights to the renderer");

        var weights = TexTransTests.Avatar(2, 2);
        root = weights.Roots.Single();
        var bone = root.CreateChild("Extra");
        var surface = root.Find("Surface");
        bone.AddMonoBehaviour(Script<BoneWeightBinder>());
        root.AddMonoBehaviour(Script<BoneWeightModifier>(), ("Renderer", Renderer(surface)),
            ("Bone", bone.TransformReference), ("Weights", Sequence(Rid("5"))),
            ("references", References(Record<BoneWeightByVolume>("5", ("Radius", Text("0.5"))))));
        output = run(weights, true, []);
        NdmfExecutionTests.VerifyPasses(check, GenericPlatform.Instance, false, typeof(BoneWeightModifier));
        var skin = output.Roots.Single().Find("Surface").Deformation;
        check(skin != null && skin.Influences.Count == 3 &&
            skin.Influences.All(i => (skin.Bones[i.Bone].NodeId == bone.Id) == (i.Vertex == 0) && i.Weight == 1),
            "Bone Weight Modifier converts static geometry and weights vertices inside the volume");
        check(!output.Nodes.SelectMany(n => n.Components).Any(ScriptCatalog.IsBuildScript), "Weight component cleanup");
        var invalid = new SceneDocument();
        invalid.CreateGameObject("Avatar").AddMonoBehaviour(Script<BlendShapeModifier>(), ("Shapes", Sequence(Rid("1"))),
            ("references", References(
                Record<BlendShape>("1", ("Name", Text("Cycle")), ("Frames", Sequence(Rid("2")))),
                Record<BlendShapeFrame>("2", ("Expression", Rid("3"))),
                Record<BlendShapeMergeExpression>("3", ("Expressions", Sequence(Rid("3")))))));
        run(invalid, false, []);
        VerifyClipCopy(check);
        VerifyBlink(run, check);
        VerifyGesture(run, check);
    }

    static void VerifyClipCopy(Action<bool, string> check)
    {
        var source = new UnityEngine.AnimationClip { name = "Original", frameRate = 24 };
        var target = new UnityEngine.AnimationClip();
        var key = UnityEditor.EditorCurveBinding.FloatCurve("Face", typeof(UnityEngine.SkinnedMeshRenderer), "blendShape.Smile");
        source.curves.Add(key, UnityEngine.AnimationCurve.Linear(0, 0, 1, 100));
        using var from = new UnityEditor.SerializedObject(source);
        using var to = new UnityEditor.SerializedObject(target);
        using var iterator = from.GetIterator();
        bool children = true;
        while (iterator.Next(children))
        {
            to.CopyFromSerializedProperty(iterator);
            children = false;
        }
        to.ApplyModifiedPropertiesWithoutUndo();
        source.ClearCurves();
        check(target.name == source.name && target.frameRate == 24 && target.curves[key].Evaluate(.5f) == 50,
            "AnimatorCombiner clones clip properties without sharing curve storage");
    }

    static void VerifyBlink(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var avatar = TexTransTests.Avatar(4, 4);
        var root = avatar.Roots.Single();
        var face = root.Find("Surface");
        var head = root.CreateChild("Head");
        face.SetDeformation([new(head.Id, Matrix4x4.Identity)],
            [new(0, 0, 1), new(1, 0, 1), new(2, 0, 1)],
            [new("Blink", 100, [Vector3.Zero, Vector3.UnitY, Vector3.Zero])], head.Id);
        root.AddMonoBehaviour(BuiltinComponents.Avatars, 542108242, ("enableEyeLook", Text("1")),
            ("customEyeLookSettings", Mapping(("eyelidType", Text("2")), ("eyelidsSkinnedMesh", Renderer(face)),
                ("eyelidsBlendshapes", Sequence(Text("0"), Text("-1"), Text("-1"))))));
        root.AddMonoBehaviour(Script<BlinkSuppressor>(), ("SuppressBlink", Text("1")));
        Animate<BlinkSuppressor>(root, "SuppressBlink");
        var output = run(avatar, true, ["--project-components"]);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(BlinkSuppressor));
        var surface = output.Roots.Single().Find("Surface");
        var assets = output.Nodes.SelectMany(n => n.Snapshots.Values).ToArray();
        check(assets.Where(a => a.TypeName == "AnimationClip").SelectMany(a => a.Fields.Rows("curves"))
            .Any(c => c["target"].Children.IntOf("class") == 95 && c.Children.TextOf("property").Contains("Blink")),
            "Blink Suppressor moves animated toggles to the FX parameter");
        check(surface.Deformation.Bones.Count == 3 && output.Meshes[surface.MeshId].Triangles.Count == 6 &&
            assets.Count(a => a.TypeName == "VRCScaleConstraint") == 4 &&
            assets.Where(a => a.TypeName == "AnimatorController").SelectMany(a => a.Fields.Rows("layers"))
                .Any(l => l.Children.TextOf("name") == "BlinkSuppressor"),
            "Blink Suppressor splits geometry, adds scale constraints and drives them from FX");
    }

    static void VerifyGesture(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var avatar = new SceneDocument();
        var root = avatar.CreateGameObject("Avatar");
        root.AddMonoBehaviour(BuiltinComponents.Avatars, 542108242,
            ("customizeAnimationLayers", Text("1")), ("baseAnimationLayers", Sequence(Mapping(
                ("type", Text("5")), ("isDefault", Text("0")),
                ("animatorController", Mapping(("$snapshot", Text("AvatarController.FX"))))))));
        root.AddMonoBehaviour(Script<GestureWeightSmoothing>(),
            ("ParameterMappings", Sequence(Mapping(("Src", Text("GestureLeftWeight")), ("Dst", Text("Smooth"))))),
            ("AnimatorController", Mapping(("$snapshot", Text("AvatarController.Smoothing")))));
        foreach (string name in new[] { "FX", "Smoothing" })
        {
            string parameter = name == "FX" ? "GestureLeftWeight" : "Smooth";
            root.AddSnapshot(new("AvatarController." + name, "AnimatorController", [
                S("name", name), Vec("parameters", "Parameter", [Row("Parameter", S("name", parameter), I("type", 1))]),
                Vec("layers", "Layer", [Row("Layer", S("name", name), N("weight", 1),
                    Vec("machines", "Machine", [Row("Machine", I("parent", -1), I("default", 0), S("path", name))]),
                    Vec("states", "State", [Row("State", S("name", name), I("machine", 0),
                        S("timeParam", name == "FX" ? parameter : ""))]))])]));
        }
        var output = run(avatar, true, []);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(GestureWeightSmoothing));
        var layers = output.Roots.Single().Snapshots.Values.Where(a => a.TypeName == "AnimatorController")
            .SelectMany(a => a.Fields.Rows("layers")).ToArray();
        check(layers.Any(l => l.Children.TextOf("name") == "Smoothing") &&
            layers.Where(l => l.Children.TextOf("name") == "FX").SelectMany(l => l.Children.Rows("states"))
                .Any(s => s.Children.TextOf("timeParam") == "Smooth"),
            "Gesture Weight Smoothing remaps state time and combines controller layers");
    }
}
