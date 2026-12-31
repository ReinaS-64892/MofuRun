// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using MofuRun;
using static System.IO.Path;

internal static class BatchLocalTestTests
{
    internal static void Verify(Action<bool,string> check)
    {
        if(!OperatingSystem.IsLinux())return;
        var temp=Directory.CreateTempSubdirectory();
        var stdout=Console.Out;
        var stderr=Console.Error;
        try
        {
            Console.SetOut(TextWriter.Null);
            Console.SetError(TextWriter.Null);
            string root=temp.FullName;
            string project=temp.CreateSubdirectory("secret/Assets").Parent.FullName;
            string avatars=temp.CreateSubdirectory("Avatars").FullName;
            string broken=Combine(root,"broken");
            Directory.CreateSymbolicLink(broken,Combine(root,"missing"));
            string output=Combine(root,"report");
            check(CommandLine.Main(["--batch-local-test",project,output,"--avatars",broken])==2 &&
                !Directory.Exists(output) && !Directory.Exists(Combine(root,"missing")),"Reject missing Avatars target");
            check(CommandLine.Main(["--batch-local-test",project,Combine(project,"out"),"--scan-only"])==2,
                "Reject report inside a project");
            check(CommandLine.Main(["--batch-local-test",project,output,"--scan-only","--strict-shaders","--preview-shaders"])==2,
                "Reject conflicting shader flags");
            check(CommandLine.Main(["--batch-local-test",project,output,"--scan-workers","0"])==2 &&
                CommandLine.Main(["--scan-local-test",project,output,"--scan-workers","65"])==2 &&
                !File.Exists(output) && !Directory.Exists(output),"Validate scan concurrency before creating output");
            foreach(string path in new[]{"/home/secret/file","/tmp/with spaces/secret",@"C:\secret\file",
                @"\\server\share\secret","file:///secret/file"})
                check(BatchLocalTest.Redact($"Missing '{path}' (error)")=="Missing '<path>' (error)","Redact "+path);
            check(BatchLocalTest.Redact("NDMF / Optimize Root/Body")=="NDMF / Optimize Root/Body" &&
                BatchLocalTest.Redact("https://host/AVTR_1234-abcd?user=usr_secret")=="https://host/<vrc-id>?user=<vrc-id>",
                "Keep relative paths and mask identifiers");
            check(BatchLocalTest.Reason(1,"Warning: Missing prefab dependency x.\nInvalidDataException: Invalid Animator key.")=="invalid_animator_key" &&
                BatchLocalTest.Reason(1,"Warning: Missing prefab dependency x.\nInvalidDataException: malformed")=="invalid_data",
                "Recovered dependencies do not obscure the final exception");
            check(BatchLocalTest.Reason(1,"No Vulkan device. Install Mesa Lavapipe")=="vulkan_unavailable" &&
                BatchLocalTest.Reason(1,"TexTransTool requires TTCE-Wgpu")=="ttce_unavailable" &&
                BatchLocalTest.Reason(1,"InvalidDataException: Unsupported playback script")=="unsupported_playback_script" &&
                BatchLocalTest.Reason(1,"Animator requires an embedded controller")=="unembedded_controller","Batch diagnostics");
            check(BatchLocalTest.Run(["sleep","5"],Combine(root,"timeout.log"),1).Code==null,"Kill timed out process");

            int scans=0;
            bool rejectShader=false,sdk=false,failInstall=false,reorder=false,onlyPassed=false;
            var attempts=new System.Collections.Generic.List<string>();
            using var started=new System.Threading.ManualResetEventSlim();
            (int?,long) Worker(string[] cmd,string log,int timeout)
            {
                File.WriteAllText(log,"[NDMF] Warning (Root/Body) avtr_secret in /secret/My Project/Source.cs:line 42\n");
                int scan=Array.IndexOf(cmd,"--scan-local-test");
                if(scan>=0)
                {
                    scans++;
                    check(cmd[Array.IndexOf(cmd,"--scan-workers")+1]=="3","Forward scan concurrency");
                    check(cmd.Contains("--full-scan")==sdk,"Forward full scan switch");
                    check(cmd.Contains("--include-sdk-avatars")==sdk,"Forward SDK opt-in");
                    using var writer=File.CreateText(cmd[scan+2]);
                    void Inventory(string path,string error,params LocalTestAvatar[] items)=>
                        writer.WriteLine(JsonSerializer.Serialize(new LocalTestInventory(path,items,error)));
                    if(onlyPassed)
                    {
                        Inventory("/secret/secret.unity",null,new LocalTestAvatar("2","secret"));
                        return (0,10);
                    }
                    if(reorder)Inventory("extra.prefab",null);
                    Inventory("bad.prefab","Broken /secret/asset: usr_secret");
                    Inventory("empty.prefab",null);
                    if(reorder)Inventory("/secret/secret.unity",null,new("2","secret"),new("1","secret"),new("0","secret"),new("3","secret"));
                    else Inventory("/secret/secret.unity",null,new("0","secret"),new("1","secret"),new("2","secret"));
                    // Keep the scan open halfway through the last record.
                    writer.Write("{\"Path\":");
                    writer.Flush();
                    check(started.Wait(TimeSpan.FromSeconds(10)),"Build starts before discovery finishes");
                    writer.WriteLine("\"late.prefab\",\"Avatars\":[],\"Error\":null}");
                    return (0,10);
                }
                started.Set();
                check(cmd.Contains("ULAC_LOCAL_LZMA=fast") && cmd.Contains("MFR_PREFER_GPU=1") &&
                    cmd.Contains("WGPU_BACKEND=vulkan"),"Batch GPU and compression");
                var timing=cmd[Array.IndexOf(cmd,"--timings")+1];
                File.WriteAllText(timing,"import 1\nndmf 6\nend 12\n");
                var avatar=cmd[Array.IndexOf(cmd,"--local-test-root")+1];
                attempts.Add(avatar);
                if(avatar is "0" or "3")
                {
                    File.AppendAllText(log,"Missing playback dependency");
                    return (1,15);
                }
                check(cmd.Contains("--surface-shaders")!=cmd.Contains("--no-surface-shaders"),"Explicit shader mode for every build and retry");
                if(avatar=="1")return (null,1000);
                if(rejectShader && cmd.Contains("--surface-shaders"))
                {
                    File.WriteAllText(timing,"import 1\nndmf 6\nmaterials 8\nend 12\n");
                    File.WriteAllText(log,"Native vkd3d failed on shader job 35.");
                    return (1,14);
                }
                if(!cmd.Contains("--preview-shaders"))
                {
                    File.WriteAllText(timing,"import 1\nndmf 6\nmaterials 8\nend 12\n");
                    File.WriteAllText(log,"Unsupported avatar shader on material test. /secret/material.mat");
                    return (1,14);
                }
                File.WriteAllText(log,"[TTCE-Wgpu] Adapter : \nAdapterInfo { name: secret, device_type: DiscreteGpu, backend: Vulkan }");
                if(cmd.Contains("--surface-shaders"))
                    File.AppendAllText(log,"\nLocal Test compiled authored shader effects for 2 material(s).\nLocal Test omitted 15 invalid D3D11 shader jobs (E5010).\n");
                else File.AppendAllText(log,"\nLocal Test shader preview surface GUID 11111111111111111111111111111111 material a\n"+
                    "Local Test shader preview particle GUID 11111111111111111111111111111111 material b\n");
                var bundle=cmd[Array.IndexOf(cmd,"--project")-1];
                File.WriteAllText(bundle,"secret");
                File.WriteAllText(bundle+".licenses.txt","notice");
                if(failInstall)Directory.Move(avatars,avatars+"-old");
                return (0,20);
            }
            JsonElement Batch(string name,params string[] flags)
            {
                started.Reset();
                output=Combine(root,name);
                check(BatchLocalTest.MainCommand([project,output,"--avatars",avatars,"--scan-workers","3",..flags],Worker)==1,"Report partial failures");
                return JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Combine(output,"public/summary.json")));
            }
            var summary=Batch("normal","--no-surface-shaders");
            check(summary.GetProperty("scan_workers").GetInt32()==3,"Record scan concurrency");
            var failures=summary.GetProperty("failures");
            check(summary.GetProperty("build_ms").GetInt32()==1049 && summary.GetProperty("installed").GetInt32()==1 &&
                summary.GetProperty("success_ms").GetProperty("median").GetDouble()==20 &&
                summary.GetProperty("recovered_with_preview").GetInt32()==1 && summary.GetProperty("without_avatar").GetInt32()==2 &&
                failures.GetProperty("ndmf/timeout").GetInt32()==1 && failures.GetProperty("scan/other").GetInt32()==1 &&
                failures.GetProperty("ndmf/missing_playback_dependency").GetInt32()==1,"Batch totals including retries");
            string pub=Combine(output,"public");
            var rows=File.ReadAllLines(Combine(pub,"results.jsonl"));
            var last=rows.Select(line=>JsonSerializer.Deserialize<JsonElement>(line)).Single(row=>row.TryGetProperty("strict_attempt",out _));
            check(last.GetProperty("preview_materials").GetInt32()==2 &&
                last.GetProperty("preview_shader_guids").GetArrayLength()==1,"Report every preview and unique shader IDs");
            check(rows.Length==5 && last.GetProperty("adapter").GetProperty("device").GetString()=="DiscreteGpu" &&
                last.GetProperty("strict_attempt").GetProperty("ms").GetInt32()==14,"Both shader attempts");
            check(File.ReadAllText(Combine(pub,"logs/P0001.log")).Contains("in Source.cs:line 42") &&
                File.ReadAllText(Combine(output,"private/results.jsonl")).Contains("installed_path") &&
                !Directory.EnumerateFiles(output,"*.vrca*",SearchOption.AllDirectories).Any(),"Public and private diagnostics");
            foreach(string path in Directory.EnumerateFiles(pub,"*",SearchOption.AllDirectories))
            {
                var text=File.ReadAllText(path);
                check(!text.Contains("secret") && !text.Contains(root),"No private details in public report");
            }
            attempts.Clear();
            reorder=true;
            var resumed=Batch("normal","--no-surface-shaders");
            check(resumed.GetProperty("run").GetInt32()==2 && resumed.GetProperty("skipped").GetInt32()==1 &&
                resumed.GetProperty("builds").GetInt32()==3 && resumed.GetProperty("failed").GetInt32()==3 &&
                resumed.GetProperty("build_ms").GetInt32()==1030 && attempts.SequenceEqual(["1","0","3"]),
                "Resume after reorder skips only the success, retries both failures and builds new roots");
            var more=File.ReadAllLines(Combine(pub,"results.jsonl"));
            var skip=more.Skip(rows.Length).Select(l=>JsonSerializer.Deserialize<JsonElement>(l)).Single(r=>r.GetProperty("kind").GetString()=="skip");
            check(more.Take(rows.Length).SequenceEqual(rows) && skip.GetProperty("previous_case").GetString()==last.GetProperty("case").GetString() &&
                File.Exists(Combine(pub,"logs/R0002-P0001.log")) && File.Exists(Combine(pub,"summary-before-R0002.json")) &&
                Directory.GetFiles(avatars,"*.vrca").Length==1,"Preserve logs and avoid duplicate installation");
            // A stopped batch may have no summary and a torn final JSON line.
            File.Delete(Combine(pub,"summary.json"));
            foreach(string sub in new[]{"private","public"})File.AppendAllText(Combine(output,sub,"results.jsonl"),"{");
            onlyPassed=true;
            attempts.Clear();
            check(BatchLocalTest.MainCommand([project,output,"--avatars",avatars,"--scan-workers","3","--no-surface-shaders"],Worker)==0 &&
                attempts.Count==0,"All previously successful returns success even without a summary");
            foreach(string sub in new[]{"private","public"})
                check(File.ReadLines(Combine(output,sub,"results.jsonl")).Select(l=>JsonSerializer.Deserialize<JsonElement>(l))
                    .Last().GetProperty("project").GetString()=="R0003-P0001","Resume interrupted results");
            check(CommandLine.Main(["--batch-local-test",project,avatars,"--scan-only"])==2,"Reject unrelated nonempty output");
            reorder=onlyPassed=false;
            sdk=true;
            var strict=Batch("strict","--strict-shaders","--include-sdk-avatars","--full-scan");
            check(strict.GetProperty("full_scan").GetBoolean() && strict.GetProperty("failures").GetProperty("materials/unsupported_shader").GetInt32()==1 &&
                strict.GetProperty("shader_retries").GetInt32()==0,"Strict shaders");
            var surface=Batch("surface","--surface-shaders","--include-sdk-avatars","--full-scan");
            check(surface.GetProperty("flags").GetArrayLength()==2 && surface.GetProperty("shader_retries").GetInt32()==0 &&
                Directory.GetFiles(avatars,"*.vrca").Length==2 && Directory.GetFiles(avatars,"*.licenses.txt").Length==2,
                "Surface shaders and install collisions");
            check(File.ReadLines(Combine(output,"public/results.jsonl")).Select(l=>JsonSerializer.Deserialize<JsonElement>(l))
                .Any(r=>r.TryGetProperty("invalid_shader_jobs",out var omitted) && omitted.GetInt32()==15),
                "Report invalid shader jobs even when remaining passes build");
            rejectShader=true;
            var fallback=Batch("shader-error","--include-sdk-avatars","--full-scan");
            var retry=File.ReadLines(Combine(output,"public/results.jsonl")).Select(l=>JsonSerializer.Deserialize<JsonElement>(l))
                .Single(r=>r.TryGetProperty("surface_attempt",out _));
            check(fallback.GetProperty("shader_retries").GetInt32()==1 && fallback.GetProperty("with_preview_materials").GetInt32()==1 &&
                fallback.GetProperty("with_authored_materials").GetInt32()==0 &&
                retry.GetProperty("surface_attempt").GetProperty("reason").GetString()=="shader_compiler" &&
                retry.GetProperty("status").GetString()=="ok" && !retry.GetProperty("surface_shaders").GetBoolean(),
                "Keep the native error and retry without project shaders only once");
            check(Batch("shader-error","--include-sdk-avatars","--full-scan").GetProperty("skipped").GetInt32()==1,
                "A successful fallback records the surface attempt for resume");
            rejectShader=false;
            var source=Combine(root,"sample");
            File.WriteAllText(source,"new");
            File.WriteAllText(source+".licenses.txt","notice");
            string safe=BatchLocalTest.Install(avatars,"case","../bad:/名前",source);
            check(GetDirectoryName(safe)==avatars && !GetFileName(safe).Contains(':'),"Safe avatar filename");
            failInstall=true;
            var bad=Batch("bad","--include-sdk-avatars","--full-scan");
            check(bad.GetProperty("install_failed").GetInt32()==1 &&
                Directory.GetFiles(output,"*.vrca*",SearchOption.AllDirectories).Length==2,"Retain failed install");
            failInstall=false;
            Directory.Move(avatars+"-old",avatars);
            attempts.Clear();
            check(Batch("bad","--include-sdk-avatars","--full-scan").GetProperty("installed").GetInt32()==1 &&
                attempts.Contains("2"),"Retry an installation failure");

            sdk=false;
            onlyPassed=true;
            output=temp.CreateSubdirectory("empty").FullName;
            // Simulate an older report produced before project shaders were enabled by default.
            string[] mode=["--no-surface-shaders"];
            void Successful(int expectedAttempts,params string[] options)
            {
                attempts.Clear();
                check(BatchLocalTest.MainCommand([project,output,"--scan-workers","3",..mode,..options],Worker)==0 &&
                    attempts.Count==expectedAttempts,"Resume delivery options "+string.Join(" ",options));
            }
            scans=0;
            Successful(0,"--scan-only");
            Successful(2,"--no-install");
            Successful(0,"--no-install");
            Successful(2,"--avatars",avatars);
            Successful(0,"--avatars",avatars+"/");
            Successful(2,"--avatars",avatars,"--keep-bundles");
            Successful(0,"--avatars",avatars,"--keep-bundles");
            check(scans==4,"Scan-only does not certify a project. Delivery changes require a compatible success.");
            var allSkipped=JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Combine(output,"public/summary.json")));
            check(allSkipped.GetProperty("skipped_projects").GetInt32()==1 && allSkipped.GetProperty("skipped").GetInt32()==1 &&
                allSkipped.GetProperty("builds").GetInt32()==0 && allSkipped.GetProperty("scan_ms").GetInt32()==0,
                "Skip a previously completed project before starting a scanner");
            using(var active=File.Open(Combine(output,"private/results.jsonl"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                check(BatchLocalTest.MainCommand([project,output,"--no-install","--scan-workers","3"],Worker)==1 &&
                    !Directory.Exists(Combine(output,"private/R0008-P0001")),"Do not overlap two runs in one report");
            Successful(0,"--avatars",avatars,"--keep-bundles");
            check(scans==4,"A project skip preserves the last complete scan");
            sdk=true;
            Successful(0,"--avatars",avatars,"--full-scan","--include-sdk-avatars");
            check(scans==5,"Expanded discovery scope scans again");
            Successful(0,"--scan-only","--full-scan","--include-sdk-avatars");
            check(scans==6,"Explicit scan-only still enumerates completed projects");
            Successful(0,"--avatars",avatars,"--full-scan","--include-sdk-avatars");
            mode=[];
            Successful(1,"--avatars",avatars,"--full-scan","--include-sdk-avatars");
            var upgraded=File.ReadLines(Combine(output,"public/results.jsonl")).Select(l=>JsonSerializer.Deserialize<JsonElement>(l))
                .Last(r=>r.GetProperty("kind").GetString()=="build");
            check(upgraded.GetProperty("surface_shaders").GetBoolean() && upgraded.GetProperty("preview_materials").GetInt32()==0 &&
                upgraded.GetProperty("authored_materials").GetInt32()==2,"Upgrade previously completed preview project");
            Successful(0,"--avatars",avatars,"--full-scan","--include-sdk-avatars","--surface-shaders");
        }
        finally { Console.SetOut(stdout); Console.SetError(stderr); temp.Delete(true); }
    }
}
