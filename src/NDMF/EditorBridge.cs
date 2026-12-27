using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Object=UnityEngine.Object;

namespace UnityEngine.SceneManagement
{
    public readonly struct Scene(Unilacrum.SceneDocument document)
    {
        public bool IsValid()=>document!=null;
        public bool isLoaded=>document!=null && MofuRun.SceneBinding.Active?.Scene==document;
        public GameObject[] GetRootGameObjects()
        {
            if(!isLoaded)return [];
            return document.Roots.Select(n=>MofuRun.SceneBinding.Current.Objects[n.Id]).ToArray();
        }
        public static implicit operator Scene(Unilacrum.SceneDocument scene)=>new(scene);
    }
    public static class SceneManager
    {
        public static int sceneCount=>MofuRun.SceneBinding.Active==null?0:1;
        public static Scene GetSceneAt(int index)=>index==0 && sceneCount==1 ? GetActiveScene() : throw new System.ArgumentOutOfRangeException(nameof(index));
        public static Scene GetActiveScene()=>new(MofuRun.SceneBinding.Active?.Scene);
    }
}

namespace UnityEngine
{
    public static class Time
    {
        public static int frameCount=>MofuRun.SceneBinding.Active?.Root.GetInstanceID()??0;
    }
    public class UnityException(string message):Exception(message);
}

namespace nadena.dev.ndmf.localization
{
    // Diagnostics remain identifiable by their stable upstream keys.
    public sealed class Localizer
    {
        public bool TryGetLocalizedString(string key,out string message)
        {
            message=null;
            return false;
        }
    }
    internal static class NDMFLocales {internal static readonly Localizer L=new();}
}

namespace nadena.dev.ndmf.ui
{
    internal static class ErrorReportWindow
    {
        public static void ShowErrorReportWindow(){}
        public static void ShowReport(ErrorReport report){}
    }
    internal sealed class SimpleErrorUI : VisualElement
    {
        internal SimpleErrorUI(ErrorReport report,SimpleError error){}
        internal void AddAutofix(Action fix){}
        internal void AddStackTrace(string text){}
    }
    internal static class GeneratedAssetBundleExtractor
    {
        internal static bool IsAssetTypeHidden(Type type)=>false;
    }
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
        public static bool DeleteAsset(string path)=>MofuRun.SceneBinding.Active?.DeleteTemporaryAsset(path)==true;
        public static string GetAssetOrScenePath(Object obj)=>GetAssetPath(obj);
        public static bool IsForeignAsset(Object obj)=>!string.IsNullOrEmpty(GetAssetPath(obj));
        public static bool IsNativeAsset(Object obj)=>false;
        public static bool Contains(Object obj)=>obj is Material m ? m.Imported || !m.shader || !m.shader.HasDeclarations :
            obj is Mesh mesh ? !mesh.Temporary : EditorUtility.IsPersistent(obj);
    }
    public static class FileUtil
    {
        public static bool DeleteFileOrDirectory(string path)=>false;
    }
}

namespace nadena.dev.ndmf
{
    internal sealed class AssetSaver : IAssetSaver
    {
        readonly HashSet<Object> generated=new();
        internal AssetSaver(string path,string avatarName){}
        public void SaveAsset(Object asset)=>generated.Add(asset);
        public bool IsTemporaryAsset(Object asset)=>generated.Contains(asset) || !UnityEditor.AssetDatabase.Contains(asset);
        public Object CurrentContainer=>null;
        public IEnumerable<Object> GetPersistedAssets()=>generated;
        public void Dispose()=>generated.Clear();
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
