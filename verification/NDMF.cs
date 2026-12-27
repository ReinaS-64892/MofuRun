using MofuRun;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor.Animations;
using nadena.dev.ndmf;
using NUnit.Framework;
using UnityEngine;
using Unilacrum;
using VRC.SDK3.Avatars.Components;
using Object=UnityEngine.Object;

namespace UnitTests;

// A fresh in-memory scene takes the place of the editor test project,
// AssetDatabase temporary folders and editor lifecycle callbacks.
public class TestBase
{
    SceneBinding binding;
    static readonly string DirectoryName=Path.Combine(Fixtures.Root,"ndmf/UnitTests~/AnimationServices");
    // Only identity and the path are observed by the upstream clone test.
    // No VRChat sample animation data is included.
    static readonly AnimationClip proxy=new(){name="proxy_afk"};
    internal static void RegisterSample(SceneBinding binding)=>
        binding.RegisterAssetPath("proxy-marker","Packages/com.vrchat.avatars/Samples/AV3 Demo Assets/Animation/ProxyAnim/proxy_afk.anim",proxy);
    readonly Dictionary<string,Object> assets=new();
    [SetUp]
    public virtual void TestBaseSetup()
    {
        var document=new SceneDocument();
        document.CreateGameObject("Test");
        binding=new SceneBinding(document);
        binding.Enter();
        const string shapell="_CommonAssets/ShapellAvatar.prefab";
        binding.assetFactories["Packages/nadena.dev.ndmf/UnitTests/AnimationServices/"+shapell]=()=>
            new SceneBinding(Fixtures.Prefab(Path.Combine(DirectoryName,shapell)),DirectoryName).Root;
        RegisterSample(binding);
    }

    [TearDown]
    public virtual void TestBaseTeardown()=>binding?.Exit();

    protected GameObject CreatePrefab(string relPath)
    {
        binding.Exit();
        binding=new SceneBinding(Fixtures.Prefab(Path.Combine(DirectoryName,relPath)),DirectoryName);
        binding.Enter();
        return binding.Root;
    }
    protected T LoadAsset<T>(string relPath) where T:Object
    {
        if(assets.TryGetValue(relPath,out var previous))return (T)previous;
        var path=Path.Combine(DirectoryName,relPath);
        var guid=Fixtures.Guid(path);
        var id=Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".anim"=>7400000,".controller"=>9100000,".overridecontroller"=>22100000,_=>throw new NotSupportedException(relPath)
        };
        var doc=new SceneDocument();
        var obj=doc.CreateGameObject("Assets");
        obj.AddComponent(95,"Animator",("asset",ComponentValue.Reference(id,guid,2)));
        var library=new SceneBinding(doc,DirectoryName,new Dictionary<string,Type>
        {
            [Fixtures.Guid(Path.Combine(DirectoryName,"../RuntimeTestSupport/TestStateBehavior.cs"))]
                =typeof(nadena.dev.ndmf.UnitTestSupport.TestStateBehavior)
        });
        foreach(var key in obj.Snapshots.Keys)
        {
            string source=key[(key.IndexOf('.')+1)..];
            if(!source.Contains(':'))continue;
            var asset=library.SnapshotTarget(key,typeof(Object));
            string file=library.AssetPath(source.Split(':')[0]);
            if(file!=null && Path.GetExtension(file).Equals(".anim",StringComparison.OrdinalIgnoreCase))
                assets[Path.GetRelativePath(DirectoryName,file)]=asset;
            if(source==guid+":"+id)assets[relPath]=asset;
        }
        return (T)assets[relPath];
    }

    protected static AnimatorControllerLayer findFxLayer(GameObject prefab,string name)
    {
        var controller=prefab.GetComponent<VRCAvatarDescriptor>().baseAnimationLayers
            .First(l=>l.type==VRCAvatarDescriptor.AnimLayerType.FX).animatorController;
        return ((AnimatorController)controller).layers.First(l=>l.name==name);
    }

    protected T TrackObject<T>(T obj) where T:Object => obj;
    protected BuildContext CreateContext(GameObject root)=>new(root,null);
    protected GameObject CreateRoot(string name)
    {
        var go=new GameObject(name);
        go.AddComponent<Animator>();
        go.AddComponent<VRCAvatarDescriptor>();
        go.AddComponent<VRC.Core.PipelineManager>();
        return go;
    }
    protected GameObject CreateChild(GameObject parent,string name)
    {
        var child=new GameObject(name);
        child.transform.parent=parent.transform;
        return child;
    }
}
