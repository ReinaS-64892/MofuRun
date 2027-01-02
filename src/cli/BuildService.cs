// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MofuRun;

// One connection per request. Only the owning thread may enter the NDMF build loop.
internal sealed class BuildService
{
    const int Protocol = 1;
    sealed record Request(int protocol, string type, string id, string project, string input, string output, string mode, string blueprint, string target = null,
        bool allowUnsupportedComponents = false);
    sealed record Job(Request Request, StreamWriter Writer, TaskCompletionSource Done);
    readonly BlockingCollection<Job> jobs = new(64);
    readonly CancellationTokenSource stopping = new();
    readonly object gate = new();
    long lastActivity = Stopwatch.GetTimestamp();
    int outstanding;

    internal static int Run(string instance, TimeSpan idle)
    {
        if (instance.Length is < 1 or > 64 || !System.Text.RegularExpressions.Regex.IsMatch(instance, @"\A[a-zA-Z0-9_-]+\z"))
            return 2;
        string name = "MofuRun-" + instance;
        using var owner = new Mutex(true, name, out bool created);
        if (!created) return 0;
        try { return new BuildService().Listen(name, idle); }
        finally { owner.ReleaseMutex(); }
    }

    int Listen(string name, TimeSpan idle)
    {
        var listener = Accept(name);
        try
        {
            while (!stopping.IsCancellationRequested)
            {
                if (listener.IsFaulted) listener.GetAwaiter().GetResult();
                if (jobs.TryTake(out var job, 250))
                {
                    try { Build(job); }
                    catch (IOException) { } // Editor disconnected during a build.
                    finally
                    {
                        lock (gate)
                        {
                            outstanding--;
                            lastActivity = Stopwatch.GetTimestamp();
                        }
                        job.Done.TrySetResult();
                    }
                }
                lock (gate)
                    if (outstanding == 0 && Stopwatch.GetElapsedTime(lastActivity) > idle) stopping.Cancel();
            }
            return 0;
        }
        finally
        {
            stopping.Cancel();
            try { listener.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { }
        }
    }

    async Task Accept(string name)
    {
        while (!stopping.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try { await pipe.WaitForConnectionAsync(stopping.Token); }
            catch { pipe.Dispose(); throw; }
            _ = Serve(pipe);
        }
    }

    async Task Serve(NamedPipeServerStream pipe)
    {
        try
        {
            using (pipe)
            using (var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true))
            using (var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true })
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                var line = await reader.ReadLineAsync(timeout.Token);
                if (line == null) return;
                var request = JsonSerializer.Deserialize<Request>(line);
                if (request == null || request.protocol != Protocol)
                {
                    writer.WriteLine(JsonSerializer.Serialize(new { type = "incompatible", protocol = Protocol }));
                    return;
                }
                TaskCompletionSource done = null;
                bool stop = false;
                lock (gate)
                {
                    if (stopping.IsCancellationRequested) return;
                    switch (request.type)
                    {
                        case "heartbeat":
                            lastActivity = Stopwatch.GetTimestamp();
                            break;
                        case "stop":
                            stop = outstanding == 0;
                            break;
                        case "build":
                            done = new(TaskCreationOptions.RunContinuationsAsynchronously);
                            if (!jobs.TryAdd(new Job(request, writer, done))) throw new IOException("Queue full");
                            outstanding++;
                            lastActivity = Stopwatch.GetTimestamp();
                            break;
                        default: return;
                    }
                    if (done == null)
                    {
                        writer.WriteLine(JsonSerializer.Serialize(new { type = "ready", protocol = Protocol, pid = Environment.ProcessId, stop }));
                        if (stop) stopping.Cancel();
                    }
                }
                if (done != null) await done.Task;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or OperationCanceledException or ObjectDisposedException) { }
    }

    readonly AvatarImportCache imports = ImportMemory();

    static AvatarImportCache ImportMemory()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("MFR_IMPORT_MEMORY_MB"), out var mb) || mb < 0)
            return new AvatarImportCache();
        return mb == 0 ? null : new AvatarImportCache((long)mb << 20);
    }

    void Build(Job job)
    {
        var (r, writer, _) = job;
        writer.WriteLine(JsonSerializer.Serialize(new { type = "started", r.id, protocol = Protocol }));
        var previous = Console.Error;
        using var log = new StringWriter();
        int code = 1;
        try
        {
            if (!Path.IsPathFullyQualified(r.input) || !Path.IsPathFullyQualified(r.output) ||
                !Path.IsPathFullyQualified(r.project) || !Directory.Exists(r.project))
                throw new ArgumentException("Expected absolute input, output and project paths.");
            var target = CommandLine.ParseTarget(r.target ?? "pc") ?? throw new ArgumentException("Unknown build target.");
            var options = new AvatarBuildOptions
            {
                ProjectDirectory = r.project,
                Imports = imports,
                Target = target,
                AllowUnsupportedComponents = r.allowUnsupportedComponents,
                LocalTest = r.mode == "local-test",
                AvatarBundle = r.mode switch
                {
                    "build" or "local-test" => null,
                    "avatar-build" => AvatarBundleOptions.Assigned(r.blueprint),
                    _ => throw new ArgumentException("Unknown build mode")
                },
                SurfaceShaders = target == AvatarBuildTarget.PC && r.mode != "build"
            };
            Console.SetError(log);
            code = CommandLine.Execute(r.input, r.output, options, true, null, writer);
        }
        catch (Exception e) { log.WriteLine(e.Message); }
        finally { Console.SetError(previous); }
        writer.WriteLine(JsonSerializer.Serialize(new { type = "result", r.id, code, diagnostics = log.ToString() }));
    }
}
