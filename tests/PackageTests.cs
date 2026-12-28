// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Numerics;
using MofuRun;
using nadena.dev.ndmf.vrchat;
using net.rs64.PAngelsStealersUtility;
using Suzuryg.FaceEmo.NDMF;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;

internal static class PackageTests
{
    internal static string Script<T>() => AvatarBuilder.BuildScripts.Single(s => s.Name == typeof(T).FullName).Guid;

    internal static void Verify(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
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

        VerifyAfk(run, check);
        VerifyFaceEmo(run, check);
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
            var states = assets.Where(x => x.TypeName == "AnimatorController").SelectMany(x => x.Fields.Rows("layers"))
                .Single(l => l.Children.TextOf("name").Contains("StealingStop")).Children.Rows("states");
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
