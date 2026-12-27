using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unilacrum;
using nadena.dev.ndmf;
using nadena.dev.ndmf.platform;
using Anatawa12.AvatarOptimizer.Processors.TraceAndOptimizes;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.editor;
using Anatawa12.AvatarOptimizer;
using Anatawa12.AvatarOptimizer.Processors;
using Anatawa12.AvatarOptimizer.ndmf;

namespace MofuRun;

[RunsOnAllPlatforms]
internal class HierarchyPlugin : Plugin<HierarchyPlugin>
{
    protected override void Configure()
    {
        InPhase(BuildPhase.Resolving).Run(PlatformFilterPass.Instance)
            .Then.Run("Early Make Children", ctx => new MakeChildrenProcessor(true).Process(ctx));
        InPhase(BuildPhase.Transforming).Run(MoveToPluginPass.Instance).Then.Run(RemoveVertexColorPass.Instance);
        InPhase(BuildPhase.Optimizing)
            .Run("Index animation bindings", ctx => {
                ctx.GetState<AAOEnabled>().Enabled = ctx.GetComponents<Anatawa12.AvatarOptimizer.AvatarTagComponent>().Length != 0;
                if (ctx.GetState<AAOEnabled>().Enabled) ctx.GetState<AnimationIndex>().Index(ctx);
            })
            .Then.Run(LoadTraceAndOptimizeConfiguration.Instance)
            .Then.WithRequiredExtensions(new[] {typeof(MeshInfo2Context),typeof(GCComponentInfoContext)}, seq =>
                seq.Run("Make Children", ctx => new MakeChildrenProcessor(false).Process(ctx))
                    .Then.Run(SweepComponentsOrGameObjects.Instance)
                    .Then.Run(ConfigureMergeBone.Instance)
                    .Then.Run(ConfigureRemoveZeroSizedPolygon.Instance)
                    .Then.Run(MergeBoneProcessor.Instance)
                    .Then.Run(RemoveZeroSizedPolygonProcessor.Instance));
    }
}

internal class Build
{
    readonly SceneBinding binding;
    internal Build(SceneDocument scene) => binding = new SceneBinding(scene);
    internal void Run(string platform)
    {
        binding.Enter();
        try { Execute(platform); }
        finally { binding.Exit(); }
    }
    private void Execute(string platform)
    {
        var ctx = new BuildContext { AvatarRootObject = binding.Root, Scene = binding, PlatformProvider = new Platform(platform) };
        var resolver = new PluginResolver(new IPluginInternal[] { InternalPasses.Instance, HierarchyPlugin.Instance }, ctx.PlatformProvider);
        foreach (var step in new BuildStepPlan(resolver).Steps)
        {
            if (step.Kind == BuildStepKind.Complete) break;
            if (step.Kind == BuildStepKind.ActivateExtension) { ctx.Activate(step.ExtensionType); continue; }
            if (step.Kind == BuildStepKind.DeactivateExtension) { ctx.Deactivate(step.ExtensionType); continue; }
            var pass = step.Pass;
            Console.Error.WriteLine($"{step.PhaseName} / {pass.Description}");
            if (pass.Skipped) throw new NotSupportedException(pass.Description);
            pass.Execute(ctx);
            if (!binding.Root) throw new InvalidDataException("Avatar root was removed");
        }
        binding.CommitMeshes();
        foreach (var remover in ctx.GetComponents<ModularAvatarRemoveVertexColor>())
            UnityEngine.Object.DestroyImmediate(remover);
        foreach (var filter in ctx.GetComponents<ModularAvatarPlatformFilter>())
            UnityEngine.Object.DestroyImmediate(filter);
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
            new Build(scene).Run(args.Length == 3 ? args[2] : WellKnownPlatforms.Generic);
            using var buffer = new MemoryStream();
            ScenePackage.Write(buffer, scene, ScenePackage.AvatarSceneLimit);
            using var output = new FileStream(args[1], FileMode.CreateNew);
            buffer.WriteTo(output);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
