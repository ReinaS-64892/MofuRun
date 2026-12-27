namespace nadena.dev.ndmf.preview
{
    public static class NDMFPreviewSceneManager
    {
        internal const string PreviewSceneName="___NDMF Preview___";

        public static bool IsPreviewScene(UnityEngine.SceneManagement.Scene scene)=>
            scene.isLoaded && scene==MofuRun.SceneBinding.Current.PreviewScene;

        public static UnityEngine.SceneManagement.Scene GetPreviewScene()
        {
            if(MofuRun.SceneBinding.Active is not {} binding)return default;
            if(!binding.PreviewScene.isLoaded)binding.PreviewScene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            return binding.PreviewScene;
        }
    }

    // A build runs synchronously on its calling thread. Work that the
    // editor would defer is dispatched by the headless update loop.
    public static class NDMFSyncContext
    {
        sealed class QueueContext:System.Threading.SynchronizationContext
        {
            public override void Post(System.Threading.SendOrPostCallback callback,object state)=>
                UnityEditor.EditorApplication.delayCall+=()=>callback(state);
        }
        public static readonly System.Threading.SynchronizationContext Context=new QueueContext();
        sealed class Restore(System.Threading.SynchronizationContext previous):System.IDisposable
        {
            public void Dispose()=>System.Threading.SynchronizationContext.SetSynchronizationContext(previous);
        }
        public static System.IDisposable Scope()
        {
            var restore=new Restore(System.Threading.SynchronizationContext.Current);
            System.Threading.SynchronizationContext.SetSynchronizationContext(Context);
            return restore;
        }
        public static void RunOnMainThread(System.Threading.SendOrPostCallback callback,object state)=>callback(state);
    }
}
