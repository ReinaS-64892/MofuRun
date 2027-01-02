// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MofuRun.Unity.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase.Editor.Api;

// Run in a disposable project only. No login or network calls.
public static class UploadSmoke
{
    sealed class Fake : IPublisher
    {
        public string Account => "owner";
        internal VRCAvatar row;
        internal string platform;
        internal int reservations, uploads, consents;
        public Task<string> Reserve(string name, string description, CancellationToken token)
        {
            reservations++;
            row = new VRCAvatar { ID = "avtr_" + Guid.NewGuid().ToString("D"), AuthorId = Account,
                Name = name, ReleaseStatus = "private", PendingUpload = true };
            return Task.FromResult(row.ID);
        }
        public Task<VRCAvatar> Read(string id, CancellationToken token) => Task.FromResult(row);
        public Task Consent(PipelineManager manager, VRCAvatar avatar)
        {
            consents++;
            return Task.CompletedTask;
        }
        public Task<VRCAvatar> Upload(VRCAvatar avatar, string file, string image, Action<string, float> progress, CancellationToken token)
        {
            Assert(consents > uploads && File.Exists(file) && (avatar.PendingUpload ? File.Exists(image) : image == null));
            uploads++;
            row.Version++;
            row.PendingUpload = false;
            row.UnityPackages = new List<VRCUnityPackage> { new VRCUnityPackage {
                Platform = platform, AssetVersion = uploads, AssetUrl = "offline-" + uploads } };
            return Task.FromResult(new VRCAvatar { ID = row.ID }); // force confirmation by re-read
        }
    }

    static void Assert(bool success)
    {
        if (!success) throw new Exception("MofuRun upload assertion failed.");
    }

    static async Task CheckCli(string dir)
    {
        var token = CancellationToken.None;
        var fake = Path.GetFullPath("Packages/net.rs64.mofurun.unity/Tests~/fake-publisher.py");
        Assert(File.Exists(fake));
        try { new CliPublisher(7, false, token, fake); Assert(false); }
        catch (InvalidOperationException) { }
        var cli = new CliPublisher(7, true, token, fake);
        Assert(await cli.Account() == "Offline");
        string id = await cli.Reserve(UploadTarget.Windows);
        await cli.Update(id, UploadTarget.Windows, "Test \"名前\"", "line\n2");
        Assert(UploadTarget.IOS.Build == BuildTarget.iOS && UploadTarget.IOS.Platform == "ios");
        foreach (var target in UploadTarget.All)
        {
            Assert((await cli.Read(id, target)).releaseStatus == "private");
            string path = Path.Combine(dir, target.CliPlatform + ".vrca");
            File.WriteAllText(path, "offline");
            await cli.Upload(id, target, path, false);
        }
        string image = Path.Combine(dir, "thumbnail.png");
        File.WriteAllText(image, "offline");
        await cli.Upload(id, UploadTarget.Windows, image, true);
        try { await cli.Read("avtr_" + Guid.NewGuid().ToString("D"), UploadTarget.IOS); Assert(false); }
        catch (InvalidDataException) { }
    }

    static async Task CheckSceneSave(GameObject root)
    {
        Assert(!MofuRunSettings.UploadEnabled);
        MofuRunSettings.UploadEnabled = true;
        Assert(MofuRunSettings.UploadEnabled && MofuRunWindow.CreateUpload?.Invoke() is UploadPanel);
        MofuRunSettings.UploadEnabled = false;
        Assert(!MofuRunSettings.UploadEnabled);
        Assert(MofuRunSettings.BuildOnSave);
        Selection.activeGameObject = root;
        Assert(BuildAndTest.SelectedAvatar(root.scene) == root);
        Assert(!BuildAndTest.SelectedAvatar(default));
        var child = root.transform.GetChild(0).gameObject;
        root.SetActive(false);
        Selection.activeGameObject = child;
        Assert(BuildAndTest.TestBuildCandidate() == root);
        Assert(BuildAndTest.SelectedAvatar(root.scene) == root);
        root.SetActive(true);
        var other = new GameObject("Other");
        Selection.activeGameObject = other;
        Assert(BuildAndTest.SelectedAvatar(root.scene) == root);
        other.AddComponent<VRCAvatarDescriptor>();
        Assert(BuildAndTest.SelectedAvatar(root.scene) == other);
        // Unity batches selection changes within one editor update.
        var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Selected() => changed.TrySetResult(true);
        Selection.selectionChanged += Selected;
        try
        {
            Selection.activeGameObject = child;
            Assert(await Task.WhenAny(changed.Task, Task.Delay(3000)) == changed.Task);
        }
        finally { Selection.selectionChanged -= Selected; }
        Selection.activeObject = null;
        Assert(BuildAndTest.TestBuildCandidate() == root);
        Assert(BuildAndTest.SelectedAvatar(root.scene) == root);
        UnityEngine.Object.DestroyImmediate(other);

        Assert(MofuRunSettings.SceneSaveFile() == "00-MFR-TestBuild.vrca");
        MofuRunSettings.SceneSaveName = "Custom.vrca";
        Assert(MofuRunSettings.SceneSaveFile() == "Custom.vrca");
        Assert(!MofuRunSettings.ValidName("../escape"));
        MofuRunSettings.SceneSaveName = "";

        var directory = Path.GetFullPath("Temp/LocalTest");
        Environment.SetEnvironmentVariable("MOFURUN_AVATARS", directory);
        Assert(BuildAndTest.DefaultDirectory() == directory);
        MofuRunSettings.BuildOnSave = false;
        Assert(!MofuRunSettings.BuildOnSave);
        var before = BuildProgress.Status;
        Assert(EditorSceneManager.SaveScene(root.scene, "Assets/SaveTest.unity"));
        await Task.Delay(200);
        Assert(!BuildAndTest.Running && BuildProgress.Status == before);
        MofuRunSettings.BuildOnSave = true;
        // Never write to an existing user override during a smoke test.
        if (!string.IsNullOrEmpty(MofuRunSettings.AvatarPath))
        {
            Debug.LogWarning("Skipping automatic Local Test because an output override is configured.");
            return;
        }
        Assert(BuildAndTest.ConfiguredDirectory() == directory);
        Assert(string.IsNullOrEmpty(MofuRunSettings.AvatarPath));
        Assert(BuildAndTest.OutputDirectory() == directory);
        Directory.CreateDirectory(directory);
        var output = Path.Combine(directory, "00-MFR-TestBuild.vrca");
        File.WriteAllText(output, "old");
        // Simulate a busy builder and save two different targets. Only the last
        // save should run, even if selection changes again before the builder exits.
        var first = new GameObject("Superseded");
        first.AddComponent<VRCAvatarDescriptor>();
        BuildAndTest.Running = true;
        try
        {
            Selection.activeGameObject = first;
            Assert(EditorSceneManager.SaveScene(root.scene));
            Selection.activeGameObject = child;
            Assert(EditorSceneManager.SaveScene(root.scene));
            Assert(EditorSceneManager.SaveScene(root.scene));
            Selection.activeGameObject = first;
            await Task.Delay(200);
            Assert(BuildProgress.Status == before);
        }
        finally
        {
            BuildAndTest.Running = false;
            UnityEngine.Object.DestroyImmediate(first);
        }
        var stages = new HashSet<string>();
        var fractions = new List<float>();
        void Observe()
        {
            stages.Add(BuildProgress.Status.Split(' ')[0]);
            fractions.Add(BuildProgress.Fraction);
        }
        BuildProgress.Changed += Observe;
        try
        {
            for (int i = 0; i < 100 && BuildProgress.Status == before; i++) await Task.Delay(50);
            while (BuildAndTest.Running) await Task.Delay(100);
        }
        finally { BuildProgress.Changed -= Observe; }
        if (BuildProgress.Fraction != 1)
            throw new Exception(BuildProgress.Status + "\n" + BuildProgress.LastResult?.Diagnostics);
        Assert(stages.IsSupersetOf(new[] { "Import", "NDMF", "Materials", "Shaders", "Write" }));
        Assert(fractions[0] == 0 && BuildProgress.Fraction == 1);
        for (int i = 1; i < fractions.Count; i++) Assert(fractions[i] >= fractions[i - 1]);
        Assert(Directory.GetFiles(directory, "*.vrca").Length == 1 && new FileInfo(output).Length > 3);
        var result = BuildProgress.LastResult;
        Assert(result.Avatar == root.name && result.Outcome == "Success" && result.TotalMs > 0);
        Assert(result.Stages.Exists(stage => stage.name == "NDMF" && stage.ms > 0));
        Assert(result.Tools.Length > 0 && result.Tools[0].milliseconds > 0);
        Assert(result.Log.Contains("NDMF / " + result.Tools[0].name + " / "));
        // A manual scene request replaces a queued save and still runs with auto-build off.
        Selection.activeGameObject = root;
        BuildAndTest.Running = true;
        try
        {
            Assert(EditorSceneManager.SaveScene(root.scene));
            MofuRunSettings.BuildOnSave = false;
            File.WriteAllText(output, "old");
            Selection.activeGameObject = child;
            Assert(EditorApplication.ExecuteMenuItem("GameObject/MofuRun/Build And Test"));
            Selection.activeObject = null;
        }
        finally { BuildAndTest.Running = false; }
        await WaitForBuild(result);
        Assert(Directory.GetFiles(directory, "*.vrca").Length == 1 && new FileInfo(output).Length > 3);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/ProjectTest.prefab");
        Selection.activeObject = prefab;
        var projectOutput = Path.Combine(directory, "ProjectTest.vrca");
        for (int i = 0; i < 2; i++)
        {
            if (i == 1) File.WriteAllText(projectOutput, "old");
            result = BuildProgress.LastResult;
            Assert(EditorApplication.ExecuteMenuItem("Assets/MofuRun/Build And Test"));
            await WaitForBuild(result);
            Assert(new FileInfo(projectOutput).Length > 3);
            Assert(Directory.GetFiles(directory, "*.vrca").Length == 2 && File.Exists(output));
        }
        Debug.Log("MFR_SCENE_SAVE_OK");

        async Task WaitForBuild(BuildResult previous)
        {
            for (int i = 0; i < 100 && !BuildAndTest.Running && BuildProgress.LastResult == previous; i++)
                await Task.Delay(50);
            while (BuildAndTest.Running) await Task.Delay(100);
            if (BuildProgress.LastResult == previous || BuildProgress.LastResult?.Outcome != "Success")
                throw new Exception(BuildProgress.Status + "\n" + BuildProgress.LastResult?.Diagnostics);
        }
    }

    // A domain reload during SDK initialization drops pending async continuations.
    const string Starting = "MofuRun.UploadSmoke.Starting";

    [InitializeOnLoadMethod]
    static void Resume()
    {
        if (SessionState.GetBool(Starting, false)) EditorApplication.delayCall += Run;
    }

    public static async void Run()
    {
        try
        {
            // SDK startup schedules an asset refresh on the first editor updates.
            SessionState.SetBool(Starting, true);
            await Task.Delay(3000);
            while (EditorApplication.isCompiling || EditorApplication.isUpdating) await Task.Delay(100);
            SessionState.EraseBool(Starting);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Human.fbx"));
            root.AddComponent<VRCAvatarDescriptor>();
            var animator = root.GetComponent<Animator>();
            var rig = UnityEngine.Object.Instantiate(animator.avatar);
            AssetDatabase.CreateAsset(rig, "Assets/Rig.asset");
            animator.avatar = rig;
            PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
            var platform = Array.Find(UploadTarget.All, t => t.Build == EditorUserBuildSettings.activeBuildTarget);
            bool mobile = platform != UploadTarget.Windows;
            var other = mobile ? UploadTarget.Windows : UploadTarget.Android;
            Assert(platform != null && platform.Active && !other.Active);
            var material = new Material(Shader.Find(mobile ? "VRChat/Mobile/Toon Lit" : "Standard"));
            AssetDatabase.CreateAsset(material, "Assets/Test.mat");
            var renderer = root.GetComponentInChildren<Renderer>();
            renderer.sharedMaterial = material;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            await ProgressSmoke.Verify();
            if (!mobile) await CheckSceneSave(root);
            var sdk = new Fake { platform = platform.Platform };
            var token = CancellationToken.None;
            try { await Publication.Prepare(sdk, root, other, "Wrong", "", token); Assert(false); }
            catch (InvalidOperationException) { }
            Assert(sdk.reservations == 0);
            var first = await Publication.Prepare(sdk, root, platform, "Test", "", token);
            var manager = root.GetComponent<PipelineManager>();
            Assert(manager.blueprintId == sdk.row.ID && sdk.row.PendingUpload);
            var dir = Directory.CreateDirectory("Temp/" + Guid.NewGuid().ToString("N")).FullName;
            await CheckCli(Directory.CreateDirectory(Path.Combine(dir, "CLI test")).FullName);
            var bundle = await UploadBundle.Build(root, dir, first, new byte[] { 1 }, token);
            await first.Send(bundle, null, token);
            var update = await Publication.Prepare(sdk, root, platform, "", "", token);
            Assert(!update.Destination.PendingUpload && sdk.reservations == 1);
            var next = new UploadBundle(bundle.Path, sdk.row.ID, null, platform);
            next.VerifyInEditor();
            var wrong = new UploadBundle(bundle.Path, sdk.row.ID, null, other);
            try { await update.Send(wrong, null, token); Assert(false); }
            catch (InvalidDataException) { }
            Assert(sdk.consents == 1 && sdk.uploads == 1);
            sdk.row.Version++;
            try { await update.Send(next, null, token); Assert(false); }
            catch (InvalidOperationException) { }
            sdk.row.Version--;
            await update.Send(next, null, token);
            Assert(sdk.uploads == 2);
            var retry = await Publication.Prepare(sdk, root, platform, "", "", token);
            File.AppendAllText(next.Path, "changed");
            try { await retry.Send(next, null, token); Assert(false); }
            catch (InvalidDataException) { }
            sdk.row.AuthorId = "other";
            try { await Publication.Prepare(sdk, root, platform, "", "", token); Assert(false); }
            catch (InvalidOperationException) { }
            Assert(sdk.uploads == 2 && sdk.reservations == 1);
            if (!mobile)
            {
                Assert(await RuntimeManager.ServerStatus() == "MofuRun Server : 起動中 : 同梱版");
                await ServiceClient.Stop(RuntimeManager.BundledFolder);
            }
            Debug.Log("MFR_UPLOAD_OFFLINE_OK " + platform.Platform);
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
