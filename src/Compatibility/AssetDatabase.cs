using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MofuRun
{
    internal abstract partial class EditorContext
    {
        readonly Dictionary<string,string> assetPaths=new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> assetGuids=new(StringComparer.Ordinal);
        readonly Dictionary<string,Object> mainAssets=new(StringComparer.Ordinal);
        protected readonly Dictionary<Object,string> objectPaths=new();
        readonly Dictionary<string,List<Object>> subAssets=new(StringComparer.Ordinal);

        internal void AttachAsset(Object asset,Object container)
        {
            var path=AssetPath(container);
            if(path==null || !localAssets.Contains(path))throw new ArgumentException("Expected a temporary asset container");
            if(!asset || asset is GameObject or Component || objectPaths.ContainsKey(asset))
                throw new ArgumentException("Expected an unsaved asset");
            if(!subAssets.TryGetValue(path,out var list))subAssets.Add(path,list=new());
            list.Add(asset);
            objectPaths.Add(asset,path);
            asset.Imported=true;
            if(asset is Mesh mesh)mesh.Temporary=false;
        }

        internal bool IsSubAsset(Object asset)=>AssetPath(asset) is {} path &&
            subAssets.TryGetValue(path,out var list) && list.Contains(asset);
        internal Object[] AllAssets(string path)=>MainAsset(path) is {} asset ?
            [asset,..(subAssets.GetValueOrDefault(path)??[]).Where(a=>a)] : [];

        internal void DetachAsset(Object asset)
        {
            if(AssetPath(asset) is {} path && subAssets.TryGetValue(path,out var list) && list.Remove(asset))
                objectPaths.Remove(asset);
            asset.Imported=false;
            if(asset is Mesh mesh)mesh.Temporary=true;
        }

        // Editor tests and passes can create temporary project assets. Their
        // entire lifetime is scoped to this build, including virtual folders.
        protected readonly HashSet<string> localAssets=new(StringComparer.Ordinal);
        internal string SaveTemporaryAsset(string path,Object value)
        {
            if(localAssets.Contains(path))DeleteTemporaryAsset(path);
            localAssets.Add(path);
            var guid=Guid.NewGuid().ToString("N");
            if(value)
            {
                value.Imported=true;
                if(value is Mesh mesh)mesh.Temporary=false;
            }
            RegisterAssetPath(guid,path,value);
            return guid;
        }
        internal bool DeleteTemporaryAsset(string path)
        {
            bool removed=false;
            foreach(string file in localAssets.Where(f=>f==path || f.StartsWith(path+"/",StringComparison.Ordinal)).ToArray())
            {
                removed|=localAssets.Remove(file);
                assetPaths.Remove(assetGuids[file]);
                assetGuids.Remove(file);
                if(subAssets.Remove(file,out var owned))
                    foreach(var asset in owned)
                    {
                        objectPaths.Remove(asset);
                        asset.Imported=false;
                        if(asset is Mesh mesh)mesh.Temporary=true;
                    }
                if(mainAssets.Remove(file,out var old))
                {
                    MofuRun.EditorPackages.Current.NotifyObjectUpdate(old);
                    old.Imported=false;
                    if(old is Mesh mesh)mesh.Temporary=true;
                    objectPaths.Remove(old);
                }
            }
            return removed;
        }
        internal void RegisterAssetPath(string guid,string path,Object main=null)
        {
            assetPaths[guid]=path;
            assetGuids[path]=guid;
            if(!main)return;
            mainAssets[path]=main;
            objectPaths[main]=path;
        }
        internal string[] FindAssets(string filter,string[] folders)=>mainAssets
            .Where(pair=>folders.Any(folder=>pair.Key.StartsWith(folder,StringComparison.Ordinal)) &&
                (filter=="" || filter=="t:"+pair.Value.GetType().Name))
            .Select(pair=>assetGuids[pair.Key]).ToArray();
        internal string AssetPath(string guid)=>assetPaths.GetValueOrDefault(guid);
        internal string AssetGuid(string path)=>assetGuids.GetValueOrDefault(path);
        internal string AssetPath(Object value)
        {
            if (!value) return null;
            if (objectPaths.TryGetValue(value, out var path)) return path;
            return value is Component c && c.gameObject && UnityEditor.PrefabUtility.IsPartOfPrefabAsset(c)
                ? objectPaths.GetValueOrDefault(c.transform.root.gameObject) : null;
        }
        internal readonly Dictionary<string,Func<Object>> assetFactories=new(StringComparer.Ordinal);
        internal UnityEditor.AssetImporter Importer(string path) =>
            (mainAssets.GetValueOrDefault(path) as Texture2D)?.SourceImporter;

        internal Object MainAsset(string path)
        {
            if(!mainAssets.ContainsKey(path) && assetFactories.TryGetValue(path,out var load))
            {
                var asset=load();
                assetFactories.Remove(path);
                mainAssets[path]=asset;
                objectPaths[asset]=path;
            }
            return mainAssets.GetValueOrDefault(path);
        }
    }
}

namespace UnityEditor
{
    public enum ImportAssetOptions { Default, ForceUpdate, ForceSynchronousImport=8, ImportRecursive=256 }
    public static partial class AssetDatabase
    {
        // The in-memory editor has no persistent Unity local file IDs.
        public static bool TryGetGUIDAndLocalFileIdentifier(Object obj,out string guid,out long localId)
        {
            guid = "";
            localId = 0;
            return false;
        }

        public static void Refresh()
        {
            // Only an explicitly created scratch project supplies editable files.
            // User-supplied --assets repositories have their own GUID index.
            if(Application.ProjectDirectory==null || !Directory.Exists(Application.dataPath))return;
            var binding=MofuRun.EditorContext.Current;
            foreach(var file in Directory.EnumerateFiles(Application.dataPath,"*.txt"))
            {
                var path="Assets/"+Path.GetFileName(file);
                var text=File.ReadAllText(file);
                if(binding.MainAsset(path) is TextAsset asset)
                {
                    if(asset.text==text)continue;
                    asset.text=text;
                    MofuRun.EditorPackages.Current.NotifyObjectUpdate(asset);
                }
                else binding.SaveTemporaryAsset(path,new TextAsset(text){name=Path.GetFileNameWithoutExtension(file)});
            }
            MofuRun.EditorPackages.Current.FlushChanges();
        }
        public static void ImportAsset(string path,ImportAssetOptions options=ImportAssetOptions.Default)=>
            MofuRun.EditorPackages.Current.NotifyObjectUpdate(MofuRun.EditorContext.Current.MainAsset(path));
        public static bool CopyAsset(string path,string destination)
        {
            var asset=LoadMainAssetAtPath(path);
            if(!asset || MofuRun.EditorContext.Current.AssetGuid(destination)!=null)return false;
            if(asset is not Animations.AnimatorController)
                throw new NotSupportedException("Copying "+asset.GetType().Name);
            // Recreate subassets while preserving cross-layer and cyclic state
            // references. Clips and masks are independent project assets.
            var copies=new Dictionary<Object,Object>();
            var queue=new Queue<Object>();
            queue.Enqueue(asset);
            while(queue.TryDequeue(out var source))
            {
                if(copies.ContainsKey(source))continue;
                copies.Add(source,(Object)Activator.CreateInstance(source.GetType(),true));
                foreach(var reference in AssetGraph.References(source))
                    if(reference.Read() is Object obj && obj is Animations.AnimatorStateMachine or Animations.AnimatorState
                        or Animations.AnimatorTransitionBase or Animations.BlendTree or StateMachineBehaviour)queue.Enqueue(obj);
            }
            foreach(var (source,copy) in copies)AssetGraph.Copy(source,copy,copies);
            CreateAsset(copies[asset],destination);
            return true;
        }
        public static void AddObjectToAsset(Object obj,Object container)=>MofuRun.EditorContext.Current.AttachAsset(obj,container);
        public static void AddObjectToAsset(Object obj,string path)=>AddObjectToAsset(obj,LoadMainAssetAtPath(path)
            ?? throw new ArgumentException("Missing destination asset",nameof(path)));
        public static void RemoveObjectFromAsset(Object obj)=>MofuRun.EditorContext.Current.DetachAsset(obj);
        public static void CreateAsset(Object value,string path)=>MofuRun.EditorContext.Current.SaveTemporaryAsset(path,value);
        public static string CreateFolder(string parent,string name)=>MofuRun.EditorContext.Current.SaveTemporaryAsset(parent+"/"+name,null);
        public static bool IsValidFolder(string path)=>path=="Assets" || MofuRun.EditorContext.Current.AssetGuid(path)!=null && !MofuRun.EditorContext.Current.MainAsset(path);
        public static string GenerateUniqueAssetPath(string path)
        {
            var scene=MofuRun.EditorContext.Current;
            string candidate=path;
            var extension=System.IO.Path.GetExtension(path);
            for(int i=1;scene.AssetGuid(candidate)!=null;i++)candidate=path[..^extension.Length]+" "+i+extension;
            return candidate;
        }
        public static Object[] LoadAllAssetsAtPath(string path)=>
            MofuRun.EditorContext.Active?.AllAssets(path)??[];
    }
    [AttributeUsage(AttributeTargets.Method,AllowMultiple=true)]
    public class MenuItem(string name,bool validate=false,int priority=1000) : Attribute
    {
        public string menuItem=>name;
        public bool validateMenuItem=>validate;
        public int priorityValue=>priority;
    }
}
namespace UnityEngine
{
    public readonly record struct AnimatorStateInfo(int shortNameHash,float length=0,float normalizedTime=0,float speed=1);
}
