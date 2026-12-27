using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEditor;
using nadena.dev.modular_avatar.test.Tests;

// Adapt the Unity coroutine entry points to NUnitLite, including the original
// fixture's ValueSource cases. Nested menu operations yield their own frames.
internal sealed class FacialInspectorChecks
{
    static IEnumerable<TestCaseData> Cases()
    {
        var type = typeof(NativeFacialTrackingInspectorTests);
        foreach (var method in type.GetMethods())
        {
            if (!method.IsDefined(typeof(UnityTestAttribute))) continue;
            if (method.GetParameters() is [])
                yield return new TestCaseData(method, null).SetName(method.Name);
            else if (method.GetParameters() is [var parameter] &&
                parameter.GetCustomAttribute<ValueSourceAttribute>() is { } values)
            {
                var field = type.GetField(values.SourceName, BindingFlags.Static | BindingFlags.NonPublic);
                foreach (var entry in (IEnumerable)field.GetValue(null))
                    yield return new TestCaseData(method, entry).SetName($"{method.Name}({entry})");
            }
            else throw new NotSupportedException("Unsupported coroutine " + method);
        }
    }
    [TestCaseSource(nameof(Cases))]
    public void Run(MethodInfo method, object argument)
    {
        var fixture = new NativeFacialTrackingInspectorTests();
        fixture.Setup();
        try { Advance((IEnumerator)method.Invoke(fixture, argument == null ? null : [argument])); }
        finally
        {
            try { fixture.CloseMountedInspector(); }
            finally { fixture.Teardown(); }
        }
    }
    static void Advance(IEnumerator routine)
    {
        try
        {
            while (routine.MoveNext())
            {
                if (routine.Current is IEnumerator child) Advance(child);
                else if (routine.Current == null) EditorApplication.FlushDelayed();
                else throw new NotSupportedException("Unsupported yield " + routine.Current.GetType());
            }
        }
        finally { (routine as IDisposable)?.Dispose(); }
    }
}
