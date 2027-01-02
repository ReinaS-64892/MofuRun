// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using MofuRun;

internal static class NativeShaderTests
{
    internal static void Verify(DirectoryInfo root,Action<bool,string> check)
    {
        LocalTestTests.VerifyMobile(root,check);
        // This test runs in its own process with a private cache.
        Environment.SetEnvironmentVariable("XDG_CACHE_HOME",root.FullName);
        Environment.SetEnvironmentVariable("ULAC_SHADER_CACHE","1");
        var headers=root.CreateSubdirectory("headers");
        headers.CreateSubdirectory("Shaders/CGIncludes");
        File.WriteAllText(Path.Combine(headers.FullName,"license.txt"),"header notice");
        Environment.SetEnvironmentVariable("ULAC_BUILTIN_SHADERS",headers.FullName);
        byte[] Run(string name,int value)
        {
            string dir=root.CreateSubdirectory(name).FullName;
            File.WriteAllText(Path.Combine(dir,"liltoon-license.txt"),"shader notice");
            File.WriteAllText(Path.Combine(dir,"lil_test.hlsl"),$"#define RED {value}\n");
            File.WriteAllText(Path.Combine(dir,"0.hlsl"),"""
                #include "lil_test.hlsl"
                float4 vert(float4 pos : POSITION) : SV_Position { return pos; }
                float4 frag() : SV_Target { return float4(RED,0,0,1); }
                """);
            var counts=new System.Collections.Generic.List<int>();
            string notices=NativeShaderCompiler.Compile(dir,1,progress:counts.Add);
            check(counts is [0,1] or [1],"Shader progress counts compiled and cached variants");
            check(notices.Contains("header notice") && notices.Contains("shader notice"),"shader notices");
            check(File.ReadAllText(Path.Combine(dir,"0.vert")).Contains("input POSITION 0"),"vertex reflection");
            return File.ReadAllBytes(Path.Combine(dir,"0.frag.dxbc"));
        }
        var first=Run("first",0);
        check(first.AsSpan().StartsWith("DXBC"u8),"native shader bytecode");
        string cache=Path.Combine(root.FullName,"MofuRun","d3d11","v1");
        string entry=Directory.GetFiles(cache).Single();
        var stamp=File.GetLastWriteTimeUtc(entry);
        check(first.SequenceEqual(Run("first",0)) && Directory.GetFiles(cache).Length==1 &&
            File.GetLastWriteTimeUtc(entry)==stamp,"retry ignores previous DXBC and reflection outputs");
        check(first.SequenceEqual(Run("cached",0)) && File.GetLastWriteTimeUtc(entry)==stamp,"cache reuse");
        check(!first.SequenceEqual(Run("changed",1)),"shared include invalidation");
        File.WriteAllBytes(entry,[1,2,3]);
        check(first.SequenceEqual(Run("corrupt",0)) && new FileInfo(entry).Length>3,"corrupt cache rebuild");
        // A single batch can mix regular passes with passes specialized by
        // lilToon. Only the fragment stage of the latter opens the nested input.
        var lil=root.CreateSubdirectory("lil-input").FullName;
        File.WriteAllText(Path.Combine(lil,"lil_wrapper.hlsl"),"""
            #if defined(SPECIALIZE) && defined(SHADER_STAGE_FRAGMENT)
            #include "Includes/lil_common_input_opt.hlsl"
            #else
            #define RED 0
            #endif
            """);
        const string program="""
            #include "lil_wrapper.hlsl"
            float4 vert(float4 pos : POSITION) : SV_Position { return pos; }
            float4 frag() : SV_Target { return float4(RED,0,0,1); }
            """;
        File.WriteAllText(Path.Combine(lil,"0.hlsl"),program);
        File.WriteAllText(Path.Combine(lil,"1.hlsl"),"#define SPECIALIZE 1\n"+program);
        byte[] CompilePair(int red,int hits)
        {
            File.WriteAllText(Path.Combine(lil,"lil_common_input_opt.hlsl"),$"#define RED {red}\n");
            var progress=new System.Collections.Generic.List<int>();
            NativeShaderCompiler.Compile(lil,2,progress:progress.Add);
            check(progress[0]==hits && progress[^1]==2,"Invalidate only jobs reading optimized lilToon input");
            check(first.SequenceEqual(File.ReadAllBytes(Path.Combine(lil,"0.frag.dxbc"))),"Regular pass stays unchanged");
            return File.ReadAllBytes(Path.Combine(lil,"1.frag.dxbc"));
        }
        var zero=CompilePair(0,0);
        var one=CompilePair(1,1);
        check(!zero.SequenceEqual(one) && one.SequenceEqual(CompilePair(1,2)) &&
            zero.SequenceEqual(CompilePair(0,2)),"Reuse both versions of specialized lilToon programs");

        // Older Light Volumes headers start with a UTF-8 signature.
        var bom=root.CreateSubdirectory("bom");
        var volumes=bom.CreateSubdirectory("VRC Light Volumes");
        string include=Path.Combine(volumes.FullName,"LightVolumes.cginc");
        File.WriteAllText(include,"#define RED 0\n",new System.Text.UTF8Encoding(true));
        File.WriteAllText(Path.Combine(bom.FullName,"0.hlsl"),"""
            #include "VRC Light Volumes/LightVolumes.cginc"
            float4 vert(float4 pos : POSITION) : SV_Position { return pos; }
            float4 frag() : SV_Target { return float4(RED,0,0,1); }
            """);
        NativeShaderCompiler.Compile(bom.FullName,1);
        check(first.SequenceEqual(File.ReadAllBytes(Path.Combine(bom.FullName,"0.frag.dxbc"))) &&
            File.ReadAllBytes(include).AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble),
            "UTF-8 signature in an include leaves shader output and source bytes intact");
        var mixed=root.CreateSubdirectory("mixed");
        var bad=Path.Combine(mixed.FullName,"1.hlsl");
        File.Copy(Path.Combine(bom.FullName,"0.hlsl"),Path.Combine(mixed.FullName,"0.hlsl"));
        File.Copy(include,Path.Combine(mixed.CreateSubdirectory("VRC Light Volumes").FullName,"LightVolumes.cginc"));
        File.WriteAllText(bad,"""
            float4 vert(float4 pos : POSITION) : SV_Position { (2.0) += pos.x; return pos; }
            float4 frag() : SV_Target { return 1; }
            """);
        void MustFail(System.Collections.Generic.HashSet<int> failed)
        {
            try { NativeShaderCompiler.Compile(mixed.FullName,2,failed); }
            catch(InvalidDataException ex) when(ex.Message.Contains("failed on shader job 1")) { return; }
            throw new Exception("Unexpected success for invalid shader");
        }
        MustFail(null);
        var invalid=new System.Collections.Generic.HashSet<int>();
        var completed=new System.Collections.Generic.List<int>();
        NativeShaderCompiler.Compile(mixed.FullName,2,invalid,completed.Add);
        check(completed is [0,1,2] or [1,2],"Shader progress includes omitted Local Test variants");
        check(invalid.SetEquals([1]) && File.Exists(Path.Combine(mixed.FullName,"0.frag.dxbc")),
            "Only the job with an invalid lvalue is omitted for Local Test");
        MustFail(null);
        File.WriteAllText(bad,"#error broken shader");
        MustFail(invalid);

        LilToonUploadTests.Verify(root,check);
        var plain=root.CreateSubdirectory("plain");
        File.WriteAllText(Path.Combine(plain.FullName,"0.hlsl"),"""
            float4 vert(float4 pos : POSITION) : SV_Position { return pos; }
            float4 frag() : SV_Target { return 1; }
            """);
        check(NativeShaderCompiler.Compile(plain.FullName,1)=="header notice","Built-in shaders need no lilToon installation");
    }
}
