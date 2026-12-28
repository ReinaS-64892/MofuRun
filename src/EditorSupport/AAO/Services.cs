// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Anatawa12.AvatarOptimizer
{
    namespace CheckForUpdate
    {
        static class Checker
        {
            public static string CurrentVersionName=>"1.9.27-beta.0";
            public static string LatestVersionName=>CurrentVersionName;
            public static bool OutOfDate=>false;
            public static bool IsBeta=>CurrentVersionName.Contains("-beta");
        }
        static class MenuItems {public static bool CheckForUpdateEnabled {get;set;}}
    }
    namespace BugReportHelper
    {
        // AAO's editor window normally receives these callbacks. Pass its
        // internal analysis objects straight through to Core, the only layer
        // that can reference both the report interface and AAO.
        internal abstract class Context
        {
            [ThreadStatic] public static Context Current;
            public abstract void AddTraceAndOptimizeStateReport(object context);
            public abstract void AddGcDebugInfo(Enum position, string text, GameObject root,
                Func<Renderer, object> mesh, IEnumerable<object> info, object state);
            public abstract void AnimatorParserResult(object context, object modifications);
        }
    }
    internal abstract class AvatarTagComponentEditorBase:UnityEditor.Editor
    {
        protected abstract void OnInspectorGUIInner();
    }
}
