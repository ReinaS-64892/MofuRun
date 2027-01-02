// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Numerics;
using jp.lilxyzw.anythingreplacer.runtime;
using jp.lilxyzw.outlinesmoother.runtime;
using MofuRun;
using nadena.dev.ndmf.platform;
using nadena.dev.ndmf.vrchat;
using net.puk06.TexStackEditor;
using net.puk06.TextureReplacer;
using Numeira;
using Prefabulous.Universal.Common.Runtime;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static PackageTests;
using static Unilacrum.ComponentValue;

internal static class MaterialToolTests
{
    const string Destination = "ff2b70dce4444e46a96889970dcf9f57";
    static ComponentValue From => Reference(2800000, TexTransTests.Target, 3);
    static ComponentValue To => Reference(2800000, Destination, 3);

    internal static void VerifyTexStack(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        foreach (bool trace in new[] { false, true })
        {
            var scene = TexTransTests.Avatar(64, 64);
            if (trace)
            {
                var modifier = scene.Roots.Single().CreateChild("Inactive TTT");
                modifier.AddMonoBehaviour(Script<net.rs64.TexTransTool.TextureBlender>());
                modifier.Active = false;
            }
            var stack = scene.Roots.Single().CreateChild("Stack");
            stack.AddMonoBehaviour(Script<TSELayerStack>(), ("TargetTexture", From));
            var folder = stack.CreateChild("Folder");
            folder.AddMonoBehaviour(Script<TSELayerFolder>(),
                ("LayerNodeConfiguration", Mapping(("Opacity", Text("0.5")))));
            stack.CreateChild("Base").AddMonoBehaviour(Script<TSETextureLayer>(), ("LayerTexture", From));
            var pixels = Enumerable.Repeat(new byte[] { 0, 255, 0, 255 }, 64 * 64).SelectMany(p => p).ToArray();
            scene.AddTexture(Destination, "Green", 64, 64, pixels);
            folder.CreateChild("Green").AddMonoBehaviour(Script<TSETextureLayer>(), ("LayerTexture", To));
            var output = run(scene, true, trace ? ["--trace-and-optimize"] : []);
            NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, trace, typeof(TSELayerStack));
            var texture = TexTransTests.Surface(run(output, true, []));
            // Half green over sRGB red (128) in linear light, with RGBA8 rounding.
            check(texture.Width == 64 && texture.Height == 64 &&
                texture.Rgba32.ToArray().Chunk(4).All(p => p is [>= 91 and <= 94, >= 187 and <= 188, 0, 255]) &&
                !output.Nodes.SelectMany(n => n.Components).Any(ScriptCatalog.IsBuildScript),
                $"TexStackEditor bakes nested layers and removes the stack (trace={trace})");
        }

        foreach (int width in new[] { 32, 95 })
        {
            var scene = TexTransTests.Avatar(width, 17);
            var stack = scene.Roots.Single().CreateChild("Unaligned");
            stack.AddMonoBehaviour(Script<TSELayerStack>(), ("TargetTexture", From));
            stack.CreateChild("Layer").AddMonoBehaviour(Script<TSETextureLayer>(), ("LayerTexture", From));
            var result = TexTransTests.Surface(run(scene, true, []));
            check(result.Width == width && result.Height == 17 &&
                result.Rgba32.ToArray().Chunk(4).All(p => p is [>= 125 and <= 129, 0, 0, 255]),
                $"TexStackEditor reads back {width}x17 without resizing");
        }
    }

    internal static void Verify(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        foreach (var tool in new[] { typeof(PukoTextureReplacer), typeof(PrefabulousReplaceTextures), typeof(AnythingReplacer) })
        foreach (bool trace in new[] { false, true })
        {
            var scene = TexTransTests.Avatar(2, 2);
            var root = scene.Roots.Single();
            scene.AddTexture(Destination, "New", 1, 1, [0, 220, 35, 255]);
            if (tool == typeof(PukoTextureReplacer))
                root.AddMonoBehaviour(Script<PukoTextureReplacer>(), ("ReplacementDefinitions",
                    Sequence(Mapping(("SourceTexture", From), ("DestinationTexture", To)))));
            else if (tool == typeof(PrefabulousReplaceTextures))
                root.AddMonoBehaviour(Script<PrefabulousReplaceTextures>(), ("replacements",
                    Sequence(Mapping(("source", From), ("target", To)))));
            else
                root.AddMonoBehaviour(Script<AnythingReplacer>(),
                    ("references", Sequence(Mapping(("from", From), ("to", To)))));
            var output = run(scene, true, trace ? ["--trace-and-optimize"] : []);
            NdmfExecutionTests.VerifyPasses(check, tool == typeof(PukoTextureReplacer)
                ? VRChatPlatform.Instance : GenericPlatform.Instance, false, tool);
            var texture = TexTransTests.Surface(run(output, true, []));
            check(texture.Rgba32.SequenceEqual(new byte[] { 0, 220, 35, 255 }) &&
                !output.Nodes.SelectMany(n => n.Components).Any(ScriptCatalog.IsBuildScript),
                $"{tool.Name} replaces the material texture and consumes the tool (trace={trace})");
        }

        var outline = TexTransTests.Avatar(2, 2);
        var quad = new UnityEngine.Mesh
        {
            vertices = [Vector3.Zero, Vector3.UnitX, new(1, 1, 0), Vector3.UnitY],
            subMeshCount = 1
        };
        quad.SetIndices(new[] { 0, 1, 2, 3 }, 0, 4, UnityEngine.MeshTopology.Quads, 0);
        quad.RecalculateNormals();
        check(quad.normals.Length == 4 && quad.normals.All(n => n == UnityEngine.Vector3.forward),
            "Recalculated quad normals include the entire primitive");
        var node = outline.Roots.Single().Find("Surface");
        outline.AddMesh("seam", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.Zero, Vector3.UnitY, Vector3.UnitZ],
            [0, 1, 2, 3, 4, 5], Enumerable.Repeat(Vector3.UnitZ, 6),
            Enumerable.Repeat(new Vector4(1, 0, 0, 1), 6), null, Enumerable.Repeat(Vector2.Zero, 6));
        node.MeshId = "seam";
        node.AddMonoBehaviour(Script<OutlineSmoother>(), ("settings", Sequence(Mapping(("widthMask", From)))));
        var result = run(outline, true, []);
        NdmfExecutionTests.VerifyPasses(check, GenericPlatform.Instance, false, typeof(OutlineSmoother));
        var colors = result.Meshes[result.Roots.Single().Find("Surface").MeshId].Colors;
        float average = .5f + .5f / MathF.Sqrt(2);
        check(colors.Count == 6 && Vector4.Distance(colors[0], new(average, .5f, average, 128f / 255)) < .005f &&
            colors[0] == colors[3] && Vector4.Distance(colors[1], new(.5f, .5f, 1, 128f / 255)) < .005f,
            "Outline Smoother stores shared normals across split vertices and width from a texture mask");

        var fallback = LilToonUtilityTests.Avatar();
        fallback.Roots.Single().AddMonoBehaviour(Script<ShaderFallbackSettings>(),
            ("Inherit", Text("1")), ("ShaderType", Text("4")), ("RenderType", Text("1")), ("CullType", Text("1")));
        var withTag = run(fallback, true, []);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(ShaderFallbackSettings));
        var loaded = run(withTag, true, []).Roots.Single();
        var material = loaded.Snapshots["AvatarMaterial." + loaded.Find("Surface").MaterialIds.Single()];
        check(material.Fields.Rows("stringTagMap").Any(p => p.Children.TextOf("first") == "VRCFallback" &&
            p.Children.TextOf("second") == "ToonCutoutDoubleSided"), "Shader Fallback Overwriter keeps VRCFallback on a clone");
    }
}
