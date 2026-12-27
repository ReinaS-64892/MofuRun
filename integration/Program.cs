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
    var assets=project.CreateSubdirectory("Assets");
    var psd=Path.Combine(assets.FullName,"Paint.psd");
    File.WriteAllBytes(psd,Layers(packed:true));
    File.WriteAllText(psd+".meta","guid: "+Source+"\n");
    const string texture="090c75028bba453d9d2a4c0ee93b3f7a";
    var input=new SceneDocument();
    input.AddNode("unity:1:2","Avatar");
    input.AddNestedPrefab(100,Source,Transform,200,2,0,
        Mapping(("target",Reference(Canvas,Source)),("propertyPath",Text("TargetTexture.SelectTexture")),
            ("value",Text("")),("objectReference",Reference(2800000,texture))));
    input.SavePrefab(Path.Combine(assets.FullName,"Avatar.prefab"));
    File.WriteAllText(Path.Combine(assets.FullName,"Avatar.prefab.meta"),"guid: fdf94e0a6cfa417f96f3cb4749ace72b\n");

    IPrefabImporter importer=new MofuRun.TexTransToolPsdImporter();
    var resolver=new PrefabResolver(project.FullName,importer);
    var scene=SceneYaml.Import(resolver.Flatten("Assets/Avatar.prefab")).Document;
    var root=scene.Roots.Single().Children.Single();
    var canvas=root.Components.Single();
    if(canvas.FileId!=ImportedObjectIds.Instance(Canvas,100) || root.Children.Count()!=2 ||
        canvas.Properties["TargetTexture"]["SelectTexture"]["guid"].Scalar!=texture ||
        canvas.Properties["tttImportedCanvasDescription"]["guid"].Scalar!=Source)
        throw new InvalidDataException("The host lost a scripted source identity, subasset or instance override.");
    Console.WriteLine("PASS Unilacrum importer host");
}
finally { project.Delete(true); }
