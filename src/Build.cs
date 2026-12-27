using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using nadena.dev.ndmf;
using BuildContext = nadena.dev.ndmf.BuildContext;
using nadena.dev.ndmf.platform;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.editor;
using Anatawa12.AvatarOptimizer;
using Anatawa12.AvatarOptimizer.Processors;
using Anatawa12.AvatarOptimizer.ndmf;

[assembly:ExportsPlugin(typeof(MofuRun.HierarchyPlugin))]

namespace MofuRun;

[RunsOnAllPlatforms]
internal class HierarchyPlugin : Plugin<HierarchyPlugin>
{
    protected override void Configure()
    {
        InPhase(BuildPhase.Resolving).Run(PlatformFilterPass.Instance);
        InPhase(BuildPhase.Transforming)
            .Run(MoveToPluginPass.Instance)
            .Then.Run(RenameCollisionTagsPass.Instance)
            .Then.Run("PhysBone Blocker",ctx => PhysboneBlockerPass.Process(ctx.AvatarRootObject))
            .Then.Run(RemoveVertexColorPass.Instance)
            .Then.Run("Strip MA Components",ctx =>
            {
                foreach (var c in ctx.GetComponents<nadena.dev.modular_avatar.core.AvatarTagComponent>())
                    UnityEngine.Object.DestroyImmediate(c);
            });
    }
}

internal class Build
{
    readonly SceneBinding binding;
    internal Build(SceneDocument scene) => binding = new SceneBinding(scene);
    internal void Run(string platform)
    {
        if (platform==null)
            platform = binding.Root.GetComponentsInChildren<Component>(true).Any(c => c.GetType().Namespace?.StartsWith("VRC.")==true
                || c is ModularAvatarRenameVRChatCollisionTags)
                ? WellKnownPlatforms.VRChatAvatar30 : WellKnownPlatforms.Generic;
        binding.Enter();
        try { Execute(platform); }
        finally { binding.Exit(); }
    }
    private void Execute(string platform)
    {
        var ctx = new BuildContext { AvatarRootObject = binding.Root, Scene = binding, PlatformProvider = new Platform(platform) };
        var resolver = new PluginResolver(ctx.PlatformProvider);
        foreach (var step in new BuildStepPlan(resolver).Steps)
        {
            if (step.Kind == BuildStepKind.Complete) break;
            if (step.Kind == BuildStepKind.ActivateExtension) { ctx.Activate(step.ExtensionType); continue; }
            if (step.Kind == BuildStepKind.DeactivateExtension) { ctx.Deactivate(step.ExtensionType); continue; }
            var pass = step.Pass;
            Console.Error.WriteLine($"{step.PhaseName} / {pass.Description}");
            if (pass.Skipped) continue;
            pass.Execute(ctx);
            if (!binding.Root) throw new InvalidDataException("Avatar root was removed");
        }
        binding.CommitMeshes();
        foreach(var animator in ctx.GetComponents<Animator>()) animator.WriteSkeleton();
        foreach (var c in ctx.GetComponents<Anatawa12.AvatarOptimizer.AvatarTagComponent>())
            UnityEngine.Object.DestroyImmediate(c);
        binding.FlushSdkFields();
        binding.RemapBindings();
        binding.PruneReplacedResources();
    }

    public static int Main(string[] args)
    {
        if (args.Length is < 2 or > 3)
        {
            Console.Error.WriteLine("MofuRun INPUT OUTPUT [PLATFORM]");
            return 2;
        }
        try
        {
            SceneDocument scene;
            using (var input = File.OpenRead(args[0])) scene = ScenePackage.Read(input, ScenePackage.AvatarSceneLimit);
            new Build(scene).Run(args.Length == 3 ? args[2] : null);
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
