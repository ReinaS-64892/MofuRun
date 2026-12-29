using System;
using System.IO;
using Descriptor=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor;
using Animator=UnityEngine.Animator;
using System.Runtime.InteropServices;
using F=Unilacrum.SnapshotField;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;
using static Unilacrum.ConstraintAxes;

internal static class ConstraintTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    const string Convert="e362b3df8a3d478c82bf5ffe18f622e6";
    const string WorldScale="e113c01563a14226b5e863befe6fe769";
    const string WorldFixed="0e2d9f1d69e34b92a96e6cc162770fad";
    const string ReactiveMove="34bd6a44656b4f2aa58598c1d54e2454";

    static SceneNode Model()
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        scene.AddMaterial("mat",Vector3.One);
        scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        var item=root.CreateChild("Item");
        item.MeshId="mesh";
        item.MaterialId="mat";
        item.LocalPosition=new(1,2,3);
        return root;
    }
    internal static void External(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var template=new SceneDocument();
            var parent=template.CreateGameObject("Anchor");
            parent.LocalPosition=Vector3.UnitZ;
            var target=parent.CreateChild("Focus");
            target.LocalPosition=Vector3.UnitX;
            var asset=Unilacrum.Yaml.SceneYaml.Export(template,"anchor.prefab").Single();
            string file=Path.Combine(folder.FullName,asset.Path);
            File.WriteAllText(file,asset.Content.Source);
            File.WriteAllText(file+".meta",asset.Metadata.Source);

            var root=Model();
            static ComponentValue Zero()=>Mapping(("x",Text("0")),("y",Text("0")),("z",Text("0")));
            long id=target.UnityIds().Value.Transform;
            ComponentValue Source()=>Mapping(("sourceTransform",Reference(id,asset.Guid)),("weight",Text("0.5")));
            root.Find("Item").AddComponent(1818360608,"PositionConstraint",
                ("m_Enabled",Text("1")),("m_Weight",Text("1")),("m_Active",Text("1")),
                ("m_TranslationAtRest",Zero()),("m_TranslationOffset",Zero()),
                ("m_AffectTranslationX",Text("1")),("m_AffectTranslationY",Text("1")),("m_AffectTranslationZ",Text("1")),
                ("m_Sources",Sequence(Source(),Source())));
            run(root.Scene,false,[]);
            var output=run(root.Scene,true,["--assets",folder.FullName,"--project-components"]);
            for(int pass=0;pass<2;pass++)
            {
                if(pass!=0)output=run(output,true,["--trace-and-optimize"]);
                var keys=output.Roots.Single().Snapshots;
                var anchor=keys[$"AvatarConstraintSource.{asset.Guid}:{id}"];
                var source=keys[anchor.Fields.TextOf("m_Father")];
                var position=output.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="PositionConstraint");
                var rows=position.Fields.Rows("m_Sources").ToArray();
                check(position["m_TranslationAtRest"].Children.FloatOf("z")==3,
                    "project the build copy pose for raw and captured constraints");
                check(rows.Length==2 && rows.All(r=>r.Children.TextOf("sourceTransform")==anchor.Key) &&
                    anchor["m_LocalPosition"].Children.FloatOf("x")==1 && source["m_LocalPosition"].Children.FloatOf("z")==1 &&
                    output.Nodes.All(n=>n.Name!="Focus" && n.Name!="Anchor"),"reuse external constraint transform and hierarchy");
                PlaybackTests.Bundle(output);
            }
        }
        finally { folder.Delete(true); }
    }

    static void Aiming(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        foreach(bool trace in new[]{false,true})
        foreach(bool aim in new[]{false,true})
        {
            var root=Model();
            root.AddMonoBehaviour(Convert);
            if(trace)root.AddMonoBehaviour(Trace);
            var item=root.Find("Item");
            var source=root.CreateChild("Focus");
            source.LocalPosition=item.LocalPosition+Vector3.UnitZ*3;
            if(aim)
            {
                var up=root.CreateChild("Up");
                up.LocalPosition=item.LocalPosition+Vector3.UnitX;
                item.SetConstraints([new(ConstraintKind.Aim,All,true,1,default,default,[(source.Id,1f)],null,
                    new(Vector3.UnitX,Vector3.UnitY,Vector3.UnitY,ConstraintWorldUp.ObjectUp,up.Id))]);
            }
            else item.LookAt=new(source.Id,roll:90);
            var output=run(run(root.Scene,true),true);
            PlaybackTests.Bundle(output);
            var scene=new MofuRun.SceneBinding(output);
            scene.Enter();
            try
            {
                var animator=scene.Root.GetComponent<Animator>()??scene.Root.AddComponent<Animator>();
                var target=scene.Objects[item.Id].transform;
                var focus=scene.Objects[source.Id].transform;
                scene.Root.transform.localRotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,.74f);
                animator.Update(0);
                Vector3 Direction(Vector3 axis)=>Vector3.Transform(axis,target.localRotation);
                var forward=aim?Vector3.UnitX:Vector3.UnitZ;
                check(Vector3.Distance(Direction(forward),Vector3.UnitZ)<.0001f &&
                    Vector3.Distance(Direction(Vector3.UnitY),aim?Vector3.UnitX:-Vector3.UnitX)<.0001f,
                    $"MA converted Aim={aim} up axis and roll, Trace={trace}");
                focus.localPosition=target.localPosition+UnityEngine.Vector3.up;
                animator.Update(.1f);
                check(Vector3.Distance(Direction(forward),Vector3.UnitY)<.0001f,"follow a moving target");
                var prior=target.localRotation;
                focus.localPosition=target.localPosition;
                animator.Update(.1f);
                check(UnityEngine.Quaternion.Angle(prior,target.localRotation)<.001f,"hold orientation at coincident target");
            }
            finally {scene.Exit();}
        }
    }

    static void ClonePose(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        var root=Model();
        var target=root.Find("Item");
        target.LocalRotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,-27.123456f*MathF.PI/180);
        target.LocalScale=new(2,3,4);
        var from=root.CreateChild("From");
        (string,float)[] sources=[(from.Id,.5f)];
        target.SetConstraints([
            new(ConstraintKind.Position,X,false,.3f,Vector3.Zero,Vector3.UnitX,sources),
            new(ConstraintKind.Rotation,Y,true,1,Vector3.Zero,Vector3.UnitY,sources),
            new(ConstraintKind.Scale,Z,true,1,Vector3.One,Vector3.UnitZ,sources),
            new(ConstraintKind.Parent,All,true,1,Vector3.Zero,Vector3.Zero,sources,
                new(All,Vector3.Zero,[(Vector3.UnitX,Vector3.UnitZ)])),
            new(ConstraintKind.Aim,All,true,1,Vector3.Zero,Vector3.UnitY,sources,
                aim:new(Vector3.UnitZ,Vector3.UnitY,Vector3.UnitY,ConstraintWorldUp.SceneUp))]);
        var result=run(root.Scene,true).Roots.Single().Find("Item");
        var pose=result.Constraints.ToDictionary(c=>c.Kind);
        var parent=pose[ConstraintKind.Parent];
        bool Yaw(Vector3 a)=>a==new Vector3(0,-27.123f,0);
        check(pose[ConstraintKind.Position].AtRest==new Vector3(1,2,3) && !pose[ConstraintKind.Position].Active &&
            pose[ConstraintKind.Position].Offset==Vector3.UnitX && pose[ConstraintKind.Scale].AtRest==new Vector3(2,3,4) &&
            Yaw(pose[ConstraintKind.Rotation].AtRest) && Yaw(pose[ConstraintKind.Aim].AtRest) &&
            parent.AtRest==new Vector3(1,2,3) && Yaw(parent.Parent.RotationAtRest) &&
            parent.Parent.Offsets.Single()==(Vector3.UnitX,Vector3.UnitZ),"capture typed constraint pose once");

        var scene=new MofuRun.SceneBinding(result.Scene);
        scene.Enter();
        try
        {
            var transform=new UnityEngine.GameObject("Angles").transform;
            foreach(var (yaw,expected) in new[]{(-30f,330f),(-.00572f,-.00572f),(-.00573f,359.99427f)})
            {
                transform.localRotation=UnityEngine.Quaternion.Euler(0,yaw,0);
                check(MathF.Abs(transform.localEulerAngles.y-expected)<.0001f,"public local Euler wrap threshold");
            }
            var original=scene.Objects[result.Id];
            var pos=original.GetComponent<UnityEngine.Animations.PositionConstraint>();
            pos.enabled=false;
            pos.locked=true;
            var look=original.AddComponent<UnityEngine.Animations.LookAtConstraint>();
            look.m_RotationAtRest=UnityEngine.Vector3.up;
            original.transform.localPosition=UnityEngine.Vector3.forward;
            var copy=UnityEngine.Object.Instantiate(original);
            var cloned=copy.GetComponent<UnityEngine.Animations.PositionConstraint>();
            check(cloned.m_TranslationAtRest==UnityEngine.Vector3.forward && !cloned.enabled &&
                cloned.m_TranslationOffset==UnityEngine.Vector3.right && pos.m_TranslationAtRest.z==3 &&
                copy.GetComponent<UnityEngine.Animations.LookAtConstraint>().m_RotationAtRest==UnityEngine.Vector3.up,
                "Instantiate preserves offsets, the source and LookAt rest angles");
        }
        finally {scene.Exit();}
    }

    internal static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        {
            var root=Model();
            root.AddMonoBehaviour(Convert);
            var source=root.CreateChild("Source");
            var first=root.Find("Item");
            var tip=first.CreateChild("Tip");
            var last=root.CreateChild("Last");
            first.SetConstraints([new(ConstraintKind.Position,All,true,1,default,default,[(source.Id,1f)])]);
            tip.SetConstraints([new(ConstraintKind.Position,All,true,1,default,default,[(source.Id,1f)])]);
            last.SetConstraints([new(ConstraintKind.Position,All,false,1,default,default,[(tip.Id,0f)])]);
            var output=run(root.Scene,true);
            for(int i=0;i<2;i++)
            {
                if(i!=0)output=run(output,true);
                var built=output.Roots.Single();
                var groups=new[]{built.Find("Item"),built.Find("Item").Find("Tip"),built.Find("Last")}
                    .Select(n=>n.Snapshots.Values.Single(s=>s.TypeName=="VRCPositionConstraint"));
                check(groups.Select(s=>s.Fields.IntOf("latestValidExecutionGroupIndex")).SequenceEqual(new[]{0,1,2}) &&
                    groups.All(s=>s.Fields.IntOf("cachedExecutionGroupIndex")==-1),"constraint dependency groups");
            }
        }
        var stage=new MofuRun.SceneBinding(Model().Scene);
        stage.Enter();
        try
        {
            stage.Root.transform.localScale=new(2,3,4);
            var scale=stage.Root.AddComponent<VRC.SDK3.Dynamics.Constraint.Components.VRCScaleConstraint>();
            check(scale.ScaleAtRest==UnityEngine.Vector3.one && scale.ScaleOffset==UnityEngine.Vector3.one,
                "VRC scale rest and offset start at unit scale regardless of local scale");
        }
        finally {stage.Exit();}
        ClonePose(run,check);
        Aiming(run,check);
        foreach(bool optimize in new[]{false,true})
        {
            var root=Model();
            var item=root.Find("Item");
            var old=root.CreateChild("Source");
            var oldUp=root.CreateChild("Up");
            SceneNode Replace(SceneNode target)
            {
                var replacement=root.CreateChild("New"+target.Name);
                replacement.AddBoxCollider(Vector3.One);
                replacement.AddMonoBehaviour("7e949680c0864ee7b441d9b2c93b890b",
                    ("targetObject",Mapping(("targetObject",target.GameObjectReference))));
                return replacement;
            }
            var source=Replace(old);
            var up=Replace(oldUp);
            item.SetConstraints([
                new(ConstraintKind.Position,All,true,.8f,Vector3.Zero,Vector3.UnitX,[(old.Id,.7f)]),
                new(ConstraintKind.Aim,All,true,1,Vector3.Zero,Vector3.UnitZ,[(old.Id,1f)],
                    aim:new(Vector3.UnitZ,Vector3.UnitY,Vector3.UnitY,ConstraintWorldUp.ObjectUp,oldUp.Id))]);
            item.LookAt=new SceneLookAt(old.Id,oldUp.Id,15);
            if(optimize)root.AddMonoBehaviour(Trace);
            var rebuilt=run(run(root.Scene,true),true);
            var result=rebuilt.Nodes.Single(n=>n.Id==item.Id);
            check(result.Constraints.Count==2 && result.Constraints.All(c=>c.Sources.Single().NodeId==source.Id) &&
                result.Constraints[0].Weight==.8f && result.Constraints[0].Sources[0].Weight==.7f &&
                result.Constraints[1].Aim.WorldUpId==up.Id && result.LookAt.TargetId==source.Id &&
                result.LookAt.UpId==up.Id && result.LookAt.Roll==15,"replace native constraint source and up transforms");
        }
        {
            var root=Model();
            var item=root.Find("Item");
            var source=root.CreateChild("Source");
            item.SetConstraints([new(ConstraintKind.Position,All,true,1,default,default,[(source.Id,1f)])]);
            item.AddMonoBehaviour(Convert);
            var clip=new SceneAnimation("Weight",0,1,2,[],[],"",false,[],[
                new(item.Id,AnimatedProperty.ConstraintWeight,[0,1,0],[],[],0),
                new(item.Id,AnimatedProperty.ConstraintSourceWeight,[0,1],[0,2],[0,0],0,0)]);
            root.Scene.AddAnimation(clip.WithImportedCurves([new("Item","UnityEngine.Animations.PositionConstraint",
                new AnimatorCurve("m_TranslationOffset.x",[new(0,3,0,0)]))]));
            var output=run(root.Scene,true);
            var animation=output.Animations.Single();
            var curves=animation.ImportedCurves.ToDictionary(c=>c.Curve.Name);
            check(animation.Properties.Count==0 && curves.Values.All(c=>c.ComponentType.EndsWith(".VRCPositionConstraint")) &&
                curves["GlobalWeight"].Curve.Evaluate(.25)==.5f && curves["Sources.source0.Weight"].Curve.Evaluate(.25)==.15625f &&
                curves["PositionOffset.x"].Curve.Evaluate(0)==3,"converted sampled and imported constraint tracks");
        }
        {
            var root=Model();
            var item=root.Find("Item");
            var source=root.CreateChild("Space");
            item.SetConstraints([new(ConstraintKind.Position,All,true,1,default,default,
                Enumerable.Range(0,17).Select(i=>(source.Id,i==16?1f:0f)))]);
            root.AddSnapshot(new("AvatarClip.0","AnimationClip",[
                S("name","Position"),N("rate",60),N("stop",1),Vec("curves","Curve",[
                    Row("Curve",S("path","Item"),S("property","m_Sources.Array.data[16].weight"),
                        F.Group("target","Property",[I("class",1818360608),I("attribute",0),I("custom",0),S("script","")]),
                        F.Scalar("keys","float4[]",MemoryMarshal.AsBytes(new float[]{0,0,0,0,1,1,0,0}.AsSpan()).ToArray()))
                ])
            ]));
            root.AddSnapshot(PlaybackTests.Controller());
            root.AddMonoBehaviour("1bb122659f724ebf85fe095ac02dc339",("animator",Mapping(("$snapshot",Text("AvatarController.1")))));
            var native=run(root.Scene,true);
            var target=native.Roots.Single().Snapshots.Values.Where(s=>s.TypeName=="AnimationClip")
                .SelectMany(s=>s.Fields.Rows("curves")).Single(c=>c.Children.TextOf("property")=="m_Sources.Array.data[16].weight")["target"].Children;
            check(target.IntOf("custom")==31 && target.IntOf("attribute")==268,"native source index binding");
            PlaybackTests.Bundle(native);
            item.AddMonoBehaviour(Convert);
            root.AddMonoBehaviour(Trace);
            var output=run(root.Scene,true);
            var built=output.Roots.Single();
            var curve=built.Snapshots.Values.Where(s=>s.TypeName=="AnimationClip").SelectMany(s=>s.Fields.Rows("curves"))
                .Single(c=>c.Children.TextOf("property")=="Sources.overflowList.Array.data[0].Weight");
            var sources=built.Find("Item").Snapshots.Values.Single()["Sources"].Children;
            check(curve["target"].Children.IntOf("class")==114 && curve["target"].Children.TextOf("script").EndsWith(".VRCPositionConstraint")
                && sources.IntOf("totalLength")==17 && sources.Rows("overflowList")[0].Children.TextOf("SourceTransform")==source.Id,
                "MA convert animated source binding, including overflow");
            PlaybackTests.Bundle(output);
            PlaybackTests.Bundle(run(output,true));
        }
        foreach(bool trace in new[]{false,true})
        {
            var root=Model();
            root.AddMonoBehaviour(Convert);
            if(trace)root.AddMonoBehaviour(Trace);
            var source=root.CreateChild("Source");
            var up=root.CreateChild("Up");
            var item=root.Find("Item");
            (string,float)[] links=[(source.Id,.125f)];
            item.SetConstraints([
                new(ConstraintKind.Position,X|Z,true,.6f,Vector3.UnitX,Vector3.UnitY,links),
                new(ConstraintKind.Rotation,Y,true,.7f,Vector3.UnitY,Vector3.UnitX,links),
                new(ConstraintKind.Scale,All,true,.8f,Vector3.One,Vector3.UnitX,links),
                new(ConstraintKind.Parent,All,true,.9f,Vector3.UnitZ,Vector3.Zero,links,
                    new(Y|Z,Vector3.UnitY,[(Vector3.UnitX,Vector3.UnitZ)])),
                new(ConstraintKind.Aim,All,true,1,default,default,links,null,
                    new(Vector3.UnitZ,Vector3.UnitY,Vector3.UnitY,ConstraintWorldUp.ObjectUp,up.Id))]);
            item.LookAt=new(source.Id,up.Id,37);
            item.AddSnapshot(new("GameObject.components","GameObject",[
                F.Group("m_Component","vector",new[]{"Transform","MeshRenderer","MeshFilter"}
                    .Concat(Enumerable.Range(0,6).Select(i=>"Constraint."+i))
                    .Select(k=>F.Reference("data","PPtr<Component>",k)),"PPtr<Component>")]));
            var output=run(root.Scene,true);
            for(int pass=0;pass<2;pass++)
            {
                if(pass>0)output=run(output,true);
                var built=output.Roots.Single().Find("Item");
                check(built.LookAt==null && built.Constraints.Count==0,"remove converted constraints");
                var all=built.Snapshots.Values.Where(s=>s.TypeName!="GameObject").ToDictionary(s=>s.TypeName);
                var order=built.Snapshots["GameObject.components"]["m_Component"].Children.Select(f=>f.GetValue<string>()).ToArray();
                check(order.Length==9 && order[1]=="MeshRenderer" && order.Skip(3).All(built.Snapshots.ContainsKey),"Preserve captured component order");
                check(all.Count==6 && all.Values.All(c=>c["Sources"]["source0"].Children.TextOf("SourceTransform")==source.Id),
                    "constraint sources");
                var pos=all["VRCPositionConstraint"].Fields;
                var parent=all["VRCParentConstraint"]["Sources"]["source0"].Children;
                check(pos.FloatOf("GlobalWeight")==.6f && pos.Rows("PositionAtRest").FloatOf("x")==1 &&
                    pos.Rows("PositionAtRest").FloatOf("z")==3 && pos.Rows("PositionOffset").FloatOf("y")==1 &&
                    pos.FlagOf("AffectsPositionX") && !pos.FlagOf("AffectsPositionY") && pos.FlagOf("AffectsPositionZ"),"constraint axes");
                check(parent.FloatOf("Weight")==.125f && parent.Rows("ParentPositionOffset").FloatOf("x")==1 &&
                    parent.Rows("ParentRotationOffset").FloatOf("z")==1,"parent offsets");
                check(all["VRCAimConstraint"].Fields.TextOf("WorldUpTransform")==up.Id &&
                    all["VRCLookAtConstraint"].Fields.FloatOf("Roll")==37,"aim and look-at");
                PlaybackTests.Bundle(output);
            }
        }
        {
            var root=Model();
            var item=root.Find("Item");
            item.AddMonoBehaviour(WorldScale);
            item.AddMonoBehaviour(WorldFixed);
            root.AddMonoBehaviour(Trace);
            var output=run(root.Scene,true);
            for(int pass=0;pass<2;pass++)
            {
                if(pass>0)output=run(output,true);
                var anchor=output.Roots.Single().Snapshots.Keys.Single(k=>k.StartsWith("AvatarConstraintSource."));
                var constraints=output.Nodes.SelectMany(n=>n.Snapshots.Values)
                    .Where(s=>s.TypeName.EndsWith("Constraint")).ToArray();
                check(constraints.Length==2 && constraints.All(c=>c.Fields.Rows("m_Sources").Single().Children.TextOf("sourceTransform")==anchor) &&
                    output.Nodes.All(n=>n.Id!=anchor),"MA fixed reference frame");
                PlaybackTests.Bundle(output);
            }
        }
        foreach(bool trace in new[]{true,false})
        {
            var root=Model();
            var item=root.Find("Item");
            var source=root.CreateChild("Source");
            var rule=root.CreateChild("Move");
            if(trace)root.AddMonoBehaviour(Trace);
            rule.AddMonoBehaviour("7ef83cb0c23d4d7c9d41021e544a1978");
            source.LocalPosition=new(8,4,-2);
            source.LocalRotation=Quaternion.CreateFromYawPitchRoll(.7f,-.1f,.3f);
            source.LocalScale=new(2,.75f,3);
            rule.AddMonoBehaviour("3b29d45007c5493d926d2cd45a489529",("Control",Mapping(("type",Text("102")),
                ("parameter",Mapping(("name",Text("Follow")))),("value",Text("1")))));
            rule.AddMonoBehaviour(ReactiveMove,
                ("m_toMove",Mapping(("targetObject",item.GameObjectReference))),
                ("m_whereTo",Mapping(("targetObject",source.GameObjectReference))),
                ("m_setScale",Text("1")));
            var output=run(root.Scene,true);
            var result=output.Roots.Single();
            var constraints=result.Find("Item").Snapshots.Values.Where(s=>s.TypeName.EndsWith("Constraint")).ToArray();
            check(constraints.Length==3 && constraints.All(c=>c["Sources"]["source0"].Children.TextOf("SourceTransform")==source.Id),
                "MA Reactive Move position, rotation and scale");
            var curves=result.Snapshots.Values.Where(s=>s.TypeName=="AnimationClip").SelectMany(s=>s.Fields.Rows("curves")).ToArray();
            check(constraints.All(c=>curves.Any(f=>f.Children.TextOf("property")=="Sources.source0.Weight" &&
                f["target"].Children.TextOf("script").EndsWith("."+c.TypeName))),"animated constraint bindings");
            PlaybackTests.Bundle(output);
            var again=run(output,true);
            PlaybackTests.Bundle(again);
            foreach(var document in new[]{output,again})
            {
                var scene=new MofuRun.SceneBinding(document);
                scene.Enter();
                try
                {
                    var descriptor=scene.Root.GetComponent<Descriptor>();
                    var animator=scene.Root.GetComponent<Animator>();
                    animator.runtimeAnimatorController=descriptor.baseAnimationLayers
                        .Single(l=>l.type==Descriptor.AnimLayerType.FX).animatorController;
                    check(animator.parameters.Any(p=>p.name=="Follow"),"retained Reactive Move menu parameter");
                    var target=scene.Root.transform.Find("Item");
                    var baseline=target.localPosition;
                    void SetMove(bool value)
                    {
                        animator.SetBool("Follow",value);
                        for(int i=0;i<8;i++)animator.Update(1f/60);
                    }
                    SetMove(false);
                    SetMove(true);
                    check(Vector3.Distance(target.localPosition,source.LocalPosition)<.001f &&
                        Math.Abs(Quaternion.Dot(target.localRotation,source.LocalRotation))>.99999f &&
                        Vector3.Distance(target.localScale,source.LocalScale)<.001f,
                        $"replay Reactive Move from saved controller (Trace={trace})");
                    SetMove(false);
                    check(target.localPosition==baseline,"restore authored position on release");
                }
                finally {scene.Exit();}
            }
        }
    }
}
