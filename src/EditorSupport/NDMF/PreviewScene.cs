// SPDX-License-Identifier: AGPL-3.0-or-later
namespace nadena.dev.ndmf.preview
{
    public static class NDMFPreviewSceneManager
    {
        internal const string PreviewSceneName="___NDMF Preview___";

        public static bool IsPreviewScene(UnityEngine.SceneManagement.Scene scene)=>
            scene.isLoaded && scene==MofuRun.EditorContext.Current.PreviewScene;

        public static UnityEngine.SceneManagement.Scene GetPreviewScene()
        {
            if(MofuRun.EditorContext.Active is not {} binding)return default;
            if(!binding.PreviewScene.isLoaded)binding.PreviewScene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            return binding.PreviewScene;
        }
    }
}
