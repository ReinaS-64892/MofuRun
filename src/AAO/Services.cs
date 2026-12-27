using System;
using System.Collections.Generic;
using System.Linq;
using Anatawa12.AvatarOptimizer.AnimatorParsersV2;
using Anatawa12.AvatarOptimizer.API;
using Anatawa12.AvatarOptimizer.Processors;
using Anatawa12.AvatarOptimizer.Processors.SkinnedMeshes;
using nadena.dev.ndmf;
using nadena.dev.ndmf.preview;
using UnityEngine;
using VRC.Dynamics;

namespace Anatawa12.AvatarOptimizer
{
    static class OptimizationMetricsSettings { public static bool EnableOptimizationMetrics {get;set;}=true; }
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
        internal abstract class Context
        {
            public static Context Current=>null;
            public abstract void AddTraceAndOptimizeStateReport(BuildContext context);
            public abstract void AddGcDebugInfo(InternalGcDebugPosition position,string text,GameObject root,
                Func<Renderer,MeshInfo2> mesh,IEnumerable<MaterialInformation> info,AnimatorAvatarRootState state);
            public abstract void AnimatorParserResult(BuildContext context,RootPropModNodeContainer modifications);
        }
    }
    namespace EditModePreview
    {
        internal class RemoveMeshByMaskRenderFilter:DisabledRenderFilter { public static readonly RemoveMeshByMaskRenderFilter Instance=new(); }
        internal class RemoveMeshByBlendShapeRenderFilter:DisabledRenderFilter { public static readonly RemoveMeshByBlendShapeRenderFilter Instance=new(); }
        internal class RemoveMeshInBoxRenderFilter:DisabledRenderFilter { public static readonly RemoveMeshInBoxRenderFilter Instance=new(); }
        internal class RemoveMeshByUVTileRenderFilter:DisabledRenderFilter { public static readonly RemoveMeshByUVTileRenderFilter Instance=new(); }
    }
    internal abstract class AvatarTagComponentEditorBase:UnityEditor.Editor
    {
        protected abstract void OnInspectorGUIInner();
    }
}
