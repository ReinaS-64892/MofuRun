using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Unilacrum;

internal static class FixtureMatrix
{
    // These fixtures exercise explicit validation failures or depend on
    // assets outside the three pinned repositories. Check the actual cause.
    static readonly Dictionary<string,string> Invalid=new()
    {
        ["DuplicatePBStripping_HumanoidInner"]="error.merge_armature.physbone_on_humanoid_bone",
        ["doublereplace"]="error.merge_animator.multiple_replacements",
        ["ParameterConflicts"]="error.rename_params.type_conflict"
    };
    static readonly Dictionary<string,string> Missing=new()
    {
        ["ProxyAnimTest"]="645a7092829eff9478fb3a29f959a6fa",
        ["RIS-Test"]="41bb6b2c6d143428e9d37199e4eb0e72",
        ["HaolanLike"]="mask: External object reference",
        ["TempAvatar"]="mask: External object reference",
        ["WithAnimatedObject"]="f81e8172c337a714894d6fdbd0900d8d",
        ["ClapSample"]="5acca5d9b1a37724880f1a1dc1bc54d3"
    };

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run)
    {
        string root=UpstreamTests.Source;
        var folders=new[]{"modular-avatar/UnitTests~","ndmf/UnitTests~","AvatarOptimizer/Test~","modular-avatar/Samples"};
        var files=folders.SelectMany(f=>Directory.EnumerateFiles(Path.Combine(root,f),"*.prefab",SearchOption.AllDirectories))
            .OrderBy(f=>f,StringComparer.Ordinal).ToArray();
        foreach(bool trace in new[]{false,true})
        {
            int built=0,invalid=0,missing=0;
            foreach(var path in files)
            {
                var scene=UpstreamTests.Read(path);
                string name=Path.GetFileNameWithoutExtension(path);
                var stderr=Console.Error;
                using var log=new StringWriter();
                try
                {
                    Console.SetError(log);
                    bool rejected=Invalid.TryGetValue(name,out var expected) || Missing.TryGetValue(name,out expected);
                    var output=run(scene,!rejected,trace?["--assets",root,"--trace-and-optimize"]:["--assets",root]);
                    if(rejected)
                    {
                        if(!log.ToString().Contains(expected,StringComparison.Ordinal))
                            throw new InvalidOperationException("Unexpected reason for rejection");
                        if(Invalid.ContainsKey(name))invalid++;
                        else missing++;
                        continue;
                    }
                    if(output.Nodes.SelectMany(n=>n.Components).Any(c=>MofuRun.ScriptCatalog.IsBuildScript(c)))
                        throw new InvalidOperationException("Build-only components survived");
                    PrefabTests.CheckModel(name,output,trace);
                    run(output,true,[]);
                    built++;
                }
                catch(Exception e)
                {
                    throw new InvalidOperationException($"Fixture {path}, trace={trace}\n{log}",e);
                }
                finally { Console.SetError(stderr); }
            }
            Console.WriteLine($"Trace={trace}  rebuilt={built}  invalid={invalid}  missing assets={missing}");
            if(invalid!=Invalid.Count || missing!=Missing.Count || built!=113)
                throw new InvalidOperationException("The upstream fixture set has changed");
        }
    }
}
