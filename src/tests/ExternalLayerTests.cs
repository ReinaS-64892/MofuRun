// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;
using net.puk06.TexStackEditor;
using net.puk06.TexStackEditor.Interfaces;
using net.rs64.TexTransTool.MultiLayerImage;
using Unilacrum;
using UnityEngine;
using static PackageTests;
using static Unilacrum.ComponentValue;

// Only the test assembly supplies these components. No input scripts are loaded.
internal static class ExternalLayerTests
{
    sealed class Paint : MonoBehaviour, VRC.SDKBase.IEditorOnly, IExternalToolCanBehaveAsImageLayerV1, ITSEExternalLayerProvider
    {
        public Vector2Int GetExternalLayerTextureSize() => new(5, 3);
        public void RenderExternalLayerTexture(RenderTexture destination) => LoadImage(destination);
        public void LoadImage(RenderTexture destination)
        {
            if (destination.sRGB || !destination.enableRandomWrite)
                throw new Exception("Expected a writable linear surface");
            var red = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            red.SetPixels32([new(255, 0, 0, 85)]);
            Graphics.Blit(red, destination);
        }
    }

    sealed class Grab : MonoBehaviour, VRC.SDKBase.IEditorOnly, IExternalToolCanBehaveAsGrabLayerV1
    {
        public void GrabBlending(RenderTexture canvas)
        {
            var temp = RenderTexture.GetTemporary(canvas.width, canvas.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var before = RenderTexture.active;
            try
            {
                Graphics.CopyTexture(canvas, 0, 0, temp, 0, 0);
                RenderTexture.active = temp;
                var sample = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
                sample.ReadPixels(new Rect(2, 1, 1, 1), 0, 0);
                GL.Clear(false, true, new UnityEngine.Color(0, 1, 0, 1));
                if (sample.GetPixels32()[0] != new Color32(255, 0, 0, 255))
                    throw new Exception("Grab must see the opaque image layer");
                Graphics.Blit(temp, canvas);
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(temp);
            }
        }
    }

    internal static void Verify(Action<bool, string> check)
    {
        foreach (bool tse in new[] { true, false })
        {
            var scene = TexTransTests.Avatar(8, 4);
            var stack = scene.Roots.Single().CreateChild("Stack");
            var target = Reference(2800000, TexTransTests.Target, 3);
            if (tse)
            {
                stack.AddMonoBehaviour(Script<TSELayerStack>(), ("TargetTexture", target));
                stack.CreateChild("Image").AddMonoBehaviour(Script<TSEExternalToolLayer>());
            }
            else
            {
                stack.AddMonoBehaviour(Script<MultiLayerImageCanvas>(),
                    ("TargetTexture", Mapping(("SelectTexture", target))));
                stack.CreateChild("Grab").AddMonoBehaviour(Script<ExternalToolAsLayer>());
                stack.CreateChild("Image").AddMonoBehaviour(Script<ExternalToolAsLayer>());
            }

            var build = new MofuRun.Build(scene);
            var root = build.Binding.Root.transform;
            root.Find("Stack/Image").gameObject.AddComponent<Paint>();
            if (!tse) root.Find("Stack/Grab").gameObject.AddComponent<Grab>();
            build.Run(null);
            using var stream = new MemoryStream();
            ScenePackage.Write(stream, build.Output);
            stream.Position = 0;
            var result = TexTransTests.Surface(ScenePackage.Read(stream));
            var pixels = result.Rgba32.ToArray().Chunk(4);
            // TSE blends red at 1/3 opacity over black in linear light (sRGB 156).
            if (tse)
                check(result.Width == 5 && result.Height == 3 &&
                    pixels.All(p => p is [>= 154 and <= 157, 0, 0, 84 or 85]),
                    $"TSE external layer blended onto transparent black: {result.Width}x{result.Height}, {string.Join(",", pixels.First())}");
            else
                check(result.Width == 8 && result.Height == 4 && pixels.All(p => p is [0, 255, 0, 85]),
                    "TTT ExternalToolAsLayer shares writable Image and Grab surfaces and restores alpha");
        }
    }
}
