using System;
using System.Linq;
using System.Collections.Generic;
using MofuRun;
using UnityEngine.SceneManagement;

namespace UnityEngine.SceneManagement
{
    // The CLI has a single document. Scene handles group its roots for NDMF
    // queries and keep error reports tied to the originating editor scene.
    internal sealed class SceneState(EditorContext owner,bool preview)
    {
        internal readonly EditorContext Owner=owner;
        internal readonly bool Preview=preview;
        internal bool Loaded=true;
        internal string Path="";
    }

    public readonly record struct Scene
    {
        internal Scene(EditorContext owner,bool preview=false)=>State=new(owner,preview);
        internal SceneState State {get;}
        public bool IsValid()=>State is {Loaded:true};
        public bool isLoaded=>IsValid() && State.Owner==EditorContext.Active;
        public string path=>State?.Path??"";
        public string name=>System.IO.Path.GetFileNameWithoutExtension(path);
        public GameObject[] GetRootGameObjects()
        {
            if(!isLoaded)return [];
            var owner=State.Owner;
            var self=this;
            return owner.Scene.Roots.Select(n=>owner.Objects[n.Id]).Where(go=>go && go.scene==self).ToArray();
        }
    }

    public static class SceneUtility
    {
        public static string GetScenePathByBuildIndex(int index)=>throw new ArgumentOutOfRangeException(nameof(index));
    }
    public static class SceneManager
    {
        public static int sceneCountInBuildSettings=>0;
        public static int sceneCount=>EditorContext.Active?.OpenScenes.Count??0;
        public static Scene GetSceneAt(int index)=>EditorContext.Current.OpenScenes[index];
        public static Scene GetActiveScene()=>EditorContext.Active?.ActiveScene??default;
        public static bool SetActiveScene(Scene scene)
        {
            if(!scene.isLoaded || scene.State.Preview)return false;
            EditorContext.Current.ActiveScene=scene;
            return true;
        }

        public static void MoveGameObjectToScene(GameObject go,Scene scene)
        {
            if(!go || go.transform.parent || !scene.isLoaded || go.Node.Scene!=scene.State.Owner.Scene)
                throw new ArgumentException("Expected a root and a loaded scene from the same build");
            go.RootScene=scene;
        }
    }
}

namespace UnityEditor.SceneManagement
{
    public enum NewSceneSetup { EmptyScene }
    public enum NewSceneMode { Single,Additive }

    public static class EditorSceneManager
    {
        public static Scene OpenScene(string path)=>throw new NotSupportedException("Opening project scenes");
        public static Action<Scene,string> sceneSaving;
        public static Action<Scene,NewSceneMode> sceneOpened;
        public static Action<Scene> sceneClosed;
        public static Action<Scene,NewSceneSetup,NewSceneMode> newSceneCreated;
        public static bool MarkSceneDirty(Scene scene)=>scene.isLoaded;
        public static Scene NewPreviewScene()=>new(EditorContext.Current,true);
        public static Scene NewScene(NewSceneSetup setup,NewSceneMode mode=NewSceneMode.Single)
        {
            var owner=EditorContext.Current;
            if(mode==NewSceneMode.Single)
                foreach(var old in owner.OpenScenes.ToArray())CloseScene(old,true);
            var scene=new Scene(owner);
            owner.OpenScenes.Add(scene);
            if(!owner.ActiveScene.isLoaded)owner.ActiveScene=scene;
            newSceneCreated?.Invoke(scene,setup,mode);
            return scene;
        }
        public static bool SaveScene(Scene scene,string path)
        {
            if(!scene.isLoaded || scene.State.Preview)return false;
            // Only the logical asset path exists in the temporary database.
            scene.State.Path=path;
            scene.State.Owner.SaveTemporaryAsset(path,null);
            return true;
        }
        public static bool ClosePreviewScene(Scene scene)=>scene.isLoaded && scene.State.Preview && CloseScene(scene,true);
        public static bool CloseScene(Scene scene,bool removeScene)
        {
            if(!scene.isLoaded)return false;
            if(!removeScene)throw new NotSupportedException("Retaining an unloaded scene is not supported");
            foreach(var root in scene.GetRootGameObjects())UnityEngine.Object.DestroyImmediate(root);
            scene.State.Loaded=false;
            var owner=scene.State.Owner;
            owner.OpenScenes.Remove(scene);
            if(owner.ActiveScene==scene)owner.ActiveScene=owner.OpenScenes.FirstOrDefault();
            sceneClosed?.Invoke(scene);
            return true;
        }
    }
}

namespace MofuRun
{
    internal abstract partial class EditorContext
    {
        internal readonly List<Scene> OpenScenes=new();
        internal Scene ActiveScene,PreviewScene;
    }
}
