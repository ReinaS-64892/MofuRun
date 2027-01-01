// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using MofuRun;
using nadena.dev.ndmf;
using nadena.dev.ndmf.platform;
using nadena.dev.ndmf.reporting;
using net.rs64.TexTransTool.NDMF;
using Unilacrum;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;

[assembly: ExportsPlugin(typeof(HostPlugin))]

// A host can have its own NDMF plugins. MofuRun must exclude them before
// constructing the resolver, even if NDMF can discover their attributes.
internal sealed class HostPlugin : Plugin<HostPlugin>
{
    internal static bool Constructed { get; private set; }
    public HostPlugin() => Constructed = true;
    protected override void Configure() { }
}

internal static class NdmfExecutionTests
{
    internal static void Verify(Action<bool, string> check)
    {
        ControllerChanges(check);
        var previous = BuildAvatar();
        // ObjectWatcher posts listener disposal to NDMF's main-thread queue.
        // The following builds must service that queue even after a long build.
        foreach (var platform in new[] { GenericPlatform.Instance, nadena.dev.ndmf.vrchat.VRChatPlatform.Instance })
        {
            var scene = new SceneDocument();
            scene.CreateGameObject("Avatar");
            new Build(scene).Run(platform.QualifiedName, trace: true);
            VerifyPasses(check, platform, false);
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        check(!previous.IsAlive, "NDMF releases earlier avatar scenes between builds");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference BuildAvatar()
    {
        var build = new Build(HumanoidTests.Model().Scene);
        build.Run(null, localTest: true);
        return new WeakReference(build.Binding);
    }

    static void ControllerChanges(Action<bool,string> check)
    {
        var scene=new SceneDocument();
        scene.CreateGameObject("Avatar");
        var binding=new SceneBinding(scene);
        try
        {
            binding.Enter();
            var ac=new AnimatorController();
            ac.AddLayer("Base");
            var state=ac.layers[0].stateMachine.AddState("Idle");
            var clip=new AnimationClip();
            state.motion=clip;
            var curve=AnimationCurve.Linear(0,0,1,1);
            var key=EditorCurveBinding.FloatCurve("Root",typeof(Transform),"m_LocalPosition.x");
            AnimationUtility.SetEditorCurve(clip,key,curve);
            bool changed=false;
            ac.OnAnimatorControllerDirty=()=>changed=true;
            void VerifyChange(Action edit,bool expected,string label)
            {
                changed=false;
                binding.RememberControllers();
                edit();
                binding.CheckControllers();
                check(changed==expected,label);
            }
            VerifyChange(()=>UnityEngine.Object.Instantiate(clip).curves[key].RemoveKey(0),false,
                "virtual clip copies have independent sorted keys");
            VerifyChange(()=>curve.postWrapMode=WrapMode.Loop,true,"detect edited wrap mode");
            VerifyChange(()=>curve.keys=[new(0,5),new(1,1)],true,"detect in-place key change");
            VerifyChange(()=>{clip.curves.Remove(key);clip.curves.Add(key with {path="Other"},curve);},
                true,"detect changed binding path with identical keyframes");
            VerifyChange(()=>ac.layers[0].defaultWeight=0.5f,true,"detect in-place layer change");
            VerifyChange(()=>{},false,"reuse unchanged controller");
        }
        finally {binding.Exit();}
    }

    internal static void VerifyPasses(Action<bool, string> check, INDMFPlatformProvider platform, bool withTTT,
        params Type[] components)
    {
        var events = BuildEvent.LastBuildEvents;
        check(events.First() is BuildEvent.BuildStarted && events.Last() is BuildEvent.BuildEnded,
            "NDMF starts and finishes the build");
        var plugins = PluginResolver.FindPluginTypes().ToArray();
        check(plugins.Contains(typeof(HostPlugin)) && !HostPlugin.Constructed, "Exclude plugins from the host");
        check(plugins.Contains(typeof(NDMFPlugin)), "Discover TTT's editor plugin independently of its components");

        // Compare the actual execution events to NDMF's ordered passes. This
        // also detects duplicate, missing and accidentally enabled passes.
        using var scope = new AmbientPlatform.Scope(platform);
        var vqt = typeof(KRT.VRCQuestTools.Ndmf.VRCQuestToolsNdmfPlugin);
        check(plugins.Contains(vqt), "Discover VQT's upstream editor plugin");
        bool withVqt = components.Any(c => c.Assembly == typeof(KRT.VRCQuestTools.Components.PlatformTargetSettings).Assembly);
        var allowed = plugins.Where(t => BuildPackages.Tools.Contains(t.Assembly) &&
            (withVqt || t.Assembly != vqt.Assembly) &&
            (withTTT || t.Assembly != typeof(NDMFPlugin).Assembly) &&
            (!BuildPackages.OptionalScripts.Any(s => s.Assembly == t.Assembly) ||
                components.Any(c => BuildPackages.PluginAssembly(c) == t.Assembly)));
        var resolver = new PluginResolver(allowed, platform);
        var expected = resolver.Passes.SelectMany(phase => phase.Item2)
            .Where(pass => !pass.Skipped).Select(pass => pass.InstantiatedPass.QualifiedName);
        var executed = events.OfType<BuildEvent.PassExecuted>().Select(pass => pass.QualifiedName);
        check(expected.SequenceEqual(executed), $"NDMF pass order on {platform.QualifiedName} (TTT={withTTT})");
    }
}
