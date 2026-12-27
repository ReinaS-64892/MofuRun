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
        internal string AssetPath(string guid)=>assetPaths.GetValueOrDefault(guid);
        internal string AssetGuid(string path)=>assetGuids.GetValueOrDefault(path);
        internal string AssetPath(Object value)=>value?objectPaths.GetValueOrDefault(value):null;
        internal Object MainAsset(string path)=>mainAssets.GetValueOrDefault(path);
    }
}

namespace UnityEditor
{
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
