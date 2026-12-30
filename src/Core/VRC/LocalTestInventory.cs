// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unilacrum;

namespace MofuRun;

public sealed record LocalTestAvatar(string Id,string Name);

/// <summary>Private inventory. An unreadable asset is distinct from an empty one.</summary>
public sealed record LocalTestInventory(string Path,LocalTestAvatar[] Avatars,string? Error)
{
    public static IEnumerable<LocalTestInventory> Scan(string project) => Scan(project,false);
    public static IEnumerable<LocalTestInventory> Scan(string project,bool includeSdkAvatars) =>
        SceneBinding.ScanProject(project,includeSdkAvatars);
}

internal sealed partial class SceneBinding
{
    // Index once per project. Discovery stops before rig, material and NDMF binding.
    private SceneBinding(DirectoryInfo project)
    {
        Build.EnsureInitialized();
        // Discovery needs only the hierarchy, never build-time PSD subasset registrations.
        importers=new(new TexTransToolPsdImporter());
        IndexAssetDirectory(project.FullName,true);
    }

    internal static IEnumerable<LocalTestInventory> ScanProject(string directory,bool includeSdkAvatars)
    {
        var project=new DirectoryInfo(directory);
        var scanner=new SceneBinding(project);
        var options=new EnumerationOptions
        {
            RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false
        };
        foreach(string folder in new[]{"Assets","Packages"})
        {
            string root=Path.Combine(project.FullName,folder);
            if(!Directory.Exists(root))continue;
            // Filter entry points only. User variants and scene instances may
            // still need prefabs, meshes and controllers from the SDK index.
            bool SdkAsset(string path)
            {
                string top=Path.GetRelativePath(root,path).Split(Path.DirectorySeparatorChar,2)[0];
                return folder=="Packages" ? top is "com.vrchat.avatars" or "com.vrchat.base" : top=="VRCSDK";
            }
            foreach(string file in Directory.EnumerateFiles(root,"*",options)
                .Where(f=>Path.GetExtension(f).ToLowerInvariant() is ".prefab" or ".unity").Order(StringComparer.Ordinal))
                if(includeSdkAvatars || !SdkAsset(file))yield return scanner.Inspect(file);
        }
    }

    LocalTestInventory Inspect(string file)
    {
        try
        {
            var scene=ExpandPrefabs(ReadYamlPrefab(file));
            return new(file,Avatars(scene).Select(n=>new LocalTestAvatar(n.Id,n.Name)).ToArray(),null);
        }
        catch(Exception ex) { return new(file,[],ex.ToString()); }
        finally
        {
            // Imported models can be large. Only keep the project index across assets.
            templates.Clear();
            variantBases.Clear();
            pendingPrefabs.Clear();
            models.Clear();
            modelIds.Clear();
        }
    }

    static IEnumerable<SceneNode> Avatars(SceneDocument scene)
    {
        var schemas=scene.MonoBehaviours.Where(b=>b.Resolved).ToDictionary(b=>b.Component,b=>b.TypeName);
        foreach(var node in scene.Nodes)
        {
            bool descriptor=false,pipeline=false;
            foreach(var component in node.Components.Where(c=>c.ClassId==114))
            {
                var type=ScriptCatalog.ResolveSdk(component,schemas.GetValueOrDefault(component));
                descriptor|=type==typeof(VRC.SDK3.Avatars.Components.VRCAvatarDescriptor);
                pipeline|=type==typeof(VRC.Core.PipelineManager);
            }
            if(descriptor && pipeline)yield return node;
        }
    }

    internal static SceneDocument SelectAvatar(SceneDocument scene,string id)
    {
        var root=Avatars(scene).SingleOrDefault(n=>n.Id==id)
            ?? throw new InvalidDataException("The selected Local Test avatar is missing or has changed.");
        // Settings such as lighting and NavMesh belong to the containing
        // scene, even when the avatar is its only root. Bundles require a prefab.
        if(scene.Roots.Count()==1 && root.ParentId==null && scene.Settings.Count==0)return scene;
        var children=scene.Nodes.ToLookup(n=>n.ParentId);
        var keep=new HashSet<string>();
        var queue=new Queue<string>();
        queue.Enqueue(id);
        while(queue.TryDequeue(out var current))
        {
            if(!keep.Add(current))throw new InvalidDataException("Avatar hierarchy cycle.");
            foreach(var child in children[current])queue.Enqueue(child.Id);
        }
        root.SetParent(null);
        var nodes=scene.Data.Nodes.Where(n=>keep.Contains(n.Id)).ToArray();
        scene.Data.Settings.Clear();
        scene.Data.Nodes.Clear();
        scene.Data.Nodes.Add(nodes);
        return new SceneDocument(scene.Manifest,scene.Data);
    }
}
