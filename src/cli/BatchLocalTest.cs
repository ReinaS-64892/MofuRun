// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using static System.IO.Path;

namespace MofuRun;

internal sealed partial class BatchLocalTest
{
    internal const string Usage="""
        MofuRun --batch-local-test DIRECTORY OUTPUT [OPTIONS]
          DIRECTORY                  Unity project or parent of Unity projects
          OUTPUT                     new or existing report outside the projects (skip prior successes)
          --full-scan                also validate model imports on non-avatar prefabs
          --scan-workers N           parallel files (1-64, default: logical CPU count, up to 64)
          --scan-only                discover avatars without building
          --include-sdk-avatars      include bundled SDK samples
          --avatars DIRECTORY        existing Local Test destination (default: auto-detect)
          --no-install               benchmark without installing avatars
          --keep-bundles             also retain private bundles and notices
          --timeout SECONDS          per scan or build attempt (default: 1800)
          --vulkan gpu|lavapipe      prefer system GPU (default) or require Mesa Lavapipe
          --strict-shaders           disable project shaders and preview fallback
          --preview-shaders          skip project shaders and allow previews immediately
          --surface-shaders          compile trusted project shaders and retry earlier previews (default)
          --no-surface-shaders       skip project shaders and retry unsupported materials with previews
          --trace-and-optimize       enable Avatar Optimizer Trace and Optimize
        """;

    internal delegate (int? Code,long Ms) Worker(string[] command,string log,int timeout);
    readonly Worker run;
    readonly string[] cli;
    readonly List<string> flags=new();
    string output,avatars,vulkan="gpu",icd;
    bool scanOnly,fullScan,includeSdk,noInstall,keep,strict;
    int timeout=1800,scanWorkers=LocalTestInventory.DefaultWorkers;
    readonly Dictionary<string,int> failures=new();
    readonly List<long> durations=new();
    long scanMs,buildMs,installMs;
    int assets,empty,errors,candidates,installed,installFailed,retries,recovered,withPreview,withAuthored;

    BatchLocalTest(Worker worker)
    {
        run=worker;
        var assembly=typeof(CommandLine).Assembly;
        cli=System.Reflection.Assembly.GetEntryAssembly()==assembly &&
            GetFileNameWithoutExtension(Environment.ProcessPath)!="dotnet"
            ? [Environment.ProcessPath] : ["dotnet",assembly.Location];
    }

    internal static int MainCommand(string[] args,Worker worker=null)
    {
        if(args is ["--help"] or ["-h"]) { Console.WriteLine(Usage); return 0; }
        try
        {
            if(!OperatingSystem.IsLinux())throw new ArgumentException("Batch Local Test requires Linux.");
            var batch=new BatchLocalTest(worker??Run);
            return batch.Execute(batch.Parse(args));
        }
        catch(ArgumentException e) { Console.Error.WriteLine(e.Message); Console.Error.WriteLine(Usage); return 2; }
        catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }

    static string Env(string name)=>Environment.GetEnvironmentVariable(name);
    static bool Link(string path)=>new DirectoryInfo(path).LinkTarget!=null;
    static string Physical(string path)
    {
        var dir=new DirectoryInfo(path);
        if(dir.Parent==null)return dir.FullName;
        string file=Combine(Physical(dir.Parent.FullName),dir.Name);
        if(!Link(file))return file;
        var target=Directory.ResolveLinkTarget(file,true);
        if(target==null || !target.Exists)throw new ArgumentException("Broken directory link: "+file);
        return Physical(target.FullName);
    }

    string[] Parse(string[] args)
    {
        var paths=new List<string>();
        string shaderMode=null;
        bool trace=false;
        for(int i=0;i<args.Length;i++)
        {
            string Value()=>++i<args.Length && !args[i].StartsWith("--",StringComparison.Ordinal) ? args[i] : throw new ArgumentException("Missing option value.");
            switch(args[i])
            {
                case "--scan-workers":
                    if(!int.TryParse(Value(),out scanWorkers) || scanWorkers is <1 or >64)
                        throw new ArgumentException("Expected --scan-workers between 1 and 64.");
                    break;
                case "--full-scan": fullScan=true; break;
                case "--scan-only": scanOnly=true; break;
                case "--include-sdk-avatars": includeSdk=true; break;
                case "--no-install": noInstall=true; break;
                case "--keep-bundles": keep=true; break;
                case "--avatars": avatars=Value(); break;
                case "--timeout":
                    if(!int.TryParse(Value(),out timeout) || timeout<=0 || timeout>int.MaxValue/1000)
                        throw new ArgumentException("Invalid timeout.");
                    break;
                case "--vulkan": vulkan=Value(); break;
                case "--strict-shaders" or "--preview-shaders" or "--surface-shaders" or "--no-surface-shaders":
                    if(shaderMode!=null)throw new ArgumentException("Choose one batch shader mode.");
                    shaderMode=args[i];
                    break;
                case "--trace-and-optimize": trace=true; break;
                default:
                    if(args[i].StartsWith('-'))throw new ArgumentException("Unknown option: "+args[i]);
                    paths.Add(args[i]); break;
            }
        }
        if(paths.Count!=2 || noInstall && avatars!=null || vulkan is not ("gpu" or "lavapipe"))
            throw new ArgumentException("Invalid batch arguments.");
        shaderMode??="--surface-shaders";
        strict=shaderMode=="--strict-shaders";
        if(shaderMode is "--surface-shaders" or "--preview-shaders")flags.Add("--preview-shaders");
        if(shaderMode=="--surface-shaders")flags.Add(shaderMode);
        if(trace)flags.Add("--trace-and-optimize");
        string input=Physical(paths[0]);
        if(!Directory.Exists(input) || File.Exists(paths[1]) || Link(paths[1]))
            throw new ArgumentException("Expected an existing input and a non-link report directory.");
        output=Physical(paths[1]);
        static bool Project(string path)=>Directory.Exists(Combine(path,"Assets"));
        string[] projects=Project(input)?[input]:Directory.EnumerateDirectories(input)
            .Where(p=>!Link(p) && Project(p)).Order(StringComparer.Ordinal).ToArray();
        static bool Inside(string path,string root)=>path==root || path.StartsWith(root+"/",StringComparison.Ordinal);
        if(projects.Length==0 || projects.Any(p=>Inside(output,p)))
            throw new ArgumentException("Expected projects with Assets and output outside them.");
        if(scanOnly)vulkan=null;
        if(vulkan=="lavapipe")icd=Lavapipe();
        if(scanOnly || noInstall)avatars=null;
        else
        {
            avatars??=Destination();
            if(!Directory.Exists(avatars))throw new ArgumentException("Local Test Avatars directory unavailable: "+avatars);
            avatars=TrimEndingDirectorySeparator(GetFullPath(avatars));
            string destination=Physical(avatars);
            if(projects.Any(p=>Inside(destination,p)) || Inside(destination,output))
                throw new ArgumentException("Choose an Avatars directory outside the projects and report.");
            Console.WriteLine("Local Test Avatars: "+avatars);
        }
        return projects;
    }

    static string Destination()
    {
        if(Env("MOFURUN_AVATARS") is {Length:>0} custom)
            return IsPathFullyQualified(custom)?custom:throw new ArgumentException("MOFURUN_AVATARS must be absolute.");
        const string suffix="AppData/LocalLow/VRChat/VRChat/Avatars";
        if(Env("WINEPREFIX") is {Length:>0} wine)
        {
            string path=Combine(wine,"drive_c/users",Environment.UserName,suffix);
            if(Directory.Exists(path) || Link(path))return path;
        }
        string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var prefixes=new[]{".local/share/Steam",".steam/steam",".var/app/com.valvesoftware.Steam/data/Steam"}
            .Select(s=>Combine(home,s,"steamapps/compatdata/438100/pfx")).ToArray();
        return Combine(prefixes.FirstOrDefault(Directory.Exists)??prefixes[0],"drive_c/users/steamuser",suffix);
    }

    internal static string Lavapipe()
    {
        string file=Env("LAVAPIPE_ICD");
        if(string.IsNullOrEmpty(file))
        {
            var dir=new DirectoryInfo(AppContext.BaseDirectory);
            while(dir!=null && !File.Exists(Combine(dir.FullName,"MofuRun.slnx")))dir=dir.Parent;
            file=new[]{Combine(dir?.FullName??AppContext.BaseDirectory,"obj/lavapipe/lvp_icd.json"),
                "/usr/share/vulkan/icd.d/lvp_icd.json","/usr/share/vulkan/icd.d/lvp_icd.x86_64.json"}.FirstOrDefault(File.Exists);
        }
        if(!File.Exists(file) || file.Contains(':'))
            throw new ArgumentException("Install Mesa Lavapipe (vulkan-swrast or mesa-vulkan-drivers) or set LAVAPIPE_ICD to its JSON file.");
        using var input=File.OpenRead(file);
        return GetFullPath(file);
    }

    internal static (int? Code,long Ms) Run(string[] command,string log,int timeout)
    {
        var timer=Stopwatch.StartNew();
        // Keep stdout and stderr in order on one descriptor. No user input is shell code.
        var info=new ProcessStartInfo("/bin/sh") { UseShellExecute=false };
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add("set -eC; umask 077; ulimit -c 0; exec > \"$1\" 2>&1; shift; exec \"$@\"");
        info.ArgumentList.Add("MofuRun");
        info.ArgumentList.Add(log);
        foreach(string arg in command)info.ArgumentList.Add(arg);
        info.Environment["MOFURUN_DEBUG"]="1";
        using var process=Process.Start(info);
        try
        {
            if(process.WaitForExit(timeout*1000))return (process.ExitCode,timer.ElapsedMilliseconds);
            process.Kill(true);
            process.WaitForExit();
            return (null,timer.ElapsedMilliseconds);
        }
        finally { if(!process.HasExited)process.Kill(true); }
    }

    internal static string Install(string directory,string id,string name,string bundle)
    {
        string label=Regex.Replace(name,@"[<>:""/\\|?*\x00-\x1f\x7f]","_").Trim(' ','.');
        label=string.Concat(label.EnumerateRunes().Take(40));
        string stem=Combine(directory,$"MFR-{id} {(label.Length==0?"Avatar":label)}");
        const string credits=".licenses.txt";
        string stage=Combine(directory,".mofurun-"+Guid.NewGuid().ToString("N"));
        try
        {
            File.Copy(bundle,stage);
            File.Copy(bundle+credits,stage+credits);
            for(int n=1;;n++)
            {
                var file=stem+(n==1?"":$" ({n})")+".vrca";
                if(Path.Exists(file) || Link(file))continue;
                try { File.Move(stage+credits,file+credits); }
                catch(IOException) when(Path.Exists(file+credits) || Link(file+credits)) { continue; }
                try { File.Move(stage,file); return file; }
                catch(IOException)
                {
                    File.Move(file+credits,stage+credits);
                    if(!Path.Exists(file) && !Link(file))throw;
                }
            }
        }
        finally { File.Delete(stage); File.Delete(stage+credits); }
    }
}
