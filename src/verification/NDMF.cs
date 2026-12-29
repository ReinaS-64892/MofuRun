using MofuRun;
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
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
    readonly Dictionary<string,Object> assets=new();
    [SetUp]
    public virtual void TestBaseSetup()
    {
        var document=new SceneDocument();
        document.CreateGameObject("Test");
        binding=new SceneBinding(document);
        binding.Enter();
        if(GetType().Namespace=="UnitTests.MipStreamingChecks")
        {
            var folder=Path.Combine(DirectoryName,"../MipStreamingChecks");
            var resources=new SceneDocument();
            resources.CreateGameObject("Textures");
            var library=new SceneBinding(resources,folder);
            foreach(var path in Directory.GetFiles(folder,"*.png"))
                binding.assetFactories["Packages/nadena.dev.ndmf/UnitTests/MipStreamingChecks/"+Path.GetFileName(path)]=()=>
                    library.LoadTexture(Fixtures.Guid(path));
        }
        const string shapell="_CommonAssets/ShapellAvatar.prefab";
        binding.assetFactories["Packages/nadena.dev.ndmf/UnitTests/AnimationServices/"+shapell]=()=>
            new SceneBinding(Fixtures.Prefab(Path.Combine(DirectoryName,shapell)),DirectoryName).Root;
    }

    [TearDown]
    public virtual void TestBaseTeardown()=>binding?.Exit();

    static string RelativeToScript(string script,string relative)
    {
        var path=Path.GetFullPath(relative,Path.GetDirectoryName(script));
        return Path.GetRelativePath(DirectoryName,path);
    }
    protected GameObject CreatePrefab(string relPath,[CallerFilePath] string script="")
    {
        relPath=RelativeToScript(script,relPath);
        binding.Exit();
        binding=new SceneBinding(Fixtures.Prefab(Path.Combine(DirectoryName,relPath)),DirectoryName);
        binding.Enter();
        return binding.Root;
    }
    protected T LoadAsset<T>(string relPath,[CallerFilePath] string script="") where T:Object
    {
        relPath=RelativeToScript(script,relPath);
        if(assets.TryGetValue(relPath,out var previous))return (T)previous;
        var path=Path.Combine(DirectoryName,relPath);
        var guid=Fixtures.Guid(path);
        var id=Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".mask"=>31900000,".anim"=>7400000,".controller"=>9100000,".overridecontroller"=>22100000,_=>throw new NotSupportedException(relPath)
        };
        var doc=new SceneDocument();
        var obj=doc.CreateGameObject("Assets");
        obj.AddComponent(95,"Animator",("asset",ComponentValue.Reference(id,guid,2)));
        // Some NDMF controllers reference assets in the MA test package.
        var library=new SceneBinding(doc,Fixtures.Root,new Dictionary<string,Type>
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

    protected static AnimatorState FindStateInLayer(AnimatorControllerLayer layer,string stateName)=>
        layer.stateMachine.states.Select(c=>c.state).FirstOrDefault(s=>s.name==stateName);
    protected static AnimatorControllerLayer findFxLayer(GameObject prefab,string name)
    {
        var controller=prefab.GetComponent<VRCAvatarDescriptor>().baseAnimationLayers
            .First(l=>l.type==VRCAvatarDescriptor.AnimLayerType.FX).animatorController;
        return ((AnimatorController)controller).layers.First(l=>l.name==name);
    }

    protected T TrackObject<T>(T obj) where T:Object => obj;
    protected BuildContext CreateContext(GameObject root)=>new(root,"Assets/ZZZ_Temp");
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

// Tests that do not derive from TestBase also expect a loaded editor scene.
[SetUpFixture]
public sealed class EditorProject
{
    SceneBinding binding;
    [OneTimeSetUp]
    public void Initialize()
    {
        // NUnit runs editor tests on a worker with its own thread-local state.
        Application.ProjectDirectory=Environment.CurrentDirectory;
        var scene=new SceneDocument();
        scene.CreateGameObject("Test");
        binding=new SceneBinding(scene);
        foreach(var path in Directory.EnumerateFiles(Path.Combine(Fixtures.Root,"ndmf/UnitTests~"),"*.po"))
            binding.assetFactories["Packages/nadena.dev.ndmf/UnitTests/"+Path.GetFileName(path)]=()=>
            {
                using var input=File.OpenRead(path);
                return new LocalizationAsset(input);
            };
        binding.Enter();
    }

    [OneTimeTearDown]
    public void Dispose()
    {
        binding.Exit();
        Application.ProjectDirectory=null;
    }
}
