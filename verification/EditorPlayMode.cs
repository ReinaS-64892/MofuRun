// The upstream mapping suite mixes regular NUnit tests with [UnityTest]
// coroutines. The latter require editor play mode and aren't NUnit cases.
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
