// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Security.Cryptography;
using Unilacrum.Prefabs;

namespace MofuRun;

// Only immutable import products cross the process boundary. Never cache live
// editor objects or links resolved against a particular consuming scene.
internal sealed class ImportCache
{
    internal static YamlAssetCache Yaml=>new(Environment.GetEnvironmentVariable("MFR_IMPORT_CACHE")!="0");
    readonly ImportCacheEntry entry;
    internal readonly string Key;
    ImportCache(ImportCacheEntry entry,string key)=>(this.entry,Key)=(entry,key);

    internal static string Root=>ImportCacheEntry.UserCache is {} dir?Path.Combine(dir,"MofuRun","imports","v1"):null;

    // Bump the affected product when its conversion rules or wire layout change.
    // Rebuilding editor emulation (jobs, animator etc.) must not evict imports.
    internal const int TexturePixelsVersion=1, TextureSettingsVersion=3, FbxVersion=1, PsdVersion=1;

    internal static ImportCache Open(string kind,int revision,string settings,Stream source)
    {
        if(Environment.GetEnvironmentVariable("MFR_IMPORT_CACHE")=="0" || Root is not {} root)return null;
        byte[] digest;
        try { digest=SHA256.HashData(source); }
        finally { source.Position=0; }
        string version=$"{kind}\0{settings}\0{revision}\0{Environment.Version}\0";
        return new(new ImportCacheEntry(Path.Combine(root,kind),version,digest),version+Convert.ToHexString(digest));
    }

    internal static ImportCache FileAsset(string kind,int revision,string settings,string file)
    {
        if(Environment.GetEnvironmentVariable("MFR_IMPORT_CACHE")=="0")return null;
        using var input=File.OpenRead(file);
        var meta=file+".meta";
        string digest="-";
        if(File.Exists(meta))
        {
            using var sidecar=File.OpenRead(meta);
            digest=Convert.ToHexString(SHA256.HashData(sidecar));
        }
        return Open(kind,revision,$"{settings}\0{Path.GetFileName(file)}\0{digest}",input);
    }

    internal bool Read(Span<byte> buffer)=>entry.Read(buffer);
    internal byte[] Read(int? expectedSize=null)=>entry.Read(expectedSize);
    internal void Write(ReadOnlySpan<byte> data)=>entry.Write(data);
}
