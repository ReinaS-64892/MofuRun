// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using static System.IO.Path;
using Row=System.Collections.Generic.Dictionary<string,object>;

namespace MofuRun;

internal sealed partial class BatchLocalTest
{
    static readonly (string Text,string Category)[] categories=[
        ("No Vulkan device.","vulkan_unavailable"),
        ("Avatar builds require TTCE-Wgpu","ttce_unavailable"),
        ("TexTransTool requires TTCE-Wgpu","ttce_unavailable"),
        ("Install Mesa Lavapipe (vulkan-swrast","lavapipe_unavailable"),
        ("Duplicate asset GUID","duplicate_guid"),
        ("Prefab importer exited with code","importer_failed"),
        ("Invalid Animator key","invalid_animator_key"),
        ("No supported BRP passes","unsupported_shader_pass"),
        ("Key: Animator.settings","duplicate_animator"),
        ("Missing prefab dependency","missing_prefab"),
        ("Circular or excessively deep","prefab_cycle_or_depth"),
        ("requires a Humanoid","missing_humanoid"),
        ("requires a compiled Humanoid","missing_rig"),
        ("requires at least one material","missing_material"),
        ("Unsupported avatar shader","unsupported_shader"),
        ("Animator requires an embedded controller","unembedded_controller"),
        ("Missing playback dependency","missing_playback_dependency"),
        ("Missing menu icon","missing_menu_icon"),
        ("Unresolved source object","unresolved_prefab_object"),
        ("Missing component addition","missing_component_addition"),
        ("Expected a sequence","expected_sequence"),
        ("Missing prefab parent","missing_prefab_parent"),
        ("Native vkd3d build failed","compiler_setup"),
        ("Native vkd3d failed","shader_compiler"),
        ("Unsupported playback script","unsupported_playback_script"),
        ("Unsupported script","unsupported_script"),
        ("FileNotFoundException","missing_file"),
        ("DllNotFoundException","missing_library"),
        ("NotSupportedException","unsupported"),
        ("InvalidDataException","invalid_data"),
        ("NullReferenceException","null_reference"),
        ("ArgumentException","argument"),
        ("InvalidOperationException","invalid_operation"),
        ("IOException","io"),
    ];

    internal static string Reason(int? code,string message)
    {
        if(code==null)return "timeout";
        if(code is >=129 and <=192)return "signal";
        // Recovered missing references are warnings, not the build failure.
        message=Regex.Replace(message,@"(?m)^Warning:[^\n]*","");
        foreach(var (text,category) in categories)
            if(message.Contains(text,StringComparison.Ordinal))return category;
        return "other";
    }

    const string Absolute=@"(?:file:/+|(?<!\w)[a-zA-Z]:[\\/]|\\\\|(?<![\w./])/(?![\s/]))";
    static readonly Regex source=new(@"\bin "+Absolute+@"[^\r\n]*?[\\/]([^\\/\r\n:]+\.cs):line (\d+)");
    static readonly Regex pathPattern=new(Absolute+@"[^\r\n""<>|]*?(?=:line \d+|:\s|['""](?:[\s,;.)]|$)|[""<>|\r\n]|$)");
    static readonly Regex identifier=new(@"(?i)(?:usr|avtr|wrld|grp|file|inst|prnt|prop|authcookie|twofactorcookie)_[a-z0-9_-]+",
        RegexOptions.CultureInvariant);
    internal static string Redact(string line)
    {
        if(line.TrimStart().StartsWith("AdapterInfo {",StringComparison.Ordinal))return "[adapter details omitted]";
        line=source.Replace(line,"in $1:line $2");
        return identifier.Replace(pathPattern.Replace(line,"<path>"),"<vrc-id>");
    }

    static object Adapter(string text)
    {
        using var lines=new StringReader(text);
        while(lines.ReadLine() is {} line)
            if(line.Trim()=="[TTCE-Wgpu] Adapter :")
            {
                var info=lines.ReadLine()??"";
                string Match(string pattern)=>Regex.Match(info,pattern) is {Success:true} m?m.Groups[1].Value:"unknown";
                return new {device=Match("device_type: (DiscreteGpu|IntegratedGpu|VirtualGpu|Cpu|Other),"),
                    backend=Match("backend: (Vulkan|Gl|Metal|Dx12) ")};
            }
        return null;
    }

    static (Dictionary<string,long> Times,string Last) Stages(string file)
    {
        var times=new Dictionary<string,long>();
        string last="startup",previous=null;
        long start=0;
        if(File.Exists(file))
            foreach(var line in File.ReadLines(file))
            {
                if(line.Split(' ',StringSplitOptions.RemoveEmptyEntries) is not [var stage,var value] ||
                    stage is not ("import" or "ndmf" or "materials" or "write" or "end") ||
                    !long.TryParse(value,out long time) || time<0)continue;
                if(previous!=null)times[previous]=time-start;
                previous=stage;
                if(stage!="end")last=stage;
                start=time;
            }
        return (times,last);
    }

    string Private(string file)=>Combine(output,"private",file);
    string Public(string file)=>Combine(output,"public",file);
    // A killed worker can leave an unterminated record. Keep a complete
    // JSON value and discard only an incomplete tail before appending.
    static void FinishLine(FileStream file)
    {
        if(file.Length==0)return;
        long start=file.Length;
        while(start>0)
        {
            file.Position=start-1;
            if(file.ReadByte()=='\n')break;
            start--;
        }
        if(start==file.Length)return;
        file.Position=start;
        try
        {
            using var last=JsonDocument.Parse(file);
            file.WriteByte((byte)'\n');
        }
        catch(JsonException) { file.SetLength(start); }
    }

    sealed record CompletedProject(string Id,List<(string Path,string Id)> Cases);
    Dictionary<(string Path,string Id),string> Previous(FileStream file,Dictionary<string,CompletedProject> completed)
    {
        var passed=new Dictionary<(string,string),string>();
        // A scan row is emitted only after all its inventory and build rows.
        // Even without a summary, only this final row can close a project.
        var pending=new Dictionary<string,List<(string,string)>>();
        var failed=new HashSet<string>();
        file.Position=0;
        using var reader=new StreamReader(file,leaveOpen:true);
        while(reader.ReadLine() is {} line)
        {
            using var doc=JsonDocument.Parse(line);
            var row=doc.RootElement;
            string kind=row.GetProperty("kind").GetString();
            if(kind=="project_skip")continue;
            string pid=row.GetProperty("project").GetString();
            if(kind=="scan")
            {
                pending.Remove(pid,out var cases);
                bool clean=!failed.Remove(pid) && row.GetProperty("status").GetString()=="ok";
                bool Option(string name)=>row.TryGetProperty(name,out var value) && value.GetBoolean();
                string directory=row.GetProperty("directory").GetString();
                completed.Remove(directory);
                if(clean && !Option("scan_only") && Option("full_scan")==fullScan &&
                    Option("include_sdk_avatars")==includeSdk && Regex.IsMatch(pid,@"\A(?:R[0-9]+-)?P[0-9]+\z"))
                    completed[directory]=new(pid,cases??[]);
                continue;
            }
            if(kind is not ("build" or "skip"))
            {
                failed.Add(pid);
                continue;
            }
            var key=(row.GetProperty("path").GetString(),row.GetProperty("avatar").GetProperty("Id").GetString());
            if(!pending.TryGetValue(pid,out var list))pending.Add(pid,list=[]);
            list.Add(key);
            if(kind=="skip")continue;
            if(row.GetProperty("status").GetString()!="ok" ||
                row.TryGetProperty("installed",out var installed) && !installed.GetBoolean())
            {
                failed.Add(pid);
                passed.Remove(key);
                continue;
            }
            // Upgrade old preview results once, including projects that were
            // otherwise complete. Strict successes need no project source.
            if(flags.Contains("--surface-shaders") &&
                row.TryGetProperty("preview_shaders",out var preview) && preview.GetBoolean() &&
                !row.TryGetProperty("surface_attempt",out _) &&
                !(row.TryGetProperty("surface_shaders",out var surface) && surface.GetBoolean()))
            {
                passed.Remove(key);
                continue;
            }
            if(avatars!=null && (!row.TryGetProperty("installed_path",out var path) ||
                GetDirectoryName(path.GetString())!=avatars))continue;
            string id=row.GetProperty("case").GetString();
            if(!Regex.IsMatch(id,@"\A(?:R[0-9]+-)?P[0-9]+-F[0-9]+-A[0-9]+\z"))
                throw new InvalidDataException("Invalid batch case ID in private results.");
            if(keep)
            {
                string bundle=Combine(Private(id[..id.IndexOf("-F",StringComparison.Ordinal)]),id+".vrca");
                if(!File.Exists(bundle) || !File.Exists(bundle+".licenses.txt"))continue;
            }
            passed[key]=id;
        }
        return passed;
    }

    void Share(Row row,string id,string message)
    {
        string name="logs/"+id+".log";
        using var input=new StringReader(message);
        using var log=new StreamWriter(File.Open(Public(name),FileMode.CreateNew,FileAccess.Write));
        while(input.ReadLine() is {} line)log.WriteLine(Redact(line));
        row["diagnostic_log"]=name;
    }

    void Failure(string key)=>failures[key]=failures.GetValueOrDefault(key)+1;

    (Row Report,Row Detail) Build(string project,string folder,Row asset,string id,string path,LocalTestAvatar avatar,bool retry)
    {
        var file=Combine(folder,id);
        var bundle=file+".vrca";
        var credits=bundle+".licenses.txt";
        string suffix=retry?"-preview":"";
        string timings=file+suffix+".timings",log=file+suffix+".log";
        var cmd=new List<string>{"env","ULAC_LOCAL_LZMA=fast","WGPU_BACKEND=vulkan","MFR_PREFER_GPU="+(icd==null?"1":"0")};
        if(icd!=null)cmd.AddRange(["VK_DRIVER_FILES="+icd,"VK_ICD_FILENAMES="+icd]);
        cmd.AddRange(cli);
        cmd.AddRange([path,bundle,"--project",project,"--local-test","--local-test-root",avatar.Id,"--timings",timings]);
        bool surface=!retry && flags.Contains("--surface-shaders");
        cmd.AddRange(flags.Where(flag=>!retry || flag!="--surface-shaders"));
        if(!surface)cmd.Add("--no-surface-shaders");
        if(retry && !flags.Contains("--preview-shaders"))cmd.Add("--preview-shaders");
        var (code,ms)=run(cmd.ToArray(),log,timeout);
        buildMs+=ms;
        var (times,last)=Stages(timings);
        bool ok=code==0 && new FileInfo(bundle) is {Exists:true,Length:>0} && new FileInfo(credits) is {Exists:true,Length:>0};
        string message=File.ReadAllText(log);
        var previews=Regex.Matches(message,@"(?m)^Local Test shader preview (?:particle|surface) GUID ([a-f0-9]{32}|unknown) ");
        var authored=Regex.Match(message,@"(?m)^Local Test compiled authored shader effects for (\d+) material");
        var invalid=Regex.Match(message,@"(?m)^Local Test omitted (\d+) invalid D3D11 shader jobs");
        var row=new Row(asset) {
            ["invalid_shader_jobs"]=int.TryParse(invalid.Groups[1].Value,out var omitted)?omitted:0,
            ["kind"]="build",["case"]=id,["ms"]=ms,["stages_ms"]=times,["status"]=ok?"ok":"failed",
            ["adapter"]=Adapter(message),["preview_shaders"]=retry || flags.Contains("--preview-shaders"),
            ["surface_shaders"]=surface,
            ["preview_materials"]=previews.Count,
            ["preview_shader_guids"]=previews.Select(m=>m.Groups[1].Value).Distinct().ToArray(),
            ["authored_materials"]=int.TryParse(authored.Groups[1].Value,out var count)?count:0,
            ["missing_controllers"]=Regex.Count(message,"Avatar preview resolved missing Animator controller ")
        };
        var detail=new Row { ["path"]=path,["avatar"]=avatar,["exit_code"]=code,["log"]=log,["command"]=cmd };
        bool fallback=false,retain=keep;
        if(!ok)
        {
            string reason=code==0?"missing_output":Reason(code,message);
            row["stage"]=last;
            row["reason"]=reason;
            fallback=!retry && !strict && last=="materials" && (surface
                ? reason=="shader_compiler"
                : !(bool)row["preview_shaders"] && reason=="unsupported_shader");
            if(!fallback)Failure(last+"/"+reason);
        }
        else
        {
            durations.Add(ms);
            if(previews.Count>0)withPreview++;
            if((int)row["authored_materials"]>0)withAuthored++;
            if(retry)recovered++;
            if(avatars!=null)
            {
                var timer=Stopwatch.StartNew();
                try
                {
                    detail["installed_path"]=Install(avatars,id,avatar.Name,bundle);
                    row["installed"]=true;
                    installed++;
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException)
                {
                    retain=true;
                    detail["install_error"]=e.Message;
                    detail["retained_path"]=bundle;
                    row["installed"]=false;
                    installFailed++;
                    Failure("install/io");
                    Console.WriteLine($"{id} Local Test install failed, retained private bundle");
                }
                long elapsed=timer.ElapsedMilliseconds;
                row["install_ms"]=elapsed;
                installMs+=elapsed;
            }
        }
        foreach(var pair in row)detail.Add(pair.Key,pair.Value);
        Share(row,id+(fallback?(surface?"-surface":"-strict"):""),message);
        if(!retain || fallback) { File.Delete(bundle); File.Delete(credits); }
        if(!fallback)return (row,detail);
        retries++;
        Console.WriteLine($"{id} retrying with --preview-shaders");
        var result=Build(project,folder,asset,id,path,avatar,true);
        string attempt=surface?"surface_attempt":"strict_attempt";
        result.Report[attempt]=row;
        result.Detail[attempt]=detail;
        return result;
    }

    // The inventory also serves as the queue. A slow build cannot block the
    // scanner. Consume only complete UTF-8 records, even across short reads.
    static IEnumerable<LocalTestInventory> Follow(string path,Task<(int? Code,long Ms)> scan)
    {
        while(!scan.IsCompleted && !File.Exists(path))scan.Wait(50);
        if(!File.Exists(path))yield break;
        using var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        using var reader=new StreamReader(file);
        var partial=new StringBuilder();
        var buffer=new char[8192];
        while(true)
        {
            bool finished=scan.IsCompleted;
            int count=reader.Read(buffer,0,buffer.Length);
            if(count==0)
            {
                if(finished)break;
                scan.Wait(50);
                continue;
            }
            int start=0;
            for(int i=0;i<count;i++)
            {
                if(buffer[i]!='\n')continue;
                partial.Append(buffer,start,i-start);
                yield return JsonSerializer.Deserialize<LocalTestInventory>(partial.ToString());
                partial.Clear();
                start=i+1;
            }
            partial.Append(buffer,start,count-start);
        }
        // A killed scanner may leave an incomplete final record.
        if(partial.Length!=0 && scan.GetAwaiter().GetResult().Code==0)
            yield return JsonSerializer.Deserialize<LocalTestInventory>(partial.ToString());
    }

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    int Execute(string[] projects)
    {
        var timer=Stopwatch.StartNew();
        const UnixFileMode mode=UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute;
        Directory.CreateDirectory(output,mode);
        bool resume=Directory.EnumerateFileSystemEntries(output).Any();
        string history=Private("results.jsonl"),shared=Public("results.jsonl"),summaryFile=Public("summary.json");
        if(resume && (Link(Combine(output,"private")) || Link(Combine(output,"public")) || Link(Public("logs")) ||
            Link(history) || Link(shared) || Link(summaryFile) ||
            !File.Exists(history) || !File.Exists(shared) || !Directory.Exists(Public("logs"))))
            throw new ArgumentException("Expected an empty directory or an existing batch report with public and private results.");
        Directory.CreateDirectory(Private(""),mode);
        Directory.CreateDirectory(Public("logs"),mode);
        // Hold the private ledger exclusively for the entire run, including discovery.
        var open=resume?FileMode.Open:FileMode.CreateNew;
        using var ledger=File.Open(history,open,FileAccess.ReadWrite,FileShare.None);
        using var published=File.Open(shared,open,FileAccess.ReadWrite,FileShare.Read);
        FinishLine(ledger);
        FinishLine(published);
        var completed=new Dictionary<string,CompletedProject>(StringComparer.Ordinal);
        var passed=Previous(ledger,completed);
        int skippedProjects=0;
        int runNumber=resume?2:1,skipped=0;
        string prefix=resume?$"R{runNumber:D4}-":"";
        while(Path.Exists(Private(prefix+"P0001")) || Link(Private(prefix+"P0001")) ||
            File.Exists(Public($"summary-before-R{runNumber:D4}.json")))
            prefix=$"R{++runNumber:D4}-";
        if(File.Exists(summaryFile))File.Move(summaryFile,Public($"summary-before-R{runNumber:D4}.json"));
        using var results=new StreamWriter(published){AutoFlush=true};
        using var details=new StreamWriter(ledger){AutoFlush=true};
        void Emit(Row report,Row detail)
        {
            results.WriteLine(JsonSerializer.Serialize(report));
            details.WriteLine(JsonSerializer.Serialize(detail));
        }
        for(int i=0;i<projects.Length;i++)
        {
            string pid=prefix+$"P{i+1:D4}",project=projects[i],folder=Private(pid);
            if(Path.Exists(folder) || Link(folder))throw new IOException("Report folder already exists: "+folder);
            Directory.CreateDirectory(folder,mode);
            if(!scanOnly && completed.TryGetValue(project,out var prior) && prior.Cases.All(passed.ContainsKey))
            {
                skippedProjects++;
                skipped+=prior.Cases.Count;
                candidates+=prior.Cases.Count;
                var skip=new Row { ["project"]=pid,["kind"]="project_skip",["status"]="skipped",
                    ["previous_project"]=prior.Id,["candidates"]=prior.Cases.Count };
                Emit(skip,new Row(skip){["directory"]=project});
                Console.WriteLine($"{pid} skipped ({i+1}/{projects.Length}, passed {prior.Id})");
                continue;
            }
            string inventory=Combine(folder,"inventory.jsonl"),log=Combine(folder,"scan.log");
            Console.WriteLine($"{pid} scanning ({i+1}/{projects.Length})");
            var scan=new List<string>(cli) { "--scan-local-test",project,inventory };
            scan.AddRange(["--scan-workers",scanWorkers.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            if(fullScan)scan.Add("--full-scan");
            if(includeSdk)scan.Add("--include-sdk-avatars");
            var scanning=Task.Run(()=>run(scan.ToArray(),log,timeout));
            int index=0;
            try
            {
                foreach(var item in Follow(inventory,scanning))ProcessAsset(item);
            }
            finally { scanning.GetAwaiter().GetResult(); }
            var (code,ms)=scanning.Result;
            scanMs+=ms;
            var scanRow=new Row { ["project"]=pid,["kind"]="scan",["ms"]=ms,["status"]=code==0?"ok":"failed" };
            var message=File.ReadAllText(log);
            if(code!=0)
            {
                var reason=Reason(code,message);
                scanRow["reason"]=reason;
                errors++;
                Failure("scan/"+reason);
            }
            var scanDetail=new Row(scanRow){["directory"]=project,["exit_code"]=code,
                ["scan_only"]=scanOnly,["full_scan"]=fullScan,["include_sdk_avatars"]=includeSdk};
            Share(scanRow,pid,message);
            Emit(scanRow,scanDetail);

            void ProcessAsset(LocalTestInventory item)
            {
                assets++;
                string aid=$"{pid}-F{++index:D5}";
                var asset=new Row { ["project"]=pid,["asset"]=aid,
                    ["source"]=item.Path.EndsWith(".unity",StringComparison.OrdinalIgnoreCase)?"scene":"prefab" };
                if(item.Error!=null)
                {
                    errors++;
                    string reason=Reason(1,item.Error);
                    Failure("scan/"+reason);
                    var error=new Row(asset){["kind"]="asset",["status"]="failed",["reason"]=reason};
                    var detail=new Row(error){["path"]=item.Path,["error"]=item.Error};
                    Share(error,aid,item.Error);
                    Emit(error,detail);
                    return;
                }
                if(item.Avatars.Length==0)empty++;
                for(int a=0;a<item.Avatars.Length;a++)
                {
                    candidates++;
                    string id=$"{aid}-A{a+1:D3}";
                    var avatar=item.Avatars[a];
                    if(scanOnly)
                    {
                        var candidate=new Row(asset){["kind"]="candidate",["case"]=id};
                        Emit(candidate,new Row(candidate){["path"]=item.Path,["avatar"]=avatar});
                        continue;
                    }
                    if(passed.TryGetValue((item.Path,avatar.Id),out string previous))
                    {
                        skipped++;
                        var skip=new Row(asset){["kind"]="skip",["case"]=id,["status"]="skipped",["previous_case"]=previous};
                        Emit(skip,new Row(skip){["path"]=item.Path,["avatar"]=avatar});
                        Console.WriteLine($"{id} skipped (passed {previous})");
                        continue;
                    }
                    Console.WriteLine($"{id} building");
                    var (row,detail)=Build(project,folder,asset,id,item.Path,avatar,false);
                    Emit(row,detail);
                    Console.WriteLine($"{id} {row["status"]} {row["ms"]} ms {row.GetValueOrDefault("reason")}");
                }
            }
        }
        int builds=scanOnly?0:candidates-skipped;
        var summary=new Row {
            ["run"]=runNumber,["skipped"]=skipped,
            ["projects"]=projects.Length,["skipped_projects"]=skippedProjects,["assets"]=assets,["without_avatar"]=empty,["scan_errors"]=errors,
            ["candidates"]=candidates,["scan_only"]=scanOnly,["builds"]=builds,["include_sdk_avatars"]=includeSdk,["scan_workers"]=scanWorkers,["full_scan"]=fullScan,
            ["succeeded"]=durations.Count,["failed"]=builds-durations.Count,["compression"]="lzma-fast",
            ["installed"]=installed,["install_failed"]=installFailed,["install_ms"]=installMs,["shader_retries"]=retries,
            ["with_preview_materials"]=withPreview,["with_authored_materials"]=withAuthored,
            ["recovered_with_preview"]=recovered,["strict_shaders"]=strict,["elapsed_ms"]=timer.ElapsedMilliseconds,
            ["scan_ms"]=scanMs,["build_ms"]=buildMs,["failures"]=failures,["flags"]=flags,["timeout_seconds"]=timeout,
            ["vulkan"]=vulkan,["import_cache"]=Env("MFR_IMPORT_CACHE")!="0",["shader_cache"]=Env("ULAC_SHADER_CACHE")!="0"
        };
        int count=durations.Count;
        if(count>0)
        {
            durations.Sort();
            summary["success_ms"]=new { median=(durations[(count-1)/2]+durations[count/2])/2.0,
                p95=durations[(int)Math.Ceiling(.95*count)-1],max=durations[^1] };
        }
        var report=JsonSerializer.Serialize(summary,new JsonSerializerOptions { WriteIndented=true });
        using var file=new StreamWriter(File.Open(summaryFile,FileMode.CreateNew,FileAccess.Write));
        file.WriteLine(report);
        Console.WriteLine(report);
        return failures.Count>0 || candidates==0 ? 1 : 0;
    }
}
