// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Unilacrum.Prefabs;

namespace MofuRun;

internal static class NativeShaderCompiler
{
    const string OptimizedInput="lil_common_input_opt.hlsl";

    // Resolve tools relative to the installed CLI, never the input avatar.
    static string Compiler(string root)
    {
        string binary=Path.Combine(AppContext.BaseDirectory,OperatingSystem.IsWindows()?"mofurun-shader.exe":"mofurun-shader");
        if(File.Exists(binary))return binary;
        if(root==null)throw new FileNotFoundException("Missing native shader compiler",binary);
        var info=new ProcessStartInfo("bash"){UseShellExecute=false,RedirectStandardOutput=true};
        info.ArgumentList.Add(Path.Combine(root,"build-vkd3d.sh"));
        using var build=Process.Start(info) ?? throw new IOException("Cannot build vkd3d.");
        string path=build.StandardOutput.ReadToEnd().TrimEnd('\r','\n');
        build.WaitForExit();
        if(build.ExitCode!=0 || !Path.IsPathFullyQualified(path) || !File.Exists(path))
            throw new IOException("Native vkd3d build failed.");
        return path;
    }

    internal static string BuiltinShaders(string root)
    {
        string headers=Environment.GetEnvironmentVariable("ULAC_BUILTIN_SHADERS");
        if(string.IsNullOrEmpty(headers) && Directory.Exists(Path.Combine(AppContext.BaseDirectory,"BuiltinShaders~")))
            headers=Path.Combine(AppContext.BaseDirectory,"BuiltinShaders~");
        if(string.IsNullOrEmpty(headers) && root!=null)
            headers=Path.Combine(root,"unityeditor-integration","BuiltinShaders~");
        if(string.IsNullOrEmpty(headers))throw new IOException("Set ULAC_BUILTIN_SHADERS to the built-in shader package.");
        return headers;
    }

    internal static string Compile(string folder,int count,ISet<int> invalidVariants=null,Action<int> progress=null)
    {
        if(count is <1 or >1024)throw new InvalidDataException("Expected 1 to 1024 shader jobs.");
        var root=SceneBinding.RepositoryDirectory(AppContext.BaseDirectory);
        string compiler=Compiler(root);
        string headers=BuiltinShaders(root);
        string includes=Directory.CreateDirectory(Path.Combine(folder,"Shaders","CGIncludes")).FullName;
        foreach(string source in Directory.EnumerateFiles(Path.Combine(headers,"Shaders","CGIncludes")))
            File.Copy(source,Path.Combine(includes,Path.GetFileName(source)),true);
        var notices=new StringBuilder(File.ReadAllText(Path.Combine(headers,"license.txt")));
        foreach(string file in new[]{"liltoon-license.txt","liltoon-notices.md","VRC Light Volumes/license.txt"})
            if(File.Exists(Path.Combine(folder,file)))notices.AppendLine().Append(File.ReadAllText(Path.Combine(folder,file)));

        int workers=Math.Min(Environment.ProcessorCount,8);
        if(Environment.GetEnvironmentVariable("ULAC_SHADER_WORKERS") is {} value &&
           (!int.TryParse(value,out workers) || workers is <1 or >64))
            throw new ArgumentException("ULAC_SHADER_WORKERS must be between 1 and 64.");
        string cache=Environment.GetEnvironmentVariable("ULAC_SHADER_CACHE")!="0" && ImportCacheEntry.UserCache is {} home
            ?Path.Combine(home,"MofuRun","d3d11","v1"):null;
        var (shared,optimized)=cache==null?(null,null):SharedKey(folder,compiler);
        var missing=new List<(int Id,ImportCacheEntry Entry,ImportCacheEntry Specialized,string[] Files)>();
        for(int id=0;id<count;id++)
        {
            ImportCacheEntry entry=null,specialized=null;
            string[] files=null;
            if(cache!=null)
            {
                byte[] source=File.ReadAllBytes(Path.Combine(folder,$"{id}.hlsl"));
                byte[] digest=SHA256.HashData(source);
                entry=new ImportCacheEntry(cache,shared,digest);
                var stages=new List<string>{"vert","frag"};
                ReadOnlySpan<byte> header=source;
                if(header.StartsWith("// ULAC_GEOMETRY\n"u8))
                {
                    stages.Add("geom");
                    header=header["// ULAC_GEOMETRY\n"u8.Length..];
                }
                if(header.StartsWith("// ULAC_TESSELLATION\n"u8))stages.AddRange(["hull","domain"]);
                files=stages.SelectMany(stage=>new[]{stage,stage+".dxbc"}).Select(s=>Path.Combine(folder,$"{id}.{s}")).ToArray();
                if(entry.Read() is {} data && Restore(data,files))continue;
                if(optimized!=null)
                {
                    specialized=new ImportCacheEntry(cache,optimized,digest);
                    if(specialized.Read() is {} variant && Restore(variant,files))continue;
                }
            }
            missing.Add((id,entry,specialized,files));
        }
        Console.Error.WriteLine($"Native vkd3d: {count-missing.Count}/{count} cache hits, {missing.Count} to compile.");
        int completed=count-missing.Count;
        progress?.Invoke(completed);
        var progressLock=new object();
        // Count completed jobs, including variants omitted from the preview.
        void Complete()
        {
            if(progress!=null)
                lock(progressLock)progress(++completed);
        }
        int failed=-1;
        Parallel.ForEach(missing,new ParallelOptions{MaxDegreeOfParallelism=workers},(job,loop)=>
        {
            var info=new ProcessStartInfo(compiler){UseShellExecute=false,WorkingDirectory=folder,
                RedirectStandardError=invalidVariants!=null,RedirectStandardOutput=job.Specialized!=null};
            if(info.RedirectStandardOutput)info.Environment["MFR_REPORT_LIL_INPUT"]="1";
            info.Environment.TryAdd("VKD3D_DEBUG","err");
            info.Environment.TryAdd("VKD3D_SHADER_DEBUG","err");
            info.ArgumentList.Add(job.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            using var process=Process.Start(info) ?? throw new IOException("Cannot start native vkd3d.");
            // Require an explicit result from the driver. Older binaries and
            // unknown responses retain the full key including the optimized input.
            var report=info.RedirectStandardOutput?process.StandardOutput.ReadToEndAsync():null;
            string diagnostics=info.RedirectStandardError?process.StandardError.ReadToEnd():"";
            if(diagnostics.Length!=0)Console.Error.Write(diagnostics);
            process.WaitForExit();
            bool independent=report!=null && report.GetAwaiter().GetResult().Trim()=="unused:"+OptimizedInput;
            if(process.ExitCode!=0)
            {
                // D3DCompile rejects assignments to literals. Unity keeps the other
                // variants and writes empty stage tables if an entire pass fails.
                if(process.ExitCode==1 && invalidVariants!=null && OnlyInvalidLvalues(diagnostics))
                {
                    lock(invalidVariants)invalidVariants.Add(job.Id);
                    Complete();
                    return; // Never cache partial outputs.
                }
                System.Threading.Interlocked.CompareExchange(ref failed,job.Id,-1);
                loop.Stop();
                return;
            }
            Complete();
            if(job.Entry==null)return;
            using var output=new MemoryStream();
            using var writer=new BinaryWriter(output);
            foreach(var path in job.Files)
            {
                byte[] bytes=File.ReadAllBytes(path);
                writer.Write(bytes.Length);
                writer.Write(bytes);
            }
            var target=independent?job.Entry:job.Specialized??job.Entry;
            target.Write(output.GetBuffer().AsSpan(0,(int)output.Length));
        });
        if(failed>=0)throw new InvalidDataException($"Native vkd3d failed on shader job {failed}.");
        return notices.ToString();
    }

    static bool OnlyInvalidLvalues(string diagnostics)
    {
        var errors=System.Text.RegularExpressions.Regex.Matches(diagnostics,@"(?m)^.+?:\d+:\d+: (E\d+): ([^\r\n]*)");
        return errors.Count>0 && errors.All(e=>e.Groups[1].Value=="E5010" &&
            e.Groups[2].Value.TrimEnd('\0')=="Invalid lvalue.");
    }

    // Match compile.c's include allowlist. A retry may see outputs from a
    // partially completed batch, which must not invalidate successful jobs.
    static (string Shared,string Optimized) SharedKey(string folder,string compiler)
    {
        string input=null;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(SHA256.HashData(File.ReadAllBytes(compiler)));
        foreach(var path in Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name=Path.GetRelativePath(folder,path).Replace(Path.DirectorySeparatorChar,'/');
            if(name==OptimizedInput)
            {
                input=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
                continue;
            }
            if(!name.StartsWith("Shaders/CGIncludes/",StringComparison.Ordinal) &&
               !name.StartsWith("lil_",StringComparison.Ordinal) &&
               name is not ("openlit_core.hlsl" or "VRC Light Volumes/LightVolumes.cginc" or
                            "VRC Light Volumes/LightVolumesBuildConfig.cginc"))continue;
            hash.AppendData(Encoding.UTF8.GetBytes(name+"\0"));
            hash.AppendData(SHA256.HashData(File.ReadAllBytes(path)));
        }
        var shared=Convert.ToHexString(hash.GetHashAndReset());
        return (shared,input==null?null:shared+":"+OptimizedInput+":"+input);
    }

    static bool Restore(ReadOnlySpan<byte> data,string[] files)
    {
        foreach(var file in files)
        {
            if(data.Length<4)return false;
            int size=System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data);
            data=data[4..];
            if((uint)size>(uint)data.Length)return false;
            File.WriteAllBytes(file,data[..size]);
            data=data[size..];
        }
        return data.IsEmpty;
    }
}
