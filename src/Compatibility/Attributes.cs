using System;

namespace UnityEngine
{
    public class PreferBinarySerializationAttribute : Attribute {}
    public class MultilineAttribute : Attribute { public MultilineAttribute(int lines=3) {} }
    public class SerializeReference : Attribute {}
}

namespace UnityEditor
{
    public static class AnimationMode
    {
        [ThreadStatic] static bool active;
        public static bool InAnimationMode() => active;
        public static void StartAnimationMode() => active = true;
        public static void StopAnimationMode() => active = false;
    }
}

namespace UnityEngine
{
    public static partial class Gizmos
    {
        public static Color color;
        public static void DrawLineStrip(ReadOnlySpan<Vector3> points,bool loop){}
    }
}
