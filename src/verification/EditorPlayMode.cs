// Only coroutines using supported headless frame and wait operations
// are included by the NUnit fixtures below.
namespace UnityEngine.TestTools
{
    [System.AttributeUsage(System.AttributeTargets.Method)]
    internal sealed class UnityTestAttribute : System.Attribute { }
    internal sealed class EnterPlayMode { }
    internal sealed class ExitPlayMode { }
}
namespace UnityEditor
{
    [System.Flags]
    internal enum EnterPlayModeOptions { DisableDomainReload=1 }
    internal static class EditorSettings
    {
        public static EnterPlayModeOptions enterPlayModeOptions;
    }
}

namespace UnityEngine
{
    internal sealed class WaitForFixedUpdate {}
    internal sealed class WaitForSeconds(float seconds)
    {
        internal float Seconds {get;}=seconds;
    }
}
