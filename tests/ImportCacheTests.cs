// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MofuRun;
using UnityEngine;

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
            File.WriteAllText(file,"input");
            ImportCache Open(string settings="a")=>ImportCache.FileAsset("sample",settings,file);
            var cache=Open();
            check(cache.Read()==null,"empty cache");
            Parallel.For(0,4,_=>cache.Write(source));
            var entry=Directory.GetFiles(Path.Combine(ImportCache.Root,"sample")).Single();
            check(Open().Read().AsSpan().SequenceEqual(source) && Open("b").Read()==null,"atomic cache and settings key");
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
            check(cache.Read().AsSpan().SequenceEqual(source),"repair cache");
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
