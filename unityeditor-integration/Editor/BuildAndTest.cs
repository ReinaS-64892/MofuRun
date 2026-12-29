// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MofuRun.Unity.Editor
{
    internal static class BuildAndTest
    {
        const string Menu = "MofuRun/Build And Test";
        const string ProjectMenu = "Assets/" + Menu;
        const string HierarchyMenu = "GameObject/" + Menu;
        static bool running;

        [MenuItem(ProjectMenu, true)]
        static bool ValidateProject() =>
            !running && Selection.objects.Length == 1 && Selection.activeObject is GameObject &&
            AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);

        [MenuItem(ProjectMenu)]
        static void BuildProject()
        {
            if (ValidateProject()) Build((GameObject)Selection.activeObject, false);
        }

        [MenuItem(HierarchyMenu, true)]
        static bool ValidateHierarchy()
        {
            var avatar = Selection.activeGameObject;
            return !running && Selection.objects.Length == 1 && avatar && avatar.scene.IsValid() &&
                (!PrefabUtility.IsPartOfPrefabInstance(avatar) || PrefabUtility.IsAnyPrefabInstanceRoot(avatar));
        }

        [MenuItem(HierarchyMenu, false, 10)]
        static void BuildHierarchy()
        {
            if (ValidateHierarchy()) Build(Selection.activeGameObject, true);
        }

        // Save without connecting the scene object. Remove the imported asset before
        // yielding to the Editor so that a reload cannot leave it in the project.
        static void Snapshot(GameObject avatar, string destination)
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

        static async void Build(GameObject avatar, bool fromScene)
        {
            if (!avatar) return;
            running = true;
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
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BuildAndTest).Assembly);
                var binary = Path.Combine(package.resolvedPath, "Binary~", "Linux-x86_64");
                var avatars = OutputDirectory();
                var label = fromScene ? avatar.name : Path.GetFileNameWithoutExtension(prefab);
                foreach (var invalid in Path.GetInvalidFileNameChars()) label = label.Replace(invalid, '_');
                var name = label.Replace('\\', '_') + "-" + Guid.NewGuid().ToString("N");
                var output = Path.Combine(avatars, name + ".vrca");
                Debug.Log($"MofuRun starting Local Test build for {prefab}");
                int code = await Task.Run(() => Run(binary, project, prefab, output));
                if (code == 0) Debug.Log($"MofuRun exited with 0. Local Test file: {output}");
                else Debug.LogError($"MofuRun exited with {code}. See Editor.log for details.");
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
            finally
            {
                running = false;
                if (snapshot != null) File.Delete(snapshot);
            }
        }

        static string OutputDirectory()
        {
            var custom = Environment.GetEnvironmentVariable("MOFURUN_AVATARS");
            if (!string.IsNullOrWhiteSpace(custom))
            {
                if (!Path.IsPathRooted(custom)) throw new ArgumentException("MOFURUN_AVATARS must be absolute.");
                return custom;
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var wine = Environment.GetEnvironmentVariable("WINEPREFIX");
            const string suffix = "AppData/LocalLow/VRChat/VRChat/Avatars";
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

        static string Quote(string path) => "\"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        static int Run(string binary, string project, string prefab, string output)
        {
            // Keep incomplete bundles out of the client's avatar list.
            var stage = Path.Combine(Path.GetDirectoryName(output), ".mofurun-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            var bundle = Path.Combine(stage, "avatar.vrca");
            const string notices = ".licenses.txt";
            try
            {
                var info = new ProcessStartInfo("dotnet",
                    $"{Quote(Path.Combine(binary, "MofuRun.dll"))} {Quote(prefab)} {Quote(bundle)} --project {Quote(project)} --local-test")
                {
                    WorkingDirectory = project,
                    UseShellExecute = false
                };
                info.EnvironmentVariables["Uni"] = binary;
                using (var process = Process.Start(info))
                {
                    process.WaitForExit();
                    if (process.ExitCode != 0) return process.ExitCode;
                }
                if (File.Exists(bundle + notices)) File.Move(bundle + notices, output + notices);
                File.Move(bundle, output);
                return 0;
            }
            finally { Directory.Delete(stage, true); }
        }
    }
}
#endif
