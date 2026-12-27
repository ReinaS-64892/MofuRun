using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Diagnostics;
using Unilacrum;
using static Unilacrum.ComponentValue;

const string trace = "8ad67726f6714ccbbb27913837ce7b15";
const string filter = "8c8a67d5c01849629fa90c3b2eded93f";
const string move = "4e6bb6a99e499d2489ccf296662fa3cd";
const string children = "e669ae62d2734783847b8ab34e452617";
var dir = Directory.CreateTempSubdirectory();
try
{
    foreach (bool early in new[] { true,false })
    {
        var scene = new SceneDocument();
        var root = scene.CreateGameObject("Avatar");
        var mount = root.CreateChild("Mount");
        mount.LocalPosition = Vector3.UnitX;
        mount.LocalScale = new Vector3(2);
        var item = root.CreateChild("Item");
        item.AddBoxCollider(Vector3.One);
        var target = root.CreateChild("Target");
        target.LocalPosition = new Vector3(3,4,6);
        target.LocalRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY,1);
        item.AddMonoBehaviour(move,("target",Mapping(("targetObject",target.GameObjectReference))));
        mount.AddMonoBehaviour(children,("executeEarly",Text(early ? "1" : "0")),
            ("children",Mapping(("mainSet",Sequence(item.TransformReference)))));
        var excluded = root.CreateChild("Excluded");
        excluded.CreateChild("Nested");
        excluded.AddMonoBehaviour(filter,("m_platform",Text("nadena.dev.ndmf.generic")));
        target.AddMonoBehaviour(filter,("m_platform",Text("other")));
        root.CreateChild("Temp").Tag = "EditorOnly";
        var output = Run(scene,true);
        var avatar = output.Nodes[0];
        var result = avatar.Find("Mount/Item");
        Check(output.Nodes.Count == 4 && result != null,"hierarchy");
        Check(Vector3.Distance(result.LocalPosition,new Vector3(1,2,3)) < 1e-5,"position");
        Check(Vector3.Distance(result.LocalScale,new Vector3(.5f)) < 1e-5,"scale");
        Check(Math.Abs(Quaternion.Dot(result.LocalRotation,target.LocalRotation)) > .99999,"rotation");
        Check(result.Components.Count == 1 && result.GetComponent("BoxCollider") != null,"preserve collider");
        Check(avatar.Find("Target").Components.Count == 0 && avatar.Find("Mount").Components.Count == 0,"strip");
    }
    const string color = "dc5f8bfae24244aeaedcd6c2bb7264f9";
    var model = new SceneDocument();
    model.AddMaterial("white",Vector3.One);
    model.AddMesh("tri",new[] { Vector3.Zero,Vector3.UnitX,Vector3.UnitY },new[] { 0,1,2 },
        null,colors:new[] { Vector4.One,Vector4.One,Vector4.One });
    var parent = model.CreateGameObject("Model");
    parent.AddMonoBehaviour(color);
    foreach (string name in new[] { "Original","First","Second" })
    {
        var node = parent.CreateChild(name);
        node.MeshId = "tri";
        node.MaterialId = "white";
        if (name == "Original") node.AddMonoBehaviour(color,("Mode",Text("1")));
    }
    var colored = Run(model,true);
    var first = colored.Nodes[0].Find("First").MeshId;
    Check(colored.Meshes[first].Colors.Count == 0 && colored.Nodes[0].Find("Second").MeshId == first,"mesh reuse");
    Check(colored.Nodes[0].Find("Original").MeshId == "tri" && colored.Meshes["tri"].Colors.Count == 3,"color isolation");
    var skin = new SceneDocument();
    skin.AddMaterial("white",Vector3.One);
    skin.AddMesh("faces",new[] { Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.Zero,Vector3.Zero },
        new[] { 0,1,2, 0,0,0, 0,0,3, 0,0,4 });
    var rig = skin.CreateGameObject("Rig");
    var bone = rig.CreateChild("Bone");
    var body = rig.CreateChild("Body");
    body.MeshId = "faces";
    body.MaterialId = "white";
    body.SetDeformation(new[] { new SceneBone(rig.Id,Matrix4x4.Identity),new SceneBone(bone.Id,Matrix4x4.Identity) },
        new SceneInfluence[] { new(0,0,1),new(1,0,1),new(2,0,1),new(3,1,1),new(4,0,1) },
        new[] { new SceneBlendFrame("Open",100,new[] { Vector3.Zero,Vector3.Zero,Vector3.Zero,Vector3.Zero,Vector3.UnitX }) });
    var untouched = rig.CreateChild("ExcludedBody");
    untouched.MeshId = body.MeshId;
    untouched.MaterialId = body.MaterialId;
    untouched.SetDeformation(body.Deformation.Bones,body.Deformation.Influences,body.Deformation.Frames);
    rig.AddMonoBehaviour(trace,("removeZeroSizedPolygons",Text("1")),("removeUnusedObjects",Text("0")),
        ("optimizeBlendShape",Text("0")),("mergeSkinnedMesh",Text("0")),
        ("debugOptions",Mapping(("exclusions",Sequence(untouched.GameObjectReference)))));
    var optimized = Run(skin,true);
    Check(optimized.Nodes[0].Components.Count == 0,"Trace and Optimize configuration consumed");
    Check(optimized.Nodes[0].Find("ExcludedBody").MeshId == "faces" && optimized.Meshes["faces"].Triangles.Count == 12,"exclusions");
    var faces = optimized.Meshes[optimized.Nodes[0].Find("Body").MeshId];
    Check(System.Linq.Enumerable.SequenceEqual(faces.Triangles,new[] { 0,1,2,0,0,3,0,0,4 }),"animated polygons");
    var manual = Run(optimized,true);
    manual.Roots.Single().Find("ExcludedBody").AddMonoBehaviour("b87714a042f7485184e185edd88fec6c");
    var explicitOutput = Run(manual,true);
    Check(explicitOutput.Meshes[explicitOutput.Roots.Single().Find("ExcludedBody").MeshId].Triangles.Count == 9,"manual polygon removal");
    var traced = new SceneDocument();
    var tracedRoot = traced.CreateGameObject("Avatar");
    var unused = tracedRoot.CreateChild("Unused");
    unused.CreateChild("AlsoUnused");
    var referenced = tracedRoot.CreateChild("Anchor");
    var keepExplicitly = tracedRoot.CreateChild("KeepExplicitly");
    tracedRoot.AddMonoBehaviour("000000000000000000000000000000ab",("handle",referenced.TransformReference));
    tracedRoot.AddMonoBehaviour(trace,("preserveEndBone",Text("1")),
        ("debugOptions",Mapping(("exclusions",Sequence(keepExplicitly.GameObjectReference)))));
    tracedRoot.CreateChild("Loose_end");
    var kept = Run(traced,true).Roots.Single();
    Check(kept.Find("Unused") == null && kept.Find("Anchor") != null && kept.Find("KeepExplicitly") != null &&
          kept.Find("Loose_end") != null && kept.Components.Count == 1, "trace dependencies and sweep");
    foreach (bool auto in new[]{true,false})
    {
        var skinned = new SceneDocument();
        skinned.AddMaterial("mat",Vector3.One);
        skinned.AddMesh("weighted",new[]{Vector3.Zero,Vector3.UnitX,Vector3.UnitY},new[]{0,1,2});
        var top = skinned.CreateGameObject("Rig");
        var segment = top.CreateChild("Redundant");
        segment.LocalPosition = new(0,2,0);
        var face = top.CreateChild("Face");
        face.MeshId = "weighted";
        face.MaterialId = "mat";
        face.SetDeformation(new[]{new SceneBone(segment.Id,Matrix4x4.CreateTranslation(0,-2,0))},
            new SceneInfluence[]{ new(0,0,1),new(1,0,1),new(2,0,1) },Array.Empty<SceneBlendFrame>());
        if (auto) top.AddMonoBehaviour(trace);
        else segment.AddMonoBehaviour("1d42113ec3c34311b1548e7f0cbf46f2");
        var baked = Run(skinned,true);
        var bakedFace = baked.Roots.Single().Find("Face");
        var skinResult = bakedFace.Deformation;
        Check(baked.Nodes.Count==2 && skinResult.Bones.Single().NodeId == top.Id && skinResult.Influences.Count==3,
            "merge bone mapping");
        Check(Vector3.Distance(Vector3.Transform(baked.Meshes[bakedFace.MeshId].Vertices[1],skinResult.Bones[0].BindPose),Vector3.UnitX)<1e-5,
            "bind pose compensation");
    }
    var bad = new SceneDocument();
    bad.CreateGameObject("Unsupported").AddMonoBehaviour("2df373bf91cf30b4bbd495e11cb1a2ec");
    Run(bad,false);
    var cycle = new SceneDocument();
    var a = cycle.CreateGameObject("root").CreateChild("A");
    a.CreateChild("B").AddMonoBehaviour(children,("children",Mapping(("mainSet",Sequence(a.TransformReference)))));
    Run(cycle,false);
    Console.WriteLine("PASS");
}
finally { dir.Delete(true); }

void Check(bool ok,string message)
{
    if (!ok) throw new Exception(message);
}
SceneDocument Run(SceneDocument scene,bool success)
{
    var input = Path.Combine(dir.FullName,Guid.NewGuid().ToString());
    var output = input + ".out";
    using (var stream = File.Create(input)) ScenePackage.Write(stream,scene);
    int Execute()
    {
        using var p = Process.Start(new ProcessStartInfo("dotnet") {
            ArgumentList = { typeof(UnityEngine.GameObject).Assembly.Location,input,output }
        });
        p.WaitForExit();
        return p.ExitCode;
    }
    Check(Execute() == (success ? 0 : 1) && File.Exists(output) == success,"CLI status");
    if (!success) return null;
    var bytes = File.ReadAllBytes(output);
    Check(Execute() == 1 && bytes.AsSpan().SequenceEqual(File.ReadAllBytes(output)),"overwrite");
    using var file = File.OpenRead(output);
    return ScenePackage.Read(file);
}
