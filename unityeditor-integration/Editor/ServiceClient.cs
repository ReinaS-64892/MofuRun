// SPDX-License-Identifier: MPL-2.0
#if UNITY_EDITOR_LINUX || UNITY_EDITOR_WIN || UNITY_EDITOR_OSX
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using static MofuRun.Unity.Editor.RuntimeStore;

namespace MofuRun.Unity.Editor
{
    [InitializeOnLoad]
    internal static class ServiceClient
    {
        const string Key = "net.rs64.mofurun.ServiceInstance";
        static double next;
        static string instance = SessionState.GetString(Key, "");
        static ServiceClient()
        {
            EditorApplication.update += Heartbeat;
        }

        [Serializable]
        internal sealed class Request
        {
            public int protocol = Protocol;
            public bool allowUnsupportedComponents;
            internal string ComponentOptions => allowUnsupportedComponents ? " --allow-unsupported-components" : "";
            public string type, project, input, output, blueprint, mode, id;
        }

        [Serializable]
        sealed class Reply
        {
            public string type = "", id = "", diagnostics = "";
            public int protocol = 0, code = -1;
            public bool stop = false;
        }

        // Include the install location and actual build, including untagged development rebuilds.
        static string Identity(string folder)
        {
            var manifest = Path.Combine(folder, "manifest.json");
            var buildId = Path.Combine(folder, "build-id");
            var revision = File.Exists(manifest) ? File.ReadAllText(manifest) :
                File.Exists(buildId) ? File.ReadAllText(buildId) :
                File.GetLastWriteTimeUtc(Path.Combine(folder, "MofuRun.dll")).Ticks.ToString();
            using var sha = SHA256.Create();
            var key = string.Join("\n", Environment.UserName, Root, folder, Rid, "net11.0", Protocol.ToString(), revision);
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key)), 0, 16).Replace("-", "");
        }

        internal static void Detach()
        {
            instance = "";
            SessionState.EraseString(Key);
        }

        static async void Heartbeat()
        {
            if (instance == "" || EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 300;
            string target = instance;
            try { await Control(target, "heartbeat"); }
            catch (Exception) { /* A heartbeat never launches a process. */ }
        }

        static NamedPipeClientStream Connect(string name, int ms)
        {
            var pipe = new NamedPipeClientStream(".", "MofuRun-" + name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try { pipe.Connect(ms); return pipe; }
            catch (TimeoutException) { pipe.Dispose(); return null; }
            catch { pipe.Dispose(); throw; }
        }

        static Task<Reply> Control(string name, string type) => Task.Run(() =>
        {
            using var pipe = Connect(name, 300);
            if (pipe == null) return null;
            using var timeout = new CancellationTokenSource(5000);
            using var cancellation = timeout.Token.Register(pipe.Dispose);
            using var reader = new StreamReader(pipe);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            writer.WriteLine(JsonUtility.ToJson(new Request { type = type }));
            var response = reader.ReadLine();
            if (response == null) throw new IOException("MofuRun サービスから応答がありません。");
            var reply = JsonUtility.FromJson<Reply>(response);
            if (reply.type != "ready" || reply.protocol != Protocol) throw new IOException("サービスの互換性を確認してください。");
            return reply;
        });

        // A connection closed before the first request leaves the service's idle timer untouched.
        internal static Task<bool> Running(string folder) => Task.Run(() =>
        {
            using var pipe = Connect(Identity(folder), 300);
            return pipe != null;
        });

        internal static async Task Stop(string folder)
        {
            string target = Identity(folder);
            var reply = await Control(target, "stop");
            if (reply != null && !reply.stop) throw new IOException("ビルド処理中のため停止できません。");
            if (instance == target) Detach();
        }

        static NamedPipeClientStream Launch(string name, ProcessStartInfo info)
        {
            var pipe = Connect(name, 80);
            if (pipe != null) return pipe;
            info.Arguments = "--service " + name;
            info.WorkingDirectory = Path.GetDirectoryName(info.FileName);
            info.EnvironmentVariables.Remove("ULAC_AVATAR_ID");
            using var child = Process.Start(info);
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < 15)
            {
                pipe = Connect(name, 200);
                if (pipe != null) return pipe;
                if (child.HasExited && child.ExitCode != 0) throw new IOException("MofuRun 起動失敗 " + child.ExitCode);
            }
            throw new TimeoutException("MofuRun サービスの起動がタイムアウトしました。");
        }

        static async Task<FileStream> Acquire(string version, CancellationToken token)
        {
            for (int attempts = 0; ; attempts++)
            {
                try { return Lock(version); }
                catch (IOException) when (attempts < 100) { await Task.Delay(100, token); }
            }
        }

        internal static async Task Run(Request request, float start, float end, CancellationToken token = default)
        {
            string folder = await RuntimeManager.Resolve();
            token.ThrowIfCancellationRequested();
            bool bundled = folder == RuntimeManager.BundledFolder;
            using var guard = bundled ? null : await Acquire(new DirectoryInfo(folder).Parent.Name, token);
            var info = BuildAndTest.Command(folder, request);
            BuildProgress.StartSection("CLI", "ビルド待機中", start);
            if (!RuntimeManager.UseService)
            {
                await BuildProgress.Run(info, start, end, token);
                return;
            }
            var name = Identity(folder);
            using var pipe = await Task.Run(() => Launch(name, info));
            guard?.Dispose();
            token.ThrowIfCancellationRequested();
            instance = name;
            SessionState.SetString(Key, name);
            next = EditorApplication.timeSinceStartup + 300;
            // Drain the pipe off the editor thread. Posting progress in order avoids
            // paying one editor update per line when the service is already warm.
            var progress = new System.Progress<string>(line => BuildProgress.Receive(line, start, end));
            using var cancellation = token.Register(pipe.Dispose);
            Reply reply;
            try { reply = await Task.Run(() => Exchange(pipe, request, progress, token)); }
            catch (Exception) when (token.IsCancellationRequested) { throw new OperationCanceledException(token); }
            BuildProgress.AddDiagnostics(reply.diagnostics?.Trim());
            if (reply.code != 0) throw new IOException("MofuRun ビルド失敗 " + reply.diagnostics);
        }

        static Reply Exchange(NamedPipeClientStream pipe, Request request, IProgress<string> progress, CancellationToken token)
        {
            using var reader = new StreamReader(pipe);
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            request.type = "build";
            request.id = Guid.NewGuid().ToString("N");
            writer.WriteLine(JsonUtility.ToJson(request));
            while (reader.ReadLine() is string line)
            {
                token.ThrowIfCancellationRequested();
                var response = JsonUtility.FromJson<Reply>(line);
                if (string.IsNullOrEmpty(response.type))
                {
                    progress.Report(line);
                    continue;
                }
                if (response.id != request.id) throw new IOException("MofuRun の応答が一致しません。");
                if (response.type == "started" && response.protocol == Protocol) continue;
                if (response.type != "result") throw new IOException("MofuRun のプロトコルが一致しません。");
                return response;
            }
            throw new IOException("MofuRun サービスとの接続が切れました。");
        }
    }
}
#endif
