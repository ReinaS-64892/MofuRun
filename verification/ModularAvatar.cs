using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MofuRun;
using nadena.dev.modular_avatar.test.SharedInterfaces;
using nadena.dev.modular_avatar.core.editor.rc;
using nadena.dev.ndmf;
using nadena.dev.ndmf.platform;
using UnityEngine;
using Unilacrum;
using VRC.SDK3.Avatars.Components;
using Object=UnityEngine.Object;

// Keep the MA tests and their own TestBase intact. The shared fixture
// interface supplies a headless editor project and loads real OSS assets.
internal sealed class ModularAvatarSupport:ITestSupport
{
    const string Package="Packages/nadena.dev.modular-avatar/UnitTests/";
    static readonly string Tests=Path.Combine(Fixtures.Root,"modular-avatar/UnitTests~");
    static readonly string Common=Path.Combine(Tests,"_CommonAssets");
    static readonly ILookup<string,string> directories=Directory.EnumerateFiles(Tests,"*.cs",SearchOption.AllDirectories)
        .ToLookup(Path.GetFileNameWithoutExtension,Path.GetDirectoryName);
    SceneBinding scene;
    public bool ForceLegacyConstraintSmoothing {get;set;}

    public void Setup()
    {
        ErrorReport.Clear();
        scene=new SceneBinding(Fixtures.Prefab(Path.Combine(Common,"MinimalAvatarVRC.prefab")));
        scene.Enter();
        UnitTests.TestBase.RegisterSample(scene);
        foreach(var path in Directory.GetFiles(Common,"*.fbx"))
        {
            var key=Package+"_CommonAssets/"+Path.GetFileName(path);
            scene.RegisterAssetPath(Fixtures.Guid(path),key);
            scene.assetFactories[key]=()=>Model(path);
        }
        foreach(var path in Directory.GetFiles(Common,"*.prefab"))
            scene.assetFactories[Package+"_CommonAssets/"+Path.GetFileName(path)]=()=>Prefab(path);
    }

    public void Teardown()=>scene.Exit();
    public GameObject CreateTestAvatar(string name)=>Object.Instantiate(scene.Root);

    // AssetDatabase returns the same template until re-import. TestBase
    // instantiates a new hierarchy from it for every CreatePrefab call.
    static readonly Dictionary<string,GameObject> prefabs=new();
    static GameObject Prefab(string file)
    {
        if(!prefabs.TryGetValue(file,out var template))
        {
            try {prefabs.Add(file,template=new SceneBinding(Fixtures.Prefab(file),Tests).Root);}
            catch(InvalidDataException e) when(e.GetBaseException().Message=="Missing prefab dependency f81e8172c337a714894d6fdbd0900d8d")
            {
                NUnit.Framework.Assert.Ignore(e.Message);
            }
        }
        return template;
    }
    static GameObject Model(string file)
    {
        if(!prefabs.TryGetValue(file,out var template))
            prefabs.Add(file,template=new SceneBinding(new Unilacrum.Prefabs.UfbxBackend().Import(file)).Root);
        return template;
    }
    public T LoadAsset<T>(Type relativeType,string path) where T:Object
    {
        var file=directories[relativeType.Name].Select(d=>Path.GetFullPath(Path.Combine(d,path))).SingleOrDefault(File.Exists)
            ??Directory.EnumerateFiles(Tests,Path.GetFileName(path),SearchOption.AllDirectories)
                .Single(f=>f.EndsWith("/"+path,StringComparison.Ordinal));
        if(scene.MainAsset(file) is T previous)return previous;
        Object asset=Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".prefab"=>Prefab(file),
            ".fbx"=>Model(file),
            _=>throw new NotSupportedException("Unrecognized MA test asset "+file)
        };
        scene.RegisterAssetPath(Fixtures.Guid(file),file,asset);
        return (T)asset;
    }

    public void ProcessAvatar(GameObject avatar)=>
        VRChatBlendTreeBackend.WithLegacyConstraintSmoothing(ForceLegacyConstraintSmoothing,
            ()=>AvatarProcessor.ProcessAvatar(avatar,PlatformRegistry.PlatformProviders[WellKnownPlatforms.VRChatAvatar30]));

    public void ActivateFX(GameObject avatar)
    {
        var layers=avatar.GetComponent<VRCAvatarDescriptor>().baseAnimationLayers;
        avatar.GetComponent<Animator>().runtimeAnimatorController=layers.First(l=>l.type==VRCAvatarDescriptor.AnimLayerType.FX).animatorController;
    }
}
