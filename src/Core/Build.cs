using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using nadena.dev.ndmf;
using BuildContext = nadena.dev.ndmf.BuildContext;
using nadena.dev.ndmf.platform;
using nadena.dev.ndmf.preview;
using nadena.dev.ndmf.runtime.components;
using nadena.dev.ndmf.vrchat;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.armature_lock;
using nadena.dev.modular_avatar.core.editor;
using Anatawa12.AvatarOptimizer;
using Anatawa12.AvatarOptimizer.Processors;
using Anatawa12.AvatarOptimizer.Processors.OptimizationMetrics;
using Anatawa12.AvatarOptimizer.ndmf;

namespace MofuRun;

internal class Build
{
    // For CLI platform IDs without a registered provider, let NDMF apply
    // its normal platform filters using the supplied qualified name.
    private sealed record NamedPlatform(string QualifiedName) : INDMFPlatformProvider
    {
        public string DisplayName => QualifiedName;
    }

    readonly SceneBinding binding;
    internal SceneBinding Binding => binding;
    static Build()
    {
        EditorPackages.Current = new BuildPackages();
        nadena.dev.ndmf.reporting.BuildEvent.OnBuildEvent+=SceneBinding.TrackDefaultLayers;

        // Load AAO's built-in and VRChat shader analyzers once. They register
        // via class constructors in the editor, some only by shader GUID.
        var shaderInfo=typeof(Anatawa12.AvatarOptimizer.API.ShaderInformation);
        foreach(var type in shaderInfo.Assembly.GetTypes())
            if(shaderInfo.IsAssignableFrom(type) && type.IsDefined(typeof(UnityEditor.InitializeOnLoadAttribute),false))
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);

        // Let NDMF capture our main-thread dispatcher on the first editor tick.
        _=NDMFSyncContext.Context;
        UpdateLoopController.GetPlaceholderRoot=SceneBinding.ArmaturePlaceholders;
        // Register the upstream relative-path callbacks used during animator virtualization.
        foreach(var type in new[]{typeof(nadena.dev.ndmf.cs.ChangeStreamMonitor),typeof(PlatformRegistry),typeof(VRChatPlatform),typeof(nadena.dev.ndmf.multiplatform.editor.VRChatPlatformExtensions),
            typeof(AsyncProfiler),typeof(TogglablePreviewNode),typeof(TaskThrottle),typeof(VisibilityMonitor),typeof(ShadowBoneManager),
            typeof(UpdateLoopController),typeof(net.rs64.TexTransTool.TTTLog),typeof(HeuristicBoneMapper),typeof(MergeAnimatorProcessor),typeof(MergeBlendTreePass),typeof(ConstraintConverterPass),typeof(Anatawa12.AvatarOptimizer.APIInternal.ComponentInfoRegistry),
            typeof(Anatawa12.AvatarOptimizer.APIInternal.MeshRemovalProviderImpl),typeof(Anatawa12.AvatarOptimizer.APIInternal.UVUsageCompabilityAPIImpl)})
            foreach(var method in type.GetMethods(System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic))
                if(method.IsDefined(typeof(UnityEditor.InitializeOnLoadMethodAttribute),false)) method.Invoke(null,null);
    }
    internal static void EnsureInitialized() { }
    internal Build(SceneDocument scene,string assets=null,bool project=false,bool previewMaterials=false) =>
        binding=new SceneBinding(scene,assets,project:project,previewMaterials:previewMaterials);
    internal SceneDocument Output=>binding.Scene;
    internal static bool DefaultsToVRChat(GameObject root)=>root.GetComponentsInChildren<Component>(true).Any(c => c.GetType().Namespace?.StartsWith("VRC.")==true
                || c is NDMFViewpoint or PortableBlendshapeVisemes or ModularAvatarRenameVRChatCollisionTags or ModularAvatarMergeAnimator or ModularAvatarMergeBlendTree
                or ModularAvatarMenuItem or ModularAvatarMenuInstaller or ModularAvatarMenuGroup or ModularAvatarParameters
                or ModularAvatarVRChatSettings or ModularAvatarBlendshapeSync or ModularAvatarReactiveMove
                or ModularAvatarVisibleHeadAccessory or ModularAvatarFloorAdjuster or ModularAvatarSyncParameterSequence
                or ModularAvatarNativeFT or ModularAvatarGlobalCollider or ModularAvatarConvertConstraints
                or ModularAvatarWorldFixedObject or ModularAvatarWorldScaleObject);
    internal void Run(string platform,bool projectComponents=false,bool trace=false,ObjectSnapshot syncFrom=null,bool localTest=false)
    {
        if(localTest)
        {
            platform=WellKnownPlatforms.VRChatAvatar30;
            projectComponents=true;
        }
        if(trace && !binding.Root.GetComponent<TraceAndOptimize>())binding.Root.AddComponent<TraceAndOptimize>();
        platform??=DefaultsToVRChat(binding.Root) ? WellKnownPlatforms.VRChatAvatar30 : WellKnownPlatforms.Generic;
        if(platform==WellKnownPlatforms.VRChatAvatar30)
        {
            var root=binding.Root;
            var descriptor=root.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>()
                ?? root.AddComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>();
            descriptor.InitializeLayers();
            if(!root.GetComponent<Animator>()) root.AddComponent<Animator>();
        }
        if(PlatformRegistry.GetPrimaryPlatformForAvatar(binding.Root)==null)binding.Root.AddComponent<NDMFAvatarRoot>();
        var provider=PlatformRegistry.PlatformProviders.GetValueOrDefault(platform)??new NamedPlatform(platform);
        using var scope=new AmbientPlatform.Scope(provider);
        bool ttt=binding.Root.GetComponentsInChildren<net.rs64.TexTransTool.ITexTransToolTag>(true).Length!=0;
        try
        {
            binding.Enter();
            if(ttt)TexTrans.BeginBuild();
            Execute(provider,projectComponents,syncFrom,ttt,localTest);
        }
        finally
        {
            try { if(ttt)TexTrans.EndBuild(); }
            finally { binding.Exit(); }
        }
    }
    private void Execute(INDMFPlatformProvider platform,bool projectComponents,ObjectSnapshot syncFrom,bool ttt,bool localTest)
    {
        binding.PrepareShapeChannels();
        bool syncApplied=false;
        var ctx = new BuildContext(binding.Root,"Assets/MofuRun",platform,false);
        using var diagnostics=new BuildDiagnostics(ctx.ErrorReport);
        // TTT creates a native device even for an empty session. Load its
        // plugin only for avatars that contain its authoring components.
        var plugins=PluginResolver.FindPluginTypes().Where(t=>BuildPackages.Tools.Contains(t.Assembly) &&
            (ttt || t!=typeof(net.rs64.TexTransTool.NDMF.NDMFPlugin)));
        var resolver = new PluginResolver(plugins,ctx.PlatformProvider);
        foreach (var step in new BuildStepPlan(resolver).Steps)
        {
            if (step.Kind == BuildStepKind.Complete) break;
            if(step.Kind==BuildStepKind.ActivateExtension)
            {
                if(step.ExtensionType==typeof(nadena.dev.ndmf.animator.VirtualControllerContext))binding.CheckControllers();
                ctx.RunExtensionContextActivation(step.Pass,step.ExtensionType);
                diagnostics.Check();
                if(step.ExtensionType==typeof(nadena.dev.ndmf.animator.AnimatorServicesContext))
                    binding.BeginObjectRemapping(ctx.Extension<nadena.dev.ndmf.animator.AnimatorServicesContext>().ObjectPathRemapper);
                continue;
            }
            if(step.Kind==BuildStepKind.DeactivateExtension)
            {
                if(step.ExtensionType==typeof(nadena.dev.ndmf.animator.AnimatorServicesContext))
                    binding.EndObjectRemapping(ctx.Extension<nadena.dev.ndmf.animator.AnimatorServicesContext>().ObjectPathRemapper);
                if(step.ExtensionType==typeof(ObjectMappingContext) &&
                    ctx.Extension<ObjectMappingContext>().MappingBuilder is {} builder)
                {
                    binding.Mapping=builder.BuildObjectMapping();
                    binding.PrepareRendererMappings();
                }
                ctx.RunExtensionContextDeactivation(step.Pass,step.ExtensionType);
                diagnostics.Check();
                if(step.ExtensionType==typeof(nadena.dev.ndmf.animator.VirtualControllerContext))binding.RememberControllers();
                continue;
            }
            var pass = step.Pass;
            if (pass.Skipped) continue;
            if(Debug.Verbose)Debug.Log($"{step.PhaseName} / {pass.Description}");
            if(pass.InstantiatedPass is Anatawa12.AvatarOptimizer.Processors.TraceAndOptimizes.LoadTraceAndOptimizeConfiguration)
                binding.RemapLegacyBindings();
            if(pass.InstantiatedPass is RemoveLayerPass)binding.CheckLayerMerges();
            if(pass.InstantiatedPass is EditSkinnedMeshComponentProcessor)binding.TrackShapeRenames(ctx);
            // A standalone outfit can request deletion of the Animator
            // attached to its Merge Animator. The merged FX lives on the
            // descriptor, and VRChat still needs a root animator for AAO.
            bool merging=platform.QualifiedName==WellKnownPlatforms.VRChatAvatar30 &&
                pass.InstantiatedPass is nadena.dev.modular_avatar.core.editor.plugin.MergeAnimatorPluginPass;
            var rig=merging ? binding.Root.GetComponent<Animator>()?.avatar : null;
#if !MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
            if(pass.InstantiatedPass is nadena.dev.modular_avatar.core.editor.SyncParameterSequence.SyncParameterSequencePass)
            {
                binding.SyncParameters(syncFrom,()=>ctx.RunPassBody(pass));
                syncApplied=true;
            }
            else
#endif
                ctx.RunPassBody(pass);
            diagnostics.Check();
            if(pass.InstantiatedPass is CaptureOptimizationMetricsBefore or LogOptimizationMetricsAfter &&
                Anatawa12.AvatarOptimizer.BugReportHelper.Context.Current is OptimizationReport report &&
                ctx.GetState<AAOEnabled>().Enabled)
            {
                if(pass.InstantiatedPass is CaptureOptimizationMetricsBefore)report.CaptureTexturesBefore(binding.Root);
                if(pass.InstantiatedPass is LogOptimizationMetricsAfter)report.CaptureMetrics(ctx);
            }
            if(merging && binding.Root && !binding.Root.GetComponent<Animator>())
                binding.Root.AddComponent<Animator>().avatar=rig;
            if(pass.InstantiatedPass is nadena.dev.ndmf.builtin.SyncPlatformConfigPass &&
                binding.Root.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>() is {} descriptor)
            {
                // Platform sync pads short viseme lists with null entries.
                // These slots have no blend shape and must not turn into AAO
                // dependencies on the unassigned property "blendShape.".
                var names=descriptor.VisemeBlendShapes;
                int used=Array.FindLastIndex(names,n=>n!=null)+1;
                if(used<names.Length)descriptor.VisemeBlendShapes=names[..used];
            }
            if (!binding.Root) throw new InvalidDataException("Avatar root was removed");
        }
        ctx.Finish();
        diagnostics.Check();
        if(syncFrom!=null && !syncApplied)throw new InvalidDataException("--sync-from requires the VRChat avatar platform.");
        binding.CommitMeshes();
        foreach(var animator in ctx.GetComponents<Animator>()) animator.WriteSkeleton(binding.RigSource);
        foreach (var c in ctx.GetComponents<Anatawa12.AvatarOptimizer.AvatarTagComponent>())
            UnityEngine.Object.DestroyImmediate(c);
        foreach(var c in ctx.GetComponents<Component>().OfType<INDMFEditorOnly>().ToArray())
            UnityEngine.Object.DestroyImmediate((Component)c);
        binding.FlushSdkFields();
        binding.RemapBindings();
        binding.RemapLegacyBindings();
        binding.WritePlayback();
        if(projectComponents)binding.ProjectComponents(localTest);
        binding.RefreshComponentOrder();
        binding.PruneReplacedResources();
        Unilacrum.AssetBundle.HumanoidRigBuilder.UpdateGeneric(binding.Scene,projectComponents);
    }
}
