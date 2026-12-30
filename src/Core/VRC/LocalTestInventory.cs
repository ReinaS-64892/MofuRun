// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Unilacrum;
using Unilacrum.Importers;

namespace MofuRun;

public sealed record LocalTestAvatar(string Id,string Name);

/// <summary>Private inventory. An unreadable asset is distinct from an empty one.</summary>
public sealed record LocalTestInventory(string Path,LocalTestAvatar[] Avatars,string? Error)
{
    public static IEnumerable<LocalTestInventory> Scan(string project) => Scan(project,false);
    public static IEnumerable<LocalTestInventory> Scan(string project,bool includeSdkAvatars) =>
        Scan(project,includeSdkAvatars,DefaultWorkers);
    public static int DefaultWorkers=>int.TryParse(Environment.GetEnvironmentVariable("MFR_IMPORT_WORKERS"),out int n)
        ? Math.Clamp(n,1,64) : Math.Min(Environment.ProcessorCount,64);
    public static IEnumerable<LocalTestInventory> Scan(string project,bool includeSdkAvatars,int workers,bool fullScan=false) =>
        Scan(project,includeSdkAvatars,workers,fullScan,new TexTransToolPsdImporter());

    public static IEnumerable<LocalTestInventory> Scan(string project,bool includeSdkAvatars,int workers,bool fullScan,IPrefabImporter importer) =>
        SceneBinding.ScanProject(project,includeSdkAvatars,workers,fullScan,importer);
}

internal sealed partial class SceneBinding
{
    // Model leaves cannot recurse into other prefabs. Share only their finished
    // templates so concurrent variants don't import the same geometry in parallel.
    sealed class InventoryModels
    {
        sealed class Entry { internal SceneDocument Template; }
        readonly Dictionary<string,Entry> entries=new(StringComparer.OrdinalIgnoreCase);
        long bytes;

        internal SceneDocument Get(SceneBinding worker,string guid)
        {
            Entry entry;
            lock(entries)
            {
                if(!entries.TryGetValue(guid,out entry))
                {
                    if(bytes>16*1024*1024 || entries.Count>=512)
                    {
                        entries.Clear();
                        bytes=0;
                    }
                    entries.Add(guid,entry=new Entry());
                }
            }
            lock(entry)
            {
                if(entry.Template!=null)return entry.Template;
                var template=worker.LoadModel(guid).Template;
                long size=template.Data.CalculateSize();
                lock(entries)bytes+=size;
                return entry.Template=template;
            }
        }
    }
    readonly InventoryModels inventoryModels;
    readonly int inventoryWorkers;

    // Index once per project. Discovery stops before rig, material and NDMF binding.
    private SceneBinding(DirectoryInfo project,int workers,bool fullScan,IPrefabImporter importer,SceneBinding index=null)
    {
        Build.EnsureInitialized();
        // Discovery needs only the hierarchy, never build-time PSD subasset registrations.
        importers=new(importer);
        inventoryDepths=new(StringComparer.OrdinalIgnoreCase);
        inventoryHints=new(StringComparer.OrdinalIgnoreCase);
        inventoryWorkers=workers;
        tolerateMissing=!fullScan;
        if(index==null)
        {
            inventoryModels=new();
            IndexAssetDirectory(project.FullName,true);
        }
        else
        {
            resourceFiles=index.resourceFiles;
            projectLayout=index.projectLayout;
            otherGuids=index.otherGuids;
            inventoryModels=index.inventoryModels;
        }
    }

    internal static IEnumerable<LocalTestInventory> ScanProject(string directory,bool includeSdkAvatars,int workers,bool fullScan,IPrefabImporter importer)
    {
        var project=new DirectoryInfo(directory);
        if(workers is <1 or >64)throw new ArgumentOutOfRangeException(nameof(workers));
        var scanner=new SceneBinding(project,workers,fullScan,importer);
        var pool=new ConcurrentBag<SceneBinding> { scanner };
        LocalTestInventory InspectFile(string file)
        {
            if(!pool.TryTake(out var worker))worker=new SceneBinding(project,workers,fullScan,importer,scanner);
            try { return worker.Inspect(file,fullScan); }
            finally { pool.Add(worker); }
        }
        // Start shallow builds without waiting for the slowest partition.
        // Keep a bounded window of work and emit in deterministic input order.
        var pending=new Queue<Task<LocalTestInventory>>();
        foreach(string folder in new[]{"Assets","Packages"})
        {
            string root=Path.Combine(project.FullName,folder);
            if(!Directory.Exists(root))continue;
            foreach(string file in BreadthFirst(root,folder=="Packages",includeSdkAvatars))
            {
                if(workers==1)yield return scanner.Inspect(file,fullScan);
                else
                {
                    pending.Enqueue(Task.Run(()=>InspectFile(file)));
                    if(pending.Count==workers)yield return pending.Dequeue().GetAwaiter().GetResult();
                }
            }
        }
        while(pending.TryDequeue(out var item))yield return item.GetAwaiter().GetResult();
    }

    static IEnumerable<string> BreadthFirst(string root,bool packages,bool includeSdk)
    {
        var options=new EnumerationOptions { AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false };
        var queue=new Queue<string>();
        queue.Enqueue(root);
        while(queue.TryDequeue(out var dir))
        {
            foreach(var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos("*",options)
                .OrderBy(e=>e.Name,StringComparer.Ordinal))
            {
                if(entry is DirectoryInfo)
                {
                    if(IgnoredProjectDirectory(entry.Name))continue;
                    // SDK dependencies remain in the project index.
                    if(!includeSdk && dir==root && (packages
                        ? entry.Name is "com.vrchat.avatars" or "com.vrchat.base"
                        : entry.Name=="VRCSDK"))continue;
                    queue.Enqueue(entry.FullName);
                }
                else if(entry.Extension.ToLowerInvariant() is ".prefab" or ".unity")yield return entry.FullName;
            }
        }
    }

    readonly Dictionary<string,int> inventoryDepths;
    long templateBytes;

    // Only YAML can supply the SDK components: imported FBX/OBJ nodes have
    // native renderers, transforms and animators. A variant can add a script
    // on a stripped owner or change an existing script, so inspect both sets
    // of documents and follow every source before ruling a file out.
    readonly Dictionary<string,(int Depth,bool Model)> inventoryHints;
    (int Depth,bool Model) InspectSources(SceneDocument doc,int level)
    {
        // A negative depth means the normal expansion must make the decision.
        if(doc.BehaviourSchemas.Any())return (-1,false);
        foreach(var c in doc.Nodes.SelectMany(n=>n.Components)
            .Concat(doc.PrefabInstances.SelectMany(i=>i.ComponentDocuments)))
        {
            if(c.ClassId!=114)continue;
            var type=ScriptCatalog.ResolveSdk(c,null);
            if(type==typeof(VRC.SDK3.Avatars.Components.VRCAvatarDescriptor) ||
                type==typeof(VRC.Core.PipelineManager))return (-1,false);
        }
        int depth=0;
        bool model=false;
        foreach(var instance in doc.PrefabInstances)
        {
            if(level>=128)return (-1,false);
            foreach(var edit in instance.Overrides)
            {
                string path=edit["propertyPath"].Scalar;
                if(path.StartsWith("m_Script",StringComparison.Ordinal) ||
                    path.StartsWith("m_EditorClassIdentifier",StringComparison.Ordinal))return (-1,false);
            }
            string guid=instance.SourceGuid;
            if(!resourceFiles.TryGetValue(guid,out var file))return (-1,false);
            if(IsModel(file))
            {
                model=true;
                depth=Math.Max(depth,1);
                continue;
            }
            if(!file.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))return (-1,false);
            if(!inventoryHints.TryGetValue(guid,out var child))
            {
                // Back edges and unreadable sources must still be diagnosed.
                inventoryHints.Add(guid,(-1,false));
                var nested=ReadYamlPrefab(file);
                pendingPrefabs[file]=()=>nested;
                child=InspectSources(nested,level+1);
                inventoryHints[guid]=child;
            }
            if(child.Depth<0 || level+1+child.Depth>128)return (-1,false);
            depth=Math.Max(depth,child.Depth+1);
            model|=child.Model;
        }
        return (depth,model);
    }

    // Recognize ordinary Unity model wrappers before constructing a YAML tree.
    // Possible avatar scripts, indirect prefabs and ambiguous syntax go
    // through the normal dependency walk, including its cycle and depth checks.
    bool ModelWrapper(string file)
    {
        if(!file.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))return false;
        var text=File.ReadAllText(file).AsSpan();
        if(!text.StartsWith("%YAML 1.1") || text.Contains('\\'))return false;
        const string script="  m_Script: {fileID: ";
        const string source="  m_SourcePrefab: {fileID: 100100000, guid: ";
        bool instance=false,model=false,behaviour=false;
        foreach(var line in text.EnumerateLines())
        {
            if(line.StartsWith("---"))
            {
                if(instance || behaviour)return false;
                instance=line.StartsWith("--- !u!1001 &");
                behaviour=line.StartsWith("--- !u!114 &");
                if(!instance && !behaviour && !line.StartsWith("--- !u!1 &") && !line.StartsWith("--- !u!4 &") &&
                    !line.StartsWith("--- !u!23 &") && !line.StartsWith("--- !u!33 &") &&
                    !line.StartsWith("--- !u!137 &"))return false;
            }
            else if(line.Contains("m_EditorClassIdentifier",StringComparison.Ordinal))
            {
                if(!line.TrimEnd().SequenceEqual("  m_EditorClassIdentifier:"))return false;
            }
            else if(line.Contains("m_Script",StringComparison.Ordinal))
            {
                if(!behaviour || !line.StartsWith(script))return false;
                int separator=line.IndexOf(", guid: ");
                if(separator<=script.Length || line.Length!=separator+8+32+10 ||
                    !line.EndsWith(", type: 3}") || !long.TryParse(line[script.Length..separator],out long id))return false;
                string guid=line.Slice(separator+8,32).ToString().ToLowerInvariant();
                var type=BuiltinComponents.SdkScript(guid,id);
                if(type==typeof(VRC.SDK3.Avatars.Components.VRCAvatarDescriptor) ||
                    type==typeof(VRC.Core.PipelineManager))return false;
                behaviour=false;
            }
            else if(line.Contains("m_SourcePrefab",StringComparison.Ordinal))
            {
                if(!instance || !line.StartsWith(source) || line.Length<source.Length+32 ||
                    !line[(source.Length+32)..].SequenceEqual(", type: 3}"))return false;
                string guid=line.Slice(source.Length,32).ToString();
                if(!resourceFiles.TryGetValue(guid,out string path) || !IsModel(path))return false;
                instance=false;
                model=true;
            }
        }
        return model && !instance && !behaviour;
    }

    LocalTestInventory Inspect(string file,bool fullScan)
    {
        try
        {
            if(!fullScan && ModelWrapper(file))return new(file,[],null);
            var source=ReadYamlPrefab(file);
            if(!fullScan && source.PrefabInstances.Count!=0 && InspectSources(source,0) is { Depth:>=0, Model:true })
                return new(file,[],null);
            var scene=ExpandPrefabs(source);
            return new(file,Avatars(scene).Select(n=>new LocalTestAvatar(n.Id,n.Name)).ToArray(),null);
        }
        catch(Exception ex)
        {
            // Do not reuse incomplete checks from a failed dependency walk.
            inventoryHints.Clear();
            return new(file,[],ex.ToString());
        }
        finally
        {
            // InstantiatePrefab clones each completed template before applying edits.
            // Retain those even if an outer variant fails, but release full FBX data.
            if(inventoryHints.Count>2048)inventoryHints.Clear();
            pendingPrefabs.Clear();
            models.Clear();
            modelIds.Clear();
            // Evict the whole dependency graph between entries. Ancestor removals
            // rely on all intermediate templates being available together.
            if(templateBytes>16*1024*1024/inventoryWorkers || templates.Count>512)
            {
                templates.Clear();
                variantBases.Clear();
                primaryRoots.Clear();
                inventoryDepths.Clear();
                templateBytes=0;
            }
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
