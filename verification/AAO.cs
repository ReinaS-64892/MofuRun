using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using MofuRun;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using Unilacrum;
using Unilacrum.Yaml;
using Object=UnityEngine.Object;
using V=Unilacrum.ComponentValue;

namespace Anatawa12.AvatarOptimizer.Test;

// Substitute the asset-loading portion of the upstream test environment.
// Every clip and controller used by the tests shares the same object identity.
[SetUpFixture]
public class AssetSetup
{
    static readonly string Folder=Path.Combine(Fixtures.Root,"AvatarOptimizer/Test~");
    static readonly string AnyState=Path.Combine(Folder,"AnimatorOptimizer","AnyStateToEntryExit");
    static readonly Dictionary<string,Object> assets=new(StringComparer.Ordinal);
    SceneBinding binding;
    string risProject;

    [OneTimeSetUp]
    public void Load()
    {
        var dir=Path.Combine(Folder,"AnimatorParser");
        var prefab=Path.Combine(dir,"AnimatorParserAnimated.prefab");
        var scene=Fixtures.Prefab(prefab);
        var animator=scene.Roots.Single().Components.Single(c=>c.ClassId==95);
        var files=Directory.GetFiles(dir).Where(path=>Path.GetExtension(path) is ".controller" or ".anim").ToList();
        animator.SetField("testAssets",V.Sequence(files.Select(path=>V.Reference(path.EndsWith(".anim")?7400000:9100000,
            Fixtures.Guid(path),2)).ToArray()));
        binding=new SceneBinding(scene,dir);
        assets.Add(Fixtures.Guid(prefab),binding.Root);
        foreach(var path in files)
        {
            var guid=Fixtures.Guid(path);
            var key=scene.Roots.Single().Snapshots.Keys.Single(s=>s.Contains("."+guid+":",StringComparison.Ordinal));
            assets.Add(guid,binding.SnapshotTarget(key,typeof(Object)));
        }
        // AAO's ACUtils tests expect the editor representation. The player
        // snapshot importer normally flattens these references at load time.
        var overrides=Directory.GetFiles(dir,"*.overrideController");
        foreach(var file in overrides)assets.Add(Fixtures.Guid(file),new AnimatorOverrideController());
        foreach(var file in overrides)
        {
            using var input=File.OpenRead(file);
            var doc=UnityYamlFile.Read(input).Documents.Single();
            var fields=V.FromDocument(YamlProtobuf.ToDocument(doc))["AnimatorOverrideController"];
            T Get<T>(V pointer) where T:Object=>(T)assets[pointer["guid"].Scalar];
            var target=(AnimatorOverrideController)assets[Fixtures.Guid(file)];
            target.runtimeAnimatorController=Get<RuntimeAnimatorController>(fields["m_Controller"]);
            foreach(var row in fields["m_Clips"].Items)
                target[Get<AnimationClip>(row["m_OriginalClip"])]=Get<AnimationClip>(row["m_OverrideClip"]);
        }
        foreach(var path in Directory.GetFiles(Path.Combine(Folder,"MeshInfo2"),"*.asset"))
            binding.RegisterAssetPath(Fixtures.Guid(path),path,binding.ReadMeshAsset(path,4300000));
        foreach(var path in Directory.GetFiles(Path.Combine(Folder,"MeshInfo2"),"*.fbx"))
            binding.RegisterAssetPath(Fixtures.Guid(path),path,new SceneBinding(new Unilacrum.Prefabs.UfbxBackend().Import(path)).Root);
        // The source and both expected RIS controllers refer to clips outside
        // the package. Load them as a project so the missing motions are null
        // on both sides of AAO's graph comparison. Program owns this temp tree.
        risProject=Path.GetFullPath("RIS");
        var risAssets=Directory.CreateDirectory(Path.Combine(risProject,"Assets"));
        foreach(var file in Directory.GetFiles(AnyState,"RIS-Test*.controller")
            .Concat(Directory.GetFiles(Path.Combine(AnyState,"RIS-Animations"),"*.anim")))
        {
            string target=Path.Combine(risAssets.FullName,Path.GetFileName(file));
            File.Copy(file,target);
            File.Copy(file+".meta",target+".meta");
        }
        var optimizerFiles=Directory.EnumerateFiles(Path.Combine(Folder,"AnimatorOptimizer"),"*",SearchOption.AllDirectories)
            .Where(path=>Path.GetExtension(path) is ".controller" or ".prefab");
        foreach(var path in optimizerFiles.Concat(Directory.GetFiles(Path.Combine(dir,"Issue967"),"*.controller")))
        {
            binding.RegisterAssetPath(Fixtures.Guid(path),path);
            binding.assetFactories[path]=()=>LoadOptimizerAsset(path);
        }
        var folder=Path.Combine(Folder,"Basic/RemoveUnusedMaterialProperties");
        var resources=new SceneDocument();
        resources.CreateGameObject("Materials");
        var materials=Directory.GetFiles(folder,"*.mat");
        foreach(var file in materials)resources.AddExternalMaterial(Fixtures.Guid(file),Fixtures.Guid(file),2100000);
        var library=new SceneBinding(resources,folder);
        foreach(var file in materials.Concat(Directory.GetFiles(folder,"*.png")))
        {
            var guid=Fixtures.Guid(file);
            if(file.EndsWith(".png") && !resources.Textures.ContainsKey(guid))continue;
            var type=file.EndsWith(".png") ? typeof(Texture2D):typeof(Material);
            binding.RegisterAssetPath(guid,file,library.SnapshotTarget(guid,type));
        }
        binding.Enter();
        // A cube generated by the OSS fixture helper is enough for these
        // tests. No external resource file is read or loaded.
        var cube=TestUtils.NewCubeMesh();
        cube.name="Cube";
        binding.RegisterAssetPath("0000000000000000e000000000000000","Library/unity default resources",cube);
        binding.RegisterAssetPath(Fixtures.Guid(Path.Combine(Folder,"Utils")),Path.Combine(Folder,"Utils"));
        foreach(var file in files.Concat(overrides).Append(prefab))
            binding.RegisterAssetPath(Fixtures.Guid(file),file,assets[Fixtures.Guid(file)]);
    }

    readonly Dictionary<string,Object> shared=new();
    Object LoadOptimizerAsset(string path)
    {
        // The RemoveMeaninglessLayer inputs are checked-in symlinks into
        // MergeBlendTreeLayer. Only follow links within the upstream tests.
        if(File.ResolveLinkTarget(path,true) is {} target)
        {
            if(!target.FullName.StartsWith(Folder+Path.DirectorySeparatorChar,StringComparison.Ordinal))
                throw new InvalidDataException(path);
            path=target.FullName;
        }
        bool prefab=path.EndsWith(".prefab",StringComparison.Ordinal);
        var scene=prefab?Fixtures.Prefab(path):new SceneDocument();
        string key="AvatarController."+Fixtures.Guid(path)+":9100000";
        if(!prefab)scene.CreateGameObject("Controller").AddComponent(95,"Animator",
            ("m_Controller",V.Reference(9100000,Fixtures.Guid(path),2)));
        bool ris=Path.GetDirectoryName(path)==AnyState && Path.GetFileName(path).StartsWith("RIS-Test.",StringComparison.Ordinal);
        var library=new SceneBinding(scene,ris?risProject:Folder,components:new Dictionary<string,Type>
        {
            [Fixtures.Guid(Path.Combine(Folder,"Runtime","CheckEnabled.cs"))]=typeof(Runtime.CheckEnabled)
        },project:ris);
        if(ris)
        {
            var missing=library.Scene.Roots.Single().Snapshots.Values.Where(s=>s.TypeName=="MissingMotion")
                .Select(s=>(s.Fields.TextOf("asset"),s.Fields.TextOf("reason"),s.Fields.Rows("sources").Count));
            Assert.That(missing,Is.EquivalentTo(new[]{
                ("41bb6b2c6d143428e9d37199e4eb0e72","MissingAsset",2),
                ("6b7d0d49669364c63adff47af600fbb6","MissingAsset",1)
            }));
        }
        if(prefab)return library.Root;
        var controller=library.SnapshotTarget(key,typeof(AnimatorController));
        // Each graph is read independently. Reuse the same external project
        // objects across expected and source controllers for identity checks.
        var visited=new HashSet<Object>();
        var queue=new Queue<Object>();
        queue.Enqueue(controller);
        while(queue.TryDequeue(out var asset))
        {
            if(!visited.Add(asset))continue;
            foreach(var link in AssetGraph.References(asset))
                if(link.Read() is Object obj)
                {
                    if(obj is AnimationClip or AvatarMask && obj.Origin!=null)
                    {
                        shared.TryAdd(obj.Origin.Key,obj);
                        link.Write(shared[obj.Origin.Key]);
                    }
                    else queue.Enqueue(obj);
                }
        }
        return controller;
    }

    [OneTimeTearDown]
    public void Exit()=>binding?.Exit();
}
