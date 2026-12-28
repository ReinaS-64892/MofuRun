// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.Linq;
using MofuRun;
using nadena.dev.ndmf;
using nadena.dev.ndmf.platform;
using nadena.dev.ndmf.reporting;
using net.rs64.TexTransTool.NDMF;
using Unilacrum;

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
        foreach (var platform in new[] { GenericPlatform.Instance, nadena.dev.ndmf.vrchat.VRChatPlatform.Instance })
        {
            var scene = new SceneDocument();
            scene.CreateGameObject("Avatar");
            new Build(scene).Run(platform.QualifiedName, trace: true);
            VerifyPasses(check, platform, false);
        }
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
        var allowed = plugins.Where(t => BuildPackages.Tools.Contains(t.Assembly) &&
            (withTTT || t.Assembly != typeof(NDMFPlugin).Assembly) &&
            (!BuildPackages.OptionalScripts.Any(s => s.Assembly == t.Assembly) ||
                components.Any(c => c.Assembly == t.Assembly)));
        var resolver = new PluginResolver(allowed, platform);
        var expected = resolver.Passes.SelectMany(phase => phase.Item2)
            .Where(pass => !pass.Skipped).Select(pass => pass.InstantiatedPass.QualifiedName);
        var executed = events.OfType<BuildEvent.PassExecuted>().Select(pass => pass.QualifiedName);
        check(expected.SequenceEqual(executed), $"NDMF pass order on {platform.QualifiedName} (TTT={withTTT})");
    }
}
