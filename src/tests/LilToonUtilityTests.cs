// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Numerics;
using lilToonNDMFUtility;
using MofuRun;
using nadena.dev.ndmf.vrchat;
using net.rs64.PAngelsStealersUtility;
using Unilacrum;
using F = Unilacrum.SnapshotField;
using static MofuRun.PlaybackFields;
using static Unilacrum.ComponentValue;
using static PackageTests;

internal static class LilToonUtilityTests
{
    const string Shader = "ShaderProperties.f28aa2016af745e09def6b97bf9df0f1";
    const string Original = "ecca81ab93714f26aba5de38ce8f1fdb";
    internal const string ReferenceMat = "107460061d354f1f9cc0be65af86b0ed";

    internal static SceneDocument Avatar(bool gradation = false, bool missingShadow = false, bool embedded = false, bool referenceShadow = false)
    {
        var scene = TexTransTests.Avatar(16, 16);
        var root = scene.Roots.Single();
        F Prop(string name, int type) => Row("SerializedProperty", S("m_Name", name), I("m_Type", type));
        F Color(string name, float r, float g, float b, float a) => Row("pair", S("first", name),
            F.Group("second", "ColorRGBA", [N("r", r), N("g", g), N("b", b), N("a", a)]));
        root.AddSnapshot(new(Shader, "Shader", [
            S("name", "lilToon"), F.Group("m_PropInfo", "SerializedProperties", [
                Vec("m_Props", "SerializedProperty", [
                    Prop("_MainTex", 4), Prop("_UseShadow", 2), Prop("_ShadowColorTex", 4),
                    Prop("_MainTexHSVG", 1), Prop("_MainGradationStrength", 3),
                    Prop("_MainGradationTex", 4), Prop("_MainColorAdjustMask", 4),
                    Prop("_UseBumpMap", 2), Prop("_BumpMap", 4), Prop("_UseBump2ndMap", 2), Prop("_Bump2ndMap", 4),
                    Prop("_Main2ndTex", 4), Prop("_UseMain2ndTex", 2), Prop("_Color2nd", 0),
                    Prop("_EmissionBlendMask", 4), Prop("_EmissionBlend", 3),
                    Prop("_AlphaMask", 4), Prop("_AlphaMaskMode", 2), Prop("_AlphaMaskScale", 2), Prop("_AlphaMaskValue", 2),
                    Prop("_Color", 0), Prop("_LightMaxLimit", 3), Prop("_UseEmission", 2)])])]));
        scene.AddTexture("mask", "mask", 1, 1, [255, 255, 255, 255]);
        scene.AddTexture("layer", "layer", 1, 1, [255, 255, 255, 255]);
        scene.AddTexture("alpha", "alpha", 1, 1, [255, 255, 255, 255]);
        scene.AddTexture("blend", "blend", 1, 1, [255, 255, 255, 255]);
        if (gradation)
        {
            scene.AddTexture("gradient", "gradient", 1, 1, [0, 0, 255, 255]);
            scene.AddTexture("adjust", "adjust", 16, 1, [..new byte[32], ..Enumerable.Repeat((byte)255, 32)]);
        }
        void AddMaterial(string id, float limit)
        {
            if (embedded) scene.AddHdrMaterial(id, Vector3.One);
            else scene.AddExternalMaterial(id, id, 2100000);
            root.AddSnapshot(new("AvatarMaterial." + id, "Material", [
                Link("shader", "Shader", Shader), S("name", "Surface"), I("queue", 2451),
                Vec("textureSlots", "TextureSlot", [
                    Row("TextureSlot", S("property", "_MainGradationTex"), Link("texture", "Texture2D", gradation ? "gradient" : "")),
                    Row("TextureSlot", S("property", "_MainColorAdjustMask"), Link("texture", "Texture2D", gradation ? "adjust" : "")),
                    missingShadow
                        ? Row("TextureSlot", S("property", "_ShadowColorTex"), Link("texture", "Texture2D", ""),
                            F.Group("externalTexture", "ResourceReference", [S("guid", "4fc9782cae844cf58285edfd4c2b9834"),
                                I("fileID", 2800000), I("type", 3)]))
                        : Row("TextureSlot", S("property", "_ShadowColorTex"), Link("texture", "Texture2D", "mask")),
                    Row("TextureSlot", S("property", "_Main2ndTex"), Link("texture", "Texture2D", "layer")),
                    Row("TextureSlot", S("property", "_AlphaMask"), Link("texture", "Texture2D", "alpha")),
                    Row("TextureSlot", S("property", "_EmissionBlendMask"), Link("texture", "Texture2D", "blend")),
                    Row("TextureSlot", S("property", "_MainTex"), Link("texture", "Texture2D", TexTransTests.Target),
                        F.Group("m_Offset", "Vector2", [N("x", .125f), N("y", 0)]))]),
                Vec("m_Colors", "pair", [Color("_Color", 1, 1, 1, 1), Color("_MainTexHSVG", 1f/3, 1, 1, 1),
                    Color("_Color2nd", .5f, 1, 0, .5f)]),
                Vec("m_Floats", "pair", [
                    Row("pair", S("first", "_MainGradationStrength"), N("second", gradation ? 1 : 0)),
                    Row("pair", S("first", "_UseMain2ndTex"), N("second", 1)),
                    Row("pair", S("first", "_AlphaMaskMode"), N("second", 1)),
                    Row("pair", S("first", "_AlphaMaskScale"), N("second", .75f)),
                    Row("pair", S("first", "_AlphaMaskValue"), N("second", -.25f)),
                    Row("pair", S("first", "_EmissionBlend"), N("second", .25f)),
                    Row("pair", S("first", "_UseEmission"), N("second", 1)),
                    Row("pair", S("first", "_UseShadow"), N("second", referenceShadow && id == ReferenceMat ? 1 : 0)),
                    Row("pair", S("first", "_LightMaxLimit"), N("second", limit))])]));
        }
        AddMaterial(Original, 1);
        AddMaterial(ReferenceMat, .75f);
        root.Find("Surface").MaterialId = Original;
        return scene;
    }

    static float Float(ObjectSnapshot data, string name) =>
        data.Fields.Rows("m_Floats").Single(p => p.Children.TextOf("first") == name).Children.FloatOf("second");
    static F Slot(ObjectSnapshot data, string name) =>
        data.Fields.Rows("textureSlots").Single(p => p.Children.TextOf("property") == name);

    internal static void Verify(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        check(lilToon.lilConstants.currentVersionName == "2.4.1", "Bundled lilToon package metadata");
        var missing = Avatar(missingShadow: true);
        var unoptimized = run(missing, true, []);
        check(Slot(unoptimized.Roots.Single().Snapshots["AvatarMaterial." + Original], "_ShadowColorTex")
            .Children.Find("externalTexture") != null, "Keep unresolved slots until the tool explicitly clears them");
        unoptimized.Roots.Single().AddMonoBehaviour(Script<lilToonMaterialOptimizer>());
        var optimized = run(unoptimized, true, []).Roots.Single();
        check(Slot(optimized.Snapshots["AvatarMaterial." + optimized.Find("Surface").MaterialId], "_ShadowColorTex")
            .Children.Find("externalTexture") == null, "Do not restore a missing texture removed by LNU");
        foreach (bool active in new[] { true, false })
        {
            var scene = Avatar();
            var root = scene.Roots.Single();
            var unify = root.AddMonoBehaviour(Script<lilToonMaterialPropertyUnificator>(),
                ("UnificationReferenceMaterial", Reference(2100000, ReferenceMat)),
                ("UnificationTargetProperties", Sequence(Text("_LightMaxLimit"))));
            var optimize = root.AddMonoBehaviour(Script<lilToonMaterialOptimizer>());
            if (!active)
            {
                unify.SetField("m_Enabled", Text("0"));
                optimize.SetField("m_Enabled", Text("0"));
            }
            var output = run(scene, true, []);
            NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(lilToonMaterialOptimizer));
            for (int i = 0; i < 2; i++)
            {
                if (i != 0) output = run(output, true, []);
                var avatar = output.Roots.Single();
                var id = avatar.Find("Surface").MaterialId;
                var data = avatar.Snapshots["AvatarMaterial." + id];
                check(output.Materials[id].External?.Guid == Original && data.Fields.TextOf("shader") == Shader &&
                    data.Fields.IntOf("queue") == 2451 && Slot(data, "_MainTex").Children.Rows("m_Offset").FloatOf("x") == .125f,
                    "LNU retains the original shader, texture transform and render queue");
                check(Float(data, "_LightMaxLimit") == (active ? .75f : 1) &&
                    Slot(data, "_ShadowColorTex").Children.TextOf("texture") == (active ? "" : "mask"),
                    $"LNU unification and unused texture removal (enabled={active})");
                check(!output.Nodes.SelectMany(n => n.Components).Any(ScriptCatalog.IsBuildScript), "LNU purge");
            }
        }

        var normal = Avatar();
        normal.Roots.Single().AddMonoBehaviour(Script<lilToonMaterialNormalizer>());
        var normalized = run(normal, true, []);
        var result = normalized.Roots.Single();
        var baked = result.Snapshots["AvatarMaterial." + result.Find("Surface").MaterialId];
        byte[] Pixel(string slot) => normalized.Textures[Slot(baked, slot).Children.TextOf("texture")].Rgba32[..4].ToArray();
        check(Pixel("_MainTex") is [0, 128, 0, 255] && Pixel("_Main2ndTex") is [128, 255, 0, 128],
            "LNU bakes hue rotation and second layer tint into output textures");
        check(Pixel("_AlphaMask") is [188, 188, 188, 128] && Pixel("_EmissionBlendMask") is [137, 137, 137, 64] &&
            Float(baked, "_AlphaMaskScale") == 1 && Float(baked, "_AlphaMaskValue") == 0 && Float(baked, "_EmissionBlend") == 1,
            "LNU normalizes alpha and emission masks in linear space");

        var all = Avatar(gradation: true);
        all.Roots.Single().AddMonoBehaviour(Script<lilToonMaterialNormalizer>(), ("NormalizeTargetDetectionMode", Text("1")));
        var defaults = run(all, true, []);
        var allRoot = defaults.Roots.Single();
        var complete = allRoot.Snapshots["AvatarMaterial." + allRoot.Find("Surface").MaterialId];
        var pixels = defaults.Textures[Slot(complete, "_MainTex").Children.TextOf("texture")].Rgba32;
        check(pixels[..4] is [128, 0, 0, 255] && pixels[60..64] is [0, 0, 255, 255] &&
            Float(complete, "_MainGradationStrength") == 0 && Slot(complete, "_MainColorAdjustMask").Children.TextOf("texture") == "",
            "LNU applies the gradation map only inside the color mask");
        var normalMap = Slot(complete, "_BumpMap").Children.TextOf("texture");
        check(normalMap == Slot(complete, "_Bump2ndMap").Children.TextOf("texture") &&
            defaults.Textures.TryGetValue(normalMap, out var map) && map.Width == 64 && map.Rgba32[2] == 255,
            "LNU fills both missing bump slots with the supplied normal map");

        var afk = Avatar();
        afk.Roots.Single().AddMonoBehaviour(Script<StealingStopAFK>(),
            ("ReinaSEditTargetTextures", Sequence(Reference(2800000, TexTransTests.Target))),
            ("InSuspendingEmissionTargetMaterials", Sequence(Reference(2100000, Original))));
        var built = run(afk, true, []);
        var snapshots = built.Roots.Single().Snapshots;
        var swaps = snapshots.Values.Where(s => s.TypeName == "AnimationClip")
            .SelectMany(s => s.Fields.Rows("materialCurves")).SelectMany(s => s.Children.Rows("frames"))
            .Select(f => f.Children.TextOf("material")).Distinct().ToArray();
        var stop = snapshots["AvatarMaterial." + swaps.Single(id => id != Original)];
        check(stop.Fields.TextOf("shader") == Shader && Float(stop, "_UseEmission") == 0 &&
            Float(snapshots["AvatarMaterial." + Original], "_UseEmission") == 1 &&
            built.Textures[Slot(stop, "_MainTex").Children.TextOf("texture")].Width == 4 &&
            Slot(stop, "_ShadowColorTex").Children.TextOf("texture") == "mask",
            "PASU retains the shader and auxiliary slots on an animated AFK clone");

        // The pinned PASU pass looks up every slot once one material matches.
        // Preserve empty slots and their animation indices, and surface the upstream error.
        afk.Roots.Single().Find("Surface").AddSnapshot(new("Renderer.materials", "MeshRenderer", [
            Vec("m_Materials", "PPtr<Material>", [Link("data", "Material", Original), Link("data", "Material", "")])]));
        var stderr = Console.Error;
        using var log = new System.IO.StringWriter();
        try
        {
            Console.SetError(log);
            run(afk, false, []);
        }
        finally { Console.SetError(stderr); }
        check(log.ToString().Contains("ArgumentNullException") && log.ToString().Contains("WriteMaterialStealingStopping"),
            "PASU reports an empty slot alongside the AFK material");
    }
}
