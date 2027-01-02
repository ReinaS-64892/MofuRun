// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MofuRun.Unity.Editor
{
    // Use only the public command interface. Authentication belongs to the selected CLI profile.
    internal sealed class CliPublisher
    {
        [Serializable]
        sealed class Response
        {
            public bool ok = false;
            public int profile = -1;
            public string error = null;
            public Result result = null;
        }

        [Serializable]
        internal sealed class Result
        {
            public string id = null, name = null, releaseStatus = null, displayName = null, authentication = null;
        }

        [Serializable]
        sealed class Metadata
        {
            public string name, description;
        }

        readonly int profile;
        readonly CancellationToken token;
        readonly string executable;

        internal CliPublisher(int profile, bool rightsConfirmed, CancellationToken token, string executable)
        {
            if (!rightsConfirmed) throw new InvalidOperationException("権利の確認が必要です。");
            if (profile < 0) throw new ArgumentOutOfRangeException(nameof(profile));
            this.profile = profile;
            this.token = token;
            if (string.IsNullOrEmpty(executable)) executable = "VRCSDK-CLI";
            else if (!Path.IsPathFullyQualified(executable) || !File.Exists(executable))
                throw new FileNotFoundException("Settings の「実験的機能」で VRCSDK-CLI の実行パスを確認してください。", executable);
            this.executable = executable;
        }

        internal async Task<string> Account()
        {
            var result = await Run("status", "--verify");
            if (result.authentication != "verified" || string.IsNullOrEmpty(result.displayName))
                throw new InvalidOperationException("VRCSDK-CLI のログインを確認してください。");
            return result.displayName;
        }

        internal async Task<string> Reserve(UploadTarget target)
        {
            var result = await Run("avatar", "new", "--target-platform", target.CliPlatform);
            Publication.CheckId(result.id);
            return result.id;
        }

        internal Task<Result> Read(string id, UploadTarget target) =>
            Avatar(id, target, "info", id);

        internal Task<Result> Update(string id, UploadTarget target, string name, string description) =>
            Avatar(id, target, "info", "update", id, JsonUtility.ToJson(new Metadata { name = name, description = description }));

        internal Task<Result> Upload(string id, UploadTarget target, string path, bool image) =>
            Avatar(id, target, "upload", image ? "image" : "bundle", id, path, "--yes");

        async Task<Result> Avatar(string id, UploadTarget target, params string[] args)
        {
            Publication.CheckId(id);
            var result = await Run(new[] { "avatar", "--target-platform", target.CliPlatform }.Concat(args).ToArray());
            if (result.id != id || string.IsNullOrEmpty(result.releaseStatus))
                throw new InvalidDataException("VRCSDK-CLI の応答で送信先を確認できません。");
            return result;
        }

        // Unity's Mono profile uses Arguments. Preserve backslashes in JSON and file paths.
        static string Quote(string value)
        {
            var text = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                text.Append('\\', c == '"' ? 2 * slashes + 1 : slashes).Append(c);
                slashes = 0;
            }
            return text.Append('\\', 2 * slashes).Append('"').ToString();
        }

        async Task<Result> Run(params string[] args)
        {
            token.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo(executable,
                string.Join(" ", args.Select(Quote)) + $" --profile {profile} --json")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using var process = Process.Start(info);
            process.StandardInput.Close();
            using var cancellation = token.Register(() =>
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
            });
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            await Task.Run(process.WaitForExit);
            await Task.WhenAll(output, errors);
            token.ThrowIfCancellationRequested();
            var response = JsonUtility.FromJson<Response>(await output);
            if (process.ExitCode != 0 || response == null || !response.ok || response.profile != profile || response.result == null)
                throw new IOException($"VRCSDK-CLI ({process.ExitCode}) {response?.error ?? "応答を確認できません。"}");
            return response.result;
        }
    }
}
#endif
