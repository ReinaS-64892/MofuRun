// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

[assembly: InternalsVisibleTo("MofuRun.Unity.Upload.Editor")]

namespace MofuRun.Unity.Editor
{
    internal static class BuildAndTest
    {
        const string Menu = "MofuRun/Build And Test";
        const string ProjectMenu = "Assets/" + Menu;
        const string HierarchyMenu = "GameObject/" + Menu;
        static bool running;
        static (Scene scene, GameObject avatar) pendingSave;

        internal static bool Running
        {
            get => running;
            set
            {
                running = value;
                if (!running && pendingSave.avatar) SchedulePendingSave();
            }
        }

        internal static string Status { get; private set; } = "待機中";
        internal static event Action StatusChanged;

        internal static void Report(string message)
        {
            Status = message;
            StatusChanged?.Invoke();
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

        internal static GameObject SelectedAvatar(Scene scene)
        {
            var root = FindAvatar(Selection.activeGameObject);
            if (!root) root = FindAvatar(lastAvatar);
            if (!root || root.scene != scene) return null;
            lastAvatar = root;
            return root;
        }

        static bool CanBuildOnSave(Scene scene) =>
            MofuRunSettings.BuildOnSave && !EditorApplication.isPlayingOrWillChangePlaymode &&
            scene.IsValid() && !EditorSceneManager.IsPreviewScene(scene);

        static void OnSceneSaved(Scene scene)
        {
            if (!CanBuildOnSave(scene)) return;
            var avatar = SelectedAvatar(scene);
            if (!avatar) return;
            // Only another eligible save can replace the target, not a selection change.
            pendingSave = (scene, avatar);
            if (!Running) SchedulePendingSave();
        }

        static void SchedulePendingSave()
        {
            // Import the temporary prefab only after Unity finishes saving the scene.
            EditorApplication.delayCall -= StartPendingSave;
            EditorApplication.delayCall += StartPendingSave;
        }

        static void StartPendingSave()
        {
            if (Running) return;
            var (scene, avatar) = pendingSave;
            pendingSave = default;
            if (avatar && avatar.scene == scene && CanBuildOnSave(scene) && FindAvatar(avatar) == avatar)
                Build(avatar, true, onSave: true);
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

        [MenuItem(HierarchyMenu, true)]
        internal static bool ValidateHierarchy()
        {
            var avatar = Selection.activeGameObject;
            return !Running && Selection.objects.Length == 1 && avatar && avatar.scene.IsValid() &&
                (!PrefabUtility.IsPartOfPrefabInstance(avatar) || PrefabUtility.IsAnyPrefabInstanceRoot(avatar));
        }

        [MenuItem(HierarchyMenu, false, 10)]
        static void BuildHierarchy()
        {
            if (ValidateHierarchy()) Build(Selection.activeGameObject, true);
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
                    Debug.LogWarning($"MofuRun could not remove temporary prefab at {asset}.");
            }
        }

        static async void Build(GameObject avatar, bool fromScene, bool onSave = false)
        {
            if (!avatar) return;
            Running = true;
            Report($"Local Test ビルド中　{avatar.name}");
            string snapshot = null;
            try
            {
                var project = Directory.GetParent(Application.dataPath).FullName;
                if (fromScene)
                {
                    snapshot = Path.Combine(project, "Temp", $"MofuRun-{Guid.NewGuid():N}.prefab");
                    Snapshot(avatar, snapshot);
                }
                var prefab = snapshot ?? Path.Combine(project, AssetDatabase.GetAssetPath(avatar));
                var avatars = OutputDirectory();
                var file = onSave ? MofuRunSettings.SceneSaveFile() :
                    ManualFile(fromScene ? avatar.name : Path.GetFileNameWithoutExtension(prefab));
                var output = Path.Combine(avatars, file);
                Debug.Log($"MofuRun starting Local Test build for {prefab}");
                var stage = Path.Combine(avatars, ".mofurun-" + Guid.NewGuid().ToString("N"));
                var bundle = Path.Combine(stage, "avatar.vrca");
                var info = Command(project, prefab, bundle, null);
                int code = await Task.Run(() => Run(info, bundle, output));
                if (code == 0)
                {
                    Report($"Local Test 完了　{output}");
                    Debug.Log($"MofuRun exited with 0. Local Test file: {output}");
                }
                else
                {
                    Report($"Local Test 失敗（終了コード {code}）。Editor.log を確認してください。");
                    Debug.LogError($"MofuRun exited with {code}. See Editor.log for details.");
                }
            }
            catch (Exception error)
            {
                Report($"Local Test 失敗　{error.Message}");
                Debug.LogException(error);
            }
            finally
            {
                Running = false;
                if (snapshot != null) File.Delete(snapshot);
            }
        }

        static string ManualFile(string label)
        {
            foreach (var invalid in Path.GetInvalidFileNameChars()) label = label.Replace(invalid, '_');
            return label.Replace('\\', '_') + "-" + Guid.NewGuid().ToString("N") + ".vrca";
        }

        internal static string OutputDirectory()
        {
            var path = MofuRunSettings.AvatarPath;
            if (string.IsNullOrWhiteSpace(path)) path = DefaultDirectory();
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

        internal static ProcessStartInfo Command(string project, string prefab, string bundle, string blueprint)
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BuildAndTest).Assembly);
            var windows = Application.platform == RuntimePlatform.WindowsEditor;
            var platform = windows ? "Win" : Application.platform == RuntimePlatform.OSXEditor ? "Mac" : "Linux";
            var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture;
            var target = platform + (arch == System.Runtime.InteropServices.Architecture.Arm64 ? "-Arm64" : "-x86_64");
            var binary = Path.Combine(package.resolvedPath, "Binary~", target);
            var cli = Path.Combine(binary, windows ? "MofuRun.exe" : "MofuRun");
            if (!File.Exists(cli)) throw new FileNotFoundException("Install the UnityIntegration package for " + target, cli);
            var mode = blueprint == null ? "--local-test" : "--avatar-build --surface-shaders";
            var info = new ProcessStartInfo(cli,
                $"{Quote(prefab)} {Quote(bundle)} --project {Quote(project)} {mode}")
            {
                WorkingDirectory = project,
                UseShellExecute = false
            };
            info.EnvironmentVariables["Uni"] = binary;
            // Package-relative headers work from both embedded and symlinked packages.
            var headers = info.EnvironmentVariables["ULAC_BUILTIN_SHADERS"];
            if (string.IsNullOrEmpty(headers) || !File.Exists(Path.Combine(headers, "Shaders/CGIncludes/UnityCG.cginc")) ||
                !File.Exists(Path.Combine(headers, "license.txt")))
                info.EnvironmentVariables["ULAC_BUILTIN_SHADERS"] = Path.Combine(package.resolvedPath, "BuiltinShaders~");

            // Use the same patched vkd3d compiler for Local Test and upload.
            var compiler = Path.Combine(binary, windows ? "mofurun-shader.exe" : "mofurun-shader");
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

        static int Run(ProcessStartInfo info, string bundle, string output)
        {
            // Keep incomplete bundles out of the client's avatar list.
            var stage = Path.GetDirectoryName(bundle);
            Directory.CreateDirectory(stage);
            try
            {
                using (var process = Process.Start(info))
                {
                    process.WaitForExit();
                    if (process.ExitCode != 0) return process.ExitCode;
                }
                Publish(bundle, output);
                return 0;
            }
            finally { Directory.Delete(stage, true); }
        }
    }
}
#endif
