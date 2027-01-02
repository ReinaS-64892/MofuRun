// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using Anatawa12.AvatarOptimizer;
using Anatawa12.AvatarOptimizer.ndmf;
using Anatawa12.AvatarOptimizer.Processors;
using Anatawa12.AvatarOptimizer.Processors.OptimizationMetrics;
using Anatawa12.AvatarOptimizer.Processors.TraceAndOptimizes;
using nadena.dev.modular_avatar.core.editor;
using nadena.dev.modular_avatar.core.editor.plugin;
using nadena.dev.ndmf;
using nadena.dev.ndmf.animator;
using nadena.dev.ndmf.builtin;
using Unilacrum;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using BuildEvent = nadena.dev.ndmf.reporting.BuildEvent;
using BuildContext = nadena.dev.ndmf.BuildContext;

namespace MofuRun;

// AvatarProcessor constructs an unfiltered resolver and runs each pass together
// with its extension transitions. Use NDMF's single-step API so we can snapshot
// mappings while the extensions are still active. NDMF supplies the entire plan.
internal sealed class NdmfBuildSteps(SceneBinding binding, BuildContext context, BuildDiagnostics diagnostics,
    Action<string,double> passCompleted)
{
    bool syncApplied = false;

    internal void Run(bool includeTexTransTool, ObjectSnapshot syncFrom, Action<string,string,float> progress)
    {
        var resolver = new PluginResolver(BuildPackages.Plugins(binding.Root, includeTexTransTool), context.PlatformProvider);
        var steps = new BuildStepPlan(resolver).Steps;
        int index = 0;
        foreach (var step in steps)
        {
            float fraction = .2f + .4f * index++ / steps.Count;
            switch (step.Kind)
            {
                case BuildStepKind.ActivateExtension:
                    Activate(step);
                    break;
                case BuildStepKind.DeactivateExtension:
                    Deactivate(step);
                    break;
                case BuildStepKind.ExecutePass:
                    if (step.IsSkipped) break;
                    progress?.Invoke("NDMF", $"{step.PluginName} / {step.Pass.Description}", fraction);
                    if (passCompleted == null) RunPass(step, syncFrom);
                    else RunTimedPass(step, syncFrom);
                    break;
                case BuildStepKind.Complete:
                    progress?.Invoke("NDMF", "Finish passes", fraction);
                    context.Finish();
                    diagnostics.Check();
                    if (syncFrom != null && !syncApplied)
                        throw new InvalidDataException("--sync-from requires the VRChat avatar platform.");
                    return;
                default:
                    throw new NotSupportedException($"Unknown NDMF build step {step.Kind}");
            }
        }
        throw new InvalidDataException("Missing NDMF build completion step");
    }

    void Activate(BuildStep step)
    {
        if (step.ExtensionType == typeof(VirtualControllerContext)) binding.CheckControllers();
        context.RunExtensionContextActivation(step.Pass, step.ExtensionType);
        diagnostics.Check();
        if (step.ExtensionType == typeof(AnimatorServicesContext))
            binding.BeginObjectRemapping(context.Extension<AnimatorServicesContext>().ObjectPathRemapper);
    }

    void Deactivate(BuildStep step)
    {
        // NDMF drops its remapper on deactivation. AAO applies mappings to
        // Unity objects here, but cannot see references stored only in .ulac.
        if (step.ExtensionType == typeof(AnimatorServicesContext))
            binding.EndObjectRemapping(context.Extension<AnimatorServicesContext>().ObjectPathRemapper);
        if (step.ExtensionType == typeof(ObjectMappingContext) &&
            context.Extension<ObjectMappingContext>().MappingBuilder is { } builder)
        {
            binding.Mapping = builder.BuildObjectMapping();
            binding.PrepareRendererMappings();
        }
        context.RunExtensionContextDeactivation(step.Pass, step.ExtensionType);
        diagnostics.Check();
        if (step.ExtensionType == typeof(VirtualControllerContext)) binding.RememberControllers();
    }

    void RunTimedPass(BuildStep step, ObjectSnapshot syncFrom)
    {
        // The event supplies the pass duration, the current plan step identifies its owner.
        void OnEvent(BuildEvent ev)
        {
            if (ev is BuildEvent.PassExecuted pass && pass.QualifiedName == step.Pass.InstantiatedPass.QualifiedName)
                passCompleted(step.PluginName, pass.PassExecutionTime);
        }

        BuildEvent.OnBuildEvent += OnEvent;
        try { RunPass(step, syncFrom); }
        finally { BuildEvent.OnBuildEvent -= OnEvent; }
    }

    void RunPass(BuildStep step, ObjectSnapshot syncFrom)
    {
        var pass = step.Pass;
        var plugin = pass.Plugin.GetType().Assembly;
        using var meshJobs = plugin == typeof(Meshia.MeshSimplification.Ndmf.MeshiaMeshSimplifier).Assembly ||
                             plugin == typeof(com.aoyon.OverallNDMFMeshSimplifier.OverallNdmfMeshSimplifier).Assembly
            ? new MeshJobScope() : null;
        var instance = pass.InstantiatedPass;
        if (Debug.Verbose) Debug.Log($"{step.PhaseName} / {pass.Description}");
        using var rendering = instance is net.puk06.TexStackEditor.Editor.Ndmf.BuildTextures
            ? TexStack.Prepare(binding.Root) : null;
        if (instance is KRT.VRCQuestTools.Ndmf.BuildTargetConfigurationPass)
            QuestEditorComponents.ApplyEditorComponents(binding.Root);
        if (instance is KRT.VRCQuestTools.Ndmf.AvatarConverterResolvingPass)
            QuestEditorComponents.ValidateSettings(binding.Root);
        if (instance is LoadTraceAndOptimizeConfiguration) binding.RemapLegacyBindings();
        if (instance is RemoveLayerPass) binding.CheckLayerMerges();
        if (instance is EditSkinnedMeshComponentProcessor) binding.TrackShapeRenames(context);

        // An outfit can request deletion of its Merge Animator. VRChat still
        // needs a root animator for AAO after MA moves the FX to the descriptor.
        bool merging = instance is MergeAnimatorPluginPass &&
            context.PlatformProvider.QualifiedName == WellKnownPlatforms.VRChatAvatar30;
        var rig = merging ? binding.Root.GetComponent<Animator>()?.avatar : null;
#if !MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
        if (instance is nadena.dev.modular_avatar.core.editor.SyncParameterSequence.SyncParameterSequencePass)
        {
            binding.SyncParameters(syncFrom, () => context.RunPassBody(pass));
            syncApplied = true;
        }
        else
#endif
            context.RunPassBody(pass);
        diagnostics.Check();

        if (instance is CaptureOptimizationMetricsBefore or LogOptimizationMetricsAfter &&
            Anatawa12.AvatarOptimizer.BugReportHelper.Context.Current is OptimizationReport report &&
            context.GetState<AAOEnabled>().Enabled)
        {
            if (instance is CaptureOptimizationMetricsBefore) report.CaptureTexturesBefore(binding.Root);
            else report.CaptureMetrics(context);
        }
        if (!binding.Root) throw new InvalidDataException($"Avatar root was removed during {step.PhaseName} / {pass.Description}");
        if (merging && !binding.Root.GetComponent<Animator>())
            binding.Root.AddComponent<Animator>().avatar = rig;
        if (instance is SyncPlatformConfigPass && binding.Root.GetComponent<VRCAvatarDescriptor>() is { } descriptor)
        {
            // Platform sync pads short viseme lists with null entries. These
            // must not turn into AAO dependencies on the property "blendShape.".
            var names = descriptor.VisemeBlendShapes;
            int used = Array.FindLastIndex(names, name => name != null) + 1;
            if (used < names.Length) descriptor.VisemeBlendShapes = names[..used];
        }
    }
}
