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

    static SceneDocument ImportModel(string path,bool meshSource)
    {
        var cache=bridgeVersion.Value is {} version
            ? ImportCache.FileAsset("fbx",$"{typeof(UfbxBackend).Module.ModuleVersionId}:{version}:{meshSource}",path)
            : null;
        // The backend creates a default manifest. Reconstruct a fresh document
        // on every hit; links to external materials are still resolved later.
        if(cache?.Read() is {} bytes)
        {
            try { return new SceneDocument(new Unilacrum.Wire.Manifest { Major=1,Kind="scene" },
                Unilacrum.Wire.Scene.Parser.ParseFrom(bytes)); }
            catch(InvalidProtocolBufferException) { }
        }
        var backend=new UfbxBackend();
        var scene=meshSource?backend.ImportMeshSource(path):backend.Import(path);
        if(cache!=null && scene.Data.CalculateSize()<=ScenePackage.ExtendedAvatarSceneLimit)
            cache.Write(scene.Data.ToByteArray());
        return scene;
    }

    readonly Dictionary<string,Func<SceneDocument>> pendingModels=new(StringComparer.Ordinal);

    void PrepareModels(SceneDocument source)
    {
        // Only import actual sibling prefab dependencies. Each worker owns its
        // ufbx handle. Defer exceptions and binding to the original traversal.
        if(ImportWorkers.Count==1)return;
        var paths=source.PrefabInstances.Select(p=>p.SourceGuid).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(g=>!models.ContainsKey(g) && resourceFiles.TryGetValue(g,out var file) &&
                file.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase) && !pendingModels.ContainsKey(file))
            .Select(g=>resourceFiles[g]).ToArray();
        if(paths.Length<2)return;
        var results=new Func<SceneDocument>[paths.Length];
        Parallel.For(0,paths.Length,new ParallelOptions { MaxDegreeOfParallelism=Math.Min(4,ImportWorkers.Count) },i=>
        {
            try
            {
                var scene=ImportModel(paths[i],false);
                results[i]=()=>scene;
            }
            catch(Exception error)
            {
                var failure=ExceptionDispatchInfo.Capture(error);
                results[i]=()=>{ failure.Throw(); return null; };
            }
        });
        for(int i=0;i<paths.Length;i++)pendingModels.Add(paths[i],results[i]);
    }
}
