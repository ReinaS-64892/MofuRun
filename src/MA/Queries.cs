using UnityEngine.UIElements;
using UnityEngine;

namespace UnityEditor
{
    public static class SceneView
    {
        public static void RepaintAll() {}
    }
}

namespace Unity.Profiling
{
    public readonly struct ProfilerMarker(string name)
    {
        public nadena.dev.ndmf.ProfilerScope Auto()=>new(name);
    }
}
namespace nadena.dev.modular_avatar.core.editor
{
    // The inspector hosts a serialized property tree, with no GUI display or layout.
    public abstract class MAEditorBase : UnityEditor.Editor
    {
        protected virtual VisualElement CreateInnerInspectorGUI()=>null;
        public sealed override VisualElement CreateInspectorGUI()=>CreateInnerInspectorGUI();
        public sealed override void OnInspectorGUI()=>OnInnerInspectorGUI();
        protected abstract void OnInnerInspectorGUI();
    }
    internal static class LogoDisplay {public static Texture2D LOGO_ASSET=>null;}
}
namespace nadena.dev.ndmf.preview
{
    public static class NDMFPreview {public static GameObject GetOriginalObjectForProxy(GameObject obj)=>obj;}
}
