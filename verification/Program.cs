using System;
using System.IO;
using System.Linq;
using NUnitLite;
using Unilacrum;
using Unilacrum.Yaml;

// The compatibility runtime has one active scene binding per thread.
nadena.dev.modular_avatar.test.SharedInterfaces.ITestSupport.Instance=new ModularAvatarSupport();
return new AutoRun().Execute(["--workers=0","--noresult",..args]);

internal static class Fixtures
{
    internal static readonly string Root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../upstream"));
    internal static SceneDocument Prefab(string path)
    {
        using var input=File.OpenRead(path);
        return SceneYaml.Import(UnityYamlFile.Read(input)).Document;
    }
    internal static string Guid(string path)=>File.ReadLines(path+".meta")
        .Single(s=>s.StartsWith("guid:",StringComparison.Ordinal))[5..].Trim();
}
