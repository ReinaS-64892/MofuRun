// SPDX-License-Identifier: MPL-2.0
using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading.Tasks;
using MofuRun.Unity.Editor;
using UnityEditor;

internal static class ProgressSmoke
{
    static void VerifyUpdateSettings()
    {
        const string prefix = "net.rs64.mofurun.";
        const string current = "1.0.0", newer = "1.1.0";
        var keys = new[] { "Pinned", "SuggestUpdates", "AutoUpdate", "UseLatestInstalled", "LastVersion", "Channel" };
        try
        {
            var installed = new[] { new RuntimeStore.Release { version = current }, new RuntimeStore.Release { version = newer } };
            EditorUserSettings.SetConfigValue(prefix + "LastVersion", current);
            if (!RuntimeManager.UseLatestInstalled || RuntimeManager.LocalVersion(installed) != newer)
                throw new Exception("Expected the latest installed CLI by default");
            if (!RuntimeManager.SuggestUpdates || RuntimeManager.AutoUpdate ||
                RuntimeManager.AcceptUpdate(current, newer, () => false) ||
                !RuntimeManager.AcceptUpdate(current, newer, () => true))
                throw new Exception("Updates must require confirmation by default");

            bool Unexpected() => throw new Exception("Unexpected update prompt");
            EditorUserSettings.SetConfigValue(prefix + "Pinned", current);
            if (RuntimeManager.UseLatestInstalled || RuntimeManager.AcceptUpdate(current, newer, Unexpected))
                throw new Exception("Legacy pinned version was not preserved");

            RuntimeManager.SetUpdates(false, false, true, current);
            if (RuntimeManager.LocalVersion(installed) != newer || RuntimeManager.AcceptUpdate(current, newer, Unexpected))
                throw new Exception("Local selection must not require online updates");
            var preview = new RuntimeStore.Release { version = "2.0.0-beta.1" };
            var mixed = new[] { preview, installed[1] };
            EditorUserSettings.SetConfigValue(prefix + "Channel", "Stable");
            if (RuntimeManager.LocalVersion(mixed) != newer) throw new Exception("Stable selected a preview");
            EditorUserSettings.SetConfigValue(prefix + "Channel", "Preview");
            if (RuntimeManager.LocalVersion(mixed) != preview.version) throw new Exception("Preview ignored a newer beta");

            RuntimeManager.SetUpdates(true, false, false, current);
            if (!string.IsNullOrEmpty(EditorUserSettings.GetConfigValue(prefix + "Pinned")) ||
                RuntimeManager.LocalVersion(installed) != current ||
                RuntimeManager.AcceptUpdate(current, current, Unexpected) ||
                RuntimeManager.AcceptUpdate(newer, current, Unexpected))
                throw new Exception("Unexpected change to the project version");

            RuntimeManager.SetUpdates(true, true, false, current);
            if (!RuntimeManager.AcceptUpdate(current, newer, Unexpected))
                throw new Exception("Automatic update was not applied");
            RuntimeManager.SetUpdates(false, false, false, current);
            if (RuntimeManager.AcceptUpdate(current, newer, Unexpected) ||
                EditorUserSettings.GetConfigValue(prefix + "Pinned") != current)
                throw new Exception("Disabling updates did not pin the project version");
        }
        finally
        {
            foreach (var key in keys) EditorUserSettings.SetConfigValue(prefix + key, "");
        }
    }

    static void VerifyRelease()
    {
        if (RuntimeStore.Valid("../0.3.0") || RuntimeStore.Valid("0.3.0/../../") ||
            RuntimeStore.CliVersion("ui-v1.0.0") != null || RuntimeStore.CliVersion("cli-v01.0.0") != null ||
            RuntimeStore.CliVersion("cli-v1.0.0-rc.1") != "1.0.0-rc.1" ||
            RuntimeStore.CliVersion("v1.0.0") != null || RuntimeStore.CliVersion("1.0.0") != null ||
            new RuntimeStore.Release { version = "1.0.0" }.Tag != "cli-v1.0.0" ||
            RuntimeStore.Valid("1.0.0-01") || RuntimeStore.Valid("1.0.0+build..1") ||
            !RuntimeStore.Valid("1.0.0-rc.1+build.01") || RuntimeStore.Prerelease("1.0.0+build-1") ||
            !RuntimeStore.Prerelease("1.0.0-beta+build") || RuntimeStore.Compare("1.0.0+build-1", "1.0.0") != 0 ||
            RuntimeStore.Compare("3000000000.0.0", "999999999.0.0") <= 0 ||
            !RuntimeStore.Valid("0.3.0-beta.10") || RuntimeStore.Compare("0.3.0-beta.9", "0.3.0-beta.10") >= 0 ||
            RuntimeStore.Compare("0.3.0", "0.3.0-rc.1") <= 0 || RuntimeStore.Compare("0.10.0", "0.9.0") <= 0)
            throw new Exception("Release ordering or path validation");
        const string channel = "net.rs64.mofurun.Channel";
        var saved = EditorUserSettings.GetConfigValue(channel);
        try
        {
            if (RuntimeManager.IsPreviewPackage(null) || RuntimeManager.IsPreviewPackage("1.0.0+build-1") ||
                !RuntimeManager.IsPreviewPackage("1.0.0-rc.1") || !RuntimeManager.IsPreviewPackage("0.0.0-dev"))
                throw new Exception("Unity Integration channel detection");
            var version = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(RuntimeManager).Assembly).version;
            foreach (var choice in new[] { "", "Stable", "Preview", "Auto" })
            {
                EditorUserSettings.SetConfigValue(channel, choice);
                bool expected = choice == "Preview" || (choice != "Stable" && RuntimeStore.Prerelease(version));
                if (RuntimeManager.Preview != expected) throw new Exception("Unexpected CLI channel for " + choice);
            }
        }
        finally { EditorUserSettings.SetConfigValue(channel, saved ?? ""); }
        var dir = Directory.CreateDirectory("Temp/MofuRun-Zip-" + Guid.NewGuid().ToString("N")).FullName;
        try
        {
            var file = Path.Combine(dir, "test.zip");
            var stage = Path.Combine(dir, "stage");
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create)) zip.CreateEntry("../outside");
            var asset = new RuntimeStore.Asset { rid = RuntimeStore.Rid, size = new FileInfo(file).Length };
            var release = new RuntimeStore.Release { assets = new[] { asset } };
            void Reject()
            {
                try { RuntimeStore.Extract(release, file, stage); }
                catch (InvalidDataException) { return; }
                throw new Exception("Invalid ZIP accepted");
            }
            Reject();
            if (Directory.Exists(stage)) throw new Exception("Unverified ZIP extracted");
            using var sha = SHA256.Create();
            asset.sha256 = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-", "");
            Reject();
            if (File.Exists(Path.Combine(dir, "outside"))) throw new Exception("File outside staging directory");
        }
        finally { Directory.Delete(dir, true); }
    }

    internal static async Task Verify()
    {
        VerifyRelease();
        VerifyUpdateSettings();
        foreach (var result in new[] { Progress.Status.Succeeded, Progress.Status.Failed, Progress.Status.Canceled })
        {
            BuildProgress.Begin("Local Test", "Progress test");
            int id = BuildProgress.UnityId;
            if (!Progress.Exists(id)) throw new Exception("Missing Unity progress item");
            BuildProgress.Report("NDMF", .5f);
            BuildProgress.Finish("Done", result);
            var outcome = result == Progress.Status.Succeeded ? "Success" :
                result == Progress.Status.Canceled ? "Canceled" : "Error";
            var report = BuildProgress.LastResult;
            if (report.Avatar != "Progress test" || report.Outcome != outcome || !report.Log.Contains("NDMF"))
                throw new Exception("Missing build result");
            // Finish is deferred. A successful item can disappear on the next update.
            for (int i = 0; i < 100 && Progress.Exists(id) && Progress.GetStatus(id) == Progress.Status.Running; i++)
                await Task.Delay(20);
            if (BuildProgress.UnityId != -1 || (Progress.Exists(id) && Progress.GetStatus(id) != result))
                throw new Exception("Unexpected Unity progress result");
        }

        var previous = BuildProgress.LastResult;
        BuildProgress.Begin("Local Test", "Removed during build");
        if (BuildProgress.LastResult != previous) throw new Exception("Previous result cleared on start");
        BuildProgress.ClearResult();
        if (BuildProgress.LastResult != null) throw new Exception("Clear did not hide result");
        int removed = BuildProgress.UnityId;
        Progress.Remove(removed);
        // Removal can be deferred until a subsequent editor update.
        for (int i = 0; i < 100 && Progress.Exists(removed); i++) await Task.Delay(20);
        if (Progress.Exists(removed)) throw new Exception("Unity did not remove progress");
        BuildProgress.Report("Write", .94f);
        if (BuildProgress.UnityId != -1 || BuildProgress.Status != "Write")
            throw new Exception("Stale Unity progress ID or lost Status update");
        BuildProgress.Finish("Done", Progress.Status.Succeeded);
        if (BuildProgress.Fraction != 1) throw new Exception("Lost completion after removal");
        if (BuildProgress.LastResult.Avatar != "Removed during build") throw new Exception("Missing new result");
        BuildProgress.ClearResult();
        UnityEngine.Debug.Log("MFR_PROGRESS_OK");
    }
}
