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
        ["RIS-Test"]="41bb6b2c6d143428e9d37199e4eb0e72",
        ["TempAvatar"]="mask: External object reference",
        ["WithAnimatedObject"]="f81e8172c337a714894d6fdbd0900d8d"
    };

    // Separate projection failures from data accepted by the scene model
    // that cannot be serialized by the current prefab writer.
    static string ProjectionError(string name,bool trace)=>name switch
    {
        "ScaleAdjuster_FixesHumanAvatarDescription" when !trace=>"AvatarDescriptor requires the avatar root",
        "ClapSample"=>"Missing menu icon for --project-components: MofuRun.MenuIcon.5acca5d9b1a37724880f1a1dc1bc54d3",
        "UnityBehaviorTester"=>"No managed layout for StoredComponent",
        _=>null
    };

    static bool VerifyBundle(string name,SceneDocument scene)
    {
        string expected=name switch
        {
            "DeletionTest_WithAnimation" or "Android Variant"=>"Expected a simple prefab name.",
            "BuiltinResourceTest" or "Fingerpen"=>"External materials require a resolver.",
            "NaNimationTest" or "NaNimationTest_no_bones" or "PreventMergingNaNimationBuffers"=>"Nonfinite animation value.",
            "PlayAudio" or "PlayAudioRemapping"=>"Unsupported playback script on AvatarBehaviour.",
            "ShapellAvatar"=>"Supply pixels for 'a834fed7e9986dc4499cbde908741a82-texture-0'",
            _=>null
        };
        try { PlaybackTests.Bundle(scene); }
        catch(Exception e) when(expected!=null && e.Message.Contains(expected,StringComparison.Ordinal))
        {
            return false;
        }
        if(expected!=null)throw new InvalidOperationException("Unexpectedly supported by the writer: "+name);
        return true;
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,bool bundle=false)
    {
        string root=UpstreamTests.Source;
        var folders=new[]{"modular-avatar/UnitTests~","ndmf/UnitTests~","AvatarOptimizer/Test~","modular-avatar/Samples"};
        var files=folders.SelectMany(f=>Directory.EnumerateFiles(Path.Combine(root,f),"*.prefab",SearchOption.AllDirectories))
            .OrderBy(f=>f,StringComparer.Ordinal).ToArray();
        foreach(bool trace in new[]{false,true})
        {
            int built=0,invalid=0,missing=0,projectionErrors=0,bundled=0;
            foreach(var path in files)
            {
                var scene=UpstreamTests.Read(path);
                string name=Path.GetFileNameWithoutExtension(path);
                var stderr=Console.Error;
                var stdout=Console.Out;
                using var report=new StringWriter();
                using var log=new StringWriter();
                try
                {
                    Console.SetError(log);
                    Console.SetOut(report);
                    var expected=Invalid.GetValueOrDefault(name) ?? Missing.GetValueOrDefault(name)
                        ?? (bundle?ProjectionError(name,trace):null);
                    string[] options=trace?["--assets",root,"--trace-and-optimize","--dump-aao"]:["--assets",root];
                    if(bundle)options=[..options,"--project-components"];
                    var output=run(scene,expected==null,options);
                    if(expected!=null)
                    {
                        if(!log.ToString().Contains(expected,StringComparison.Ordinal))
                            throw new InvalidOperationException("Unexpected reason for rejection");
                        if(Invalid.ContainsKey(name))invalid++;
                        else if(Missing.ContainsKey(name))missing++;
                        else projectionErrors++;
                        continue;
                    }
                    if(trace)
                    {
                        using var parsed=System.Text.Json.JsonDocument.Parse(report.ToString());
                        if(parsed.RootElement.GetProperty("stages").GetArrayLength()!=7)
                            throw new InvalidOperationException("Missing AAO diagnostics");
                    }
                    if(output.Nodes.SelectMany(n=>n.Components).Any(c=>MofuRun.ScriptCatalog.IsBuildScript(c)))
                        throw new InvalidOperationException("Build-only components survived");
                    PrefabTests.CheckModel(name,output,trace);
                    var rebuilt=run(output,true,[]);
                    if(bundle && VerifyBundle(name,rebuilt))bundled++;
                    built++;
                }
                catch(Exception e)
                {
                    throw new InvalidOperationException($"Fixture {path}, trace={trace}, bundle={bundle}\n{log}",e);
                }
                finally { Console.SetError(stderr); Console.SetOut(stdout); }
            }
            Console.WriteLine($"Trace={trace}  rebuilt={built}  invalid={invalid}  missing assets={missing}");
            if(bundle)Console.WriteLine($"Projection errors={projectionErrors}  bundled={bundled}  writer errors={built-bundled}");
            if(invalid!=Invalid.Count || missing!=Missing.Count || built+projectionErrors!=116 ||
                bundle && bundled!=(trace?104:103))
                throw new InvalidOperationException("The upstream fixture set has changed");
        }
    }
}
