using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using BuildTarget = UnityEditor.BuildTarget;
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
    readonly SceneBinding binding;
    static Build()
    {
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
        var provider=PlatformRegistry.PlatformProviders.GetValueOrDefault(platform)??new Platform(platform);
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
        var plugins=PluginResolver.FindPluginTypes().Where(t=>ttt || t!=typeof(net.rs64.TexTransTool.NDMF.NDMFPlugin));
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

    const string Usage="""
        MofuRun INPUT.ulac OUTPUT.ulac [PLATFORM] [OPTIONS]
        MofuRun --list-components
        MofuRun --print-trace-settings

        Input and output use Unilacrum ScenePackages by default. OUTPUT must be a new file.
        The avatar selects the platform by default. Common platform IDs are
        nadena.dev.ndmf.generic and nadena.dev.ndmf.vrchat.avatar3.

        --project DIRECTORY     Resolve .meta GUIDs in Assets and Packages, also accepts INPUT.prefab
        --assets DIRECTORY      Resolve dependencies using .meta GUIDs below DIRECTORY
        --build-target TARGET   Set the SDK build target to pc (default), android or ios
        --sync-from PRIMARY     Read MA Sync Parameter Sequence from a primary .ulac (Legacy build)
        --trace-and-optimize    Add AAO Trace and Optimize if absent on the root
        --trace-settings FILE   Add or override Trace and Optimize settings using JSON
        --print-trace-settings  Print AAO component defaults as editable JSON
        --local-test            Prepare a Win64 Humanoid .ulac for Unilacrum Local Test (requires --project)
        --preview-shaders       Allow unlit previews of non-lilToon surfaces (requires --local-test)
        --project-components    Convert supported raw components to player snapshots
        --aao-settings FILE     Use ignored script references from AvatarOptimizerSettings.asset
        --aao-trace AREAS       Log AAO decisions on stderr (All or comma-separated names)
                                TraceAndOptimizeDecision,OptimizeTexture,AnimatorParser,
                                OptimizationMetrics,ApplyObjectMapping,BuildObjectMapping,Assertions
        --dump-aao              Print AAO settings, animation and GC diagnostics as JSON on stdout
        --dump-reactive         Print MA reactive diagnostics as JSON on stdout
        --list-components       List build script GUIDs and component types
        --help                  Print this help
        """;

    public static int Main(string[] args)
    {
        if(args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Usage);
            return 0;
        }
        if(args is ["--print-trace-settings"])
        {
            Console.WriteLine(SceneBinding.DefaultTraceSettings());
            return 0;
        }
        if(args is ["--list-components"])
        {
            foreach(var (guid,name) in ScriptCatalog.BuildScripts)Console.WriteLine($"{guid}\t{name}");
            return 0;
        }
        bool trace=false,projection=false,dump=false,dumpAao=false,project=false,localTest=false,previewShaders=false;
        TracingArea? areas=null;
        BuildTarget? target=null;
        string assets=null,syncFile=null,optimizerSettings=null,traceSettings=null;
        var paths=new List<string>();
        for(int i=0;i<args.Length;i++)
        {
            switch(args[i])
            {
                case "--trace-and-optimize" when !trace:trace=true;break;
                case "--local-test" when !localTest:localTest=true;break;
                case "--preview-shaders" when !previewShaders:previewShaders=true;break;
                case "--project-components" when !projection:projection=true;break;
                case "--dump-aao" when !dump && !dumpAao:dumpAao=true;break;
                case "--dump-reactive" when !dump && !dumpAao:dump=true;break;
                case "--build-target" when target==null && i+1<args.Length:
                    target=args[++i].ToLowerInvariant() switch
                    {
                        "pc"=>BuildTarget.StandaloneWindows64,
                        "android"=>BuildTarget.Android,
                        "ios"=>BuildTarget.iOS,
                        _=>null
                    };
                    if(target==null)return InvalidArguments();
                    break;
                case "--sync-from" when syncFile==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    syncFile=args[++i];
                    break;
                case "--trace-settings" when traceSettings==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    traceSettings=args[++i];
                    break;
                case "--aao-settings" when optimizerSettings==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    optimizerSettings=args[++i];
                    break;
                case "--aao-trace" when areas==null && i+1<args.Length:
                    if(!BuildLogging.Areas(args[++i],out var selection))return InvalidArguments();
                    areas=selection;
                    break;
                case "--project" when assets==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    project=true;
                    assets=args[++i];
                    break;
                case "--assets" when assets==null && i+1<args.Length && !args[i+1].StartsWith("--",StringComparison.Ordinal):
                    assets=args[++i];
                    break;
                default:
                    if(args[i].StartsWith("--",StringComparison.Ordinal))return InvalidArguments();
                    paths.Add(args[i]);
                    break;
            }
        }
        if(paths.Count is <2 or >3)return InvalidArguments();
        if(previewShaders && !localTest)return InvalidArguments();
        if(localTest && (!project || (target!=null && target!=BuildTarget.StandaloneWindows64) ||
            paths.Count==3 && paths[2]!=WellKnownPlatforms.VRChatAvatar30))return InvalidArguments();

        static int InvalidArguments()
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        try
        {
            ObjectSnapshot syncFrom=null;
            if(syncFile!=null)
            {
#if MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
                throw new InvalidDataException("--sync-from requires a Legacy build (dotnet run -c Legacy).");
#else
                using var source=File.OpenRead(syncFile);
                var primary=ScenePackage.Read(source,ScenePackage.ExtendedAvatarSceneLimit).Roots.Single();
                if(!primary.Snapshots.TryGetValue(SceneBinding.ParameterSyncKey,out syncFrom))
                    throw new InvalidDataException("--sync-from needs a primary build with MA Sync Parameter Sequence and a blueprint ID.");
#endif
            }
            SceneDocument scene;
            using (var input = File.OpenRead(paths[0]))
                scene = project && paths[0].EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
                    ? Unilacrum.Yaml.SceneYaml.Import(Unilacrum.Yaml.UnityYamlFile.Read(input)).Document
                    : ScenePackage.Read(input, ScenePackage.ExtendedAvatarSceneLimit);
            using var logging=new BuildLogging(areas??TracingArea.None,dump,target??BuildTarget.StandaloneWindows64,dumpAao);
            var build=new Build(scene,assets,project,previewMaterials:localTest);
            if(optimizerSettings!=null)build.binding.ReadOptimizerSettings(optimizerSettings);
            if(traceSettings!=null)build.binding.ReadTraceSettings(traceSettings);
            build.Run(paths.Count==3 ? paths[2] : null,projection,trace,syncFrom,localTest);
            string licenses=localTest ? build.binding.CompileLocalTest(previewShaders) : null;
            scene=build.Output;
            using var buffer = new MemoryStream();
            ScenePackage.Write(buffer, new SceneDocument(scene.Manifest,scene.Data), ScenePackage.ExtendedAvatarSceneLimit);
            var json=logging.ReadDump();
            WriteOutput(paths[0],paths[1],buffer,licenses);
            if(json!=null)Console.WriteLine(json);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(Environment.GetEnvironmentVariable("MOFURUN_DEBUG") == "1" ? ex.ToString() : ex.Message);
            return 1;
        }
    }

    static void WriteOutput(string input,string output,MemoryStream package,string licenses)
    {
        const string suffix=".licenses.txt";
        bool includeNotices=File.Exists(input+suffix);
        // A pre-existing output or companion file belongs to the caller.
        // Clean up only files this invocation successfully created.
        bool created=false,companion=false;
        try
        {
            using var stream=new FileStream(output,FileMode.CreateNew,FileAccess.Write);
            created=true;
            if(includeNotices || licenses!=null)
            {
                using var notices=new FileStream(output+suffix,FileMode.CreateNew,FileAccess.Write);
                companion=true;
                if(includeNotices)
                {
                    using var source=File.OpenRead(input+suffix);
                    source.CopyTo(notices);
                    if(licenses!=null)notices.WriteByte(10);
                }
                if(licenses!=null)notices.Write(System.Text.Encoding.UTF8.GetBytes(licenses));
            }
            package.WriteTo(stream);
        }
        catch
        {
            if(created)File.Delete(output);
            if(companion)File.Delete(output+suffix);
            throw;
        }
    }
}
