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
    const string ReferenceMat = "107460061d354f1f9cc0be65af86b0ed";

    static SceneDocument Avatar()
    {
        var scene = TexTransTests.Avatar(16, 16);
        var root = scene.Roots.Single();
        F Prop(string name, int type) => Row("SerializedProperty", S("m_Name", name), I("m_Type", type));
        root.AddSnapshot(new(Shader, "Shader", [
            S("name", "lilToon"), F.Group("m_PropInfo", "SerializedProperties", [
                Vec("m_Props", "SerializedProperty", [
                    Prop("_MainTex", 4), Prop("_UseShadow", 2), Prop("_ShadowColorTex", 4),
                    Prop("_Color", 0), Prop("_LightMaxLimit", 3), Prop("_UseEmission", 2)])])]));
        scene.AddTexture("mask", "mask", 1, 1, [255, 255, 255, 255]);
        void AddMaterial(string id, float limit)
        {
            scene.AddExternalMaterial(id, id, 2100000);
            root.AddSnapshot(new("AvatarMaterial." + id, "Material", [
                Link("shader", "Shader", Shader), S("name", "Surface"), I("queue", 2451),
                Vec("textureSlots", "TextureSlot", [
                    Row("TextureSlot", S("property", "_ShadowColorTex"), Link("texture", "Texture2D", "mask")),
                    Row("TextureSlot", S("property", "_MainTex"), Link("texture", "Texture2D", TexTransTests.Target),
                        F.Group("m_Offset", "Vector2", [N("x", .125f), N("y", 0)]))]),
                Vec("m_Floats", "pair", [
                    Row("pair", S("first", "_UseEmission"), N("second", 1)),
                    Row("pair", S("first", "_UseShadow"), N("second", 0)),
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
    }
}
