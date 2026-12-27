using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using MofuRun;
using NUnit.Framework;
using UnityEngine;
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
    static readonly Dictionary<string,Object> assets=new(StringComparer.Ordinal);
    SceneBinding binding;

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
        binding.Enter();
        binding.RegisterAssetPath(Fixtures.Guid(Path.Combine(Folder,"Utils")),Path.Combine(Folder,"Utils"));
        foreach(var file in files.Concat(overrides).Append(prefab))
            binding.RegisterAssetPath(Fixtures.Guid(file),file,assets[Fixtures.Guid(file)]);
    }

    [OneTimeTearDown]
    public void Exit()=>binding?.Exit();
}
