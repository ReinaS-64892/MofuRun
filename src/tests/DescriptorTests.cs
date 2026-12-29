using System;
using System.Linq;
using System.Numerics;
using Unilacrum;
using Unilacrum.AssetBundle;
using static Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;

internal static class DescriptorTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    const string Rename="71ba6c5e4332471bb8048f7890eaab73";
    const string Avatars="67cc4cb7839cd3741b63733d5adf0442";
    static SceneNode Model()
    {
        var scene=new SceneDocument();
        scene.AddMaterial("mat",Vector3.One);
        scene.AddMesh("mesh",[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],[0,1,2]);
        var root=scene.CreateGameObject("Avatar");
        root.AddMonoBehaviour(Trace);
        var face=root.CreateChild("Face");
        face.MeshId="mesh";
        face.MaterialId="mat";
        face.SetDeformation([new(root.Id,Matrix4x4.Identity)],[new(0,0,1),new(1,0,1),new(2,0,1)],[
            new("Unused",100,[Vector3.Zero,Vector3.UnitY,Vector3.Zero]),
            new("Lips",100,[Vector3.UnitX,Vector3.Zero,Vector3.UnitY]),
            new("Blink",100,[Vector3.Zero,Vector3.Zero,Vector3.UnitZ])],root.Id);
        return root;
    }

    public static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        {
            var root=Model();
            root.LocalScale=new(2);
            root.LocalPosition=new(1,2,3);
            root.AddMonoBehaviour("52fa21b17bc14dc294959f976e3e184f");
            var view=root.CreateChild("View");
            view.LocalPosition=new(0,.75f,.1f);
            view.AddMonoBehaviour("0ab1015720c14a6f8fc82e619577ae94");
            var face=root.Find("Face");
            face.AddMonoBehaviour("af3bdc53cbb9418e970a35a186cc6a8b",
                ("m_targetRenderer",Mapping(("$snapshot",Text(face.Id)))),
                ("m_shapes",Sequence(Mapping(("VisemeName",Text("silence")),("Blendshape",Text("Lips"))),
                    Mapping(("VisemeName",Text("PP")),("Blendshape",Text("Blink"))))));
            var result=run(root.Scene,true);
            var fields=result.Roots.Single().Snapshots["AvatarDescriptor"].Fields;
            check(fields.Rows("ViewPosition").FloatOf("y")==1.5f && Math.Abs(fields.Rows("ViewPosition").FloatOf("z")-.2f)<1e-5,
                $"NDMF portable viewpoint {fields.Rows("ViewPosition").FloatOf("y")}, {fields.Rows("ViewPosition").FloatOf("z")}");
            check(fields.TextOf("VisemeSkinnedMesh")==face.Id && fields.IntOf("lipSync")==3 &&
                fields.Rows("VisemeBlendShapes").Select(f=>f.GetValue<string>()).SequenceEqual(["Lips","Blink"]),
                "NDMF portable viseme indices after T&O");
            check(!result.Nodes.SelectMany(n=>n.Components).Any(),"NDMF editor-only components removed");
            PlaybackTests.Bundle(run(result,true));
        }
        foreach(bool manual in new[]{true,false})
        {
            var scene=new SceneDocument();
            var root=scene.CreateGameObject("Avatar");
            var obj=root.CreateChild("Collide");
            obj.AddMonoBehaviour("49bb23f95a7baca4186efa68bc5891b6",
                ("m_manualRemap",Text(manual?"1":"0")),("m_colliderToHijack",Text("0")),
                ("m_radius",Text(".12")),("m_height",Text(".32")));
            root.AddMonoBehaviour(Trace);
            var output=run(scene,true);
            var collider=manual?output.Roots.Single().Snapshots["AvatarDescriptor"]["collider_head"].Children:
                output.Nodes.SelectMany(n=>n.Snapshots.Values).Single(s=>s.TypeName=="VRCPhysBoneCollider").Fields;
            check(collider.TextOf(manual?"transform":"rootTransform")==obj.Id && collider.FloatOf("radius")==.12f &&
                collider.FloatOf("height")==.32f && collider.IntOf(manual?"state":"globalCollision")==1,"MA Global Collider");
            PlaybackTests.Bundle(output);
            PlaybackTests.Bundle(run(output,true));
        }
        {
            var root=Model();
            var face=root.Find("Face");
            static ComponentValue Id(string id)=>Mapping(("rid",Text(id)));
            static ComponentValue Entry(string id,params (string,ComponentValue)[] members)=>
                Mapping(("rid",Text(id)),("data",Mapping(members)));
            var set=Entry("21",("m_name",Text("Face")),("m_defaultWeight",Text("0.5")),("m_mappings",Sequence(
                Mapping(("m_inputName",Text("JawOpen")),("m_blendshapeName",Text("Lips")),("m_multiplier",Text("2"))),
                Mapping(("m_inputName",Text("Viseme_aa")),("m_blendshapeName",Text("Lips"))))));
            var driver=Entry("22",("m_target",Text("0")),("m_animatorParameter",Text("Signal")),
                ("m_inputs",Sequence(Id("23"),Id("24"))));
            var voice=Entry("23",("m_inputName",Text("Voice")));
            var viseme=Entry("24",("m_inputName",Text("Viseme_aa")),("m_invert",Text("1")));
            root.AddMonoBehaviour("cd2b9ca1994e4dfcb0745960305b0b5f",
                ("m_useAllTrackingKeys",Text("1")),("m_moveLipSyncToViseme",Text("1")),
                ("m_faceTrackingMeshes",Sequence(Mapping(("targetObject",face.GameObjectReference)))),
                ("m_blendshapeSets",Sequence(Id("21"))),("m_parameterBehaviors",Sequence(Id("22"))),
                ("references",Mapping(("version",Text("2")),("RefIds",Sequence(driver,voice,viseme,set)))));
            var output=run(root.Scene,true);
            var descriptor=output.Roots.Single().Snapshots["AvatarDescriptor"];
            check(descriptor.Fields.FlagOf("enableFaceTracking") && descriptor.Fields.FlagOf("useAllTrackingKeys") &&
                descriptor.Fields.Rows("faceTrackingMeshes").Single().GetValue<string>()==face.Id,"MA Native FT renderer");
            var nativeSet=descriptor.Fields.Rows("faceTrackingBlendshapesSetList").Single().Children;
            var behavior=descriptor.Fields.Rows("faceTrackingParameterBehaviors").Single().Children;
            check(nativeSet.FloatOf("setWeight")==.5f && nativeSet.Rows("faceTrackingBlendshapeNames")[36].GetValue<string>()=="Lips"
                && nativeSet.Rows("faceTrackingBlendshapeMultipliers")[36].GetValue<float>()==2 &&
                nativeSet.Rows("visemeBlendshapeNames")[10].GetValue<string>()=="Lips" &&
                output.Roots.Single().Find("Face").Deformation.Frames.Single().Name=="Lips","T&O face tracking retention");
            check(behavior.TextOf("outputParameterName")=="Signal" &&
                behavior.Rows("inputTrackingKeyNames").Select(f=>f.GetValue<string>()).SequenceEqual(["Voice","Viseme_aa"]) &&
                behavior.Rows("inputInverted").Last().GetValue<bool>(),"Face tracking input references");
            PlaybackTests.Bundle(output);
            PlaybackTests.Bundle(run(output,true));
        }
        foreach(bool raw in new[]{true,false})
        {
            var root=Model();
            var face=root.Find("Face");
            face.AddMonoBehaviour(Rename,("nameMap",Mapping(("mainSet",Sequence(
                Mapping(("key",Text("Lips")),("value",Text("Speech"))))))));
            var mesh=raw?face.AddComponent(137,"SkinnedMeshRenderer").Reference:Reference(1);
            (string name,ComponentValue value)[] fields=[
                ("lipSync",Text("3")),("VisemeSkinnedMesh",mesh),("VisemeBlendShapes",Sequence(Text("Lips"))),
                ("enableEyeLook",Text("1")),("customEyeLookSettings",Mapping(
                    ("eyeMovement",Mapping(("confidence",Text(".75")))),
                    ("eyelidType",Text("2")),("eyelidsSkinnedMesh",mesh),("eyelidsBlendshapes",Sequence(Text("2"),Text("-1"),Text("-1"))),
                    ("futureField",Text("keep"))))];
            if(raw)root.AddMonoBehaviour(Avatars,542108242,fields);
            else root.AddSnapshot(AvatarScriptBuilder.Build("AvatarDescriptor","VRCAvatarDescriptor",Mapping(fields),(_,_)=>face.Id));
            var output=run(root.Scene,true);
            var avatar=output.Roots.Single();
            var shapes=avatar.Find("Face").Deformation.Frames.Select(f=>f.Name).ToArray();
            check(shapes.Length==2 && shapes.Contains("Blink") && shapes.Contains("Speech"),"T&O SDK facial channels");
            if(raw)
            {
                var descriptor=avatar.Components.Single().Properties;
                var eyes=descriptor["customEyeLookSettings"];
                check(descriptor["VisemeBlendShapes"][0].Scalar=="Speech","viseme name (file ID)");
                check(shapes[int.Parse(eyes["eyelidsBlendshapes"][0].Scalar)]=="Blink" &&
                    eyes["futureField"].Scalar=="keep" && eyes["eyeMovement"]["confidence"].Scalar==".75","eyelid (file ID)");
            }
            else
            {
                var descriptor=avatar.Snapshots["AvatarDescriptor"];
                var eyes=descriptor["customEyeLookSettings"];
                check(descriptor["VisemeBlendShapes"].Children.Single().GetValue<string>()=="Speech","viseme name");
                check(shapes[eyes["eyelidsBlendshapes"].Children[0].GetValue<long>()]=="Blink" &&
                    eyes["eyeMovement"]["confidence"].GetValue<float>()==.75f,"eyelid");
                PlaybackTests.Bundle(output);
                PlaybackTests.Bundle(run(output,true));
            }
        }
    }
}
