// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Google.Protobuf;
using Unilacrum;
using Unilacrum.Prefabs;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    static readonly Lazy<string> bridgeVersion=new(()=>
    {
        string name=OperatingSystem.IsWindows()?"unilacrum_ufbx.dll":
            OperatingSystem.IsMacOS()?"libunilacrum_ufbx.dylib":"libunilacrum_ufbx.so";
        try
        {
            using var input=File.OpenRead(Path.Combine(AppContext.BaseDirectory,name));
            return Convert.ToHexString(SHA256.HashData(input));
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) { return null; }
    });

    static bool IsModel(string path)=>Path.GetExtension(path).ToLowerInvariant() is ".fbx" or ".obj";

    SceneDocument ImportModel(string path,bool meshSource)
    {
        var cache=bridgeVersion.Value is {} version
            ? ImportCache.FileAsset("fbx",ImportCache.FbxVersion,$"{typeof(UfbxBackend).Module.ModuleVersionId}:{version}:{meshSource}",path)
            : null;
        // The backend creates a default manifest. Reconstruct a fresh document
        // on every hit; links to external materials are still resolved later.
        static SceneDocument Restore(Unilacrum.Wire.Scene data)=>new(new Unilacrum.Wire.Manifest { Major=1,Kind="scene" },data);
        if(imports?.Model(cache) is {} cached)return Restore(cached);
        if(cache?.Read() is {} bytes)
        {
            try
            {
                var data=Unilacrum.Wire.Scene.Parser.ParseFrom(bytes);
                var result=Restore(data);
                imports?.Remember(cache,data,bytes.Length);
                return result;
            }
            catch(InvalidProtocolBufferException) { }
        }
        var backend=new UfbxBackend();
        var scene=meshSource?backend.ImportMeshSource(path):backend.Import(path);
        if(cache!=null && scene.Data.CalculateSize()<=ScenePackage.ExtendedAvatarSceneLimit)
        {
            var encoded=scene.Data.ToByteArray();
            cache.Write(encoded);
            imports?.Remember(cache,scene.Data,encoded.Length);
        }
        return scene;
    }

    readonly bool tolerateMissing;
    internal static void WarnMissing(string message)=>Console.Error.WriteLine("Warning: "+message);

    SceneDocument ReadYamlPrefab(string path)
    {
        using var input=File.OpenRead(path);
        return ImportCache.Yaml.ReadScene(input,tolerateMissing?WarnMissing:null,
            hierarchyOnly:inventoryWorkers!=0 && tolerateMissing);
    }

    readonly Dictionary<string,Func<SceneDocument>> pendingPrefabs=new(StringComparer.Ordinal);

    void PreparePrefabs(SceneDocument source)
    {
        // Only import actual sibling prefab dependencies. Each worker owns its
        // own parser or ufbx handle. Expand nested prefabs and bind IDs only
        // in the original traversal, preserving cycle checks and errors.
        // Inventory already parallelizes whole files. Avoid nesting import pools.
        if(inventoryWorkers!=0 || ImportWorkers.Count==1)return;
        var paths=source.PrefabInstances.Select(p=>p.SourceGuid).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(g=>!models.ContainsKey(g) && resourceFiles.TryGetValue(g,out var file) &&
                !pendingPrefabs.ContainsKey(file) && !templates.ContainsKey(g) &&
                (IsModel(file) || file.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase)))
            .Select(g=>resourceFiles[g]).ToArray();
        if(paths.Length<2)return;
        var results=new Func<SceneDocument>[paths.Length];
        Parallel.For(0,paths.Length,new ParallelOptions { MaxDegreeOfParallelism=Math.Min(4,ImportWorkers.Count) },i=>
        {
            try
            {
                var scene=IsModel(paths[i])
                    ? ImportModel(paths[i],false) : ReadYamlPrefab(paths[i]);
                results[i]=()=>scene;
            }
            catch(Exception error)
            {
                var failure=ExceptionDispatchInfo.Capture(error);
                results[i]=()=>{ failure.Throw(); return null; };
            }
        });
        for(int i=0;i<paths.Length;i++)pendingPrefabs.Add(paths[i],results[i]);
    }
}
