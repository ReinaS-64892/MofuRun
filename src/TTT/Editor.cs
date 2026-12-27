using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading.Tasks;
using nadena.dev.ndmf.preview;
using UnityEngine;

namespace net.rs64.TexTransTool
{
    internal static class TTTImageAssets
    {
        public static Texture2D Logo => null;
        public static Texture2D VramICon => null;
    }
    internal static class EditorTextureUtility
    {
        public static Texture2D TryGetUnCompress(Texture2D source) => source;
        public static (bool, bool) GetOriginInformation(Texture2D texture) => (false, false);
    }
}

namespace net.rs64.TexTransTool.MultiLayerImage.Importer
{
    internal static class CanvasImportedImagePreviewManager
    {
        public static void InvalidatesCache(string guid) { }
        public static void InvalidatesCacheAll() { }
        public static Texture2D GetPreview(TTTImportedImage image) => throw new NotSupportedException();
        public static void PreloadPreviewImage(TTTImportedImage image) => throw new NotSupportedException();
    }
}

namespace net.rs64.TexTransTool.Editor.OtherMenuItem
{
    internal static class PreviewUtility
    {
        public static bool IsPreviewContains => false;
        public static void ExitPreviews() { }
    }
}

namespace net.rs64.TexTransTool.NDMF
{
    // The headless host runs the build passes, with no live preview targets.
    internal abstract class NoPreview : IRenderFilter
    {
        public ImmutableList<RenderGroup> GetTargetGroups(ComputeContext context) => [];
        public Task<IRenderFilterNode> Instantiate(RenderGroup group, IEnumerable<(Renderer, Renderer)> proxyPairs,
            ComputeContext context) => throw new NotSupportedException();
    }
    internal class TexTransDomainFilter : NoPreview
    {
        internal TexTransDomainFilter(TexTransPhase phase) { }
    }
    internal class EverythingUnlitTexture : NoPreview { }
    internal class PreviewIslandSelector : NoPreview { }
}

// Upstream separates runtime and editor assemblies. In the combined build,
// qualify the inspector base within the namespace containing TTTImportedImage.
namespace net.rs64.TexTransTool.MultiLayerImage
{
    public abstract class Editor : UnityEditor.Editor { }
}

namespace net.rs64.TexTransTool.Utils
{
    internal static class DecalGizmoUtility
    {
        public static void DrawGizmoQuad(Texture2D texture, Color color, Matrix4x4 matrix) { }
    }
}
