// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Numerics;
using MofuRun;
using nadena.dev.ndmf.vrchat;
using Narazaka.VRChat.AddMaterialSlots;
using Narazaka.VRChat.AddPBCollider;
using Narazaka.VRChat.ChangeRenderQueue;
using Narazaka.VRChat.ExcludeChildBones;
using Narazaka.VRChat.FloorAdjuster;
using Narazaka.VRChat.SetActiveOnBuild;
using Unilacrum;
using static MofuRun.PlaybackFields;
using static PackageTests;
using static Unilacrum.ComponentValue;

internal static class NarazakaTests
{
    internal static void Verify(Func<SceneDocument, bool, string[], SceneDocument> run, Action<bool, string> check)
    {
        var scene = LilToonUtilityTests.Avatar();
        var root = scene.Roots.Single();
        var surface = root.Find("Surface");
        root.AddMonoBehaviour(Script<AddMaterialSlots>(), ("RendererPath", Text("Surface")),
            ("MaterialCount", Text("1")), ("Material", Reference(2100000, LilToonUtilityTests.ReferenceMat)));
        surface.AddMonoBehaviour(Script<ChangeRenderQueue>(), ("RenderQueue", Text("2501")), ("MaterialIndex", Text("1")));
        surface.AddMonoBehaviour(Script<ChangeRenderQueue>(), ("RenderQueue", Text("2452")));
        var reused = root.CreateChild("Reused");
        reused.MeshId = surface.MeshId;
        reused.MaterialId = surface.MaterialId;
        reused.AddMonoBehaviour(Script<ChangeRenderQueue>(), ("RenderQueue", Text("2720")));
        var queued = run(scene, true, []);
        NdmfExecutionTests.VerifyPasses(check, VRChatPlatform.Instance, false, typeof(AddMaterialSlots), typeof(ChangeRenderQueue));
        for (int i = 0; i < 2; i++)
        {
            if (i != 0) queued = run(queued, true, []);
            var avatar = queued.Roots.Single();
            var materials = avatar.Find("Surface").Snapshots["Renderer.materials"].Fields.Rows("m_Materials")
                .Select(s => s.GetValue<string>()).ToArray();
            var other = avatar.Find("Reused").MaterialId;
            check(other != materials[0] && avatar.Snapshots["AvatarMaterial." + other].Fields.IntOf("queue") == 2720 &&
                queued.Materials[other].External?.Guid == surface.MaterialId && queued.Materials[materials[0]].External?.Guid == surface.MaterialId,
                "A single material can yield several independent queue variants");
            check(materials.Length == 2 && queued.Materials[materials[1]].External?.Guid == LilToonUtilityTests.ReferenceMat &&
                materials.Select(id => avatar.Snapshots["AvatarMaterial." + id].Fields.IntOf("queue")).SequenceEqual([2452, 2501]),
                "Add Material Slots and Change Render Queue preserve explicit slot priority and extra slots");
        }

        var embedded = LilToonUtilityTests.Avatar(embedded: true);
        embedded.Roots.Single().Find("Surface").AddMonoBehaviour(Script<ChangeRenderQueue>(), ("RenderQueue", Text("2101")));
        var edited = run(run(embedded, true, []), true, []);
        var editedId = edited.Roots.Single().Find("Surface").MaterialId;
        var bound = edited.Materials[editedId];
        check(bound.External == null && edited.Roots.Single().Snapshots["AvatarMaterial." + editedId].Fields.IntOf("queue") == 2101 &&
            bound.Textures.Single(t => t.Property == "_MainTex").MaterialUVTransform.M31 == .125f &&
            bound.Textures.Single(t => t.Property == "_ShadowColorTex").Id == "mask",
            "A material copied from an embedded shader retains its shader slots and UV transform");

        var switches = TexTransTests.Avatar(4, 4);
        root = switches.Roots.Single();
        var later = root.CreateChild("Later");
        later.MeshId = root.Find("Surface").MeshId;
        later.MaterialId = root.Find("Surface").MaterialId;
        var renderer = root.Find("Surface").Data;
        renderer.MeshFilterFileId = switches.AllocateId();
        renderer.MeshRendererFileId = switches.AllocateId();
        ComponentValue Disable(ComponentValue target) => Mapping(("target", target), ("active", Text("0")));
        root.AddMonoBehaviour(Script<SetActiveOnBuild>(), ("states", Sequence(Disable(later.GameObjectReference))));
        later.AddMonoBehaviour(Script<SetActiveOnBuild>(), ("phase", Text("1")),
            ("states", Sequence(Disable(Reference(renderer.MeshRendererFileId)))));
        var switched = run(switches, true, []).Roots.Single();
        check(switched.Find("Later")?.Active == false && switched.Find("Surface")?.RendererEnabled == false,
            "Set Active on Build records the optimizing targets before resolving deactivates their parent");

        var dynamics = new SceneDocument();
        root = dynamics.CreateGameObject("Avatar");
        var hair = root.CreateChild("Hair");
        hair.CreateChild("Tip").LocalPosition = Vector3.UnitY;
        const string physics = "2a2c05204084d904aa4945ccff20d8e5";
        var collider = root.CreateChild("Guard").AddMonoBehaviour(physics, -1631200402, ("radius", Text(".2")));
        hair.AddMonoBehaviour(physics, 1661641543, ("colliders", Sequence()));
        root.AddMonoBehaviour(Script<AddPBCollider>(), ("subPath", Text("Hair")),
            ("pbIndex", Text("0")), ("colliders", Sequence(collider.Reference)));
        var projected = run(dynamics, true, ["--project-components"]);
        var snapshots = projected.Nodes.SelectMany(n => n.Snapshots.Values).ToArray();
        check(snapshots.Single(x => x.TypeName == "VRCPhysBone").Fields.Rows("colliders").Single().GetValue<string>() ==
            snapshots.Single(x => x.TypeName == "VRCPhysBoneCollider").Key, "Add PB Collider survives player projection");

        var bones = new SceneDocument();
        root = bones.CreateGameObject("Avatar");
        var bone = root.CreateChild("Bone");
        bone.LocalPosition = Vector3.UnitX;
        var kept = bone.CreateChild("Kept");
        kept.AddBoxCollider(Vector3.One);
        var moved = bone.CreateChild("Moved");
        moved.LocalPosition = Vector3.UnitZ;
        moved.AddBoxCollider(Vector3.One);
        root.CreateChild("Bone_ExcludeChildBones").AddBoxCollider(Vector3.One);
        bone.AddMonoBehaviour(Script<ExcludeChildBones>(), ("KeepTransforms", Sequence(kept.TransformReference)));
        var separated = run(run(bones, true, []), true, ["--project-components"]);
        var parent = separated.Roots.Single().Find("Bone_ExcludeChildBones (1)");
        var constraints = parent.Snapshots.Values.Where(s => s.TypeName.EndsWith("Constraint")).ToArray();
        check(parent.Find("Moved")?.LocalPosition == Vector3.UnitZ && separated.Roots.Single().Find("Bone/Kept") != null &&
            constraints.Length == 2 && constraints.All(s => s.Fields.Rows("m_Sources").Single().Children.TextOf("sourceTransform") == bone.Id) &&
            constraints.Single(s => s.TypeName == "ParentConstraint").Fields.Rows("m_TranslationOffsets").Count == 1,
            "Exclude Child Bones preserves children and creates constrained siblings without name collisions");
        PlaybackTests.Bundle(separated);

        var floor = new SceneDocument();
        root = floor.CreateGameObject("Avatar");
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442", 542108242, ("ViewPosition", Mapping(("y", Text("1.5")))));
        var armature = root.CreateChild("Armature");
        var hips = armature.CreateChild("Hips");
        hips.AddBoxCollider(Vector3.One);
        hips.LocalPosition = new(0, 1, .5f);
        armature.AddMonoBehaviour(Script<FloorAdjuster>(), ("Height", Text(".25")), ("Hips", hips.TransformReference));
        var adjusted = run(floor, true, ["--project-components"]).Roots.Single();
        var view = adjusted.Snapshots["AvatarDescriptor"]["ViewPosition"].Children;
        check(adjusted.Find("Armature").LocalScale == new Vector3(1.25f) &&
            adjusted.Find("Armature/Hips").LocalScale == new Vector3(.8f) && view.FloatOf("y") == 1.75f && view.FloatOf("z") == .125f,
            "Floor Adjuster updates the view and compensates for the armature scale");

        static float HumanScale(SceneNode avatar) =>
            avatar.Snapshots["Animator.avatar"]["m_Avatar"]["m_Human"]["data"]["m_Scale"].GetValue<float>();
        foreach (bool compiled in new[] { true, false })
        {
            var humanoid = HumanoidTests.Model();
            float before = HumanScale(humanoid);
            if (!compiled) humanoid.RemoveSnapshot(humanoid.Snapshots["Animator.avatar"]);
            var level = humanoid.CreateChild("Level");
            level.LocalPosition = new(0, -.125f, 0);
            level.AddMonoBehaviour(Script<SkeletalFloorAdjuster>());
            var shifted = run(humanoid.Scene, true, ["--project-components"]);
            var saved = run(shifted, true, []).Roots.Single();
            check(HumanScale(saved) == before + .125f && saved.Find("Pelvis").LocalPosition == Vector3.UnitY,
                "Skeletal Floor Adjuster persists its compiled scale without shifting the skeleton");
        }
    }
}
