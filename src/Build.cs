using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using nadena.dev.ndmf;
using BuildContext = nadena.dev.ndmf.BuildContext;
using nadena.dev.ndmf.platform;
using nadena.dev.ndmf.runtime.components;
using nadena.dev.ndmf.vrchat;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.editor;
using Anatawa12.AvatarOptimizer;
using Anatawa12.AvatarOptimizer.Processors;
using Anatawa12.AvatarOptimizer.ndmf;

namespace MofuRun;

internal class Build
{
    readonly SceneBinding binding;
    static Build()
    {
        // Register the upstream relative-path callbacks used during animator virtualization.
        foreach(var type in new[]{typeof(PlatformRegistry),typeof(VRChatPlatform),typeof(nadena.dev.ndmf.multiplatform.editor.VRChatPlatformExtensions),
            typeof(HeuristicBoneMapper),typeof(MergeAnimatorProcessor),typeof(MergeBlendTreePass),typeof(ConstraintConverterPass),typeof(Anatawa12.AvatarOptimizer.APIInternal.ComponentInfoRegistry)})
            foreach(var method in type.GetMethods(System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic))
                if(method.IsDefined(typeof(UnityEditor.InitializeOnLoadMethodAttribute),false)) method.Invoke(null,null);
    }
    internal static void EnsureInitialized() { }
    internal Build(SceneDocument scene,string assets=null) => binding = new SceneBinding(scene,assets);
    internal SceneDocument Output=>binding.Scene;
    internal void Run(string platform,bool projectComponents=false,bool trace=false)
    {
        if(trace && !binding.Root.GetComponent<TraceAndOptimize>())binding.Root.AddComponent<TraceAndOptimize>();
        if (platform==null)
            platform = binding.Root.GetComponentsInChildren<Component>(true).Any(c => c.GetType().Namespace?.StartsWith("VRC.")==true
                || c is NDMFViewpoint or PortableBlendshapeVisemes or ModularAvatarRenameVRChatCollisionTags or ModularAvatarMergeAnimator or ModularAvatarMergeBlendTree
                or ModularAvatarMenuItem or ModularAvatarMenuInstaller or ModularAvatarMenuGroup or ModularAvatarParameters
                or ModularAvatarVRChatSettings or ModularAvatarBlendshapeSync or ModularAvatarReactiveMove
                or ModularAvatarVisibleHeadAccessory or ModularAvatarFloorAdjuster or ModularAvatarSyncParameterSequence
                or ModularAvatarNativeFT or ModularAvatarGlobalCollider or ModularAvatarConvertConstraints
                or ModularAvatarWorldFixedObject or ModularAvatarWorldScaleObject)
                ? WellKnownPlatforms.VRChatAvatar30 : WellKnownPlatforms.Generic;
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
        try { binding.Enter(); Execute(provider,projectComponents); }
        finally { binding.Exit(); }
    }
    private void Execute(INDMFPlatformProvider platform,bool projectComponents)
    {
        var ctx = new BuildContext(binding.Root,null,platform,false);
        var resolver = new PluginResolver(ctx.PlatformProvider);
        foreach (var step in new BuildStepPlan(resolver).Steps)
        {
            if (step.Kind == BuildStepKind.Complete) break;
            if(step.Kind==BuildStepKind.ActivateExtension)
            {
                if(step.ExtensionType==typeof(nadena.dev.ndmf.animator.VirtualControllerContext))binding.CheckControllers();
                ctx.RunExtensionContextActivation(step.Pass,step.ExtensionType);
                if(step.ExtensionType==typeof(nadena.dev.ndmf.animator.AnimatorServicesContext))
                    binding.BeginObjectRemapping(ctx.Extension<nadena.dev.ndmf.animator.AnimatorServicesContext>().ObjectPathRemapper);
                continue;
            }
            if(step.Kind==BuildStepKind.DeactivateExtension)
            {
                if(step.ExtensionType==typeof(nadena.dev.ndmf.animator.AnimatorServicesContext))
                    binding.EndObjectRemapping(ctx.Extension<nadena.dev.ndmf.animator.AnimatorServicesContext>().ObjectPathRemapper);
                if(step.ExtensionType==typeof(ObjectMappingContext) &&
                    ctx.Extension<ObjectMappingContext>().MappingBuilder is {} builder)binding.Mapping=builder.BuildObjectMapping();
                ctx.RunExtensionContextDeactivation(step.Pass,step.ExtensionType);
                if(step.ExtensionType==typeof(nadena.dev.ndmf.animator.VirtualControllerContext))binding.RememberControllers();
                continue;
            }
            var pass = step.Pass;
            if (pass.Skipped) continue;
            if(Debug.Verbose)Debug.Log($"{step.PhaseName} / {pass.Description}");
            if(pass.InstantiatedPass is EditSkinnedMeshComponentProcessor)binding.TrackShapeRenames(ctx);
            ctx.RunPassBody(pass);
            if(!ctx.Successful)throw new InvalidDataException(string.Join(Environment.NewLine,ctx.ErrorReport.Errors
                .Where(e=>e.TheError.Severity>=ErrorSeverity.Error).Select(e=>e.TheError.ToMessage())));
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
        binding.CommitMeshes();
        foreach(var animator in ctx.GetComponents<Animator>()) animator.WriteSkeleton();
        foreach (var c in ctx.GetComponents<Anatawa12.AvatarOptimizer.AvatarTagComponent>())
            UnityEngine.Object.DestroyImmediate(c);
        foreach(var c in ctx.GetComponents<Component>().OfType<INDMFEditorOnly>().ToArray())
            UnityEngine.Object.DestroyImmediate((Component)c);
        binding.FlushSdkFields();
        binding.RemapBindings();
        binding.WritePlayback();
        if(projectComponents)binding.ProjectComponents();
        binding.RefreshComponentOrder();
        binding.PruneReplacedResources();
    }

    public static int Main(string[] args)
    {
        int trace=Array.IndexOf(args,"--trace-and-optimize");
        if(trace>=0)args=[..args[..trace],..args[(trace+1)..]];
        int projection=Array.IndexOf(args,"--project-components");
        if(projection>=0)args=[..args[..projection],..args[(projection+1)..]];
        string assets=null;
        int assetOption=Array.IndexOf(args,"--assets");
        if(assetOption>=0 && assetOption+1<args.Length)
        {
            assets=args[assetOption+1];
            args=[..args[..assetOption],..args[(assetOption+2)..]];
        }
        if (args.Length is < 2 or > 3 || args.Any(s=>s.StartsWith("--",StringComparison.Ordinal)))
        {
            Console.Error.WriteLine("MofuRun INPUT OUTPUT [PLATFORM] [--assets DIRECTORY] [--project-components] [--trace-and-optimize]");
            return 2;
        }
        try
        {
            SceneDocument scene;
            using (var input = File.OpenRead(args[0])) scene = ScenePackage.Read(input, ScenePackage.AvatarSceneLimit);
            var build=new Build(scene,assets);
            build.Run(args.Length == 3 ? args[2] : null,projection>=0,trace>=0);
            scene=build.Output;
            using var buffer = new MemoryStream();
            ScenePackage.Write(buffer, new SceneDocument(scene.Manifest,scene.Data), ScenePackage.AvatarSceneLimit);
            using var output = new FileStream(args[1], FileMode.CreateNew);
            buffer.WriteTo(output);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(Environment.GetEnvironmentVariable("MOFURUN_DEBUG") == "1" ? ex.ToString() : ex.Message);
            return 1;
        }
    }
}
