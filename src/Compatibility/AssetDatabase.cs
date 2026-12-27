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
            if(!mainAssets.ContainsKey(path) && assetFactories.Remove(path,out var load))
            {
                var asset=load();
                mainAssets[path]=asset;
                objectPaths[asset]=path;
            }
            return mainAssets.GetValueOrDefault(path);
        }
    }
}

namespace UnityEditor
{
    public static partial class AssetDatabase
    {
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
