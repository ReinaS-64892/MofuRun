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
using Unilacrum.Yaml;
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
        .ToLookup(Path.GetFileNameWithoutExtension);
    SceneBinding scene;
    public bool ForceLegacyConstraintSmoothing {get;set;}

    public void Setup()
    {
        ErrorReport.Clear();
        scene=new SceneBinding(Fixtures.Prefab(Path.Combine(Common,"MinimalAvatarVRC.prefab")));
        scene.Blits=net.rs64.TexTransTool.TTCEWgpuDeviceWithTTT4UnityHolder.BeginBlits();
        scene.Enter();
        foreach(var path in Directory.GetFiles(Common,"*.fbx"))
        {
            var key=Package+"_CommonAssets/"+Path.GetFileName(path);
            scene.RegisterAssetPath(Fixtures.Guid(path),key);
            scene.assetFactories[key]=()=>Model(path);
        }
        foreach(var path in Directory.GetFiles(Common,"*.prefab"))
            scene.assetFactories[Package+"_CommonAssets/"+Path.GetFileName(path)]=()=>Prefab(path);
    }

    public void Teardown()
    {
        try { scene.Exit(); }
        finally { scene.Blits.Dispose(); }
    }
    public GameObject CreateTestAvatar(string name)
    {
        var avatar=Object.Instantiate(scene.Root);
        avatar.name=name;
        return avatar;
    }

    // AssetDatabase returns the same template until re-import. TestBase
    // instantiates a new hierarchy from it for every CreatePrefab call.
    static readonly Dictionary<string,GameObject> prefabs=new();
    static GameObject Prefab(string file)
    {
        if(!prefabs.TryGetValue(file,out var template))
        {
            try {prefabs.Add(file,template=new SceneBinding(Fixtures.Prefab(file),Path.GetDirectoryName(Tests)).Root);}
            catch(InvalidDataException e) when(e.GetBaseException().Message is
                "Missing prefab dependency f81e8172c337a714894d6fdbd0900d8d")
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
        var sources=directories[relativeType.Name].ToArray();
        if(sources.Length>1)sources=sources.Where(cs=>File.ReadLines(cs)
            .Any(line=>line.Trim()=="namespace "+relativeType.Namespace)).ToArray();
        var file=sources.Select(cs=>Path.GetFullPath(Path.Combine(Path.GetDirectoryName(cs),path))).SingleOrDefault(File.Exists)
            ??Directory.EnumerateFiles(Tests,Path.GetFileName(path),new EnumerationOptions
                {RecurseSubdirectories=true,MatchCasing=MatchCasing.CaseInsensitive})
                .Single(f=>f.EndsWith("/"+path,StringComparison.OrdinalIgnoreCase));
        // NUnit evaluates ValueSource before the first per-test Setup.
        scene??=new SceneBinding(Fixtures.Prefab(Path.Combine(Common,"MinimalAvatarVRC.prefab")));
        if(scene.MainAsset(file) is T previous)return previous;
        Object asset=Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".prefab"=>Prefab(file),
            ".fbx"=>Model(file),
            _=>Playback(file)
        };
        if(typeof(T)==typeof(Mesh) && asset is GameObject model)
            asset=model.GetComponentsInChildren<MeshComponent>(true).Select(c=>c.sharedMesh).First(m=>m);
        scene.RegisterAssetPath(Fixtures.Guid(file),file,asset);
        return (T)asset;
    }

    Object Playback(string file)
    {
        var guid=Fixtures.Guid(file);
        var id=Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".anim"=>7400000,".controller"=>9100000,".overridecontroller"=>22100000,
            ".asset"=>11400000,".mask"=>31900000,_=>throw new NotSupportedException(file)
        };
        var doc=new SceneDocument();
        var obj=doc.CreateGameObject("Assets");
        obj.AddComponent(95,"Animator",("asset",ComponentValue.Reference(id,guid,2)));
        var library=new SceneBinding(doc,Tests);
        foreach(var key in obj.Snapshots.Keys)
        {
            string source=key[(key.IndexOf('.')+1)..];
            if(!source.Contains(':'))continue;
            string code=source.Split(':')[0];
            string path=library.AssetPath(code);
            if(path!=null && scene.MainAsset(path)==null)
                scene.RegisterAssetPath(code,path,library.SnapshotTarget(key,typeof(Object)));
        }
        if(id==22100000)
        {
            // Restore the editor wrapper from the same asset graph as its base.
            using var stream=File.OpenRead(file);
            var entry=UnityYamlFile.Read(stream).Documents.Single(d=>d.FileId==id);
            var fields=ComponentValue.FromDocument(YamlProtobuf.ToDocument(entry))["AnimatorOverrideController"];
            T Get<T>(ComponentValue pointer) where T:Object=>(T)scene.MainAsset(library.AssetPath(pointer["guid"].Scalar));
            var controller=new AnimatorOverrideController(Get<RuntimeAnimatorController>(fields["m_Controller"]));
            foreach(var row in fields["m_Clips"].Items)
                if(row["m_OverrideClip"]["fileID"].Scalar!="0")
                    controller[Get<AnimationClip>(row["m_OriginalClip"])]=Get<AnimationClip>(row["m_OverrideClip"]);
            return controller;
        }
        // Imported masks use an Assets/ path even when the fixture was opened by absolute path.
        return scene.MainAsset(library.AssetPath(guid) ?? file) ?? throw new InvalidDataException(file);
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
