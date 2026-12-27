using System;
using System.Collections.Immutable;
using UnityEngine;
using nadena.dev.ndmf.preview;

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
    namespace Simulator
    {
        internal class ROSimulator:UnityEditor.EditorWindow
        {
            public static void OpenDebugger(GameObject obj)=>throw new NotSupportedException("Editor UI");
            internal static readonly PublishedValue<ImmutableDictionary<string,float>> PropertyOverrides=new(null,"ROSimulator.PropertyOverrides");
            internal static readonly PublishedValue<ImmutableDictionary<string,ModularAvatarMenuItem>> MenuItemOverrides=new(null,"ROSimulator.MenuItemOverrides");
        }
    }
    internal sealed class ScaleAdjusterPreview : DisabledRenderFilter {}
    internal sealed class MeshDeleterPreview : DisabledRenderFilter {}
    internal sealed class ShapeChangerPreview : DisabledRenderFilter {}
    internal sealed class ObjectSwitcherPreview : DisabledRenderFilter {}
    internal sealed class MaterialSetterPreview : DisabledRenderFilter {}
    internal sealed class ReactiveMovePreview : DisabledRenderFilter {}
    internal sealed class RemoveVertexColorPreview : DisabledRenderFilter {}
    internal static class LogoDisplay {public static Texture2D LOGO_ASSET=>null;}
}
namespace nadena.dev.ndmf.preview
{
    public static class NDMFPreview {public static GameObject GetOriginalObjectForProxy(GameObject obj)=>obj;}
}
