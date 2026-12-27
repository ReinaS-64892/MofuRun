using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MofuRun
{
    internal sealed partial class SceneBinding
    {
        readonly Dictionary<string,string> assetPaths=new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> assetGuids=new(StringComparer.Ordinal);
        readonly Dictionary<string,Object> mainAssets=new(StringComparer.Ordinal);
        readonly Dictionary<Object,string> objectPaths=new();

        // Editor tests and passes can create temporary project assets. Their
        // entire lifetime is scoped to this build, including virtual folders.
        readonly HashSet<string> localAssets=new(StringComparer.Ordinal);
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
                if(mainAssets.Remove(file,out var old))
                {
                    old.Imported=false;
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
        internal string AssetPath(Object value)=>value?objectPaths.GetValueOrDefault(value):null;
        internal readonly Dictionary<string,Func<Object>> assetFactories=new(StringComparer.Ordinal);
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
    public enum ImportAssetOptions { Default, ForceUpdate }
    public static partial class AssetDatabase
    {
        public static void ImportAsset(string path,ImportAssetOptions options=ImportAssetOptions.Default)=>
            nadena.dev.ndmf.preview.ComputeContext.NotifyChanged(MofuRun.SceneBinding.Current.MainAsset(path));
        public static bool CopyAsset(string path,string destination)
        {
            var asset=LoadMainAssetAtPath(path);
            if(!asset || MofuRun.SceneBinding.Current.AssetGuid(destination)!=null)return false;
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
        public static void RemoveObjectFromAsset(Object value)
        {
            value.Imported=false;
            if(value is Mesh mesh)mesh.Temporary=true;
        }
        public static void CreateAsset(Object value,string path)=>MofuRun.SceneBinding.Current.SaveTemporaryAsset(path,value);
        public static string CreateFolder(string parent,string name)=>MofuRun.SceneBinding.Current.SaveTemporaryAsset(parent+"/"+name,null);
        public static bool IsValidFolder(string path)=>path=="Assets" || MofuRun.SceneBinding.Current.AssetGuid(path)!=null && !MofuRun.SceneBinding.Current.MainAsset(path);
        public static string GenerateUniqueAssetPath(string path)
        {
            var scene=MofuRun.SceneBinding.Current;
            string candidate=path;
            var extension=System.IO.Path.GetExtension(path);
            for(int i=1;scene.AssetGuid(candidate)!=null;i++)candidate=path[..^extension.Length]+" "+i+extension;
            return candidate;
        }
        public static Object[] LoadAllAssetsAtPath(string path)=>
            MofuRun.SceneBinding.Active?.MainAsset(path) is {} asset ? [asset] : [];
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
    public readonly record struct AnimatorStateInfo(int shortNameHash);
}
