// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading.Tasks;
using Unilacrum;

static class ServiceTests
{
    internal static void Verify(DirectoryInfo temp, Action<bool,string> check)
    {
        var instance = Guid.NewGuid().ToString("N");
        Process Start() => Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList = { typeof(MofuRun.CommandLine).Assembly.Location, "--service", instance },
            UseShellExecute = false
        });
        async Task<JsonElement> Send(object request)
        {
            using var pipe = new NamedPipeClientStream(".", "MofuRun-" + instance, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(5000);
            using var reader = new StreamReader(pipe);
            using var writer = new StreamWriter(pipe) { AutoFlush = true };
            await writer.WriteLineAsync(JsonSerializer.Serialize(request));
            bool complete = false;
            while (await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)) is {} line)
            {
                var json = JsonSerializer.Deserialize<JsonElement>(line);
                if (json.TryGetProperty("stage", out var stage))
                {
                    if (stage.GetString() == "Complete") complete = json.GetProperty("tools").GetArrayLength() > 0;
                    continue;
                }
                if (json.GetProperty("type").GetString() == "started") continue;
                if (json.TryGetProperty("code",out var code) && code.GetInt32() == 0)
                    check(complete, "Service streams progress and NDMF timings");
                return json;
            }
            throw new EndOfStreamException();
        }
        using var service = Start();
        try
        {
            var ping = new { protocol = 1, type = "heartbeat" };
            check(Send(ping).Result.GetProperty("pid").GetInt32() == service.Id, "Connect to service");
            using var duplicate = Start();
            check(duplicate.WaitForExit(5000) && duplicate.ExitCode == 0, "One service per instance");
            check(Send(new {protocol=2,type="heartbeat"}).Result.GetProperty("type").GetString()=="incompatible","Reject protocol mismatch");
            var input = Path.Combine(temp.FullName, "avatar.ulac");
            var root = HumanoidTests.Model();
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
                ("ViewPosition",ComponentValue.Mapping(("y",ComponentValue.Text("1.5")))));
            using (var file = File.Create(input)) ScenePackage.Write(file, root.Scene);
            Task<JsonElement> Build(string id, string mode, string target = null) => Send(new {
                protocol=1, type="build", id, mode, target, input, output=Path.Combine(temp.FullName,id+".ulac"),
                project=temp.CreateSubdirectory(Path.Combine(id,"Assets")).Parent.FullName
            });
            check(Build("invalid","avatar-build").Result.GetProperty("code").GetInt32()!=0,"Reject missing upload ID");
            check(Build("unknown","build","other").Result.GetProperty("code").GetInt32()!=0,"Reject unknown target");
            var a = Build("first","build","android");
            var b = Build("second","build","ios");
            check(Send(ping).Result.GetProperty("pid").GetInt32()==service.Id,"Heartbeat during build");
            foreach (var result in Task.WhenAll(a,b).Result)
            {
                check(result.GetProperty("code").GetInt32()==0,result.GetProperty("diagnostics").GetString());
                using var output = File.OpenRead(Path.Combine(temp.FullName,result.GetProperty("id").GetString()+".ulac"));
                check(ScenePackage.Read(output).Roots.Single().Find("Pelvis") != null,"Service preserves the avatar hierarchy");
            }
            string blueprint="avtr_"+Guid.NewGuid().ToString("D");
            root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861,("blueprintId",ComponentValue.Text(blueprint)));
            root.AddMonoBehaviour("88db121b9ca3f4245a63b3de7c28fa18");
            using (var file = File.Create(input)) ScenePackage.Write(file, root.Scene);
            var permissive = Send(new {
                protocol=1, type="build", id="permissive", mode="avatar-build", target="android", blueprint, allowUnsupportedComponents=true,
                input, output=Path.Combine(temp.FullName,"permissive.ulac"), project=temp.CreateSubdirectory("Assets").Parent.FullName
            }).Result;
            check(permissive.GetProperty("code").GetInt32()==0 &&
                permissive.GetProperty("diagnostics").GetString().Contains("as a missing script"),
                "Service reports unsupported components on an opted-in build: "+permissive.GetProperty("diagnostics").GetString());
            check(Build("strict","local-test").Result.GetProperty("diagnostics").GetString().Contains("Unsupported script"),
                "Service does not reuse the previous request's component policy");
            check(Send(new {protocol=1,type="stop"}).Result.GetProperty("stop").GetBoolean() && service.WaitForExit(5000),
                "Stop idle service");
        }
        finally { if (!service.HasExited) service.Kill(); }
        check(MofuRun.BuildService.Run(instance,TimeSpan.FromMilliseconds(250))==0,"Idle service expires");
    }
}
