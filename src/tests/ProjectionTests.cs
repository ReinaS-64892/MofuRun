using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Descriptor=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor;
using Unilacrum;
using Unilacrum.Yaml;
using static Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

internal static class ProjectionTests
{
    const string Physics="2a2c05204084d904aa4945ccff20d8e5";
    const string Contacts="80f1b8067b0760e4bb45023bc2e9de66";
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    static void BlendFrameOrder(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var scene=new SceneDocument();
        scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        var root=scene.CreateGameObject("Avatar");
        var node=root.CreateChild("Body");
        scene.AddMaterial("mat",Vector3.One);
        node.MaterialId="mat";
        node.MeshId="mesh";
        node.AddComponent(137,"SkinnedMeshRenderer");
        node.SetDeformation([new(root.Id,Matrix4x4.Identity)],[new(0,0,1),new(1,0,1),new(2,0,1)],
            [new("Raise",100,[Vector3.UnitX,Vector3.Zero,Vector3.Zero]),
             new("Raise",100,[Vector3.UnitY,Vector3.Zero,Vector3.Zero]),
             new("Raise",50,[Vector3.UnitZ,Vector3.Zero,Vector3.Zero])],root.Id);
        var frames=run(scene,true,[]).Roots.Single().Find("Body").Deformation.Frames;
        check(frames.All(f=>f.Name=="Raise" && f.NameOccurrence==0) &&
            frames.Select(f=>f.FrameWeight).SequenceEqual([100f,100f,50f]) &&
            frames.Select(f=>f.DeltaVertices[0]).SequenceEqual([Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ]),
            "Keep equal and descending blend shape weights paired with their deltas through the build");
    }

    static void MergedViseme(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var scene=new SceneDocument();
        scene.AddMaterial("mat",Vector3.One);
        scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        var root=scene.CreateGameObject("Avatar");
        ComponentValue Skin(string name,params SceneBlendFrame[] frames)
        {
            var node=root.CreateChild(name);
            node.MeshId="mesh";
            node.MaterialId="mat";
            node.SetDeformation([new(root.Id,Matrix4x4.Identity)],
                [new(0,0,1),new(1,0,1),new(2,0,1)],frames,root.Id);
            return node.AddComponent(137,"SkinnedMeshRenderer").Reference;
        }
        var face=Skin("Face",new SceneBlendFrame("Lips",100,[Vector3.Zero,Vector3.UnitX,Vector3.UnitZ]));
        var other=Skin("Hair");
        var target=root.CreateChild("Merged");
        target.AddMonoBehaviour("d95379eb5690423ebd102a3902be341b",
            ("renderersSet",Mapping(("mainSet",Sequence(face,other)))),("blendShapeMode",Text("1")));
        root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
            ("lipSync",Text("3")),("VisemeSkinnedMesh",face),("VisemeBlendShapes",Sequence(Text("Lips"))));
        root.AddMonoBehaviour("45da21a324e147228aaee066e399bff0");
        var result=run(scene,true,["--project-components"]);
        check(!result.Nodes.SelectMany(n=>n.Snapshots.Values).Any(s=>s.TypeName=="VRCPerPlatformOverrides"),
            "Per-platform SDK selection does not become a player component");
        var descriptor=result.Roots.Single().Snapshots["AvatarDescriptor"].Fields;
        check(descriptor.TextOf("VisemeSkinnedMesh")==target.Id &&
            descriptor.Rows("VisemeBlendShapes").First().GetValue<string>()==
                result.Roots.Single().Find("Merged").Deformation.Frames.Single().Name,"project newly merged viseme renderer");
        PlaybackTests.Bundle(result);
    }

    static void CameraTarget(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        using var input=File.OpenRead(Path.Combine(UpstreamTests.Source,"AvatarOptimizer/.docs/Unity/Anon.unity"));
        var camera=UnityYamlFile.Read(input).Documents.First(d=>d.ClassId==20);
        var fields=FromDocument(YamlProtobuf.ToDocument(camera))["Camera"];
        const string guid="d46be10981a54c0b8b94323dcc883b4d";
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        foreach(string name in new[]{"Left","Right"})
        {
            var target=root.CreateChild(name);
            target.AddComponent(20,"Camera",fields.Entries.Where(p=>p.Key.Scalar is not
                ("m_GameObject" or "m_Iso" or "m_ShutterSpeed" or "m_Aperture" or "m_FocusDistance" or "m_BladeCount"
                or "m_Curvature" or "m_BarrelClipping" or "m_Anamorphism"))
                .Select(p=>(p.Key.Scalar,p.Key.Scalar=="m_TargetTexture"?Reference(8400000,guid,2):p.Value)).ToArray());
        }
        var assets=Directory.CreateTempSubdirectory();
        try
        {
            string file=Path.Combine(assets.FullName,"View.renderTexture");
            File.WriteAllText(file+".meta","guid: "+guid+"\n");
            File.WriteAllText(file,"""
                %YAML 1.1
                %TAG !u! tag:unity3d.com,2011:
                --- !u!84 &8400000
                RenderTexture:
                  m_Name: View
                  m_Width: 128
                  m_Height: 64
                  m_AntiAliasing: 2
                  m_MipCount: -1
                  m_DepthFormat: 2
                  m_ColorFormat: 8
                  m_MipMap: 0
                  m_GenerateMips: 0
                  m_SRGB: 1
                  m_UseDynamicScale: 0
                  m_BindMS: 0
                  m_EnableCompatibleFormat: 1
                  m_TextureSettings: {m_FilterMode: 0, m_Aniso: 0, m_MipBias: 0, m_WrapU: 1, m_WrapV: 1, m_WrapW: 1}
                  m_Dimension: 2
                  m_VolumeDepth: 1
                """);
            string[] args=["--assets",assets.FullName,"--project-components"];
            var projected=run(scene,true,args);
            for(int pass=0;pass<2;pass++)
            {
                if(pass==1)projected=run(projected,true,[]);
                var rt=projected.Roots.Single().Snapshots.Values.Single(s=>s.TypeName=="RenderTexture");
                var cameras=projected.Nodes.SelectMany(n=>n.Snapshots.Values).Where(s=>s.TypeName=="Camera").ToArray();
                check(cameras.Length==2 && cameras.All(c=>c.Fields.TextOf("m_TargetTexture")==rt.Key &&
                    c.Fields.IntOf("m_Iso")==200 && c["m_Curvature"].Children.FloatOf("y")==11) &&
                    rt.Fields.IntOf("m_DepthStencilFormat")==92 && rt.Fields.IntOf("m_Height")==64,
                    "legacy camera settings and shared render target");
                PlaybackTests.Bundle(projected);
            }
            File.WriteAllText(file,File.ReadAllText(file).Replace("m_Width: 128","m_Width: 0"));
            run(scene,false,args);
        }
        finally { assets.Delete(true); }
    }

    static void DefaultParameters(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var assets=Directory.CreateTempSubdirectory();
        try
        {
            var file=Path.Combine(assets.FullName,"Defaults.asset");
            File.WriteAllText(file+".meta","guid: 03a6d797deb62f0429471c4e17ea99a7\n");
            File.WriteAllText(file,"""
                --- !u!114 &11400000
                MonoBehaviour:
                  m_Name: Test Defaults
                  m_Script: {fileID: -1506855854, guid: 67cc4cb7839cd3741b63733d5adf0442, type: 3}
                  parameters:
                  - {name: FromPackage, valueType: 1, defaultValue: 0.25, networkSynced: 1}
                  - {name: LocalOnly, valueType: 2, networkSynced: 0}
                """);
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
            root.AddMonoBehaviour("71a96d4ea0c344f39e277d82035bf9bd",("parameters",Sequence(
                Mapping(("nameOrPrefix",Text("FromMA")),("syncType",Text("2"))))));
            var output=run(scene,true,["--assets",assets.FullName,"--project-components"]);
            foreach(var doc in new[]{output,run(output,true,[])})
            {
                var all=doc.Roots.Single().Snapshots;
                var list=all[all["AvatarDescriptor"].Fields.TextOf("expressionParameters")].Fields.Rows("parameters");
                check(list.Select(p=>p.Children.TextOf("name")).SequenceEqual(new[]{"FromPackage","LocalOnly","FromMA"}) &&
                    list[0].Children.FloatOf("defaultValue")==.25f && list[0].Children.FlagOf("networkSynced") &&
                    !list[1].Children.FlagOf("networkSynced"),"MA inherits the indexed SDK parameter asset once");
                PlaybackTests.Bundle(doc);
            }
        }
        finally {assets.Delete(true);}
    }

    static void Cloth(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory=null,bool trace=false)
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Root");
        var sphere=root.AddComponent(135,"SphereCollider");
        var capsule=root.AddComponent(136,"CapsuleCollider");
        var flag=root.CreateChild("Flag");
        var options=new System.Collections.Generic.List<string>{"--project-components"};
        if(trace)options.Add("--trace-and-optimize");
        if(directory==null)
        {
            flag.MeshId=scene.AddMesh("triangle",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]).Id;
            flag.MaterialId=scene.AddMaterial("mat",Vector3.One).Id;
            flag.SetDeformation([new(root.Id,Matrix4x4.Identity)],[new(0,0,1),new(1,0,1),new(2,0,1)],[],root.Id);
        }
        else
        {
            const string guid="434f544847524944434f544847524944";
            string file=Path.Combine(directory,"ClothGrid.fbx");
            File.Copy(Path.Combine(AppContext.BaseDirectory,"../../../Fixtures/ClothGrid.fbx"),file,true);
            File.WriteAllText(file+".meta","guid: "+guid+"\nModelImporter:\n  meshes:\n    meshOptimizationFlags: -1\n");
            var model=new Unilacrum.Prefabs.UfbxBackend().ImportMeshSource(file);
            flag.AddComponent(137,"SkinnedMeshRenderer",
                ("m_Mesh",Reference(Unilacrum.Prefabs.ModelIds.Mesh(model.Meshes.Values.Single().Name),guid)),
                ("m_Materials",Sequence(Reference(10303,"0000000000000000f000000000000000",0))));
            options.AddRange(["--assets",directory]);
        }
        ComponentValue Zero()=>Mapping(("x",Text("0")),("y",Text("0")),("z",Text("0")));
        ComponentValue Point(int i)=>Mapping(("maxDistance",Text(i.ToString())),("collisionSphereDistance",Text("0")));
        flag.AddComponent(183,"Cloth",("m_Enabled",Text("1")),("m_StretchingStiffness",Text("1")),
            ("m_BendingStiffness",Text("0")),("m_UseTethers",Text("1")),("m_UseGravity",Text("1")),
            ("m_Damping",Text("0")),("m_ExternalAcceleration",Zero()),("m_RandomAcceleration",Zero()),
            ("m_WorldVelocityScale",Text("0.5")),("m_WorldAccelerationScale",Text("1")),
            ("m_Friction",Text("0.5")),("m_CollisionMassScale",Text("0")),("m_UseContinuousCollision",Text("1")),
            ("m_UseVirtualParticles",Text("1")),("m_SolverFrequency",Text("120")),("m_SleepThreshold",Text("0.1")),
            ("m_Coefficients",Sequence(Enumerable.Range(0,directory==null?3:16).Select(Point).ToArray())),("m_CapsuleColliders",Sequence(capsule.Reference)),
            ("m_SphereColliders",Sequence(Mapping(("first",sphere.Reference),("second",Reference(0))))),
            ("m_SelfCollisionDistance",Text("0")),("m_SelfCollisionStiffness",Text("0.2")),
            ("m_SelfAndInterCollisionIndices",Text("0000000002000000")),
            ("m_VirtualParticleWeights",Sequence()),("m_VirtualParticleIndices",Text("")));
        var output=run(scene,true,options.ToArray());
        var components=output.Nodes.SelectMany(n=>n.Snapshots.Values).Where(s=>s.Key.StartsWith("AvatarComponent.")).ToDictionary(s=>s.TypeName);
        var cloth=components["Cloth"];
        if(directory!=null)
        {
            // Grid coordinates in Unity 6000.0.67f1 particle order.
            int[] unity=[0,4,1,5,2,8,6,3,7,9,12,13,10,11,14,15];
            var positions=output.Meshes[output.Roots.Single().Find("Flag").MeshId].Vertices.Distinct().ToArray();
            var distances=cloth["m_Coefficients"].Children;
            check(positions.Length==16 && distances.Count==16 && positions.Select((v,i)=>
                unity[(int)distances[i]["maxDistance"].GetValue<float>()]==(int)MathF.Round(100*(-v.X+4*v.Y))).All(x=>x),
                "FBX Cloth distances follow positions after mesh optimization");
        }
        check(cloth["m_Coefficients"].Children.Count==(directory==null?3:16) &&
            cloth["m_SelfAndInterCollisionIndices"].Children.Last().GetValue<ulong>()==2 &&
            cloth["m_CapsuleColliders"].Children.Single().GetValue<string>()==components["CapsuleCollider"].Key &&
            cloth["m_SphereColliders"].Children.Single()["first"].GetValue<string>()==components["SphereCollider"].Key,
            "Cloth preserves collider links, coefficients and packed indices");
        PlaybackTests.Bundle(output);
    }

    static void MissingRendererMaterial(Action<bool,string> check)
    {
        var project=Directory.CreateTempSubdirectory();
        try
        {
            project.CreateSubdirectory("Assets");
            var root=new SceneDocument().CreateGameObject("Missing");
            var body=root.CreateChild("Body");
            var keep=Reference(10303,"0000000000000000f000000000000000",0);
            var missing=Reference(2100000,"abababababababababababababababab",2);
            body.AddComponent(33,"MeshFilter",("m_Mesh",Reference(10202,"0000000000000000e000000000000000",0)));
            body.AddComponent(23,"MeshRenderer",("m_Materials",Sequence(keep,keep,missing)));
            var build=new MofuRun.Build(root.Scene,project.FullName,project:true,tolerateMissing:true);
            build.Run(null,localTest:true);
            var mesh=build.Output.Nodes.Single(n=>n.MeshId!="");
            var slots=mesh.Snapshots["Renderer.materials"]["m_Materials"].Children.Select(s=>s.GetValue<string>()).ToArray();
            check(slots.Length==3 && slots[0]!="" && slots[1]==slots[0] && slots[2]=="" &&
                build.Output.Materials.Count==1,"Keep missing renderer material slots null without a white preview");
            PlaybackTests.Bundle(build.Output);
        }
        finally {project.Delete(true);}
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        MissingRendererMaterial(check);
        Cloth(run,check);
        var grid=Directory.CreateTempSubdirectory();
        try { foreach(bool trace in new[]{false,true})Cloth(run,check,grid.FullName,trace); }
        finally { grid.Delete(true); }
        DefaultParameters(run,check);
        CameraTarget(run,check);
        BlendFrameOrder(run,check);
        MergedViseme(run,check);
        Raycast(run,check);
        Lines(run,check);
        Standalone(run,check);
        MaterialContact(run,check);
        foreach(bool trace in new[]{false,true})
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            scene.AddMaterial("mat",Vector3.One);
            scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
            var target=root.CreateChild("Target");
            target.MeshId="mesh";
            target.MaterialId="mat";
            var source=root.CreateChild("Source");
            var reference=root.CreateChild("Reference");
            var sources=Mapping(("totalLength",Text("1")),("source0",Mapping(
                ("SourceTransform",source.TransformReference),("Weight",Text(".625")))));
            foreach(int id in new[]{1116338486,1788371120,41250163,575728033,-926596935,-372946275})
                target.AddMonoBehaviour("58e2f01a24261a14cb82e6d3399e8b16",id,("Sources",sources),
                    ("GlobalWeight",Text(".75")),("IsActive",Text("1")),("WorldUpTransform",reference.TransformReference));
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",-1888410255,("globalScaleFactor",Text(".3")),
                ("targetBones",Sequence(Mapping(("transform",target.TransformReference),("scaleFactor",Text(".5"))))));
            if(trace)root.AddMonoBehaviour(Trace);
            var result=run(scene,true,["--project-components"]);
            for(int pass=0;pass<2;pass++)
            {
                if(pass!=0)result=run(result,true,[]);
                var avatar=result.Roots.Single();
                var constraints=avatar.Find("Target").Snapshots.Values.Where(s=>s.TypeName.EndsWith("Constraint")).ToArray();
                check(constraints.Select(s=>s.TypeName).Order().SequenceEqual(
                    new[]{"VRCAimConstraint","VRCLookAtConstraint","VRCParentConstraint","VRCPositionConstraint","VRCRotationConstraint","VRCScaleConstraint"}) &&
                    constraints.All(c=>c.Fields.FloatOf("GlobalWeight")==.75f && c["Sources"]["source0"].Children.FloatOf("Weight")==.625f &&
                        c["Sources"]["source0"].Children.TextOf("SourceTransform")==source.Id) &&
                    constraints.Single(c=>c.TypeName=="VRCAimConstraint").Fields.TextOf("WorldUpTransform")==reference.Id,
                    $"Raw constraint script IDs, trace={trace}");
                var chop=avatar.Snapshots.Values.Single(s=>s.TypeName=="VRCHeadChop");
                check(chop.Fields.FloatOf("globalScaleFactor")==.3f &&
                    chop.Fields.Rows("targetBones").Single().Children.TextOf("transform")==target.Id,"Raw head chop ID");
                PlaybackTests.Bundle(result);
            }
        }
        {
            var root=new SceneDocument().CreateGameObject("Duplicate");
            root.AddComponent(95,"Animator",("m_ApplyRootMotion",Text("1")));
            root.AddComponent(95,"Animator",("m_Controller",Reference(0)));
            var binding=new MofuRun.SceneBinding(root.Scene,tolerateMissing:true);
            binding.ProjectComponents(true);
            check(!root.Components.Any() && root.Snapshots["Animator.settings"].Fields.FlagOf("m_ApplyRootMotion"),
                "Local Test projects the first root Animator once");
            var conflict=new SceneDocument().CreateGameObject("Controllers");
            conflict.AddComponent(95,"Animator",("m_ApplyRootMotion",Text("1")));
            conflict.AddComponent(95,"Animator",("m_Controller",Reference(9100000,"11111111111111111111111111111111",2)));
            var preview=new MofuRun.SceneBinding(conflict.Scene,tolerateMissing:true);
            preview.ProjectComponents(true);
            check(!conflict.Components.Any() && conflict.Snapshots["Animator.settings"].Fields.FlagOf("m_ApplyRootMotion"),
                "Local Test keeps the same root Animator as playback when controllers differ");
        }
        foreach(bool trace in new[]{true,false})
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            root.AddComponent(95,"Animator",("m_ApplyRootMotion",Text("1")));
            root.AddMonoBehaviour("4ecd63eff847044b68db9453ce219299",-1427037861,("blueprintId",Text("example")));
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242,
                ("ViewPosition",Mapping(("x",Text("0")),("y",Text("1.5")),("z",Text(".25")))));
            root.AddMonoBehaviour("71a96d4ea0c344f39e277d82035bf9bd",("parameters",Sequence(
                Mapping(("nameOrPrefix",Text("Touch")),("syncType",Text("2"))),
                Mapping(("nameOrPrefix",Text("Hair_Angle")),("syncType",Text("2"))))));
            if(trace)root.AddMonoBehaviour(Trace);
            var hair=root.CreateChild("Hair");
            hair.CreateChild("Tip").LocalPosition=Vector3.UnitY;
            var foot=root.CreateChild("Foot");
            foot.AddBoxCollider(new(1,2,3),isTrigger:true);
            foot.AddComponent(136,"CapsuleCollider",("m_Height",Text("1.75")),("m_Direction",Text("2")));
            foot.AddComponent(135,"SphereCollider",("m_IsTrigger",Text("1")),("m_Radius",Text("0.125")),
                ("m_Center",Mapping(("x",Text("0")),("y",Text("0.25")),("z",Text("0")))));
            var collider=foot.AddMonoBehaviour(Physics,-1631200402,("radius",Text("2")));
            hair.AddMonoBehaviour(Physics,1661641543,("colliders",Sequence(collider.Reference)),("parameter",Text("Hair")));
            foot.AddMonoBehaviour(Contacts,-1450912254,("parameter",Text("Touch")),("rootTransform",hair.TransformReference),
                ("height",Text("1.25")),("collisionTags",Sequence(Text("Test"))));
            foot.AddMonoBehaviour(Contacts,-802764141,("collisionTags",Sequence(Text("Test"))));
            var result=run(scene,true,["--project-components"]);
            for(int n=0;n<2;n++)
            {
                if(n!=0)result=run(result,true,[]);
                var avatar=result.Roots.Single();
                check(!result.Nodes.SelectMany(node=>node.Components).Any(),"Project all raw SDK components");
                var a=avatar.Snapshots;
                check(a["PipelineManager"].Fields.TextOf("blueprintId")=="example" && a["Animator.settings"].Fields.FlagOf("m_ApplyRootMotion"),
                    "Animator and pipeline settings");
                var descriptor=a["AvatarDescriptor"].Fields;
                check(descriptor.Rows("ViewPosition").FloatOf("y")==1.5f &&
                    a[descriptor.TextOf("expressionParameters")].TypeName=="VRCExpressionParameters" &&
                    descriptor.Rows("networkIDs").Single().Children.TextOf("gameObject")==hair.Id,"Projected descriptor links");
                var nodes=result.Nodes.SelectMany(node=>node.Snapshots.Values).Where(s=>s.Key.StartsWith("AvatarComponent.")).ToDictionary(s=>s.TypeName);
                check(nodes["VRCContactSender"].Fields.TextOf("rootTransform")==foot.Id &&
                    nodes["VRCPhysBoneCollider"].Fields.TextOf("rootTransform")==foot.Id &&
                    nodes["VRCPhysBone"].Fields.TextOf("rootTransform")==hair.Id,"MA assigned dynamics roots");
                var receiver=nodes["VRCContactReceiver"].Fields;
                check(receiver.TextOf("rootTransform")==hair.Id && receiver.FloatOf("height")==1.25f &&
                    receiver.Rows("collisionTags").Single().GetValue<string>()=="Test","Projected contact");
                check(receiver.IntOf("contentTypes")==-1 && receiver.Rows("size").FloatOf("x")==1 &&
                    receiver.FloatOf("radius")==.5f && receiver.FloatOf("minVelocity")==.05f &&
                    receiver.FlagOf("allowSelf") && receiver.FlagOf("allowOthers"),
                    "Serialized contacts have full size and default permissions");
                check(!nodes["VRCPhysBone"].Fields.FlagOf("ignoreOtherPhysBones",true),
                    "Older serialized PhysBones without the ignore flag load as false");
                if(!trace)
                {
                    check(nodes["VRCPhysBone"].Fields.Rows("colliders").Single().GetValue<string>()==nodes["VRCPhysBoneCollider"].Key,
                        "Projected PhysBone collider reference");
                    check(nodes["BoxCollider"].Fields.FlagOf("m_IsTrigger"),"Projected BoxCollider");
                    var capsule=nodes["CapsuleCollider"].Fields;
                    check(capsule.FloatOf("m_Radius")==.5f && capsule.FloatOf("m_Height")==1.75f &&
                        capsule.IntOf("m_Direction")==2,"Projected CapsuleCollider");
                    var sphereFields=nodes["SphereCollider"].Fields;
                    check(sphereFields.FlagOf("m_IsTrigger") && sphereFields.FloatOf("m_Radius")==.125f &&
                        sphereFields.Rows("m_Center").FloatOf("y")==.25f,"Projected SphereCollider");
                }
                PlaybackTests.Bundle(result);
            }
        }
        foreach(var file in new[]{
            "UnitTests~/GenericTests/ScaleAdjusterTests/Generic",
            "UnitTests~/GenericTests/TransformMappingThroughSwitchedObject/TransformMappingThroughSwitchedObject",
            "UnitTests~/VRChatTests/AnimateAddedBones/AnimateAddedBones",
            "UnitTests~/VRChatTests/ReactiveComponent/ParameterAssignment/MenuItemsWithChildRC_CreateParameterOnAnimator",
            "Samples/ReactiveMove_FixToWorldExample"})
        {
            var input=UpstreamTests.Read(Path.Combine(UpstreamTests.Source,"modular-avatar",file+".prefab"));
            var numbers=input.Nodes.Where(n=>n.LinkedRendering?.Mesh!=null)
                .Select(n=>n.LinkedRendering.Mesh.FileId).Distinct().Order().ToArray();
            input.Roots.Single().AddMonoBehaviour(Trace);
            var result=run(input,true,["--assets",UpstreamTests.Source,"--project-components"]);
            var projected=result.Roots.Single().Snapshots.Values.Where(s=>s.Key.StartsWith("AvatarMesh."))
                .Select(s=>s["defaultResourceId"].GetValue<long>()).Order();
            check(numbers.Length>0 && numbers.SequenceEqual(projected),"Built-in meshes for "+file);
            PlaybackTests.Bundle(run(result,true,[]));
        }
        var particles=UpstreamTests.Read(Path.Combine(UpstreamTests.Source,"ndmf/UnitTests~/MipStreamingChecks/BuiltinResourceTest.prefab"));
        var system=particles.Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==198);
        var emission=system.Properties["EmissionModule"];
        ComponentValue BurstCurve()=>Mapping(("m_PreInfinity",Text("2")),("m_PostInfinity",Text("2")),
            ("m_RotationOrder",Text("4")),("m_Curve",Sequence(Mapping(("value",Text("3")),
                ("inWeight",Text("0.3")),("outWeight",Text("0.3"))))));
        var burst=Mapping(("countCurve",Mapping(("scalar",Text("3")),("minScalar",Text("1")),
            ("maxCurve",BurstCurve()),("minCurve",BurstCurve()))),("cycleCount",Text("1")),
            ("repeatInterval",Text("0.5")),("probability",Text("1")));
        emission["m_BurstCount"].Scalar="1";
        emission.SetEntry("m_Bursts",emission["m_Bursts"],Sequence(burst));
        particles=new SceneDocument(particles.Manifest,particles.Data);
        var projectedParticles=run(particles,true,["--trace-and-optimize","--project-components"]);
        foreach(int pass in new[]{1,2})
        {
            if(pass==2)projectedParticles=run(projectedParticles,true,["--trace-and-optimize"]);
            var fields=projectedParticles.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="ParticleSystemRenderer").Fields;
            var projectedSystem=projectedParticles.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="ParticleSystem");
            var entry=projectedSystem.Fields.Rows("EmissionModule").Rows("m_Bursts").Single();
            var frame=entry["countCurve"]["maxCurve"]["m_Curve"].Children.Single();
            check(entry.Children.FloatOf("time")==0 && frame.Children.FloatOf("value")==3 &&
                frame.Children.FloatOf("inSlope")==0 && frame.Children.FloatOf("outWeight")==.3f,
                "sparse particle burst defaults");
            check(fields.Rows("m_VertexStreams").Select(f=>f.GetValue<ulong>()).SequenceEqual(new ulong[]{0,1,3,4}) &&
                fields.Rows("m_LightmapTilingOffset").FloatOf("x")==1 &&
                projectedParticles.Materials[fields.Rows("m_Materials").Single().GetValue<string>()].External.FileId==10308,
                "Particle renderer streams, tiling and material references");
        }
        particles.AddMaterial("particle",Vector3.One);
        var drawing=particles.Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==199);
        drawing.SetField("m_Materials",Sequence(Mapping(("$snapshot",Text("particle")))));
        var sphere=Reference(10207,"0000000000000000e000000000000000",0);
        drawing.SetField("m_Mesh",sphere);
        drawing.SetField("m_Mesh1",sphere);
        drawing.SetField("m_RenderMode",Text("4"));
        var emitter=particles.Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==198);
        emitter.SetField("ShapeModule",Mapping(emitter.Properties["ShapeModule"].Entries
            .Select(p=>(p.Key.Scalar,p.Key.Scalar=="m_Mesh"?sphere:p.Value)).ToArray()));
        var embedded=run(particles,true,["--trace-and-optimize","--project-components"]);
        foreach(var output in new[]{embedded,run(embedded,true,["--trace-and-optimize"])})
        {
            var data=output.Nodes.SelectMany(n=>n.Snapshots.Values).ToArray();
            var drawingData=data.Single(s=>s.TypeName=="ParticleSystemRenderer");
            var particleData=data.Single(s=>s.TypeName=="ParticleSystem");
            var id=drawingData["m_Mesh"].GetValue<string>();
            check(id==drawingData["m_Mesh1"].GetValue<string>() &&
                id==particleData["ShapeModule"]["m_Mesh"].GetValue<string>() &&
                data.Single(s=>s.Key=="AvatarMesh."+id)["defaultResourceId"].GetValue<long>()==10207,
                "Particle shape and renderer share a built-in mesh resource");
            PlaybackTests.Bundle(output);
        }
        var project=Directory.CreateTempSubdirectory();
        try
        {
            project.CreateSubdirectory("Assets");
            foreach(var (mode,preview) in new[]{(14,true),(14,false),(6,true)})
            {
                var input=UpstreamTests.Read(Path.Combine(UpstreamTests.Source,"ndmf/UnitTests~/MipStreamingChecks/BuiltinResourceTest.prefab"));
                var source=input.Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==198);
                source.SetField("ShapeModule",Mapping(source.Properties["ShapeModule"].Entries
                    .Select(p=>(p.Key.Scalar,p.Key.Scalar switch {
                        "type"=>Text(mode.ToString()), "m_Mesh"=>Reference(4300000,"112233445566778899aabbccddeeff00"), _=>p.Value
                    })).ToArray()));
                var binding=new MofuRun.SceneBinding(input,project.FullName,project:true);
                bool unused=preview && mode==14;
                try
                {
                    binding.ProjectComponents(preview);
                    var shape=binding.Scene.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="ParticleSystem")["ShapeModule"];
                    check(unused && shape["m_Mesh"].GetValue<string>()=="","Only preview may clear an unused missing particle mesh");
                }
                catch(InvalidDataException e) when(!unused && e.Message.Contains("Unresolved player asset")) {}
            }
        }
        finally { project.Delete(true); }
        var physics=new SceneDocument();
        var body=physics.CreateGameObject("Body");
        body.AddComponent(54,"Rigidbody");
        body.CreateChild("Explicit").AddComponent(54,"Rigidbody",("m_ImplicitTensor",Text("0")),
            ("m_InertiaTensor",Mapping(("x",Text("2")),("y",Text("3")),("z",Text("4")))));
        var bodies=run(physics,true,["--project-components"]).Roots.Single();
        var tensor=bodies.Snapshots.Values.Single(s=>s.TypeName=="Rigidbody")["m_InertiaTensor"];
        check(tensor.Children.All(axis=>axis.GetValue<float>()==1) &&
            bodies.Find("Explicit").Snapshots.Values.Single(s=>s.TypeName=="Rigidbody")["m_InertiaTensor"]["z"].GetValue<float>()==4,
            "Legacy Rigidbody inertia defaults and explicit tensor");
        var unsupported=new SceneDocument();
        unsupported.CreateGameObject("Unrecognized").AddMonoBehaviour("f1111111111111111111111111111111");
        run(unsupported,false,["--project-components"]);
        var light=UpstreamTests.Read(Path.Combine(UpstreamTests.Source,"modular-avatar/UnitTests~/GenericTests/MergeArmatureTests/ColliderMergeTest.prefab"));
        light.Roots.Single().AddMonoBehaviour(Trace);
        var lights=run(light,true,["--project-components"]);
        check(lights.Nodes.SelectMany(n=>n.Snapshots.Values).Any(s=>s.TypeName=="Light" &&
            s.Fields.Rows("m_BakingOutput").IntOf("probeOcclusionLightIndex")==-1),"Projected lights after armature merge");
        PlaybackTests.Bundle(run(lights,true,[]));
        var folder=Path.Combine(UpstreamTests.Source,"modular-avatar/UnitTests~/VRChatTests");
        foreach(string path in new[]{"Animation/AnimParameterPathRewrite/AnimParameterPathRewriting",
            "ActiveAnimationRetargeterTests/SimpleRetarget","MergeAnimatorTests/Replacement/ReplaceParameters",
            "MergeAnimatorTests/Replacement/ReplacePreservesMergedBlendTrees","MergeDBT/DBT_DoesNotOverwriteParameters"})
        {
            var fixture=UpstreamTests.Read(Path.Combine(folder,path+".prefab"));
            fixture.Roots.Single().AddMonoBehaviour(Trace);
            var projected=run(fixture,true,["--assets",folder,"--project-components"]);
            PlaybackTests.Bundle(run(projected,true,[]));
        }
    }

    static void Standalone(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        // Unilacrum's dedicated mesh and root Animator writer uses these
        // layouts. A standalone component must not change their type trees.
        foreach(var (id,expected) in new[]{
            (23,"B47811B5366005E2B97826A07B238FA2"),
            (95,"A33B5C17A664FCB2F4BCDFA05C45774B"),
            (137,"7C67A729806278472108DC8D8E14315B")})
        {
            var tree=Unilacrum.AssetBundle.TypeTree.Create(id);
            using var writer=new BinaryWriter(Stream.Null);
            tree.Write(writer);
            check(Convert.ToHexString(tree.TypeHash)==expected,"Shared player type tree "+id);
        }
        var scene=new SceneDocument();
        var avatar=scene.CreateGameObject("Avatar");
        var bone=avatar.CreateChild("Bone");
        var point=Mapping(("x",Text("1")),("y",Text("2")),("z",Text("3")));
        avatar.CreateChild("Static").AddComponent(23,"MeshRenderer",("m_Enabled",Text("0")),
            ("m_Materials",Sequence()),("m_ProbeAnchor",bone.TransformReference));
        avatar.CreateChild("Skinned").AddComponent(137,"SkinnedMeshRenderer",("m_RootBone",bone.TransformReference),
            ("m_Bones",Sequence(bone.TransformReference,Reference(0))),("m_Mesh",Reference(0)),
            ("m_Quality",Text("2")),("m_UpdateWhenOffscreen",Text("1")),("m_SkinnedMotionVectors",Text("0")),
            ("m_AABB",Mapping(("m_Center",point),("m_Extent",point))));
        const string pipeline="4ecd63eff847044b68db9453ce219299";
        for(int i=0;i<2;i++)avatar.AddMonoBehaviour(pipeline,-1427037861,("blueprintId",Text("same")));
        var output=run(scene,true,["--project-components"]);
        for(int i=0;i<2;i++)
        {
            if(i!=0)output=run(output,true,[]);
            var root=output.Roots.Single();
            var skin=root.Find("Skinned").Snapshots.Values.Single(s=>s.TypeName=="SkinnedMeshRenderer").Fields;
            var mesh=root.Find("Static").Snapshots.Values.Single(s=>s.TypeName=="MeshRenderer").Fields;
            check(root.Snapshots["PipelineManager"].Fields.TextOf("blueprintId")=="same" &&
                output.Meshes.Count==0 && output.Nodes.All(node=>node.MeshId=="") &&
                !mesh.FlagOf("m_Enabled") && mesh.TextOf("m_ProbeAnchor")==bone.Id &&
                skin.TextOf("m_RootBone")==bone.Id && skin.IntOf("m_Quality")==2 &&
                skin.FlagOf("m_UpdateWhenOffscreen") && !skin.FlagOf("m_SkinnedMotionVectors") &&
                skin.Rows("m_Bones").Select(b=>b.GetValue<string>()).SequenceEqual(new[]{bone.Id,""}) &&
                skin.Rows("m_AABB").Rows("m_Extent").FloatOf("z")==3,"Standalone renderers and identical pipeline");
            PlaybackTests.Bundle(output);
        }
        avatar.AddMonoBehaviour(pipeline,-1427037861,("blueprintId",Text("different")));
        run(scene,false,["--project-components"]);
    }

    static void MaterialContact(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var input=new SceneDocument();
        var root=input.CreateGameObject("Avatar");
        input.AddMaterial("mat",Vector3.One);
        input.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        var screen=root.CreateChild("Screen");
        screen.MeshId="mesh";
        screen.MaterialId="mat";
        var origin=root.CreateChild("Origin");
        foreach(bool linked in new[]{false,true})
        {
            root.CreateChild(linked?"Sensor":"Unused").AddMonoBehaviour(Contacts,-1450912254,
                ("rootTransform",origin.TransformReference),("shapeType",Text("2")),("receiverType",Text("2")),
                ("size",Mapping(("x",Text("1")),("y",Text("1.5")),("z",Text(".1")))),
                ("contentTypes",Text("-1")),("minVelocity",Text(".75")),("allowSelf",Text("1")),
                ("allowOthers",Text("0")),
                ("useFaceProximity",Text("1")),("writeToMaterialsContactTags",Text("1")),
                ("writeToMaterials",Text("1")),("separateShaderParameter",Text("ScreenData")),
                ("collisionTags",Sequence(Text("Finger"))),
                ("shaderTargetRenderers",linked?Sequence(Mapping(("$snapshot",Text(screen.Id)))):Sequence()));
        }
        var projected=run(input,true,["--trace-and-optimize","--project-components"]);
        foreach(var scene in new[]{projected,run(projected,true,["--trace-and-optimize"])})
        {
            var binding=new MofuRun.SceneBinding(scene);
            var receiver=binding.Root.GetComponentsInChildren<VRC.Dynamics.ContactReceiver>(true).Single();
            check(receiver.name=="Sensor" && receiver.GetRootTransform().name=="Origin" &&
                receiver.shapeType==VRC.Dynamics.ContactBase.ShapeType.Box && receiver.size.y==1.5f &&
                receiver.contentTypes==VRC.Dynamics.DynamicsUsageFlags.Everything && receiver.minVelocity==.75f &&
                receiver.useFaceProximity && receiver.allowSelf && !receiver.allowOthers &&
                receiver.writeToMaterialsContactTags && receiver.shaderTargetRenderers.Single().name=="Screen" &&
                receiver.ShaderPropertyNameData=="_VRChatContact_Data_ScreenData","AAO tracks a material-only contact");
            PlaybackTests.Bundle(scene);
        }
    }

    static void Lines(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var folder=Path.Combine(UpstreamTests.Source,"modular-avatar/Samples");
        var file=Path.Combine(folder,"Fingerpen.prefab");
        foreach(bool trace in new[]{false,true})
        {
            var input=UpstreamTests.Read(file);
            if(trace)input.Roots.Single().AddMonoBehaviour(Trace);
            var projected=run(input,true,["--assets",folder,"--project-components"]);
            foreach(var scene in new[]{projected,run(projected,true,[])})
            {
                var trail=scene.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="TrailRenderer");
                var material=trail["m_Materials"].Children.Single().GetValue<string>();
                check(scene.Materials.ContainsKey(material) &&
                    trail.Fields.FloatOf("m_Time")==15 && trail.Fields.FloatOf("m_MinVertexDistance")==.005f &&
                    !trail.Fields.FlagOf("m_Emitting",true) &&
                    trail["m_Parameters"]["widthCurve"]["m_Curve"].Children.Single().Children.FloatOf("value")==.01086998f &&
                    trail["m_Parameters"]["colorGradient"]["key0"].Children.FloatOf("r")==.30780983f,
                    $"Fingerpen trail, Trace={trace}");
                var binding=new MofuRun.SceneBinding(scene);
                binding.Enter();
                try
                {
                    var tip=binding.Root.GetComponentsInChildren<UnityEngine.TrailRenderer>(true).Single();
                    check(tip.time==15 && !tip.emitting && tip.sharedMaterial,"trail playback inputs");
                    var animator=binding.Root.GetComponent<UnityEngine.Animator>();
                    animator.runtimeAnimatorController=binding.Root.GetComponent<Descriptor>().baseAnimationLayers
                        .Single(l=>l.type==Descriptor.AnimLayerType.FX).animatorController;
                    string Param(string name)=>animator.parameters.Single(p=>p.name.Contains(name,StringComparison.Ordinal)).name;
                    animator.SetBool(Param("Enable"),true);
                    animator.SetBool(Param("Draw"),true);
                    animator.Update(1);
                    check(tip.gameObject.activeInHierarchy && tip.emitting,$"Fingerpen draw, Trace={trace}");
                    animator.SetBool(Param("Draw"),false);
                    animator.Update(1);
                    check(!tip.emitting,$"Fingerpen stop drawing, Trace={trace}");
                }
                finally {binding.Exit();}
            }
        }
        var parameters=UpstreamTests.Read(file).Nodes.SelectMany(n=>n.Components).Single(c=>c.ClassId==96).Properties["m_Parameters"];
        var lines=new SceneDocument();
        var avatar=lines.CreateGameObject("Avatar");
        ComponentValue Point(string x)=>Mapping(("x",Text(x)),("y",Text("1")),("z",Text("0")));
        avatar.CreateChild("Curve").AddComponent(120,"LineRenderer",("m_Parameters",parameters),
            ("m_Positions",Sequence(Point("0"),Point("1"),Point("2"))),("m_UseWorldSpace",Text("0")),
            ("m_Loop",Text("1")),("m_ApplyActiveColorSpace",Text("0")),("m_Materials",Sequence()));
        var first=run(lines,true,["--trace-and-optimize","--project-components"]);
        var next=run(first,true,[]);
        var line=new MofuRun.SceneBinding(next).Root.GetComponentInChildren<UnityEngine.LineRenderer>();
        check(line && line.loop && !line.useWorldSpace && line.positionCount==3 && line.GetPosition(2).x==2,"LineRenderer positions");
        PlaybackTests.Bundle(next);
    }

    static void Raycast(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var folder=Path.Combine(UpstreamTests.Source,"modular-avatar/UnitTests~/VRChatTests/RenameParametersTests");
        var input=UpstreamTests.Read(Path.Combine(folder,"RaycastAndPhysBone/RaycastAndPhysBone.prefab"));
        var projected=run(input,true,["--assets",folder,"--project-components"]);
        foreach(var scene in new[]{projected,run(projected,true,[])})
        {
            var fields=scene.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="VRCRaycast").Fields;
            check(fields.TextOf("parameter")=="rc2" && fields.FloatOf("distance")==10 &&
                fields.Find("raycastDirection").Children.FloatOf("z")==1,"project MA raycast parameter rename");
            PlaybackTests.Bundle(scene);
        }

        var source=new SceneDocument();
        var avatar=source.CreateGameObject("Avatar");
        var start=avatar.CreateChild("Origin");
        var end=avatar.CreateChild("Hit");
        source.AddMesh("triangle",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        source.AddMaterial("mat",Vector3.One);
        end.MeshId="triangle";
        end.MaterialId="mat";
        avatar.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",1472509199,("version",Text("1")),
            ("rootTransform",start.TransformReference),("resultTransform",end.TransformReference),
            ("raycastDirection",Mapping(("x",Text("1")))),("applyRotation",Text("1")),
            ("distance",Text("3.5")),("customCollisionLayers",Mapping(("m_Bits",Text("2147483649")))));
        var result=run(source,true,["--trace-and-optimize","--project-components"]);
        var again=run(result,true,["--trace-and-optimize"]);
        var ray=new MofuRun.SceneBinding(again).Root.GetComponent<VRC.SDK3.Avatars.Components.VRCRaycast>();
        check(ray && ray.Version==VRC.SDK3.Avatars.Components.VRCRaycast.RaycastComponentVersion.Version_1_1 &&
            ray.RootTransform.name=="Origin" && ray.ResultTransform.name=="Hit" && ray.ApplyRotation &&
            ray.distance==3.5f && ray.customCollisionLayers.value==unchecked((int)0x80000001),
            "T&O keeps raycast dependencies and layer mask");
        PlaybackTests.Bundle(again);
    }
}
