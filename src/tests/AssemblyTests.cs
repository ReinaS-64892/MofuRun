// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using MofuRun;
using N = Narazaka.VRChat;
using Nekobako = net.nekobako;

internal static class AssemblyTests
{
    internal static void Verify(Action<bool, string> check)
    {
        var cli = typeof(CommandLine).Assembly;
        var core = typeof(AvatarBuilder).Assembly;
        var api = typeof(UnityEditor.Editor).Assembly;
        var editor = typeof(nadena.dev.ndmf.localization.LanguagePrefs).Assembly;
        var ndmf = typeof(nadena.dev.ndmf.BuildContext).Assembly;
        var ma = typeof(nadena.dev.modular_avatar.core.ModularAvatarMoveTo).Assembly;
        var aao = typeof(Anatawa12.AvatarOptimizer.TraceAndOptimize).Assembly;
        var sets = typeof(Anatawa12.AvatarOptimizer.PrefabSafeSet.PrefabSafeSet<>).Assembly;
        var tse = typeof(net.puk06.TexStackEditor.TSELayerStack).Assembly;
        var fbx = typeof(GokouKotori.FBXUVTextureTransfer.FBXUVTextureTransferLayer).Assembly;
        var tttRuntime = typeof(net.rs64.TexTransTool.ITexTransToolTag).Assembly;
        var ttt = typeof(net.rs64.TexTransTool.NDMF.NDMFPlugin).Assembly;
        var vqtPlugin = typeof(KRT.VRCQuestTools.Ndmf.VRCQuestToolsNdmfPlugin).Assembly;
        var vqtSupport = typeof(KRT.VRCQuestTools.VRCQuestTools).Assembly;
        var vqt = typeof(KRT.VRCQuestTools.Components.PlatformTargetSettings).Assembly;
        check(vqt == typeof(KRT.VRCQuestTools.Models.VRChat.AvatarConverter).Assembly &&
            vqt == typeof(KRT.VRCQuestTools.Models.VRChat.VRChatAvatar).Assembly &&
            vqt == typeof(KRT.VRCQuestTools.Models.Unity.MaterialWrapperBuilder).Assembly,
            "Use the pinned VQT converter, avatar and material classification sources");
        var pasu = typeof(net.rs64.PAngelsStealersUtility.MirroringTransform).Assembly;
        var faceEmo = typeof(Suzuryg.FaceEmo.NDMF.BlinkDisabler).Assembly;
        var faceTune = typeof(Aoyon.FaceTune.ExpressionComponent).Assembly;
        var lnu = typeof(lilToonNDMFUtility.lilToonMaterialOptimizer).Assembly;
        var lilToon = typeof(lilToon.lilMaterialUtils).Assembly;
        var materialEditor = typeof(Aoyon.MaterialEditor.MaterialEditorComponent).Assembly;
        var overall = typeof(com.aoyon.OverallNDMFMeshSimplifier.OverallNdmfMeshSimplifier).Assembly;
        var meshia = typeof(Meshia.MeshSimplification.Ndmf.MeshiaMeshSimplifier).Assembly;
        var light = typeof(io.github.azukimochi.LightLimitChangerSettings).Assembly;
        var mmd = typeof(enitimeago.NonDestructiveMMD.BlendShapeMappings).Assembly;
        var shadow = typeof(net.puk06.ShadowSyncer.MaterialShadowSync).Assembly;
        var sync = typeof(net.puk06.PropertySyncer.MaterialPropertySync).Assembly;
        var prefabulous = typeof(Prefabulous.Universal.Common.Runtime.PrefabulousEditAllMeshBounds).Assembly;
        var prefabulousVRChat = typeof(Prefabulous.VRC.Runtime.PrefabulousBlankExpressions).Assembly;
        Assembly[] ndmfOnly = [
            sync, prefabulous,
            typeof(jp.lilxyzw.ndmfmeshsimplifier.runtime.NDMFMeshSimplifier).Assembly,
            typeof(Numeira.ShaderFallbackSettings).Assembly,
            typeof(net.puk06.TextureReplacer.PukoTextureReplacer).Assembly,
            typeof(LuiStudio.Utilities.BlendShapeClamper.BlendShapeClamper).Assembly,
            typeof(Meatwo310.HideOnUpload.HideOnUpload).Assembly,
            typeof(jp.lilxyzw.anythingreplacer.runtime.AnythingReplacer).Assembly,
            typeof(jp.lilxyzw.outlinesmoother.runtime.OutlineSmoother).Assembly,
            typeof(Nekobako.BlendShapeModifier.Runtime.BlendShapeModifier).Assembly,
            typeof(Nekobako.BoneWeightModifier.Runtime.BoneWeightModifier).Assembly,
            typeof(Nekobako.BlinkSuppressor.Runtime.BlinkSuppressor).Assembly,
            typeof(Nekobako.GestureWeightSmoothing.Runtime.GestureWeightSmoothing).Assembly,
            typeof(N.SetActiveOnBuild.SetActiveOnBuild).Assembly,
            typeof(N.AddPBCollider.AddPBCollider).Assembly,
            typeof(N.ExcludeChildBones.ExcludeChildBones).Assembly,
            typeof(N.AddMaterialSlots.AddMaterialSlots).Assembly,
            typeof(N.ChangeRenderQueue.ChangeRenderQueue).Assembly,
            typeof(N.FloorAdjuster.FloorAdjuster).Assembly
        ];
        var textureSupport = typeof(net.rs64.TexTransCoreEngineForUnity.Conversions).Assembly;
        var wgpuSupport = typeof(WgpuRuntime).Assembly;
        var ttce = typeof(net.rs64.TexTransCore.ITTRenderTexture).Assembly;
        var scene = typeof(Unilacrum.SceneDocument).Assembly;

        Assembly[] assemblies = [cli, core, api, editor, ndmf, ma, aao, sets, tttRuntime, ttt, tse, fbx, textureSupport, wgpuSupport, ttce, scene, pasu, faceEmo, faceTune, lnu, lilToon, meshia, overall, materialEditor, light, mmd, shadow, prefabulousVRChat, vqt, vqtPlugin, vqtSupport, ..ndmfOnly];
        check(assemblies.Distinct().Count() == assemblies.Length,
            "Build, compatibility and tool assemblies must be separate");
        check(api == typeof(UnityEngine.GameObject).Assembly &&
            api == typeof(VRC.SDK3.Avatars.Components.VRCAvatarDescriptor).Assembly,
            "Unity and SDK types share one compatibility layer");
        check(core == typeof(SceneBinding).Assembly && core == typeof(TexTransToolPsdImporter).Assembly,
            "Core owns scene binding and the public importer");
        check(editor == typeof(nadena.dev.ndmf.preview.NDMFPreviewSceneManager).Assembly &&
            editor == typeof(nadena.dev.modular_avatar.core.editor.MAEditorBase).Assembly &&
            editor == typeof(Anatawa12.AvatarOptimizer.BugReportHelper.Context).Assembly,
            "The headless editor services are outside the upstream assemblies");
        const string prefabEditor = "com.anatawa12.avatar-optimizer.internal.prefab-safe-set.editor";
        check(sets.GetName().Name == prefabEditor,
            "AAO resolves its prefab editor by assembly name without an AssemblyResolve handler");
        check(typeof(nadena.dev.ndmf.BuildContext).GetMethod("GetComponents") == null,
            "BuildContext must not shadow Avatar Optimizer's GetComponents extension");
        check(BuildPackages.Tools.ToHashSet().SetEquals([ndmf, ma, aao, tttRuntime, ttt, tse, fbx, pasu, faceEmo, faceTune, lnu, meshia, overall, materialEditor, light, mmd, shadow, prefabulousVRChat, vqt, vqtPlugin, ..ndmfOnly]), "Bundled tool discovery");
        var friends = api.GetCustomAttributes<InternalsVisibleToAttribute>().Select(a => a.AssemblyName);
        check(!BuildPackages.Tools.Append(sets).Any(tool => friends.Contains(tool.GetName().Name)),
            "Upstream code must compile against the public compatibility API");
        check(typeof(net.rs64.TexTransTool.MultiLayerImage.TTTImportedPngEditor).BaseType == typeof(UnityEditor.Editor),
            "Runtime inspectors use the UnityEditor compatibility API directly");

        // Check the actual compiled dependencies, including references reached
        // through transitive project references or accidentally linked sources.
        void Dependencies(Assembly owner, params Assembly[] expected)
        {
            var names = owner.GetReferencedAssemblies().Select(a => a.Name)
                .Where(n => n == "MofuRun" || n == prefabEditor || n.StartsWith("MofuRun.", StringComparison.Ordinal))
                .ToHashSet();
            check(names.SetEquals(expected.Select(a => a.GetName().Name)),
                $"Unexpected dependencies of {owner.GetName().Name} ({string.Join(", ", names)})");
        }
        Dependencies(cli, core);
        Dependencies(core, [api, editor, lilToon, scene, ndmf, ma, aao, sets, tttRuntime, ttt, tse, fbx, ttce, wgpuSupport, pasu, faceEmo, faceTune, lnu, meshia, overall, materialEditor, light, mmd, shadow, prefabulousVRChat, vqt, vqtPlugin, ..ndmfOnly]);
        foreach (var tool in ndmfOnly) Dependencies(tool, api, ndmf);
        Dependencies(materialEditor, api, editor, ndmf, ma);
        Dependencies(overall, api, ndmf, meshia);
        Dependencies(meshia, api, ndmf, ma);
        Dependencies(light, api, ndmf, ma);
        Dependencies(mmd, api, editor, ndmf);
        Dependencies(shadow, sync);
        Dependencies(prefabulousVRChat, api, ndmf, ma, prefabulous);
        Dependencies(vqt, api, editor, ndmf, ma);
        Dependencies(vqtSupport, api, ndmf, vqt);
        Dependencies(vqtPlugin, api, editor, ndmf, vqt, vqtSupport);
        Dependencies(lnu, api, ndmf, lilToon);
        Dependencies(lilToon, api, editor);
        Dependencies(faceTune, api, editor, ndmf, ma);
        Dependencies(pasu, api, ndmf);
        Dependencies(faceEmo, api, ndmf);
        Dependencies(api, scene);
        Dependencies(editor, api);
        Dependencies(ndmf, api, editor);
        Dependencies(ma, api, editor, ndmf);
        Dependencies(sets, api);
        Dependencies(aao, api, editor, ndmf, sets);
        Dependencies(textureSupport, api, ttce);
        Dependencies(tttRuntime, api, ttce, textureSupport);
        Dependencies(wgpuSupport, api, ttce, ndmf, tttRuntime, textureSupport);
        Dependencies(tse, api, ndmf);
        Dependencies(fbx, api, editor, ndmf, tttRuntime, tse);
        Dependencies(ttt, api, ndmf, ma, aao, ttce, tttRuntime, textureSupport, wgpuSupport);
        Dependencies(ttce);
        Dependencies(scene);
    }
}
