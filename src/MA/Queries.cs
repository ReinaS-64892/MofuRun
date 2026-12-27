using UnityEngine.UIElements;
using UnityEngine;

namespace UnityEditor
{
    public class SceneView
    {
        public static SceneView currentDrawingSceneView=>null;
        public Camera camera=>null;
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
        protected virtual void OnDestroy() { }
    }
    internal static class LogoDisplay {public static Texture2D LOGO_ASSET=>null;}
}
