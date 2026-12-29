// SPDX-License-Identifier: AGPL-3.0-or-later
using Unilacrum;
using Unilacrum.Importers;
using Unilacrum.Prefabs;
using Unilacrum.Yaml;
using static Unilacrum.ComponentValue;
using static PsdFixture;

// Compile this caller with Unilacrum's own assemblies, as an external host would.
var project=Directory.CreateTempSubdirectory();
try
{
    // This process references the public Unilacrum assemblies and Core only.
    // Pass files across that boundary, keeping Core's scene types private.
    var source = Path.Combine(project.FullName, "source.ulac");
    var output = Path.Combine(project.FullName, "built.ulac");
    var avatar = new SceneDocument();
    var rootNode = avatar.CreateGameObject("Avatar");
    rootNode.CreateChild("Authoring").Tag = "EditorOnly";
    using (var file = File.Create(source)) ScenePackage.Write(file, avatar);
    var dump = MofuRun.AvatarBuilder.Build(source, output, new MofuRun.AvatarBuildOptions
    {
        TraceAndOptimize = true,
        Dump = MofuRun.AvatarBuildDump.AvatarOptimizer
    });
    using (var file = File.OpenRead(output))
    {
        var built = ScenePackage.Read(file);
        if (built.Roots.Single().Name != "Avatar" || built.Nodes.Count != 1 || string.IsNullOrEmpty(dump))
            throw new InvalidDataException("Core did not return a built avatar and AAO report.");
    }
    Console.WriteLine("PASS MofuRun Core host");

    var assets=project.CreateSubdirectory("Assets");
    var psd=Path.Combine(assets.FullName,"Paint.psd");
    File.WriteAllBytes(psd,Layers(packed:true));
    File.WriteAllText(psd+".meta","guid: "+Source+"\n");
    const string texture="090c75028bba453d9d2a4c0ee93b3f7a";
    var expected=new PrefabImportContext(psd,Source);
    var sourceRoot=expected.AddRoot("RootCanvas","Paint.psd-Canvas");
    var first=sourceRoot.AddChild("Ink");
    var second=sourceRoot.AddChild("Ink");
    var description=expected.AddScriptableObject("CanvasDescription");
    var input=new SceneDocument();
    input.AddNode("unity:1:2","Avatar");
    input.AddNestedPrefab(100,Source,Transform,200,2,0,
        Mapping(("target",Reference(Canvas,Source)),("propertyPath",Text("TargetTexture.SelectTexture")),
            ("value",Text("")),("objectReference",Reference(2800000,texture))));
    input.AddNestedPrefab(101,Source,Transform,201,2,1,
        Mapping(("target",Reference(second.GameObject,Source)),("propertyPath",Text("m_IsActive")),
            ("value",Text("0")),("objectReference",Reference(0))));
    input.SavePrefab(Path.Combine(assets.FullName,"Avatar.prefab"));
    File.WriteAllText(Path.Combine(assets.FullName,"Avatar.prefab.meta"),"guid: fdf94e0a6cfa417f96f3cb4749ace72b\n");

    IPrefabImporter importer=new MofuRun.TexTransToolPsdImporter();
    var resolver=new PrefabResolver(project.FullName,importer);
    var scene=SceneYaml.Import(resolver.Flatten("Assets/Avatar.prefab")).Document;
    using var package=new MemoryStream();
    ScenePackage.Write(package,scene);
    package.Position=0;
    var instances=ScenePackage.Read(package).Roots.Single().Children.ToArray();
    if(instances.Length!=2)throw new InvalidDataException("Expected two scripted prefab instances.");
    foreach(long id in new long[]{100,101})
    {
        long Local(long source)=>ImportedObjectIds.Instance(source,id);
        var root=instances.Single(n=>n.Components.Single().FileId==Local(Canvas));
        var canvas=root.Components.Single().Properties;
        var layers=root.Children.ToArray();
        var asset=canvas["tttImportedCanvasDescription"];
        if(long.Parse(root.GameObjectReference["fileID"].Scalar)!=Local(sourceRoot.GameObject) ||
            long.Parse(root.TransformReference["fileID"].Scalar)!=Local(Transform) ||
            layers.Length!=2 || !layers[0].Active || layers[1].Active!=(id==100) ||
            long.Parse(layers[0].GameObjectReference["fileID"].Scalar)!=Local(first.GameObject) ||
            long.Parse(layers[1].GameObjectReference["fileID"].Scalar)!=Local(second.GameObject) ||
            asset["guid"].Scalar!=Source || long.Parse(asset["fileID"].Scalar)!=description ||
            (canvas["TargetTexture"]["SelectTexture"].Values("guid").SingleOrDefault()?.Scalar==texture)!=(id==100))
            throw new InvalidDataException("The host lost a scripted source identity, subasset or instance override.");
    }
    Console.WriteLine("PASS Unilacrum importer host");
}
finally { project.Delete(true); }
