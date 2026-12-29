using System;
using System.IO;
using System.Linq;
using UnityEditor;
using Unilacrum;
using static Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

internal static class SyncParameterTests
{
    const string Id="avtr-84f431fb-693e-438d-874e-037a4ef6649a";
    static SceneDocument Avatar(string id,params string[] names)
    {
        var root=PlaybackTests.Fixture();
        root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861,("blueprintId",Text(id)));
        root.AddMonoBehaviour("934543afe4744213b5621aa13a67e3b4",("PrimaryPlatform",Text("0")));
        root.AddMonoBehaviour("71a96d4ea0c344f39e277d82035bf9bd",("parameters",Sequence(names.Select(name=>
            Mapping(("nameOrPrefix",Text(name)),("syncType",Text("1")),("defaultValue",Text("3")),
                ("localOnly",Text(name=="Local"?"1":"0")),("saved",Text("1")))).ToArray())));
        return root.Scene;
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        string path=Path.Combine(directory,"pc.ulac");
        var pc=run(Avatar(Id,"B","Local","A"),true,["--build-target","pc","--trace-and-optimize"]);
        using(var output=File.Create(path))ScenePackage.Write(output,pc);
        string[] options=["--build-target","android","--sync-from",path,"--trace-and-optimize"];
#if MA_VRCSDK3_AVATARS_3_11_0_BETA_1_OR_NEWER
        check(!pc.Roots.Single().Snapshots.ContainsKey("MofuRun.ParameterSync"),"No legacy sync data in current SDK build");
        run(Avatar(Id,"B"),false,options);
#else
        var primary=pc.Roots.Single().Snapshots[MofuRun.SceneBinding.ParameterSyncKey];
        check(primary.Fields.Rows("parameters").Select(r=>r.Children.TextOf("name")).SequenceEqual(["A","B"]),
            "Primary build records only network parameters");
        var android=run(Avatar(Id,"B"),true,options);
        var assets=android.Roots.Single().Snapshots;
        var rows=assets[assets["AvatarDescriptor"].Fields.TextOf("expressionParameters")].Fields.Rows("parameters");
        check(rows.Select(r=>r.Children.TextOf("name")).SequenceEqual(["A","B"]) &&
            rows[0].Children.FlagOf("saved") && rows[0].Children.FloatOf("defaultValue")==3 &&
            rows[0].Children.FlagOf("networkSynced") && !assets.ContainsKey(MofuRun.SceneBinding.ParameterSyncKey),
            "Android inherits the PC-only synced parameter and retains shared values");
        run(Avatar(Id,"C"),false,options);
        run(Avatar("different","B"),false,options);
        run(Avatar(Id,"B"),false,["--sync-from",path]);
        var ios=run(Avatar(Id,"B"),true,["--build-target","ios"]);
        assets=ios.Roots.Single().Snapshots;
        check(assets[assets["AvatarDescriptor"].Fields.TextOf("expressionParameters")].Fields.Rows("parameters").Count==1,
            "Isolated MA parameter registry");
#endif
        check(EditorUserBuildSettings.activeBuildTarget==BuildTarget.StandaloneWindows64,"Build target restored");
    }
}
