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

// This single upstream coroutine only yields frame boundaries. It exercises
// the preview's remapping calculation on separate proxy meshes in memory.
internal sealed class BlendShapeSyncPreviewChecks
{
    [NUnit.Framework.Test]
    public void RemapCurvePreview()
    {
        var test=new nadena.dev.modular_avatar.test.Tests.BlendShapeSyncRemapCurveTest();
        test.Setup();
        try
        {
            var preview=test.PreviewRemapsCurrentSourceProxyWeightWithoutChangingOriginal();
            try
            {
                while(preview.MoveNext())
                {
                    NUnit.Framework.Assert.That(preview.Current,NUnit.Framework.Is.Null);
                    UnityEditor.EditorApplication.FlushDelayed();
                }
            }
            finally {(preview as System.IDisposable)?.Dispose();}
        }
        finally {test.Teardown();}
    }
}
