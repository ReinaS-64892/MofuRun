using System;
using System.Linq;
using Unilacrum;
using static Unilacrum.ComponentValue;
using F=Unilacrum.SnapshotField;

static class DynamicsTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    const string Merge="2650884bd6834672915418cf56ffbfde";
    const string Physics="2a2c05204084d904aa4945ccff20d8e5";
    public static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        foreach(bool auto in new[]{true,false})
        {
            var scene=new SceneDocument();
            var avatar=scene.CreateGameObject("Avatar");
            var hair=avatar.CreateChild("Hair");
            var refs=new[]{ "Left","Right" }.Select(name=>
            {
                var strand=hair.CreateChild(name);
                strand.CreateChild("Tip");
                return strand.AddMonoBehaviour(Physics,1661641543,("allowGrabbing",Text("0")),("pull",Text("0.45")),
                    ("spring",Text("0.3")),("radius",Text("0.01"))).Reference;
            }).ToArray();
            if(auto) avatar.AddMonoBehaviour(Trace,("removeUnusedObjects",Text("0")));
            else avatar.CreateChild("Combined").AddMonoBehaviour(Merge,("componentsSet",Mapping(("mainSet",Sequence(refs)))),
                ("pullConfig",Mapping(("override",Text("1")),("value",Text("0.85")))));
            var result=run(scene,true);
            var merged=result.Nodes.SelectMany(n=>n.Components).Single().Properties;
            check(merged["rootTransform"]["fileID"].Scalar==hair.TransformReference["fileID"].Scalar &&
                merged["spring"].Scalar=="0.3" && merged["pull"].Scalar==(auto?"0.45":"0.85"),"merged PhysBone properties");
            check(run(result,true).Nodes.Count==result.Nodes.Count,"import generated PhysBone");
        }
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            var ears=root.CreateChild("Ears");
            for(int i=0;i<2;i++)
            {
                var ear=ears.CreateChild("Ear"+i);
                ear.CreateChild("Tip");
                ear.AddSnapshot(new ObjectSnapshot("AvatarComponent."+i,"VRCPhysBone",[
                    F.Scalar("allowGrabbing","int",0),F.Scalar("spring","float",.8f)]));
            }
            root.AddSnapshot(new ObjectSnapshot("AvatarDescriptor","VRCAvatarDescriptor",[]));
            root.AddMonoBehaviour(Trace,("removeUnusedObjects",Text("0")));
            var result=run(scene,true);
            var owner=result.Nodes.Single(n=>n.Snapshots.Values.Any(s=>s.TypeName=="VRCPhysBone"));
            var merged=owner.Snapshots.Values.Single();
            check(merged["rootTransform"].GetValue<string>()==ears.Id && merged["spring"].GetValue<float>()==.8f &&
                result.Roots.Single().Snapshots["AvatarDescriptor"]["networkIDs"].Children.Single()["gameObject"].GetValue<string>()==owner.Id,
                "merged snapshot and network ID");
            run(result,true);
        }
    }
}
