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
