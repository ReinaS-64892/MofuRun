// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MofuRun;
using UnityEngine;
using UnityEditor;
using Unilacrum;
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
            ResidentTexture(dir.CreateSubdirectory("images").FullName,check);
            File.WriteAllText(file,"input");
            ImportCache Open(string settings="a",int revision=1)=>ImportCache.FileAsset("sample",revision,settings,file);
            var cache=Open();
            check(cache.Read()==null,"empty cache");
            var memory=new AvatarImportCache(8);
            var pixels=Google.Protobuf.ByteString.CopyFrom(new byte[]{1,2,3,4});
            memory.Remember(cache,pixels);
            memory.Remember(Open("b"),pixels);
            check(memory.Pixels(Open())==pixels,"touch cached import");
            memory.Remember(Open("c"),pixels);
            check(memory.Pixels(Open("b"))==null && memory.Pixels(Open())==pixels,"evict least recently used import");
            memory.Remember(Open("large"),Google.Protobuf.ByteString.CopyFrom(new byte[9]));
            check(memory.Pixels(Open("large"))==null && memory.Pixels(Open())==pixels,"skip oversized imports");
            var model=new Unilacrum.Wire.Scene();
            model.Nodes.Add(new Unilacrum.Wire.Node{Name="a"});
            var models=new AvatarImportCache();
            models.Remember(cache,model,model.CalculateSize());
            model.Nodes.Clear();
            models.Model(Open()).Nodes[0].Name="b";
            check(models.Model(Open()).Nodes[0].Name=="a","model instances cannot mutate resident templates");
            Parallel.For(0,4,_=>cache.Write(source));
            var entry=Directory.GetFiles(Path.Combine(ImportCache.Root,"sample")).Single();
            check(Open().Read().AsSpan().SequenceEqual(source) && Open("b").Read()==null,"atomic cache and settings key");
            var revised=Open(revision:2);
            check(revised.Read()==null,"revision invalidates only the affected import product");
            revised.Write([7]);
            check(Open().Read().AsSpan().SequenceEqual(source) && Open(revision:2).Read().Single()==7,
                "import revisions coexist");
            File.WriteAllText(file+".meta","meta");
            check(Open().Read()==null && models.Model(Open())==null,"sidecar invalidates cache");
            File.Delete(file+".meta");
            File.WriteAllText(file,"other");
            check(Open().Read()==null && memory.Pixels(Open())==null,"source bytes invalidate cache");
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

    static void ResidentTexture(string directory,Action<bool,string> check)
    {
        const string guid="78147814781478147814781478147814";
        string path=Path.Combine(directory,"sample.tga");
        byte[] tga=[0,0,2,0,0,0,0,0,0,0,0,0,1,0,1,0,32,8,30,20,10,255];
        File.WriteAllBytes(path,tga);
        var imports=new AvatarImportCache();
        Texture2D Load(int filter)
        {
            File.WriteAllText(path+".meta",$"guid: {guid}\nTextureImporter:\n  textureSettings: {{filterMode: {filter}}}\n");
            var scene=new SceneDocument();
            scene.CreateGameObject("Root");
            return new SceneBinding(scene,directory,imports:imports).LoadTexture(guid);
        }
        var first=Load(0);
        var second=Load(1);
        var shared=second.SnapshotPixels();
        check(first.filterMode!=second.filterMode && ReferenceEquals(shared,Load(0).SnapshotPixels()),
            "resident pixels survive sampler edits while each build rebinds settings");
        var raw=second.GetRawTextureData<byte>();
        raw[0]=99;
        check(Load(1).GetPixels32()[0].r==10,"native writes detach from resident pixels");
        var stamp=File.GetLastWriteTimeUtc(path);
        tga[20]=42;
        File.WriteAllBytes(path,tga);
        File.SetLastWriteTimeUtc(path,stamp);
        check(Load(1).GetPixels32()[0].r==42,"same-size edits with preserved timestamps invalidate resident pixels");
    }
}
