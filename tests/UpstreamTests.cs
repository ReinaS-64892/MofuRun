using System;
using System.IO;
using System.Linq;
using Unilacrum;
using Unilacrum.Yaml;
using static MofuRun.PlaybackFields;

// Exercise actual serialized data from the pinned OSS repositories. The
// CLI always receives a ScenePackage, including for these editor fixtures.
internal static class UpstreamTests
{
    internal static readonly string Source=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../upstream"));
    internal static SceneDocument Read(string path)
    {
        using var stream=File.OpenRead(path);
        return SceneYaml.Import(UnityYamlFile.Read(stream)).Document;
    }
    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var fixtures=Path.Combine(Source,"modular-avatar/UnitTests~/VRChatTests");
        var rename=Path.Combine(fixtures,"RenameParametersTests");
        {
            var input=Read(Path.Combine(fixtures,"WorldFixedObjectTest/Simple.prefab"));
            var output=run(input,true,[]);
            check(output.Nodes.Any(n=>n.Snapshots.Values.Any(s=>s.TypeName=="ParentConstraint")),"MA Simple World Fixed Object fixture");
        }
        foreach(var test in new[]{"RenamesTransitionParameters","RaycastAndPhysBone/RaycastAndPhysBone"})
        {
            var input=Read(Path.Combine(rename,test+".prefab"));
            var output=run(input,true,["--assets",rename]);
            for(int pass=0;pass<2;pass++)
            {
                if(pass>0)output=run(output,true,[]);
                var root=output.Roots.Single();
                var conditions=root.Snapshots.Values.Where(s=>s.TypeName=="AnimatorController")
                    .SelectMany(c=>c.Fields.Rows("layers")).SelectMany(l=>l.Children.Rows("states"))
                    .SelectMany(state=>state.Children.Rows("transitions")).SelectMany(t=>t.Children.Rows("conditions"))
                    .Select(c=>c.Children.TextOf("parameter")).ToHashSet();
                if(test.StartsWith("Renames"))
                    check(conditions.Contains("y") && !conditions.Contains("x"),"MA upstream transition parameter remap");
                else
                {
                    check(new[]{"rc2_Hit","rc2_Ratio","rc2_Distance","pb2_IsGrabbed","pb2_Angle","pb2_Stretch","pb2_Squish"}
                        .All(conditions.Contains) && !conditions.Contains("pb2_Unmapped") && !conditions.Contains("rc2_Unmapped"),
                        "MA upstream raycast and PhysBone transitions: "+string.Join(",",conditions));
                    var names=output.Nodes.SelectMany(n=>n.Components).SelectMany(c=>c.Properties.Values("parameter"))
                        .Select(v=>v.Scalar).ToHashSet();
                    check(names.Contains("rc2") && names.Contains("pb2"),"SDK parameter writeback");
                }
            }
        }
    }
}
