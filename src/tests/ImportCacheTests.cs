// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MofuRun;
using UnityEngine;
using UnityEditor;
using Unilacrum.Prefabs;

internal static class ImportCacheTests
{
    internal static void Verify(DirectoryInfo dir,Action<bool,string> check)
    {
        var workers=Environment.GetEnvironmentVariable("MFR_IMPORT_WORKERS");
        var enabled=Environment.GetEnvironmentVariable("MFR_IMPORT_CACHE");
        var root=Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        try
        {
            byte[] source=new byte[773*711*4];
            new System.Random(40).NextBytes(source);
            Color32[] Resize(string n,bool linear)
            {
                Environment.SetEnvironmentVariable("MFR_IMPORT_WORKERS",n);
                var image=new Texture2D(543,517,TextureFormat.RGBA32,true,linear);
                image.ImportImage(source,773,711);
                image.Apply();
                return image.pixels;
            }
            foreach(bool linear in new[]{true,false})
                check(Resize("1",linear).AsSpan().SequenceEqual(Resize("4",linear)),"parallel NPOT resize and every mip");

            if(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())return;
            Environment.SetEnvironmentVariable("XDG_CACHE_HOME",dir.FullName);
            Environment.SetEnvironmentVariable("MFR_IMPORT_CACHE","1");
            string file=Path.Combine(dir.FullName,"sample");
            var original=EditorUserBuildSettings.activeBuildTarget;
            try
            {
                var meta=file+".meta";
                File.WriteAllText(meta,"TextureImporter:\n  mipmapLimitGroupName: test\n  textureSettings: {mipBias: 0.5}\n  maxTextureSize: 64\n  platformSettings:\n  - {buildTarget: Android, overridden: 1, maxTextureSize: 32, textureFormat: 50, textureCompression: 1}\n  - {buildTarget: iPhone, overridden: 1, maxTextureSize: 128, textureFormat: 67}\n");
                EditorUserBuildSettings.activeBuildTarget=BuildTarget.Android;
                SceneBinding.TextureOptions(meta,out _,out _).Clear();
                check(SceneBinding.TextureOptions(meta,out var bias,out var group)["maxTextureSize"]==32 &&
                    SceneBinding.TextureOptions(meta,out _,out _)["textureFormat"]==50 &&
                    bias==0.5f && group=="test","independent cached texture settings");
                var mobile=SceneBinding.TextureOptions(meta,out _,out _);
                check(mobile["mobileAstcFormat"]==49 && mobile["mobileAstcLimit"]==128,"VQT selects the finer mobile ASTC format and largest limit");
                EditorUserBuildSettings.activeBuildTarget=BuildTarget.StandaloneWindows64;
                check(SceneBinding.TextureOptions(meta,out _,out _)["maxTextureSize"]==64 &&
                    !SceneBinding.TextureOptions(meta,out _,out _).ContainsKey("textureFormat"),"platform-specific sidecar");
                File.WriteAllText(meta,"TextureImporter: {maxTextureSize: 16}");
                check(SceneBinding.TextureOptions(meta,out _,out _)["maxTextureSize"]==16,"edited texture sidecar");
                foreach(int id in new[]{4300001,4300001,4300002})
                {
                    File.WriteAllText(meta,$"ModelImporter:\n  fileIDToRecycleName:\n    {id}: test\n");
                    check(FbxObjectIds.Read(file,ImportCache.Yaml).Mesh("test")==id,"model sidecar identity");
                }
                File.Delete(meta);
            }
            finally { EditorUserBuildSettings.activeBuildTarget=original; }
            File.WriteAllText(file,"input");
            ImportCache Open(string settings="a",int revision=1)=>ImportCache.FileAsset("sample",revision,settings,file);
            var cache=Open();
            check(cache.Read()==null,"empty cache");
            Parallel.For(0,4,_=>cache.Write(source));
            var entry=Directory.GetFiles(Path.Combine(ImportCache.Root,"sample")).Single();
            check(Open().Read().AsSpan().SequenceEqual(source) && Open("b").Read()==null,"atomic cache and settings key");
            var revised=Open(revision:2);
            check(revised.Read()==null,"revision invalidates only the affected import product");
            revised.Write([7]);
            check(Open().Read().AsSpan().SequenceEqual(source) && Open(revision:2).Read().Single()==7,
                "import revisions coexist");
            File.WriteAllText(file+".meta","meta");
            check(Open().Read()==null,"sidecar invalidates cache");
            File.Delete(file+".meta");
            File.WriteAllText(file,"other");
            check(Open().Read()==null,"source bytes invalidate cache");
            var bytes=File.ReadAllBytes(entry);
            bytes[^1]^=1;
            File.WriteAllBytes(entry,bytes);
            check(cache.Read()==null,"reject corrupted cache");
            File.WriteAllBytes(entry,bytes[..9]);
            check(cache.Read()==null,"reject truncated cache");
            cache.Write(source);
            check(cache.Read(source.Length-1)==null && cache.Read(source.Length).AsSpan().SequenceEqual(source),"repair cache and verify size");
            Environment.SetEnvironmentVariable("MFR_IMPORT_CACHE","0");
            check(Open()==null,"disabled cache");
        }
        finally
        {
            Environment.SetEnvironmentVariable("MFR_IMPORT_WORKERS",workers);
            Environment.SetEnvironmentVariable("MFR_IMPORT_CACHE",enabled);
            Environment.SetEnvironmentVariable("XDG_CACHE_HOME",root);
        }
    }
}
