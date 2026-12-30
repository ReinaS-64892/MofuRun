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
            check(BatchLocalTest.Reason(1,"No Vulkan device. Install Mesa Lavapipe")=="vulkan_unavailable" &&
                BatchLocalTest.Reason(1,"TexTransTool requires TTCE-Wgpu")=="ttce_unavailable" &&
                BatchLocalTest.Reason(1,"InvalidDataException: Unsupported playback script")=="unsupported_playback_script" &&
                BatchLocalTest.Reason(1,"Animator requires an embedded controller")=="unembedded_controller","Batch diagnostics");
            check(BatchLocalTest.Run(["sleep","5"],Combine(root,"timeout.log"),1).Code==null,"Kill timed out process");

            bool sdk=false,failInstall=false;
            using var started=new System.Threading.ManualResetEventSlim();
            (int?,long) Worker(string[] cmd,string log,int timeout)
            {
                File.WriteAllText(log,"[NDMF] Warning (Root/Body) avtr_secret in /secret/My Project/Source.cs:line 42\n");
                int scan=Array.IndexOf(cmd,"--scan-local-test");
                if(scan>=0)
                {
                    check(cmd[Array.IndexOf(cmd,"--scan-workers")+1]=="3","Forward scan concurrency");
                    check(cmd.Contains("--full-scan")==sdk,"Forward full scan switch");
                    check(cmd.Contains("--include-sdk-avatars")==sdk,"Forward SDK opt-in");
                    using var writer=File.CreateText(cmd[scan+2]);
                    void Inventory(string path,string error,params LocalTestAvatar[] items)=>
                        writer.WriteLine(JsonSerializer.Serialize(new LocalTestInventory(path,items,error)));
                    Inventory("bad.prefab","Broken /secret/asset: usr_secret");
                    Inventory("empty.prefab",null);
                    Inventory("/secret/secret.unity",null,new("0","secret"),new("1","secret"),new("2","secret"));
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
                if(avatar=="0")
                {
                    File.AppendAllText(log,"Missing playback dependency");
                    return (1,15);
                }
                if(avatar=="1")return (null,1000);
                if(!cmd.Contains("--preview-shaders"))
                {
                    File.WriteAllText(timing,"import 1\nndmf 6\nmaterials 8\nend 12\n");
                    File.WriteAllText(log,"Unsupported avatar shader on material test. /secret/material.mat");
                    return (1,14);
                }
                File.WriteAllText(log,"[TTCE-Wgpu] Adapter : \nAdapterInfo { name: secret, device_type: DiscreteGpu, backend: Vulkan }");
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
            var summary=Batch("normal");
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
            sdk=true;
            var strict=Batch("strict","--strict-shaders","--include-sdk-avatars","--full-scan");
            check(strict.GetProperty("full_scan").GetBoolean() && strict.GetProperty("failures").GetProperty("materials/unsupported_shader").GetInt32()==1 &&
                strict.GetProperty("shader_retries").GetInt32()==0,"Strict shaders");
            var surface=Batch("surface","--surface-shaders","--include-sdk-avatars","--full-scan");
            check(surface.GetProperty("flags").GetArrayLength()==2 && surface.GetProperty("shader_retries").GetInt32()==0 &&
                Directory.GetFiles(avatars,"*.vrca").Length==2 && Directory.GetFiles(avatars,"*.licenses.txt").Length==2,
                "Surface shaders and install collisions");
            var source=Combine(root,"sample");
            File.WriteAllText(source,"new");
            File.WriteAllText(source+".licenses.txt","notice");
            string safe=BatchLocalTest.Install(avatars,"case","../bad:/名前",source);
            check(GetDirectoryName(safe)==avatars && !GetFileName(safe).Contains(':'),"Safe avatar filename");
            failInstall=true;
            var bad=Batch("bad","--include-sdk-avatars","--full-scan");
            check(bad.GetProperty("install_failed").GetInt32()==1 &&
                Directory.GetFiles(output,"*.vrca*",SearchOption.AllDirectories).Length==2,"Retain failed install");
        }
        finally { Console.SetOut(stdout); Console.SetError(stderr); temp.Delete(true); }
    }
}
