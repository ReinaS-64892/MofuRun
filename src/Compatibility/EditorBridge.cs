// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace UnityEngine
{
    public static class Time
    {
        public static float captureDeltaTime;
        public static int frameCount=>MofuRun.EditorContext.Active?.Root.GetInstanceID()??0;
    }
    public class UnityException(string message):Exception(message);
}

namespace VRC.SDKBase.Editor.BuildPipeline
{
    public interface IVRCSDKPreprocessAvatarCallback
    {
        int callbackOrder {get;}
        bool OnPreprocessAvatar(GameObject avatar);
    }
}

namespace UnityEditor
{
    public static partial class AssetDatabase
    {
        // All assets live in memory. Never edit the indexed source directory.
        public static void StartAssetEditing() {}
        public static void StopAssetEditing() {}
        public static void SaveAssets() {}
        public static bool DeleteAsset(string path)=>MofuRun.EditorContext.Active?.DeleteTemporaryAsset(path)==true;
        public static string GetAssetOrScenePath(Object obj)=>GetAssetPath(obj);
        public static bool IsForeignAsset(Object obj)=>!string.IsNullOrEmpty(GetAssetPath(obj));
        public static bool IsNativeAsset(Object obj)=>false;
        public static bool Contains(Object obj)=>EditorUtility.IsPersistent(obj);
    }
    public static class FileUtil
    {
        public static bool DeleteFileOrDirectory(string path)=>false;
    }
}

namespace UnityEngine
{
    public partial class Mesh
    {
        // UV distribution metrics are editor streaming metadata, absent
        // from SceneMesh. The serialized UV channels themselves are retained.
        public void RecalculateUVDistributionMetrics(){}
    }
}

namespace UnityEngine.Profiling
{
    public sealed class CustomSampler
    {
        public static CustomSampler Create(string name)=>new();
        public void Begin(Object context=null){}
        public void End(){}
    }
}
