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
    static class OptimizationMetricsSettings { public static bool EnableOptimizationMetrics=>true; }
    static class AAOL10N {public static string Tr(string key)=>key; public static string TryTr(string key)=>null; }
    static class AssetDescription { public static (string[] ExactMatch,System.Text.RegularExpressions.Regex[] RegexMatch) GetParametersReadByExternalTools()=>([],[]);public static Type[] GetMeaninglessComponents()=>[]; public static void Reload() {} }
    namespace CheckForUpdate
    {
        static class Checker
        {
            public static string CurrentVersionName=>"1.9.27-beta.0";
            public static string LatestVersionName=>CurrentVersionName;
            public static bool OutOfDate=>false;
        }
        static class MenuItems {public static bool CheckForUpdateEnabled=>false;}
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
        internal class RemoveMeshByMaskRenderFilter:IRenderFilter { public static readonly RemoveMeshByMaskRenderFilter Instance=new(); }
        internal class RemoveMeshByBlendShapeRenderFilter:IRenderFilter { public static readonly RemoveMeshByBlendShapeRenderFilter Instance=new(); }
        internal class RemoveMeshInBoxRenderFilter:IRenderFilter { public static readonly RemoveMeshInBoxRenderFilter Instance=new(); }
        internal class RemoveMeshByUVTileRenderFilter:IRenderFilter { public static readonly RemoveMeshByUVTileRenderFilter Instance=new(); }
    }
    internal static class MergePhysBoneValidator
    {
        public static void Validate(MergePhysBone config)
        {
            var inputs=config.componentsSet.GetAsList();
            if(inputs.Count==0) return;
            var targets=inputs.Select(pb=>pb.GetTarget()).ToArray();
            if(targets.Any(t=>!t.parent) || targets.Distinct().Count()!=targets.Length)
                BuildLog.LogError("Invalid PhysBone merge roots",config.name);
            if(config.makeParent ? config.transform.childCount>0 : targets.Any(t=>t.parent!=targets[0].parent))
                BuildLog.LogError("Incompatible PhysBone merge parents",config.name);
        }
    }
}
