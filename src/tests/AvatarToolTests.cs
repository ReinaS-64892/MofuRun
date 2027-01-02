// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Numerics;
using enitimeago.NonDestructiveMMD;
using jp.lilxyzw.ndmfmeshsimplifier.runtime;
using MofuRun;
using nadena.dev.ndmf.platform;
using nadena.dev.ndmf.vrchat;
using net.puk06.PropertySyncer;
using net.puk06.ShadowSyncer;
using Prefabulous.Universal.Common.Runtime;
using Prefabulous.VRC.Runtime;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static PackageTests;
using static Unilacrum.ComponentValue;

internal static class AvatarToolTests
{
    static void Lighting(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var scene = LilToonUtilityTests.Avatar();
        var root = scene.Roots.Single();
        root.CreateChild("Controls").AddMonoBehaviour(Script<io.github.azukimochi.LightLimitChangerSettings>(),
            ("Parameters", Mapping(("IsSeparateLightControl", Text("1")), ("AddResetButton", Text("1")))));
        var result = run(scene, true, []);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(io.github.azukimochi.LightLimitChangerSettings));
        var assets = result.Roots.Single().Snapshots;
        var parameters = assets[assets["AvatarDescriptor"].Fields.TextOf("expressionParameters")].Fields.Rows("parameters")
            .Select(p => p.Children.TextOf("name").Split('$')[0]).ToHashSet();
        check(parameters.IsSupersetOf(["LightLimitEnable", "LightLimitMin", "LightLimitMax", "LightLimitReset"]),
            "Light Limit Changer generates separate controls and reset " + string.Join(",",parameters));
        check(assets.Values.Where(a => a.TypeName == "VRCExpressionsMenu").SelectMany(a => a.Fields.Rows("controls"))
            .Any(c => result.Textures.ContainsKey(c.Children.TextOf("icon"))), "Light Limit Changer menu icon");
        check(assets.Values.Where(a => a.TypeName == "AnimationClip").SelectMany(a => a.Fields.Rows("curves"))
            .Any(c => c.Children.TextOf("path") == "Surface" && c.Children.TextOf("property") == "material._LightMaxLimit"),
            "Light Limit Changer animates the lilToon renderer");
    }

    static ComponentValue Snapshot(string id) => Mapping(("$snapshot", Text(id)));

    static SceneNode Face()
    {
        var root = TexTransTests.Avatar(2, 2).Roots.Single();
        var face = root.Find("Surface");
        face.SetDeformation([new(root.Id, Matrix4x4.Identity)],
            [new(0, 0, 1), new(1, 0, 1), new(2, 0, 1)],
            [new("Smile", 100, [Vector3.Zero, Vector3.UnitY, Vector3.Zero]),
             new("EyeClosedLeft", 100, [Vector3.UnitX, Vector3.Zero, Vector3.Zero]),
             new("EyeClosedRight", 100, [Vector3.Zero, Vector3.Zero, Vector3.UnitZ])], root.Id);
        return root;
    }

    internal static void Verify(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        Materials(run, check);
        Lighting(run, check);
        Prefabs(run, check);
        Meshes(run, check);
        SimplifyOctahedron(run, check, typeof(Meshia.MeshSimplification.Ndmf.MeshiaMeshSimplifier));
        SimplifyOctahedron(run, check, typeof(Meshia.MeshSimplification.Ndmf.MeshiaCascadingAvatarMeshSimplifier));
        SimplifyOctahedron(run, check, typeof(com.aoyon.OverallNDMFMeshSimplifier.OverallNdmfMeshSimplifier));
        Mmd(run, check);
        Controllers(run, check);
    }

    static void Materials(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var edited = LilToonUtilityTests.Avatar();
        var avatarRoot = edited.Roots.Single();
        var target = Reference(2100000, avatarRoot.Find("Surface").MaterialId);
        avatarRoot.AddMonoBehaviour(Script<Aoyon.MaterialEditor.MaterialEditorComponent>(), ("DataVersion", Text("1")),
            ("TargetSettings", Mapping(("SingleMaterial", Mapping(("TargetMaterial", target))))),
            ("OverrideSettings", Mapping(("PropertyOverrides", Sequence(Mapping(
                ("PropertyName", Text("_LightMaxLimit")), ("PropertyType", Text("3")), ("FloatValue", Text("0.625"))))))));
        var built = run(edited, true, []).Roots.Single();
        var data = built.Snapshots["AvatarMaterial." + built.Find("Surface").MaterialId].Fields;
        check(data.Rows("m_Floats").Single(p => p.Children.TextOf("first") == "_LightMaxLimit").Children.FloatOf("second") == .625f,
            "AO Material Editor changes the selected material");

        static void ChangeShader(SceneDocument scene, ComponentValue replacement)
        {
            var root = scene.Roots.Single();
            var source = Reference(2100000, root.Find("Surface").MaterialId);
            root.AddMonoBehaviour(Script<Aoyon.MaterialEditor.MaterialEditorComponent>(), ("DataVersion", Text("1")),
                ("TargetSettings", Mapping(("SingleMaterial", Mapping(("TargetMaterial", source))))),
                ("OverrideSettings", Mapping(("OverrideShader", Text("1")), ("TargetShader", replacement))));
        }

        foreach (var captured in new[] { true, false })
        {
            var switched = captured ? LilToonUtilityTests.Avatar() : TexTransTests.Avatar(16, 16);
            var rootWithOverride = switched.Roots.Single();
            const string guid = "5797a58cd5e242c598f2ac70b78af932";
            const string shader = "ShaderProperties." + guid;
            rootWithOverride.AddSnapshot(new(shader, "Shader", [S("name", "Test/Replacement"), S("guid", guid)]));
            ChangeShader(switched, Reference(4800000, guid, 3));
            var output = run(switched, true, []);
            var switchedRoot = output.Roots.Single();
            var id = switchedRoot.Find("Surface").MaterialId;
            var material = switchedRoot.Snapshots["AvatarMaterial." + id].Fields;
            if (!captured)
                check(output.Materials[id].Textures.Any(t => t.Property == "_MainTex" && t.Id == TexTransTests.Target),
                    "Keep the Standard material's main texture when switching shaders");
            check(material.TextOf("shader") == shader && switchedRoot.Snapshots[shader].Fields.TextOf("guid") == guid &&
                material.IntOf("queue") == (captured ? 2451 : -1),
                "AO Material Editor persists a shader-only override and preserves the custom render queue");
        }

        const string extra = "0000000000000000f000000000000000";
        foreach (var (fileId, name) in new[] { (46, "Standard"), (10701, "Mobile/VertexLit"), (211, "Particles/Standard Unlit") })
        {
            var scene = LilToonUtilityTests.Avatar();
            ChangeShader(scene, Reference(fileId, extra, 0));
            var output = run(scene, true, []);
            // Force another material write after reloading the built-in reference.
            var owner = output.Roots.Single();
            owner.AddMonoBehaviour(Script<Aoyon.MaterialEditor.MaterialEditorComponent>(), ("DataVersion", Text("1")),
                ("TargetSettings", Mapping(("SingleMaterial", Mapping(("TargetMaterial", Reference(2100000, owner.Find("Surface").MaterialId)))))),
                ("OverrideSettings", Mapping(("OverrideRenderQueue", Text("1")), ("RenderQueueValue", Text("2505")))));
            var rebuilt = run(output, true, []).Roots.Single();
            var material = rebuilt.Snapshots["AvatarMaterial." + rebuilt.Find("Surface").MaterialId].Fields;
            var shader = rebuilt.Snapshots[material.TextOf("shader")].Fields;
            check(shader.TextOf("guid") == extra && shader.IntOf("fileID") == fileId && shader.TextOf("name") == name &&
                material.IntOf("queue") == 2505, "AO Material Editor keeps built-in shader " + name + " across rebuilds");
        }

        foreach (var shadow in new[] { false, true })
        {
            var scene = LilToonUtilityTests.Avatar(referenceShadow: true);
            var root = scene.Roots.Single();
            var source = Reference(2100000, LilToonUtilityTests.ReferenceMat);
            var targets = Sequence(Reference(2100000, root.Find("Surface").MaterialId));
            if (shadow)
                root.AddMonoBehaviour(Script<MaterialShadowSync>(), ("SourceMaterial", source), ("TargetMaterials", targets));
            else
                root.AddMonoBehaviour(Script<MaterialPropertySync>(), ("SourceMaterial", source), ("TargetMaterials", targets),
                    ("TargetProperties", Sequence(Text("_LightMaxLimit"))));
            var result = run(scene, true, []);
            NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false,
                shadow ? typeof(MaterialShadowSync) : typeof(MaterialPropertySync));
            var avatar = result.Roots.Single();
            var floats = avatar.Snapshots["AvatarMaterial." + avatar.Find("Surface").MaterialId].Fields.Rows("m_Floats");
            float Value(string name) => floats.Single(p => p.Children.TextOf("first") == name).Children.FloatOf("second");
            check(Value("_LightMaxLimit") == (shadow ? 1 : .75f) && Value("_UseShadow") == (shadow ? 1 : 0),
                "Material sync copies only the requested properties");
        }
    }

    static void Prefabs(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var root = Face();
        var face = root.Find("Surface");
        face.Name = "Body";
        root.AddMonoBehaviour(Script<PrefabulousEditAllMeshAnchorOverride>(), ("anchorOverride", root.TransformReference));
        root.AddMonoBehaviour(Script<PrefabulousEditAllMeshBounds>());
        root.AddMonoBehaviour(Script<PrefabulousConvertBlendshapeConventions>(), ("keyValueMapping", Text("Smile=Happy")));
        root.AddMonoBehaviour(Script<PrefabulousGenerateBlendshapesFTE>(),
            ("EyeClosedInverse_Smile_EyeLeft", Text("Smile")), ("EyeClosedInverse_Smile_EyeRight", Text("Smile")));
        root.AddMonoBehaviour(Script<PrefabulousAssignUVTile>(), ("mode", Text("1")), ("entireMeshes", Sequence(Snapshot(face.Id))),
            ("u", Text("2")), ("v", Text("3")));
        var output = run(root.Scene, true, []);
        NdmfExecutionTests.VerifyPasses(check, GenericPlatform.Instance, false, typeof(PrefabulousAssignUVTile));
        root = output.Roots.Single();
        face = root.Find("Body");
        check(face.Deformation.Renderer.LocalBounds.Extents == Vector3.One &&
            face.Snapshots["Renderer.settings"].Fields.TextOf("m_ProbeAnchor") == root.Id, "Prefabulous bounds and probe anchor");
        var shapes = face.Deformation.Frames.ToDictionary(f => f.Name);
        check(shapes["Happy"].DeltaVertices[1] == Vector3.UnitY &&
            shapes["HaiXT_EyeClosedInverse_SmileLeft"].DeltaVertices[0] == -Vector3.UnitX &&
            shapes["HaiXT_EyeClosedInverse_SmileRight"].DeltaVertices[2] == -Vector3.UnitZ, "Prefabulous expression generation");
        check(output.Meshes[face.MeshId].GetUVs(1).SequenceEqual(Enumerable.Repeat(new Vector2(2.5f, 3.5f), 3)),
            "Prefabulous writes a UV tile to the selected renderer");

        root = Face();
        root.AddMonoBehaviour(BuiltinComponents.Avatars, 542108242);
        root.AddMonoBehaviour(Script<PrefabulousChangeAvatarScale>(), ("customSourceSize", Text("1")),
            ("sourceSizeInMeters", Text("2")), ("desiredSizeInMeters", Text("1")));
        var scaled = run(root.Scene, true, []);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(PrefabulousChangeAvatarScale));
        check(scaled.Roots.Single().LocalScale == Vector3.One * .5f, "Prefabulous scales the avatar in Resolving");
    }

    static void SimplifyOctahedron(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check, Type tool)
    {
        var scene = TexTransTests.Avatar(2, 2);
        var root = scene.Roots.Single();
        var face = root.Find("Surface");
        Vector3[] points = [Vector3.UnitX, Vector3.UnitY, -Vector3.UnitX, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        scene.AddMesh("oct", points, [4,0,1, 4,1,2, 4,2,3, 4,3,0, 5,1,0, 5,2,1, 5,3,2, 5,0,3],
            points, null, null, points.Select(p => new Vector2(p.X, p.Y)));
        face.MeshId = "oct";
        face.SetDeformation([new(root.Id, Matrix4x4.Identity)],
            Enumerable.Range(0, 6).Select(i => new SceneInfluence(i, 0, 1)),
            [new("笑顔", 100, Enumerable.Repeat(Vector3.UnitY, 6).ToArray())], root.Id);
        bool overall = tool == typeof(com.aoyon.OverallNDMFMeshSimplifier.OverallNdmfMeshSimplifier);
        if (overall)
            root.AddMonoBehaviour(Script<com.aoyon.OverallNDMFMeshSimplifier.OverallNdmfMeshSimplifier>(),
                ("Targets", Sequence(Mapping(("Renderer", Snapshot(face.Id)), ("State", Text("0")),
                    ("AbsoulteTriangleCount", Text("4")), ("TotalTriangleCount", Text("8"))))));
        else if (tool == typeof(Meshia.MeshSimplification.Ndmf.MeshiaCascadingAvatarMeshSimplifier))
            root.AddMonoBehaviour(Script<Meshia.MeshSimplification.Ndmf.MeshiaCascadingAvatarMeshSimplifier>(),
                ("Entries", Sequence(Mapping(("RendererObjectReference", Mapping(("targetObject", face.GameObjectReference))),
                    ("Enabled", Text("1")), ("TargetTriangleCount", Text("4"))))));
        else
            face.AddMonoBehaviour(Script<Meshia.MeshSimplification.Ndmf.MeshiaMeshSimplifier>(),
                ("target", Mapping(("Kind", Text("5")), ("Value", Text("4")))));
        var output = run(scene, true, []);
        NdmfExecutionTests.VerifyPasses(check, overall ? VRChatPlatform.Instance : GenericPlatform.Instance, false, tool);
        var result = output.Roots.Single().Find("Surface");
        var mesh = output.Meshes[result.MeshId];
        check(mesh.Triangles.Count == 12 && mesh.Vertices.Count == 4 && mesh.UV0.Count == 4 &&
            result.Deformation.Influences.Count == 4 && result.Deformation.Frames.Single(f => f.Name == "笑顔")
                .DeltaVertices.SequenceEqual(Enumerable.Repeat(Vector3.UnitY, 4)),
            $"{tool.Name} octahedron {mesh.Triangles.Count} indices, {mesh.Vertices.Count} vertices");
    }

    static void Meshes(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        foreach (bool simplify in new[] { false, true })
        {
            var scene = TexTransTests.Avatar(2, 2);
            var root = scene.Roots.Single();
            var face = root.Find("Surface");
            scene.AddMesh("pair", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.UnitZ + Vector3.UnitX, Vector3.One],
                [0, 1, 2, 3, 4, 5], Enumerable.Repeat(Vector3.UnitZ, 6), null, null, new[] { Vector2.Zero, Vector2.UnitX, Vector2.UnitY, Vector2.Zero, Vector2.UnitX, Vector2.UnitY });
            face.MeshId = "pair";
            if (simplify)
                face.AddMonoBehaviour(Script<NDMFMeshSimplifier>(), ("quality", Text("0.5")));
            else
            {
                face.SetDeformation([new(root.Id, Matrix4x4.Identity)],
                    Enumerable.Range(0, 6).Select(i => new SceneInfluence(i, 0, 1)),
                    [new("Cut", 100, [Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ])], root.Id);
                root.AddMonoBehaviour(Script<PrefabulousDeletePolygons>(), ("blendShapes", Sequence(Text("Cut"))));
            }
            var output = run(scene, true, []);
            var result = output.Roots.Single().Find("Surface");
            var mesh = output.Meshes[result.MeshId];
            check(mesh.Triangles.Count == 3 && mesh.Vertices.Count == 3 && mesh.UV0.Count == 3 &&
                (simplify || result.Deformation.Influences.Count == 3), "Mesh reduction and vertex streams, simplify=" + simplify);
        }
    }

    static void Controllers(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var root = Face();
        root.AddSnapshot(PlaybackTests.Clip("Surface"));
        root.AddSnapshot(new("AvatarController.1", "AnimatorController", [
            S("name", "Expressions"), Vec("layers", "Layer", new[] { "Keep", "Drop" }.Select(name =>
                Row("Layer", S("name", name), N("weight", 1),
                    Vec("machines", "Machine", [Row("Machine", I("parent", -1), I("default", 0), S("path", name))]),
                    Vec("states", "State", [Row("State", S("name", name), I("machine", 0), B("writeDefault", false),
                        Vec("motions", "Motion", [Row("Motion", I("type", -1), Link("clip", "AnimationClip", "AvatarClip.0"))]))]))))]));
        root.AddMonoBehaviour(BuiltinComponents.Avatars, 542108242, ("customizeAnimationLayers", Text("1")),
            ("baseAnimationLayers", Sequence(Mapping(("type", Text("5")), ("isDefault", Text("0")),
                ("animatorController", Snapshot("AvatarController.1"))))));
        root.AddMonoBehaviour(Script<WriteDefaultsComponent>(), ("forceAvatarWriteDefaults", Text("1")));
        root.AddMonoBehaviour(Script<RemoveAnimatorLayersComponent>(), ("layersToRemove", Sequence(Text("Drop"))));
        var output = run(root.Scene, true, ["--project-components"]);
        var assets = output.Roots.Single().Snapshots;
        var fx = assets["AvatarDescriptor"].Fields.Rows("baseAnimationLayers").Single(l => l.Children.IntOf("type") == 5);
        var layers = assets[fx.Children.TextOf("animatorController")].Fields.Rows("layers");
        check(layers.All(l => l.Children.TextOf("name") != "Drop") &&
            layers.Single(l => l.Children.TextOf("name") == "Keep").Children.Rows("states").Single().Children.FlagOf("writeDefault"),
            "Make It MMD removes the selected FX layer and enables Write Defaults");
    }

    static void Mmd(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var root = Face();
        root.AddMonoBehaviour(BuiltinComponents.Avatars, 542108242, ("lipSync", Text("3")),
            ("VisemeSkinnedMesh", Snapshot(root.Find("Surface").Id)));
        root.AddMonoBehaviour(Script<RenameFaceForMmdComponent>());
        root.AddMonoBehaviour(Script<BlendShapeMappings>(), ("dataVersion", Text("1")),
            ("_blendShapeMappings", Sequence(Mapping(("mmdKey", Text("笑い")), ("avatarKeys", Sequence(Text("Smile"))),
                ("avatarKeyScaleOverrides", Sequence(Text("0.5")))))));
        var scene = run(root.Scene, true, []);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(BlendShapeMappings));
        var body = scene.Roots.Single().Find("Body");
        check(body.Deformation.Frames.Single(f => f.Name == "笑い").DeltaVertices[1] == Vector3.UnitY * .5f,
            "Make It MMD renames the viseme renderer and copies the scaled morph");
    }
}
