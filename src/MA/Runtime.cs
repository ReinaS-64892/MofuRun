using System;
using UnityEngine.SceneManagement;
using nadena.dev.ndmf.preview;
using UnityEngine;

namespace UnityEngine
{
    public class PreferBinarySerializationAttribute : Attribute {}
    public class MultilineAttribute : Attribute { public MultilineAttribute(int lines=3) {} }
    public class SerializeReference : Attribute {}
}
namespace MofuRun
{
    internal partial class SceneBinding
    {
        // Each editor scene owns the hidden bones used by MA's job arrays.
        // The placeholder hierarchy must never enter the avatar itself.
        Transform armaturePlaceholders;
        internal static Transform ArmaturePlaceholders()
        {
            var binding=Current;
            var preview=NDMFPreviewSceneManager.GetPreviewScene();
            if(!binding.armaturePlaceholders)
                binding.armaturePlaceholders=new GameObject("Armature Lock Placeholders")
                    { hideFlags=HideFlags.HideAndDontSave }.transform;
            var root=binding.armaturePlaceholders.gameObject;
            if(root.scene!=preview) SceneManager.MoveGameObjectToScene(root,preview);
            return root.transform;
        }
    }
}
namespace UnityEditor
{
    public static class AnimationMode
    {
        public static bool InAnimationMode()=>false;
    }
}
namespace UnityEngine
{
    public static class Gizmos
    {
        public static Color color;
        public static void DrawLineStrip(ReadOnlySpan<Vector3> points,bool loop){}
    }
}
