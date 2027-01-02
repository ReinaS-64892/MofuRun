using System;
using System.Collections.Generic;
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
using ShapeProcessors=net.nekobako.BlendShapeModifier.Editor;
using WeightProcessors=net.nekobako.BoneWeightModifier.Editor;

namespace MofuRun;

internal class Build
{
    // For CLI platform IDs without a registered provider, let NDMF apply
    // its normal platform filters using the supplied qualified name.
    private sealed record NamedPlatform(string QualifiedName) : INDMFPlatformProvider
    {
        public string DisplayName => QualifiedName;
    }

    // The upstream device and its command encoders are shared by builds in
    // this process. Serialize NDMF execution, leaving import workers independent.
    static readonly System.Threading.Lock BuildGate = new();
    readonly SceneBinding binding;
    internal SceneBinding Binding => binding;
    internal Action<string,double> NdmfPassCompleted { get; init; }
    static Build()
    {
        EditorPackages.Current = new BuildPackages();
        nadena.dev.ndmf.reporting.BuildEvent.OnBuildEvent+=SceneBinding.TrackDefaultLayers;

        // The settings deserializer uses the shader registry's legacy bitmask delegate.
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(io.github.azukimochi.ShaderInfo).TypeHandle);

        // Load AAO's built-in and VRChat shader analyzers once. They register
        // via class constructors in the editor, some only by shader GUID.
        var shaderInfo=typeof(Anatawa12.AvatarOptimizer.API.ShaderInformation);
        foreach(var type in shaderInfo.Assembly.GetTypes())
            if(shaderInfo.IsAssignableFrom(type) && type.IsDefined(typeof(UnityEditor.InitializeOnLoadAttribute),false))
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);

        // Let NDMF capture our main-thread dispatcher on the first editor tick.
        _=NDMFSyncContext.Context;
        UpdateLoopController.GetPlaceholderRoot=SceneBinding.ArmaturePlaceholders;
        // Headless builds do not need ChangeStreamMonitor's live preview
        // invalidations. Keep explicit ObjectChangeEvents subscribers intact.
        foreach(var type in new[]{typeof(PlatformRegistry),typeof(VRChatPlatform),typeof(nadena.dev.ndmf.multiplatform.editor.VRChatPlatformExtensions),
            typeof(Aoyon.FaceTune.Platforms.VRChatSupport),
            typeof(jp.lilxyzw.outlinesmoother.OutlineSmootherProcessor),
            typeof(ShapeProcessors.BlendShapeSampleExpressionProcessor),typeof(ShapeProcessors.BlendShapeMergeExpressionProcessor),
            typeof(ShapeProcessors.BlendShapeFilterByAxisExpressionProcessor),typeof(ShapeProcessors.BlendShapeFilterByMaskExpressionProcessor),
            typeof(WeightProcessors.BoneWeightByVolumeProcessor),typeof(WeightProcessors.BoneWeightByMaskProcessor),
            // Reset NDMF's task budget on each editor tick so queued listener disposals can run.
            typeof(TaskThrottle),typeof(AsyncProfiler),
            typeof(UpdateLoopController),typeof(net.rs64.TexTransTool.TTTLog),typeof(HeuristicBoneMapper),typeof(MergeAnimatorProcessor),typeof(MergeBlendTreePass),typeof(ConstraintConverterPass),typeof(Anatawa12.AvatarOptimizer.APIInternal.ComponentInfoRegistry),
            typeof(Anatawa12.AvatarOptimizer.APIInternal.MeshRemovalProviderImpl),typeof(Anatawa12.AvatarOptimizer.APIInternal.UVUsageCompabilityAPIImpl)})
            foreach(var method in type.GetMethods(System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic))
                if(method.IsDefined(typeof(UnityEditor.InitializeOnLoadMethodAttribute),false)) method.Invoke(null,null);
    }
    internal static void EnsureInitialized() { }
    internal Build(SceneDocument scene,string assets=null,bool project=false,bool captureCubemapReferences=false,string localTestRoot=null,bool tolerateMissing=false,
        AvatarImportCache imports=null,bool allowUnsupportedComponents=false) =>
        binding=new SceneBinding(scene,assets,project:project,captureCubemapReferences:captureCubemapReferences,localTestRoot:localTestRoot,tolerateMissing:tolerateMissing,
            imports:imports,allowUnsupportedComponents:allowUnsupportedComponents);
    internal SceneDocument Output=>binding.Scene;
    internal static bool DefaultsToVRChat(GameObject root)=>root.GetComponentsInChildren<Component>(true).Any(c => c.GetType().Namespace?.StartsWith("VRC.")==true
                || BuildPackages.VRChatScripts.Contains(c.GetType())
                || c is NDMFViewpoint or PortableBlendshapeVisemes or ModularAvatarRenameVRChatCollisionTags or ModularAvatarMergeAnimator or ModularAvatarMergeBlendTree
                or ModularAvatarMenuItem or ModularAvatarMenuInstaller or ModularAvatarMenuGroup or ModularAvatarParameters
                or ModularAvatarVRChatSettings or ModularAvatarBlendshapeSync or ModularAvatarReactiveMove
                or ModularAvatarVisibleHeadAccessory or ModularAvatarFloorAdjuster or ModularAvatarSyncParameterSequence
                or ModularAvatarNativeFT or ModularAvatarGlobalCollider or ModularAvatarConvertConstraints
                or ModularAvatarWorldFixedObject or ModularAvatarWorldScaleObject);
    internal void Run(string platform,bool projectComponents=false,bool trace=false,ObjectSnapshot syncFrom=null,bool localTest=false,
        bool avatarBundle=false,bool preview=false,Action<string,string,float> progress=null)
    {
        if(localTest || avatarBundle)
        {
            platform=WellKnownPlatforms.VRChatAvatar30;
            projectComponents=true;
        }
        binding.AnimationIndex.PlayerProjection=projectComponents;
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
        using var gate = BuildGate.EnterScope();
        using var blits = net.rs64.TexTransTool.TTCEWgpuDeviceWithTTT4UnityHolder.BeginBlits();
        using var scope=new AmbientPlatform.Scope(provider);
        bool ttt=binding.Root.GetComponentsInChildren<net.rs64.TexTransTool.ITexTransToolTag>(true).Length!=0;
        try
        {
            binding.Blits = blits;
            binding.Enter();
            if(ttt)TexTrans.BeginBuild();
            Execute(provider,projectComponents,syncFrom,ttt,localTest || preview,progress);
        }
        finally
        {
            binding.Blits = null;
            try { if(ttt)TexTrans.EndBuild(); }
            finally { binding.Exit(); }
        }
    }
    private void Execute(INDMFPlatformProvider platform,bool projectComponents,ObjectSnapshot syncFrom,bool ttt,bool allowPreview,Action<string,string,float> progress)
    {
        binding.PrepareShapeChannels();
        var ctx = new BuildContext(binding.Root, "Assets/MofuRun", platform, isClone: false);
        using var diagnostics = new BuildDiagnostics(ctx.ErrorReport);
        new NdmfBuildSteps(binding, ctx, diagnostics, NdmfPassCompleted).Run(ttt, syncFrom, progress);

        progress?.Invoke("Projection", "Commit meshes and skeletons", .6f);
        binding.CommitMeshes();
        foreach(var animator in ctx.GetComponents<Animator>()) animator.WriteSkeleton(binding.RigSources.TryGetValue(animator.gameObject.Node.Id,out var model)?model:null);
        foreach (var c in ctx.GetComponents<Anatawa12.AvatarOptimizer.AvatarTagComponent>())
            UnityEngine.Object.DestroyImmediate(c);
        foreach(var c in ctx.GetComponents<Component>().Where(c=>c is INDMFEditorOnly or VRC.SDKBase.IEditorOnly).ToArray())
            UnityEngine.Object.DestroyImmediate(c);
        progress?.Invoke("Projection", "Remap animations and components", .65f);
        binding.FlushSdkFields();
        binding.RemapBindings();
        binding.RemapLegacyBindings();
        binding.WritePlayback();
        if(projectComponents)binding.ProjectComponents(allowPreview);
        binding.RefreshAnimationHashes();
        binding.RefreshComponentOrder();
        binding.PruneReplacedResources();
        binding.CommitTexturePixels();
        Unilacrum.AssetBundle.HumanoidRigBuilder.UpdateGeneric(binding.Scene,projectComponents);
    }
}
