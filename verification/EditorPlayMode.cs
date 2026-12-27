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

// The cached analysis checks only yield to let invalidation callbacks run.
// Run those coroutines on the same thread as the editor compatibility layer.
internal sealed class ReactiveChangeChecks
{
    [NUnit.Framework.TestCase("Parameter")]
    [NUnit.Framework.TestCase("Automatic")]
    [NUnit.Framework.TestCase("Parent")]
    public void Recompute(string change)
    {
        var test=new nadena.dev.modular_avatar.test.ReactiveComponent.ReactiveObjectAnalyzerDefaultTests();
        test.Setup();
        try
        {
            var routine=change switch
            {
                "Parameter"=>test.CachedAnalyze_InvalidatesWhenParameterProviderDefaultChanges(),
                "Automatic"=>test.CachedAnalyze_InvalidatesWhenAutomaticValueChanges(),
                "Parent"=>test.CachedAnalyze_InvalidatesWhenMenuMovesBetweenRemappedScopes(),
                _=>throw new System.ArgumentException(change)
            };
            try
            {
                while(routine.MoveNext())
                {
                    NUnit.Framework.Assert.That(routine.Current,NUnit.Framework.Is.Null);
                    UnityEditor.EditorApplication.FlushDelayed();
                }
            }
            finally {(routine as System.IDisposable)?.Dispose();}
        }
        finally {test.Teardown();}
    }
}
namespace UnityEngine
{
    internal sealed class WaitUntil(System.Func<bool> predicate)
    {
        internal bool keepWaiting=>!predicate();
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
