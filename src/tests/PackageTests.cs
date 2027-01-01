// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Numerics;
using LuiStudio.Utilities.BlendShapeClamper;
using Meatwo310.HideOnUpload;
using MofuRun;
using nadena.dev.ndmf.vrchat;
using net.rs64.PAngelsStealersUtility;
using Suzuryg.FaceEmo.NDMF;
using Unilacrum;
using AnimationUtility = UnityEditor.AnimationUtility;
using FT = Aoyon.FaceTune;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class PackageTests
{
    internal static string Script<T>() => AvatarBuilder.BuildScripts.Single(s => s.Name == typeof(T).FullName).Guid;

    internal static void Verify(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        AvatarToolTests.Verify(run, check);
        QuestToolsTests.Verify(run, check);
        NarazakaTests.Verify(run, check);
        NekobakoTests.Verify(run, check);
        MaterialToolTests.Verify(run, check);
        foreach (bool trace in new[] { false, true })
        {
            var scene = new SceneDocument();
            var root = scene.CreateGameObject("Avatar");
            var origin = root.CreateChild("Pivot");
            origin.LocalPosition = Vector3.UnitX;
            var left = origin.CreateChild("Left");
            left.LocalPosition = new(2, 3, 4);
            var right = root.CreateChild("Right");
            left.AddComponent(199, "ParticleSystemRenderer");
            right.AddComponent(199, "ParticleSystemRenderer");
            var src = left.AddComponent(198, "ParticleSystem",
                ("InitialModule", Mapping(("maxNumParticles", Text("1")))),
                ("ShapeModule", Mapping(("radius", Mapping(("value", Text("2")), ("mode", Text("3")))))),
                ("EmissionModule", Mapping(("rateOverTime", Mapping(("minMaxState", Text("1")), ("scalar", Text("1")))))),
                ("simulationSpeed", Text("0.75")));
            var dst = right.AddComponent(198, "ParticleSystem",
                ("InitialModule", Mapping(("maxNumParticles", Text("8")))));
            left.AddMonoBehaviour(Script<MirroringTransform>(), ("DestinationTransform", right.TransformReference));
            left.AddMonoBehaviour(Script<AnkletBraceletStealerScaler>(), ("Scale", Text("1.5")),
                ("BaseRadius", Text("3")), ("BaseRateOverTime", Text("5")), ("BaseMaxParticle", Text("5")));
            right.AddMonoBehaviour(Script<CopyToSerializedComponentValue>(),
                ("Source", src.Reference), ("Destination", dst.Reference));
            var output = run(scene, true, trace ? ["--trace-and-optimize"] : []);
            NdmfExecutionTests.VerifyPasses(check, nadena.dev.ndmf.platform.GenericPlatform.Instance, false,
                typeof(MirroringTransform));
            check(output.Roots.Single().Find("Right").LocalPosition == new Vector3(-1, 3, 4), "PASU mirror in pivot space");
            foreach (string path in new[] { "Pivot/Left", "Right" })
            {
                var obj = output.Roots.Single().Find(path);
                var settings = obj.GetComponent("ParticleSystem");
                var props = settings.Properties;
                check(settings.FileId == (path == "Right" ? dst : src).FileId &&
                    props["m_GameObject"]["fileID"].Scalar == obj.GameObjectReference["fileID"].Scalar &&
                    props["InitialModule"]["maxNumParticles"].Scalar == "8" &&
                    props["ShapeModule"]["radius"]["value"].Scalar == "4.5" &&
                    props["ShapeModule"]["radius"]["mode"].Scalar == "3" &&
                    props["EmissionModule"]["rateOverTime"]["minMaxState"].Scalar == "0" &&
                    props["EmissionModule"]["rateOverTime"]["scalar"].Scalar == "7.5" &&
                    props["simulationSpeed"].Scalar == "0.75", "PASU particle settings, owner and file ID");
            }
            check(!output.Nodes.SelectMany(n => n.Components).Any(ScriptCatalog.IsBuildScript), "PASU purge");
        }

        VerifyHideAndClamp(run, check);
        VerifyAfk(run, check);
        VerifyFaceEmo(run, check);
        VerifyFaceTune(run, check);
        LilToonUtilityTests.Verify(run, check);
    }

    static void VerifyHideAndClamp(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var curve = new UnityEngine.AnimationCurve(new UnityEngine.Keyframe(0, 1, 2, 3) { tangentMode = 1 });
        AnimationUtility.SetKeyLeftTangentMode(curve, 0, AnimationUtility.TangentMode.Linear);
        AnimationUtility.SetKeyRightTangentMode(curve, 0, AnimationUtility.TangentMode.Constant);
        check(AnimationUtility.GetKeyLeftTangentMode(curve, 0) == AnimationUtility.TangentMode.Linear &&
            curve[0].tangentMode == (1 | (2 << 1) | (3 << 9)) && curve[0].inTangent == 2 && curve[0].outTangent == 3,
            "Editor tangent modes preserve independent slopes and the broken flag");

        var scene = TexTransTests.Avatar(2, 2);
        var root = scene.Roots.Single();
        var guide = root.CreateChild("Guide");
        guide.MeshId = "triangle";
        guide.MaterialId = root.Find("Surface").MaterialId;
        guide.AddMonoBehaviour(Script<HideOnUpload>());
        var face = root.Find("Surface");
        face.SetDeformation([new(root.Id, Matrix4x4.Identity)],
            [new(0, 0, 1), new(1, 0, 1), new(2, 0, 1)],
            [new("Smile", 100, [Vector3.Zero, Vector3.UnitY, Vector3.Zero], weight: 75),
             new("Blink", 100, [Vector3.UnitX, Vector3.Zero, Vector3.Zero], weight: 10)], root.Id);
        face.AddMonoBehaviour(Script<BlendShapeClamper>(), ("ClampItems", Sequence(
            Mapping(("BlendShape", Text("Smile")), ("ClampTo", Text("50"))))));
        root.AddSnapshot(PlaybackTests.Clip("Surface", startWeight: 25));
        root.AddSnapshot(PlaybackTests.Controller());
        root.AddMonoBehaviour(BuiltinComponents.Avatars, 542108242,
            ("customizeAnimationLayers", Text("1")), ("baseAnimationLayers", Sequence(
                Mapping(("type", Text("5")), ("isDefault", Text("0")),
                    ("animatorController", Mapping(("$snapshot", Text("AvatarController.1"))))))));

        var output = run(scene, true, ["--project-components"]);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(HideOnUpload), typeof(BlendShapeClamper));
        root = output.Roots.Single();
        check(root.Find("Guide")?.Active == false && root.Find("Surface").Active, "Hide On Upload disables only the marked object");
        check(!output.Nodes.SelectMany(n => n.Components).Any(ScriptCatalog.IsBuildScript), "Hide and clamp components removed");
        var frames = root.Find("Surface").Deformation.Frames;
        check(frames[0].Weight == 100 && frames[0].DeltaVertices[1] == Vector3.UnitY * .5f &&
            frames[1].Weight == 10 && frames[1].DeltaVertices[0] == Vector3.UnitX, "Clamp only the selected shape");
        var smile = root.Snapshots.Values.Where(s => s.TypeName == "AnimationClip")
            .SelectMany(s => s.Fields.Rows("curves")).Single(c => c.Children.TextOf("path") == "Surface" &&
                c.Children.TextOf("property") == "blendShape.Smile");
        var keys = smile["keys"].GetValue<ReadOnlyMemory<byte>>().Span;
        check(BitConverter.ToSingle(keys[4..]) == 50 && BitConverter.ToSingle(keys[20..]) == 100,
            "Blend Shape Clamper rescales and caps FX keys");
    }

    static void VerifyFaceTune(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        // https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Hash128.Compute.html
        check(UnityEngine.Hash128.Compute("The quick brown fox jumps over the lazy dog").ToString()
            == "c79306aa46e8122b1b340724747e361d", "FaceTune parameter name hash");
        foreach (bool legacy in new[] { false, true })
        {
            var scene = TexTransTests.Avatar(4, 4);
            var root = scene.Roots.Single();
            var face = root.Find("Surface");
            face.SetDeformation([new(root.Id, Matrix4x4.Identity)],
                [new(0, 0, 1), new(1, 0, 1), new(2, 0, 1)],
                [new("Smile", 100, [Vector3.Zero, Vector3.UnitY, Vector3.Zero])], root.Id);
            root.AddMonoBehaviour(BuiltinComponents.Avatars, 542108242,
                ("lipSync", Text("3")), ("VisemeSkinnedMesh", Mapping(("$snapshot", Text(face.Id)))));
            var expression = root.CreateChild("Smile");
            var key = Mapping(("time", Text("0")), ("value", Text("75")));
            var animations = Sequence(Mapping(("name", Text("Smile")),
                ("curve", Mapping(("m_Curve", Sequence(key))))));
            if (legacy)
            {
#pragma warning disable CS0618
                expression.AddMonoBehaviour(Script<FT.LegacyExpressionComponent>());
                expression.AddMonoBehaviour(Script<FT.LegacyExpressionDataComponent>(),
                    ("BlendShapeAnimations", animations));
#pragma warning restore CS0618
            }
            else
            {
                var menu = Mapping(("MenuName", Text("Happy")), ("Icon", Mapping(("Mode", Text("20")))));
                expression.AddMonoBehaviour(Script<FT.ExpressionComponent>(),
                    ("DirectMenuEnabled", Text("1")), ("DirectMenuSettings", Mapping(("Menu", menu))),
                    ("FacialBlendShapes", Mapping(("BlendShapeAnimations", animations))));
            }
            var output = run(scene, true, []);
            NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(FT.ExpressionComponent));
            var assets = output.Roots.Single().Snapshots.Values;
            var shapes = assets.Where(s => s.TypeName == "AnimationClip").SelectMany(s => s.Fields.Rows("curves"))
                .Where(c => c.Children.TextOf("property") == "blendShape.Smile" && c.Children.TextOf("path") == "Surface");
            check(!output.Nodes.SelectMany(n => n.Components).Any(ScriptCatalog.IsBuildScript), "FaceTune purge");
            if (legacy)
            {
                check(!shapes.Any(), "FaceTune legacy expressions must not generate FX curves");
                continue;
            }
            check(shapes.Any(c => BitConverter.ToSingle(c["keys"].GetValue<ReadOnlyMemory<byte>>().Span[4..]) == 75),
                "FaceTune FX shape weight");
            var control = assets.Where(s => s.TypeName == "VRCExpressionsMenu").SelectMany(s => s.Fields.Rows("controls"))
                .Single(c => c.Children.TextOf("name") == "Happy");
            var icon = output.Textures[control.Children.TextOf("icon")];
            int filled = 0;
            for (int i = 3; i < icon.Rgba32.Length; i += 4)
                if (icon.Rgba32[i] > 127) filled++;
            // Moving vertex 1 upwards fills this point on the left of the mirrored view.
            int sample = (97 * 128 + 32) * 4;
            check(icon.Width == 128 && icon.Height == 128 && filled is > 5000 and < 11000 &&
                icon.Rgba32[sample] == 128 && icon.Rgba32[sample+1] == 0 && icon.Rgba32[sample+3] == 255,
                $"FaceTune expression menu thumbnail ({icon.Width}x{icon.Height}, opaque area {filled})");
        }
    }

    internal static void VerifyAfk(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var scene = TexTransTests.Avatar(32, 16);
        var root = scene.Roots.Single();
        root.AddMonoBehaviour(Script<StealingStopAFK>(),
            ("ReinaSEditTargetTextures", Sequence(Reference(2800000, TexTransTests.Target))));
        var output = run(scene, true, []);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(StealingStopAFK));
        for (int i = 0; i < 2; i++)
        {
            if (i != 0) output = run(output, true, []);
            var assets = output.Roots.Single().Snapshots.Values;
            var layer = assets.Where(x => x.TypeName == "AnimatorController").SelectMany(x => x.Fields.Rows("layers"))
                .Single(l => l.Children.TextOf("name").Contains("StealingStop")).Children;
            check(layer.TextOf("rootMachineName") == layer.TextOf("name") + "-state-machine",
                "PASU retains the distinct root machine name across builds");
            var states = layer.Rows("states");
            var conditions = states.SelectMany(s => s.Children.Rows("transitions"))
                .SelectMany(t => t.Children.Rows("conditions")).Select(c => c.Children.TextOf("parameter"));
            check(conditions.SequenceEqual(["AFK", "AFK", "Stealer-AFK-Exit-Wait"]), "PASU AFK transition conditions");
            var slots = assets.Where(x => x.TypeName == "AnimationClip").SelectMany(x => x.Fields.Rows("materialCurves"));
            var ids = slots.Select(c => c.Children.Rows("frames")[0].Children.TextOf("material")).Distinct().ToArray();
            var images = ids.Select(id => output.Textures[output.Materials[id].Textures.Single().Id]).OrderBy(t => t.Width).ToArray();
            check(images.Length == 2 && images[0].Width == 8 && images[0].Height == 4 &&
                images[0].Rgba32[..4].SequenceEqual(new byte[] { 128, 0, 0, 255 }) && images[1].Width == 32,
                "PASU keeps full-size idle and downsampled AFK textures through material curves");
        }
    }

    static void VerifyFaceEmo(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var scene = new SceneDocument();
        var root = scene.CreateGameObject("Avatar");
        root.AddMonoBehaviour(Script<BlinkDisabler>());
        root.AddMonoBehaviour(Script<TrackingControlDisabler>());
        root.AddMonoBehaviour(BuiltinComponents.Avatars, 542108242,
            ("enableEyeLook", Text("1")), ("customEyeLookSettings", Mapping(("eyelidType", Text("1")))),
            ("customizeAnimationLayers", Text("1")), ("baseAnimationLayers", Sequence(Mapping(
                ("type", Text("5")), ("isDefault", Text("0")),
                ("animatorController", Mapping(("$snapshot", Text("AvatarController.FX"))))))));
        root.AddSnapshot(new("AvatarBehaviour.Track", "VRCAnimatorTrackingControl",
            [I("trackingEyes", 1), I("trackingMouth", 2), I("trackingHead", 2)]));
        root.AddSnapshot(new("AvatarController.FX", "AnimatorController", [
            S("name", "FX"), Vec("layers", "Layer", [Row("Layer", S("name", "Tracking"), N("weight", 1),
                Vec("machines", "Machine", [Row("Machine", I("parent", -1), I("default", 0), S("path", "Tracking"))]),
                Vec("states", "State", [Row("State", S("name", "Idle"), I("machine", 0),
                    Vec("behaviours", "PPtr<StateMachineBehaviour>", [Link("data", "StateMachineBehaviour", "AvatarBehaviour.Track")]))]))])]));
        var result = run(scene, true, []).Roots.Single();
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(BlinkDisabler));
        var behaviour = result.Snapshots.Values.Single(s => s.TypeName == "VRCAnimatorTrackingControl");
        check(result.Components.Single().Properties["customEyeLookSettings"]["eyelidType"].Scalar == "0" &&
            behaviour.Fields.IntOf("trackingEyes") == 0 && behaviour.Fields.IntOf("trackingMouth") == 0 &&
            behaviour.Fields.IntOf("trackingHead") == 2, "FaceEmo disables only blink and eye/mouth tracking");
    }
}
