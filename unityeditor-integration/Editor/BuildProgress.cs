// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityProgress = UnityEditor.Progress;

namespace MofuRun.Unity.Editor
{
    // Local Test and Upload share one operation, including the steps outside the CLI.
    internal static class BuildProgress
    {
        [Serializable]
        sealed class Update
        {
            public string stage = "", detail = "";
            public float progress = 0;
            public double elapsedMs = 0;
            public BuildResult.ToolTiming[] tools = null;
        }

        internal static int UnityId { get; private set; } = -1;
        internal static event Action Changed;
        internal static string Title { get; private set; }
        internal static string Status { get; private set; } = "待機中";
        static BuildResult current;
        internal static BuildResult LastResult { get; private set; }
        internal static float Fraction { get; private set; }

        internal static void ClearResult()
        {
            LastResult = null;
            Changed?.Invoke();
        }

        internal static void Begin(string operation, string avatar)
        {
            EndUnityProgress(UnityProgress.Status.Canceled);
            current = new BuildResult(operation, avatar);
            Title = $"{operation} / {avatar}";
            Fraction = 0;
            UnityId = UnityProgress.Start("MofuRun / " + Title);
            Report("準備中", 0);
        }

        internal static void StartSection(string name, string text, float fraction)
        {
            current?.NextSection(name);
            Report(text, fraction);
        }

        internal static void Report(string text, float fraction)
        {
            current?.Record(text);
            Status = text;
            Fraction = Mathf.Clamp(fraction, Fraction, 1);
            // Unity can remove the item while the CLI is still writing progress.
            // Keep the Status tab live without touching the retired ID again.
            if (UnityId >= 0)
            {
                if (UnityProgress.Exists(UnityId)) UnityProgress.Report(UnityId, Fraction, text);
                else UnityId = -1;
            }
            Changed?.Invoke();
        }

        internal static void AddDiagnostics(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            var target = current ?? LastResult;
            if (target == null) return;
            target.Diagnostics = string.IsNullOrEmpty(target.Diagnostics) ? message : target.Diagnostics + "\n" + message;
            Changed?.Invoke();
        }

        internal static void Finish(string text, UnityProgress.Status result)
        {
            Report(text, result == UnityProgress.Status.Succeeded ? 1 : Fraction);
            EndUnityProgress(result);
            current.Complete(text, result);
            LastResult = current;
            current = null;
            Changed?.Invoke();
        }

        static void EndUnityProgress(UnityProgress.Status result)
        {
            int id = UnityId;
            UnityId = -1;
            if (id >= 0 && UnityProgress.Exists(id)) UnityProgress.Finish(id, result);
        }

        internal static string Receive(string line, float start, float end)
        {
            Update item;
            try { item = JsonUtility.FromJson<Update>(line); }
            catch (ArgumentException) { return null; }
            if (item == null || string.IsNullOrEmpty(item.stage)) return null;
            current?.RecordStage(item.stage, item.elapsedMs, item.tools);
            Report($"{item.stage} / {item.detail}", Mathf.Lerp(start, end, item.progress));
            return item.stage == "Failed" ? item.detail : null;
        }

        internal static async Task Run(ProcessStartInfo info, float start, float end, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            info.RedirectStandardOutput = info.RedirectStandardError = true;
            info.StandardOutputEncoding = info.StandardErrorEncoding = System.Text.Encoding.UTF8;
            using var process = Process.Start(info);
            using var cancellation = token.Register(() =>
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
            });
            // Drain both pipes concurrently. Await stdout on Unity's synchronization
            // context so that all Progress calls and repaints stay on the editor thread.
            var errors = process.StandardError.ReadToEndAsync();
            string failure = null;
            while (await process.StandardOutput.ReadLineAsync() is string line)
            {
                failure = Receive(line, start, end) ?? failure;
            }
            await Task.Run(process.WaitForExit);
            var diagnostics = (await errors).Trim();
            if (current != null) AddDiagnostics(diagnostics);
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
                throw new IOException($"MofuRun 終了コード {process.ExitCode}　{failure ?? diagnostics}");
        }
    }
}
#endif
