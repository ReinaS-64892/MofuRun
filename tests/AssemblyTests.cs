// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using System.Reflection;
using MofuRun;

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
        var ttt = typeof(net.rs64.TexTransTool.ITexTransToolTag).Assembly;
        var ttce = typeof(net.rs64.TexTransCore.ITTRenderTexture).Assembly;
        var scene = typeof(Unilacrum.SceneDocument).Assembly;

        check(new[] { cli, core, api, editor, ndmf, ma, aao, sets, ttt, ttce, scene }.Distinct().Count() == 11,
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
        check(BuildPackages.Tools.ToHashSet().SetEquals([ndmf, ma, aao, ttt]), "Bundled tool discovery");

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
        Dependencies(core, api, editor, scene, ndmf, ma, aao, sets, ttt, ttce);
        Dependencies(api, scene);
        Dependencies(editor, api);
        Dependencies(ndmf, api, editor);
        Dependencies(ma, api, editor, ndmf);
        Dependencies(sets, api);
        Dependencies(aao, api, editor, ndmf, sets);
        Dependencies(ttt, api, ndmf, ma, aao, ttce);
        Dependencies(ttce);
        Dependencies(scene);
    }
}
