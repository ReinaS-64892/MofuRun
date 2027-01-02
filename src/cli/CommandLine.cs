// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

[assembly: TypeForwardedTo(typeof(MofuRun.TexTransToolPsdImporter))]

namespace MofuRun;

internal static class CommandLine
{
    sealed record ToolTiming(string name, int passes, double milliseconds);

    const string Usage="""
        MofuRun INPUT.ulac OUTPUT.ulac [PLATFORM] [OPTIONS]
        MofuRun INPUT.prefab OUTPUT.vrca --project PROJECT --local-test [OPTIONS]
        MofuRun INPUT.prefab OUTPUT.vrca --project PROJECT --avatar-check [OPTIONS]
        MofuRun --batch-local-test DIRECTORY OUTPUT [OPTIONS]  (see --batch-local-test --help)
        MofuRun --scan-local-test PROJECT INVENTORY.jsonl [--include-sdk-avatars] [--scan-workers N] [--full-scan]
        MofuRun --service INSTANCE  (user-local JSON Lines pipe)
        MofuRun --list-components
        MofuRun --print-trace-settings

        Input and output use Unilacrum ScenePackages by default. OUTPUT must be a new file.
        The avatar selects the platform by default. Common platform IDs are
        nadena.dev.ndmf.generic and nadena.dev.ndmf.vrchat.avatar3.
        Android .vrca supports SDK Mobile Toon Standard, Toon Lit, MatCap Lit, Diffuse, Bumped Diffuse and Standard Lite.
        iOS .vrca supports experimental Metal passes for SDK Mobile Toon Lit and Diffuse.

        --project DIRECTORY     Resolve .meta GUIDs in Assets and Packages, also accepts INPUT.prefab
        --assets DIRECTORY      Resolve dependencies using .meta GUIDs below DIRECTORY
        --build-target TARGET   Set the SDK build target to pc (default), android or ios
        --sync-from PRIMARY     Read MA Sync Parameter Sequence from a primary .ulac (Legacy build)
        --trace-and-optimize    Add AAO Trace and Optimize if absent on the root
        --trace-settings FILE   Add or override Trace and Optimize settings using JSON
        --print-trace-settings  Print AAO component defaults as editable JSON
        --progress-jsonl        Stream stage, detail and estimated progress (0..1) on stdout
        --timings FILE          Write stage start times in milliseconds to a new file
        --local-test-root ID    Select a scanned avatar in a project prefab or .unity scene
        --local-test            Build a Humanoid for Local Test (requires --project)
                                Use OUTPUT.android.vrca with --build-target android
        --avatar-check          Verify packaging offline with an empty blueprint and no Local Test marker
        --avatar-build          Package an existing avatar matching ULAC_AVATAR_ID offline, never uploads
        --preview-shaders       Allow shader approximations for --local-test or --avatar-check
        --surface-shaders       Compile trusted project shaders (default for Local Test)
        --no-surface-shaders    Disable generic project shader compilation for Local Test
        --allow-unsupported-components  Treat unsupported avatar components as missing scripts
        --project-components    Convert supported raw components to player snapshots
        --aao-settings FILE     Use ignored script references from AvatarOptimizerSettings.asset
        --aao-trace AREAS       Log AAO decisions on stderr (All or comma-separated names)
                                TraceAndOptimizeDecision,OptimizeTexture,AnimatorParser,
                                OptimizationMetrics,ApplyObjectMapping,BuildObjectMapping,Assertions
        --dump-aao              Print AAO settings, animation and GC diagnostics as JSON on stdout
        --dump-reactive         Print MA reactive diagnostics as JSON on stdout
        --list-components       List build script GUIDs and component types
        --help                  Print this help
        """;

    public static int Main(string[] args)
    {
        if(args is ["--runtime-info"])
        {
            Console.WriteLine($"{Environment.Version} {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
            return 0;
        }
        if(args is ["--service",var instance])return BuildService.Run(instance,TimeSpan.FromMinutes(10));
        if(args is ["--inventory-import",var sourcePath,var sourceGuid])return InventoryImporter.Write(sourcePath,sourceGuid);
        if(args is ["--batch-local-test",.. var batch])return BatchLocalTest.MainCommand(batch);
        if(args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Usage);
            return 0;
        }
        if(args is ["--print-trace-settings"])
        {
            Console.WriteLine(AvatarBuilder.DefaultTraceSettings());
            return 0;
        }
        if(args is ["--list-components"])
        {
            foreach(var (guid,name) in AvatarBuilder.BuildScripts)Console.WriteLine($"{guid}\t{name}");
            return 0;
        }
        if(args is ["--scan-local-test",var directory,var inventory,.. var extra])
        {
            bool sdk=false,fullScan=false;
            int workers=LocalTestInventory.DefaultWorkers;
            for(int i=0;i<extra.Length;i++)
            {
                if(extra[i]=="--include-sdk-avatars" && !sdk)sdk=true;
                else if(extra[i]=="--full-scan" && !fullScan)fullScan=true;
                else if(extra[i]=="--scan-workers" && i+1<extra.Length &&
                    int.TryParse(extra[++i],out int count) && count is >=1 and <=64)workers=count;
                else return InvalidArguments();
            }
            try
            {
                using var output=new System.IO.StreamWriter(System.IO.File.Open(inventory,System.IO.FileMode.CreateNew,System.IO.FileAccess.Write,System.IO.FileShare.Read));
                output.AutoFlush=true;
                foreach(var item in LocalTestInventory.Scan(directory,sdk,workers,fullScan,new InventoryImporter()))
                    output.WriteLine(System.Text.Json.JsonSerializer.Serialize(item));
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
        string localRoot=null,timings=null;
        bool progress=false,trace=false,projection=false,dump=false,dumpAao=false,project=false,localTest=false,previewShaders=false;
        bool allowUnsupportedComponents=false;
        bool? surfaceShaders=null;
        bool? check=null;
        string areas=null;
        AvatarBuildTarget? target=null;
        string assets=null,syncFile=null,optimizerSettings=null,traceSettings=null;
        var paths=new List<string>();
        for(int i=0;i<args.Length;i++)
        {
            switch(args[i])
            {
                case "--trace-and-optimize" when !trace:trace=true;break;
                case "--progress-jsonl" when !progress:progress=true;break;
                case "--timings" when timings==null && i+1<args.Length:timings=args[++i];break;
                case "--local-test-root" when localRoot==null && i+1<args.Length:localRoot=args[++i];break;
                case "--local-test" when !localTest:localTest=true;break;
                case "--avatar-check" when check==null:check=true;break;
                case "--avatar-build" when check==null:check=false;break;
                case "--preview-shaders" when !previewShaders:previewShaders=true;break;
                case "--surface-shaders" when surfaceShaders==null:surfaceShaders=true;break;
                case "--no-surface-shaders" when surfaceShaders==null:surfaceShaders=false;break;
                case "--allow-unsupported-components" when !allowUnsupportedComponents:allowUnsupportedComponents=true;break;
                case "--project-components" when !projection:projection=true;break;
                case "--dump-aao" when !dump && !dumpAao:dumpAao=true;break;
                case "--dump-reactive" when !dump && !dumpAao:dump=true;break;
                case "--build-target" when target==null && i+1<args.Length:
                    target=ParseTarget(args[++i]);
                    if(target==null)return InvalidArguments();
                    break;
                case "--sync-from" when syncFile==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    syncFile=args[++i];
                    break;
                case "--trace-settings" when traceSettings==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    traceSettings=args[++i];
                    break;
                case "--aao-settings" when optimizerSettings==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    optimizerSettings=args[++i];
                    break;
                case "--aao-trace" when areas==null && i+1<args.Length:
                    areas=args[++i];
                    break;
                case "--project" when assets==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    project=true;
                    assets=args[++i];
                    break;
                case "--assets" when assets==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    assets=args[++i];
                    break;
                default:
                    if(args[i].StartsWith("--",StringComparison.Ordinal))return InvalidArguments();
                    paths.Add(args[i]);
                    break;
            }
        }
        if(paths.Count is <2 or >3 || surfaceShaders==false && !localTest)return InvalidArguments();
        if(progress && (dump || dumpAao))return InvalidArguments();
        AvatarBundleOptions avatar=null;
        try
        {
            if(check==true)avatar=AvatarBundleOptions.Check(Environment.GetEnvironmentVariable("ULAC_CHECK_CONTAINER_ID"));
            if(check==false)avatar=AvatarBundleOptions.Assigned(Environment.GetEnvironmentVariable("ULAC_AVATAR_ID"));
        }
        catch(ArgumentException e)
        {
            Console.Error.WriteLine((check==true?"ULAC_CHECK_CONTAINER_ID":"ULAC_AVATAR_ID")+" - "+e.Message);
            return 2;
        }
        var options = new AvatarBuildOptions
        {
            Platform = paths.Count == 3 ? paths[2] : null,
            Target = target ?? AvatarBuildTarget.PC,
            ProjectDirectory = project ? assets : null,
            AssetDirectory = project ? null : assets,
            SyncFrom = syncFile,
            TraceAndOptimize = trace,
            TraceSettings = traceSettings,
            OptimizerSettings = optimizerSettings,
            TraceAreas = areas,
            ProjectComponents = projection,
            LocalTest = localTest,
            AllowUnsupportedComponents = allowUnsupportedComponents,
            LocalTestRoot = localRoot,
            AvatarBundle = avatar,
            PreviewShaders = previewShaders,
            SurfaceShaders = surfaceShaders ?? (localTest && (target ?? AvatarBuildTarget.PC) == AvatarBuildTarget.PC),
            Dump = dump ? AvatarBuildDump.ReactiveObjects :
                dumpAao ? AvatarBuildDump.AvatarOptimizer : AvatarBuildDump.None
        };
        try { options.Validate(); }
        catch (ArgumentException) { return InvalidArguments(); }

        static int InvalidArguments()
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        return Execute(paths[0],paths[1],options,progress,timings,Console.Out);
    }

    internal static AvatarBuildTarget? ParseTarget(string value) => value.ToLowerInvariant() switch
    {
        "pc"=>AvatarBuildTarget.PC,
        "android"=>AvatarBuildTarget.Android,
        "ios"=>AvatarBuildTarget.IOS,
        _=>null
    };

    internal static int Execute(string input,string destination,AvatarBuildOptions options,bool progress,
        string timings,System.IO.TextWriter stdout)
    {
        var previous=Console.Out;
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        var tools=new Dictionary<string,ToolTiming>();
        void RecordPass(string name,double milliseconds)
        {
            var prior=tools.GetValueOrDefault(name);
            tools[name]=new ToolTiming(name,(prior?.passes??0)+1,(prior?.milliseconds??0)+milliseconds);
        }

        float last=0;
        void Report(string stage,string detail,float progress)
        {
            last=progress;
            double elapsedMs=elapsed.Elapsed.TotalMilliseconds;
            stdout.WriteLine(stage is "Complete" or "Failed"
                ? System.Text.Json.JsonSerializer.Serialize(new {stage,detail,progress,elapsedMs,tools=tools.Values})
                : System.Text.Json.JsonSerializer.Serialize(new {stage,detail,progress,elapsedMs}));
            stdout.Flush();
        }
        try
        {
            if(progress)
            {
                // Reserve stdout for the event stream even when a plugin writes to Console.
                Console.SetOut(Console.Error);
                options=options with { Progress=Report, NdmfPassCompleted=RecordPass };
            }
            using var output=timings==null ? null : new System.IO.StreamWriter(
                System.IO.File.Open(timings,System.IO.FileMode.CreateNew,System.IO.FileAccess.Write)) { AutoFlush=true };
            var timer=System.Diagnostics.Stopwatch.StartNew();
            void Mark(string stage)=>output?.WriteLine(FormattableString.Invariant($"{stage} {timer.ElapsedMilliseconds}"));
            if(output!=null)options=options with { StageStarted=Mark };
            string json;
            try { json=AvatarBuilder.Build(input,destination,options); }
            finally { Mark("end"); }
            if(json!=null)Console.WriteLine(json);
            return 0;
        }
        catch (Exception ex)
        {
            if(progress)Report("Failed",ex.Message,last);
            Console.Error.WriteLine(Environment.GetEnvironmentVariable("MOFURUN_DEBUG") == "1" ? ex.ToString() : ex.Message);
            return 1;
        }
        finally { if(progress)Console.SetOut(previous); }
    }
}
