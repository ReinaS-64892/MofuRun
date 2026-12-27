// SPDX-License-Identifier: AGPL-3.0-or-later
using UnityEngine;

namespace UnityEditor
{
    public class SceneView
    {
        public static SceneView currentDrawingSceneView=>null;
        public Camera camera=>null;
        public static void RepaintAll() {}
    }
}

namespace Unity.Profiling
{
    public readonly struct ProfilerMarker(string name)
    {
        public AutoScope Auto()
        {
            UnityEngine.Profiling.Profiler.BeginSample(name);
            return new AutoScope();
        }
        public readonly struct AutoScope : System.IDisposable
        {
            public void Dispose()=>UnityEngine.Profiling.Profiler.EndSample();
        }
    }
}
