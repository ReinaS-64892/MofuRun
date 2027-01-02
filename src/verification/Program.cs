using System;
using System.IO;
using System.Linq;
using NUnitLite;
using Unilacrum;
using Unilacrum.Yaml;

// The compatibility runtime has one active scene binding per thread.
nadena.dev.modular_avatar.test.SharedInterfaces.ITestSupport.Instance=new ModularAvatarSupport();
// Upstream debug/replay tests write diagnostics beneath Library. Isolate
// the editor project so real project assets are never used as scratch files.
var cwd=Environment.CurrentDirectory;
var project=Directory.CreateTempSubdirectory("mofurun-verification-");
try
{
    Environment.CurrentDirectory=project.FullName;
    Directory.CreateDirectory("Assets");
    Directory.CreateDirectory("Library");
    // Upstream tests invoke AvatarProcessor directly, bypassing the host's
    // per-avatar plugin selection. These suites load only MA, AAO and NDMF
    // fixtures. MA uses TTCE directly for blits even with the TTT plugin disabled.
    MofuRun.Build.EnsureInitialized();
    nadena.dev.ndmf.PluginDisablePrefs.SetPluginDisabled("net.rs64.tex-trans-tool",true);
    // Some MA fixtures mix build and preview cases in one upstream file.
    if(!args.Any(a=>a.StartsWith("--where",StringComparison.Ordinal)))
        args=[..args,"--where=method !~ 'Preview|ActiveSelfProxiesAreUniquePerGameObject'"];
    return new AutoRun().Execute(["--workers=0","--noresult",..args]);
}
finally
{
    Environment.CurrentDirectory=cwd;
    project.Delete(true);
}

internal static class Fixtures
{
    internal static readonly string Root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../upstream"));
    internal static SceneDocument Prefab(string path)
    {
        using var input=File.OpenRead(path);
        return SceneYaml.Import(UnityYamlFile.Read(input)).Document;
    }
    internal static string Guid(string path)=>File.ReadLines(path+".meta")
        .Single(s=>s.StartsWith("guid:",StringComparison.Ordinal))[5..].Trim();
}
