// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[assembly: InternalsVisibleTo("MofuRun.Unity.Upload.Editor")]

namespace MofuRun.Unity.Editor
{
    internal static class BuildAndTest
    {
        const string Menu = "MofuRun/Build And Test";
        const string ProjectMenu = "Assets/" + Menu;
        const string HierarchyMenu = "GameObject/" + Menu;
        static bool running;
        static (Scene scene, GameObject avatar, bool automatic) pendingSceneBuild;

        internal static bool Running
        {
            get => running;
            set
            {
                running = value;
                if (!running && pendingSceneBuild.avatar) SchedulePendingSceneBuild();
            }
        }

        static GameObject lastAvatar;

        [InitializeOnLoadMethod]
        static void Initialize()
        {
            EditorSceneManager.sceneSaved += OnSceneSaved;
            Selection.selectionChanged += RememberSelection;
            EditorApplication.delayCall += RememberSelection;
        }

        static GameObject FindAvatar(GameObject selected)
        {
            if (!selected || !selected.scene.IsValid()) return null;
            for (var current = selected.transform; current; current = current.parent)
                if (current.GetComponent("VRCAvatarDescriptor")) return current.gameObject;

            // Without the SDK, retain the existing active Humanoid root check.
            return selected.activeInHierarchy && selected.TryGetComponent<Animator>(out var animator) &&
                animator.isHuman ? selected : null;
        }

        static void RememberSelection()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var root = FindAvatar(Selection.activeGameObject);
            if (root && !EditorSceneManager.IsPreviewScene(root.scene)) lastAvatar = root;
        }

        internal static GameObject TestBuildCandidate()
        {
            var root = FindAvatar(Selection.activeGameObject);
            if (!root) root = FindAvatar(lastAvatar);
            return root && !EditorSceneManager.IsPreviewScene(root.scene) ? root : null;
        }

        internal static GameObject SelectedAvatar(Scene scene)
        {
            var root = TestBuildCandidate();
            if (!root || root.scene != scene) return null;
            lastAvatar = root;
            return root;
        }

        static bool CanBuildScene(Scene scene) =>
            !EditorApplication.isPlayingOrWillChangePlaymode &&
            scene.IsValid() && !EditorSceneManager.IsPreviewScene(scene);

        static void OnSceneSaved(Scene scene)
        {
            if (!MofuRunSettings.BuildOnSave || !CanBuildScene(scene)) return;
            var avatar = SelectedAvatar(scene);
            if (avatar) QueueSceneBuild(avatar, automatic: true);
        }

        internal static void QueueSceneBuild(GameObject avatar, bool automatic)
        {
            // Scene saves and manual builds share one slot. Selection changes leave it alone.
            pendingSceneBuild = (avatar.scene, avatar, automatic);
            if (!Running) SchedulePendingSceneBuild();
        }

        static void SchedulePendingSceneBuild()
        {
            // Import the temporary prefab only after Unity finishes saving the scene.
            EditorApplication.delayCall -= StartPendingSceneBuild;
            EditorApplication.delayCall += StartPendingSceneBuild;
        }

        static void StartPendingSceneBuild()
        {
            if (Running) return;
            var (scene, avatar, automatic) = pendingSceneBuild;
            pendingSceneBuild = default;
            if (automatic && !MofuRunSettings.BuildOnSave) return;
            if (avatar && avatar.scene == scene && CanBuildScene(scene) && FindAvatar(avatar) == avatar)
                Build(avatar, fromScene: true);
        }

        [MenuItem(ProjectMenu, true)]
        static bool ValidateProject() =>
            !Running && Selection.objects.Length == 1 && Selection.activeObject is GameObject &&
            AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);

        [MenuItem(ProjectMenu)]
        static void BuildProject()
        {
            if (ValidateProject()) Build((GameObject)Selection.activeObject, false);
        }

        static GameObject HierarchyAvatar()
        {
            if (Selection.objects.Length != 1) return null;
            var avatar = FindAvatar(Selection.activeGameObject);
            return avatar && CanBuildScene(avatar.scene) ? avatar : null;
        }

        [MenuItem(HierarchyMenu, true)]
        static bool ValidateHierarchy() => HierarchyAvatar();

        [MenuItem(HierarchyMenu, false, 10)]
        static void BuildHierarchy()
        {
            var avatar = HierarchyAvatar();
            if (avatar) QueueSceneBuild(avatar, automatic: false);
        }

        // Save without connecting the scene object. Remove the imported asset before
        // yielding to the Editor so that a reload cannot leave it in the project.
        internal static void Snapshot(GameObject avatar, string destination)
        {
            var asset = AssetDatabase.GenerateUniqueAssetPath($"Assets/MofuRun-{Guid.NewGuid():N}.prefab");
            try
            {
                PrefabUtility.SaveAsPrefabAsset(avatar, asset, out bool saved);
                if (!saved) throw new IOException($"Could not save temporary prefab for {avatar.name}.");
                File.Copy(Path.Combine(Application.dataPath, Path.GetFileName(asset)), destination);
            }
            finally
            {
                if (!AssetDatabase.DeleteAsset(asset))
                    BuildProgress.AddDiagnostics($"MofuRun could not remove temporary prefab at {asset}.");
            }
        }

        static async void Build(GameObject avatar, bool fromScene)
        {
            if (!avatar) return;
            Running = true;
            string snapshot = null;
            try
            {
                BuildProgress.Begin("Local Test", avatar.name);
                BuildProgress.Report("Prefab を準備中", .01f);
                var project = Directory.GetParent(Application.dataPath).FullName;
                if (fromScene)
                {
                    snapshot = Path.Combine(project, "Temp", $"MofuRun-{Guid.NewGuid():N}.prefab");
                    Snapshot(avatar, snapshot);
                }
                var prefab = snapshot ?? Path.Combine(project, AssetDatabase.GetAssetPath(avatar));
                var avatars = OutputDirectory();
                var file = fromScene ? MofuRunSettings.SceneSaveFile() :
                    ProjectFile(Path.GetFileNameWithoutExtension(prefab));
                var output = Path.Combine(avatars, file);
                var stage = Path.Combine(avatars, ".mofurun-" + Guid.NewGuid().ToString("N"));
                var bundle = Path.Combine(stage, "avatar.vrca");
                var request = new ServiceClient.Request
                {
                    project = project, input = prefab, output = bundle, mode = "local-test",
                    allowUnsupportedComponents = MofuRunSettings.AllowUnsupportedComponents
                };
                Directory.CreateDirectory(stage);
                try
                {
                    await ServiceClient.Run(request, .03f, .98f);
                    BuildProgress.StartSection("出力", "出力ファイルを配置中", .99f);
                    Publish(bundle, output);
                }
                finally { Directory.Delete(stage, true); }
                BuildProgress.Finish($"Local Test 完了　{output}", Progress.Status.Succeeded);
            }
            catch (OperationCanceledException error)
            {
                BuildProgress.Finish(error.Message, Progress.Status.Canceled);
            }
            catch (Exception error)
            {
                BuildProgress.Finish($"Local Test 失敗　{error.Message}", Progress.Status.Failed);
            }
            finally
            {
                Running = false;
                try { if (File.Exists(snapshot)) File.Delete(snapshot); }
                catch (Exception e) { BuildProgress.AddDiagnostics($"一時 Prefab を削除できませんでした。{e.Message}"); }
            }
        }

        static string ProjectFile(string label)
        {
            foreach (var invalid in Path.GetInvalidFileNameChars()) label = label.Replace(invalid, '_');
            return label.Replace('\\', '_') + ".vrca";
        }

        internal static string ConfiguredDirectory()
        {
            var path = MofuRunSettings.AvatarPath;
            return string.IsNullOrWhiteSpace(path) ? DefaultDirectory() : path;
        }

        internal static string OutputDirectory()
        {
            var path = ConfiguredDirectory();
            if (!Path.IsPathFullyQualified(path))
                throw new ArgumentException("VRChat Avatars の絶対パスを指定してください。");
            return path;
        }

        internal static string DefaultDirectory()
        {
            var custom = Environment.GetEnvironmentVariable("MOFURUN_AVATARS");
            if (!string.IsNullOrWhiteSpace(custom)) return custom;

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var wine = Environment.GetEnvironmentVariable("WINEPREFIX");
            const string suffix = "AppData/LocalLow/VRChat/VRChat/Avatars";
            if (Application.platform == RuntimePlatform.WindowsEditor) return Path.Combine(home, suffix);
            if (Application.platform == RuntimePlatform.OSXEditor && string.IsNullOrEmpty(wine))
                return "";
            if (!string.IsNullOrEmpty(wine))
            {
                var path = Path.Combine(wine, "drive_c/users", Environment.UserName, suffix);
                if (Directory.Exists(path)) return path;
            }
            var steam = Path.Combine(home, ".local/share/Steam");
            foreach (var root in new[] { steam, Path.Combine(home, ".steam/steam"),
                         Path.Combine(home, ".var/app/com.valvesoftware.Steam/data/Steam") })
            {
                var prefix = Path.Combine(root, "steamapps/compatdata/438100/pfx");
                if (Directory.Exists(prefix))
                    return Path.Combine(prefix, "drive_c/users/steamuser", suffix);
            }
            return Path.Combine(steam, "steamapps/compatdata/438100/pfx/drive_c/users/steamuser", suffix);
        }

        static string Quote(string path) => "\"" + path.Replace("\"", "\\\"") + "\"";

        internal static ProcessStartInfo Command(string binary, ServiceClient.Request request)
        {
            var cli = RuntimeStore.Executable(binary);
            var project = request.project;
            var prefab = request.input;
            var bundle = request.output;
            var blueprint = request.blueprint;
            var mode = blueprint == null ? "--local-test" : "--avatar-build --surface-shaders";
            var info = new ProcessStartInfo(cli,
                $"{Quote(prefab)} {Quote(bundle)} --project {Quote(project)} {mode}{request.ComponentOptions} --progress-jsonl")
            {
                WorkingDirectory = project,
                UseShellExecute = false
            };
            info.EnvironmentVariables["Uni"] = binary;
            info.CreateNoWindow = true;
            RuntimeManager.Configure(info);
            var headers = info.EnvironmentVariables["ULAC_BUILTIN_SHADERS"];
            if (string.IsNullOrEmpty(headers) || !File.Exists(Path.Combine(headers, "Shaders/CGIncludes/UnityCG.cginc")) ||
                !File.Exists(Path.Combine(headers, "license.txt")))
            {
                headers = Path.Combine(binary, "BuiltinShaders~");
                if (!Directory.Exists(headers)) headers = Path.Combine(Directory.GetParent(binary).Parent.FullName, "BuiltinShaders~");
            }
            info.EnvironmentVariables["ULAC_BUILTIN_SHADERS"] = headers;
            var compiler = RuntimeStore.Compiler(binary);
            if (!File.Exists(compiler)) throw new FileNotFoundException("Run build-unity-integration.sh to build vkd3d.", compiler);
            if (blueprint != null) info.EnvironmentVariables["ULAC_AVATAR_ID"] = blueprint;
            return info;
        }

        internal static void Publish(string bundle, string output)
        {
            const string notices = ".licenses.txt";
            // Keep the previous Local Test available until the new bundle is complete.
            if (File.Exists(output)) File.Replace(bundle, output, null);
            else File.Move(bundle, output);
            if (File.Exists(bundle + notices))
            {
                if (File.Exists(output + notices)) File.Replace(bundle + notices, output + notices, null);
                else File.Move(bundle + notices, output + notices);
            }
            else File.Delete(output + notices);
        }
    }
}
#endif
