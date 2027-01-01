using System;
using Descriptor=VRC.SDK3.Avatars.Components.VRCAvatarDescriptor;
using System.Linq;
using System.IO;
using static MofuRun.PlaybackFields;
using System.Numerics;
using Unilacrum;
using static Unilacrum.ComponentValue;

static class ReactiveTests
{
    const string Toggle="a162bb8ec7e24a5abcf457887f1df3fa";
    const string Change="2db441f589c3407bb6fb5f02ff8ab541";
    const string Cutter="762726b8618cac7419e39bdc2b572b3d";
    const string SetMaterial="0adf335711644e34b6c635e94ae61fa7";
    const string Swap="b259b73280ead4e4fbbdafc5e29175d1";
    const string From="aba0123456789abcaba0123456789abc";
    const string To="abc0123456789abcabc0123456789abc";
    const string MaskId="f00dcafeab17f00dcafeab17f00dcafe";
    static ComponentValue Ref(SceneNode node)=>Mapping(("targetObject",node.GameObjectReference));

    static (SceneNode rig,SceneNode body,SceneNode limb) Model()
    {
        var scene=new SceneDocument();
        var root=scene.CreateGameObject("Avatar");
        var limb=root.CreateChild("Limb");
        var obj=root.CreateChild("Body");
        scene.AddMaterial(From,Vector3.One);
        scene.AddMaterial(To,Vector3.UnitX);
        var v=new Vector3[]{new(-2,0,0),new(-1,0,0),new(-2,1,0),new(1,0,0),new(2,0,0),new(1,1,0)};
        scene.AddMesh("mesh",v,[0,1,2,3,4,5],v.Select(_=>Vector3.UnitZ),v.Select(_=>Vector4.One),v.Select(_=>Vector4.One),
            v.Select(p=>new Vector2(p.X<0?.25f:.75f,.5f)),[6],null);
        obj.MaterialId=From;
        obj.MeshId="mesh";
        obj.SetDeformation([new(limb.Id,Matrix4x4.Identity),new(root.Id,Matrix4x4.Identity)],
            Enumerable.Range(0,6).Select(i=>new SceneInfluence(i,i/3,1)),
            [new("Sleeve",100,v.Select(p=>p.X<0?Vector3.UnitY:Vector3.Zero))],root.Id);
        return (root,obj,limb);
    }

    static void Liltoon(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        const string shader="df12117ecd77c31469c224178886498e";
        const string material="30485464e29340be84797b89acee7172";
        const string emission="bb6b34af8d3146d0a4cae3081608ae38";
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var source=Path.Combine(dir.FullName,"test.shader");
            var asset=Path.Combine(dir.FullName,"test.mat");
            File.WriteAllText(source+".meta","guid: "+shader+"\n");
            File.WriteAllText(asset+".meta","guid: "+material+"\n");
            foreach(var (version,shadow,glow) in new[]{(45,0,1),(46,0,0),(45,1,0)})
            {
                File.WriteAllText(source,$$"""
                    Shader "lilToon" { Properties {
                      _DummyProperty ("A", Float) = 0
                      _DummyProperty ("B", Float) = 0
                      [MainTexture] _MainTex ("Base", 2D) = "white" {}
                      _ShadowColorTex ("Mask", 2D) = "white" {}
                      _EmissionMap ("Glow", 2D) = "black" {}
                      _UseShadow ("Shadow", Int) = 1
                      _UseEmission ("Glow", float) = {{glow}}
                      _MainTex_ScrollRotate ("Scroll", Vector) = (0,0,0,0)
                      _lilToonVersion ("Version", Int) = {{version}}
                    } }
                    """);
                File.WriteAllText(asset,$$"""
                    %YAML 1.1
                    %TAG !u! tag:unity3d.com,2011:
                    --- !u!21 &2100000
                    Material:
                      m_Shader: {fileID: 4800000, guid: {{shader}}, type: 3}
                      m_SavedProperties:
                        m_Floats:
                        - _UseShadow: {{shadow}}
                        m_TexEnvs:
                        - _ShadowColorTex: {m_Texture: {fileID: 2800000, guid: {{MaskId}}, type: 3} }
                        - _EmissionMap: {m_Texture: {fileID: 2800000, guid: {{emission}}, type: 3} }
                    """);
                var (avatar,body,_)=Model();
                avatar.Scene.AddTexture(MaskId,"mask",1,1,[210,40,90,255]);
                avatar.Scene.AddTexture(emission,"emission",1,1,[60,200,90,255]);
                avatar.Scene.AddExternalMaterial("lit",material,2100000);
                body.MaterialId="lit";
                var bound=run(avatar.Scene,true,["--assets",dir.FullName]);
                var result=run(bound,true,["--trace-and-optimize"]);
                var props=result.Roots.Single().Snapshots["ShaderProperties."+shader]["m_PropInfo"]["m_Props"].Children;
                check(props.Count==8 && result.Textures.ContainsKey(MaskId)==(version>45 || shadow==1) &&
                    result.Textures.ContainsKey(emission)==(version>45 || glow==1),
                    "AAO lilToon version, saved override and shader default "+(version,shadow,glow));
                run(result,true,[]);
            }
            // A missing secondary texture must not prevent NDMF from editing the
            // other properties. Retain its reference across another scene build.
            {
                var (avatar,body,_)=Model();
                avatar.Scene.AddTexture(MaskId,"mask",1,1,[210,40,90,255]);
                avatar.Scene.AddExternalMaterial("lit",material,2100000);
                body.MaterialId="lit";
                var pending=run(avatar.Scene,true,["--assets",dir.FullName]);
                pending=run(pending,true,[]);
                SnapshotField Slot(SceneDocument doc,string name)=>doc.Roots.Single().Snapshots["AvatarMaterial.lit"]
                    .Fields.Rows("textureSlots").Single(s=>s.Children.TextOf("property")==name);
                var missing=Slot(pending,"_EmissionMap").Children.Rows("externalTexture");
                check(Slot(pending,"_ShadowColorTex").Children.TextOf("texture")==MaskId &&
                    missing.TextOf("guid")==emission && missing.IntOf("fileID")==2800000 && missing.IntOf("type")==3,
                    "Unresolved texture and available slots round trip together");
                pending.AddTexture(emission,"emission",1,1,[60,200,90,255]);
                var recovered=Slot(run(pending,true,[]),"_EmissionMap").Children;
                check(recovered.TextOf("texture")==emission && recovered.Find("externalTexture")==null,
                    "Resolve a missing texture supplied on the next build");
            }
            const string variant="40485464e29340be84797b89acee7172";
            string child=Path.Combine(dir.FullName,"child.mat");
            File.WriteAllText(child+".meta","guid: "+variant+"\n");
            var (outfit,coat,_)=Model();
            outfit.Scene.AddTexture(MaskId,"mask",1,1,[210,40,90,255]);
            outfit.Scene.AddTexture(emission,"emission",1,1,[60,200,90,255]);
            outfit.Scene.AddExternalMaterial("variant",variant,2100000);
            coat.MaterialId="variant";
            string[] args=["--assets",dir.FullName,"--trace-and-optimize"];
            string sourceVariant=$$"""
                %YAML 1.1
                %TAG !u! tag:unity3d.com,2011:
                --- !u!21 &2100000
                Material:
                  m_Name: Leaf
                  m_Shader: {fileID: 0}
                  m_Parent: {fileID: -2100001}
                  m_ModifiedSerializedProperties: 0
                  m_SavedProperties:
                    m_Floats:
                    - _UseEmission: 1
                --- !u!21 &-2100001
                Material:
                  m_Name: Child
                  m_Parent: {fileID: 2100000, guid: {{material}}, type: 2}
                  m_SavedProperties:
                    m_Floats:
                    - _UseShadow: 0
                """;
            File.WriteAllText(child,sourceVariant);
            var inherited=run(outfit.Scene,true,args);
            check(inherited.Materials["variant"].External.Guid==variant &&
                inherited.Roots.Single().Snapshots["AvatarMaterial.variant"].Fields.TextOf("name")=="Leaf" &&
                !inherited.Textures.ContainsKey(MaskId) && inherited.Textures.ContainsKey(emission),
                "Material variant inherits grandparent textures and overrides two controls");
            run(inherited,true,[]);
            // The intermediate variant sets all four render settings. The leaf
            // explicitly resets two, and serializes defaults for the other two.
            string settings=sourceVariant.Replace("  m_Name: Child","""
                  m_Name: Child
                  m_ModifiedSerializedProperties: 30
                  m_LightmapFlags: 2
                  m_EnableInstancingVariants: 1
                  m_DoubleSidedGI: 1
                  m_CustomRenderQueue: 2601
                """).Replace("  m_ModifiedSerializedProperties: 0","""
                  m_ModifiedSerializedProperties: 20
                  m_LightmapFlags: 4
                  m_EnableInstancingVariants: 0
                  m_DoubleSidedGI: 0
                  m_CustomRenderQueue: -1
                """);
            foreach(bool optimize in new[]{false,true})
            foreach(bool reset in new[]{false,true})
            {
                File.WriteAllText(child,reset?settings:settings.Replace("Properties: 20","Properties: 0"));
                var built=run(outfit.Scene,true,optimize?args:["--assets",dir.FullName]);
                var result=run(built,true,[]);
                var fields=result.Roots.Single().Snapshots["AvatarMaterial.variant"].Fields;
                check(fields.IntOf("m_LightmapFlags")==2 && fields.FlagOf("m_DoubleSidedGI") &&
                    fields.FlagOf("m_EnableInstancingVariants")==!reset && fields.IntOf("queue")== (reset?-1:2601) &&
                    result.Materials["variant"].External.Guid==variant && result.Textures.ContainsKey(emission) &&
                    (!optimize || !result.Textures.ContainsKey(MaskId)),
                    $"Inherit and reset material variant render settings (optimize={optimize}, reset={reset})");
            }
            foreach(var unsupported in new[]{
                sourceVariant.Replace(material,"33333333333333333333333333333333"),
                sourceVariant.Replace("Properties: 0","Properties: 16"),
                settings.Replace("Properties: 20","Properties: 21"),
                sourceVariant.Replace("Properties: 0","Properties: 1")})
            {
                File.WriteAllText(child,unsupported);
                var unknown=run(outfit.Scene,true,args);
                check(!unknown.Roots.Single().Snapshots.ContainsKey("AvatarMaterial.variant") &&
                    unknown.Textures.ContainsKey(MaskId) && unknown.Materials["variant"].External.Guid==variant,
                    "Unsupported or missing variant parent retains external material");
            }
            File.WriteAllText(child,sourceVariant.Replace(material,variant));
            run(outfit.Scene,false,args);
        }
        finally {dir.Delete(true);}
    }

    static void MissingMaterialParent(Action<bool,string> check)
    {
        // Observed after deleting a Standard parent and reopening Unity 6000.0.67f1.
        // The parent's green color and .23 smoothness are no longer inherited.
        var project=Directory.CreateTempSubdirectory();
        try
        {
            var assets=project.CreateSubdirectory("Assets");
            var (rig,body,_)=Model();
            rig.Scene.AddTexture(MaskId,"TestTex",1,1,[255,255,255,255]);
            const string variant="11111111111111111111111111111111";
            var file=Path.Combine(assets.FullName,"Variants.mat");
            File.WriteAllText(file+".meta","guid: "+variant+"\n");
            File.WriteAllText(file,$$"""
                %YAML 1.1
                %TAG !u! tag:unity3d.com,2011:
                --- !u!21 &2100000
                Material:
                  m_Name: Inherit
                  m_Shader: {fileID: 46, guid: 0000000000000000f000000000000000, type: 0}
                  m_Parent: {fileID: 2100000, guid: 22222222222222222222222222222222, type: 2}
                  m_SavedProperties: {}
                --- !u!21 &2100001
                Material:
                  m_Name: Override
                  m_Shader: {fileID: 46, guid: 0000000000000000f000000000000000, type: 0}
                  m_Parent: {fileID: 2100000, guid: 22222222222222222222222222222222, type: 2}
                  m_ModifiedSerializedProperties: 16
                  m_SavedProperties:
                    m_Colors:
                    - _Color: {r: 1, g: 0, b: 0, a: 1}
                    m_TexEnvs:
                    - _MainTex:
                        m_Texture: {fileID: 2800000, guid: {{MaskId}}, type: 3}
                        m_Scale: {x: 1, y: 1}
                        m_Offset: {x: 0, y: 0}
                --- !u!21 &2100002
                Material:
                  m_Name: Grandchild
                  m_Parent: {fileID: 2100001}
                  m_SavedProperties:
                    m_Floats:
                    - _Glossiness: 0.71
                """);
            rig.Scene.AddExternalMaterial("inherit",variant,2100000);
            rig.Scene.AddExternalMaterial("red",variant,2100001);
            rig.Scene.AddExternalMaterial("grand",variant,2100002);
            body.MaterialId="grand";
            var materials=new MofuRun.SceneBinding(rig.Scene,project.FullName,project:true,tolerateMissing:true).Scene.Materials;
            check(materials["inherit"].BaseColor==Vector3.One && materials["inherit"].Smoothness==.5f &&
                materials["red"].BaseColor==Vector3.UnitX && materials["red"].Smoothness==.5f &&
                materials["red"].Textures.Single().Id==MaskId && materials["grand"].BaseColor==Vector3.UnitX &&
                materials["grand"].Textures.Single().Id==MaskId && materials["grand"].Smoothness==.71f,
                "Orphan variants retain their own properties, shader defaults and descendant overrides");
        }
        finally {project.Delete(true);}
    }

    internal static void Materials(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        Liltoon(run,check);
        MissingMaterialParent(check);
        foreach(bool share in new[]{true,false})
        {
            var (root,body,_)=Model();
            var scene=root.Scene;
            scene.AddTexture(To,"image",1,1,[32,42,20,255]);
            root.AddSnapshot(new("AvatarTexture."+To,"Texture2D",[B("m_IsReadable",true)]));
            scene.AddTexture("library","library",1,1,[3,7,10,255]);
            root.AddSnapshot(new("AvatarShader.0","Shader",[]));
            root.AddSnapshot(new("AvatarMaterial."+From,"Material",[
                S("name",From),Link("shader","Shader","AvatarShader.0"),
                Vec("textureSlots","TextureSlot",[Row("TextureSlot",S("property","_MainTex"),Link("texture","Texture2D",To))])]));
            if(share)
            {
                scene.AddMaterial("library-item",Vector3.One);
                root.AddSnapshot(new("AvatarMaterial.library-item","Material",[
                    Link("shader","Shader","AvatarShader.0"),
                    Vec("textureSlots","TextureSlot",[Row("TextureSlot",S("property","_MainTex"),Link("texture","Texture2D",To))])]));
            }
            root.AddMonoBehaviour(SetMaterial,("m_objects",Sequence(Mapping(("Object",Ref(body)),("Material",Reference(2100000,To))))));
            var built=run(scene,true,["--trace-and-optimize"]);
            var metadata=built.Roots.Single().Snapshots;
            check(!built.Materials.ContainsKey(From) && !metadata.ContainsKey("AvatarMaterial."+From) &&
                metadata.ContainsKey("AvatarTexture."+To)==share && metadata.ContainsKey("AvatarShader.0")==share && built.Textures.ContainsKey(To)==share &&
                built.Textures.ContainsKey("library") && built.Materials.ContainsKey("library-item")==share,
                "MA removes material metadata and T&O keeps shared resources "+share);
            run(built,true,[]);
        }

        const string standard="14fe6d8ede57a1a45955b9a0181223ae";
        const string other="3a2e36f3d1742de498d35f6211fad533";
        foreach(var guid in new[]{standard,other})
        {
            var (root,body,_)=Model();
            root.AddMonoBehaviour(SetMaterial,("m_objects",Sequence(Mapping(("Object",Ref(body)),("Material",Reference(2100000,guid))))));
            var scene=run(root.Scene,true,["--assets",Path.Combine(UpstreamTests.Source,"modular-avatar")]);
            var result=scene.Materials[scene.Roots.Single().Find("Body").MaterialId];
            check(guid==standard?result.Smoothness==.5f && result.BaseColor==Vector3.One:result.External?.Guid==guid,"External MA material "+guid);
            if(guid==standard)PlaybackTests.Bundle(scene);
        }
        {
            var (root,body,_)=Model();
            // Hair is file ID 2100000 in the model, remapped to an external Standard material.
            root.AddMonoBehaviour(SetMaterial,("m_objects",Sequence(Mapping(("Object",Ref(body)),
                ("Material",Reference(2100000,"1418fcab2d94f9d4982cd714b598900f",3))))));
            var scene=run(root.Scene,true,["--assets",Path.Combine(UpstreamTests.Source,"modular-avatar/UnitTests~")]);
            var result=scene.Materials[scene.Roots.Single().Find("Body").MaterialId];
            check(result.Smoothness==.5f && result.BaseColor==Vector3.One && result.External==null,"MA FBX material remap");
            PlaybackTests.Bundle(scene);
        }
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var source=Path.Combine(UpstreamTests.Source,"ndmf/UnitTests~/AnimationServices/_CommonAssets/shapell.fbx");
            var fbx=Path.Combine(dir.FullName,"mapped.fbx");
            File.Copy(source,fbx);
            File.WriteAllText(fbx+".meta",File.ReadAllText(source+".meta").Replace(
                "internalIDToNameTable: []","internalIDToNameTable:\n  - first: {21: -6123456789}\n    second: Hair"));
            const string model="a834fed7e9986dc4499cbde908741a82";
            {
                var (rig,part,_)=Model();
                rig.Scene.AddExternalMaterial("piece",model,-6123456789,3);
                part.MaterialId="piece";
                var missing=run(rig.Scene,true,["--assets",dir.FullName,"--trace-and-optimize"]);
                var hair=missing.Materials[missing.Nodes.Single(n=>n.MeshId!="").MaterialId];
                check(hair.External==null && hair.Textures.Single().FileName=="shapell_hair.png" && missing.Textures.Count==0,
                    "FBX subasset ID and unresolved image dependency");
            }
            {
                var image=Path.Combine(UpstreamTests.Source,"ndmf/UnitTests~/MipStreamingChecks/no-mips.png");
                var destination=Path.Combine(dir.CreateSubdirectory("tex").FullName,"shapell_hair.png");
                File.Copy(image,destination);
                File.Copy(image+".meta",destination+".meta");
                var (rig,part,_)=Model();
                rig.AddMonoBehaviour(SetMaterial,("m_objects",Sequence(Mapping(("Object",Ref(part)),
                    ("Material",Reference(-6123456789,model,3))))));
                var included=run(rig.Scene,true,["--assets",dir.FullName]);
                var hair=included.Materials[included.Roots.Single().Find("Body").MaterialId];
                var binding=hair.Textures.Single();
                check(binding.Embedded && binding.Id=="f789d0ecf6eaea748a953c68fe17042c" &&
                    included.Textures[binding.Id].Width==16,"FBX relative texture in supplied asset directory");
                PlaybackTests.Bundle(included);
                PlaybackTests.Bundle(run(included,true,["--trace-and-optimize"]));
            }
            string path=Path.Combine(dir.FullName,"test.mat");
            File.WriteAllText(path+".meta","guid: "+standard+"\n");
            File.WriteAllText(path,"""
                %YAML 1.1
                %TAG !u! tag:unity3d.com,2011:
                --- !u!21 &2100000
                Material:
                  m_Shader: {fileID: 46, guid: 0000000000000000f000000000000000, type: 0}
                  m_SavedProperties:
                    m_Colors:
                    - _Color: {r: 1, g: 0, b: 0, a: 0.75}
                    - _EmissionColor: {r: 0, g: 2, b: 0, a: 1}
                    m_Floats:
                    - _Glossiness: 0.125
                    m_TexEnvs:
                    - _MainTex:
                        m_Texture: {fileID: 2800000, guid: f00dcafeab17f00dcafeab17f00dcafe, type: 3}
                        m_Scale: {x: 4, y: 2}
                        m_Offset: {x: -1, y: 1}
                """);
            var (root,body,_)=Model();
            var scene=root.Scene;
            scene.AddTexture(MaskId,"image",1,1,[200,100,80,255]);
            scene.AddExternalMaterial("imported",standard,2100000);
            body.MaterialId="imported";
            var first=run(scene,true,["--assets",dir.FullName]);
            var second=run(first,true,[]);
            var result=second.Materials["imported"];
            check(result.Smoothness==.125f && result.Opacity==.75f && result.BaseColor==Vector3.UnitX &&
                result.EmissionColor==new Vector4(0,2,0,1) && result.Textures.Single().Id==MaskId &&
                result.Textures.Single().MaterialUVTransform==new Matrix3x2(4,0,0,2,-1,1),"Unilacrum external material UV and color");
            PlaybackTests.Bundle(second);

            {
                const string texture="717b841adff4cde4f94463acb139e54f";
                var image=Path.Combine(UpstreamTests.Source,"ndmf/UnitTests~/MipStreamingChecks/mip-streaming-on.png");
                var dest=Path.Combine(dir.FullName,"stream.png");
                File.Copy(image,dest);
                File.WriteAllText(dest+".meta",File.ReadAllText(image+".meta")
                    .Replace("mipBias: 0","mipBias: -0.5").Replace("streamingMipmapsPriority: 0","streamingMipmapsPriority: 5"));
                string original=File.ReadAllText(path);
                File.WriteAllText(path,original.Replace(MaskId,texture));
                var converted=run(scene,true,["--assets",dir.FullName]);
                var again=run(converted,true,[]);
                var settings=again.Roots.Single().Snapshots["AvatarTexture."+texture].Fields;
                check(again.Textures[texture].MipCount==5 && again.Textures[texture].MipBias==-.5f &&
                    !settings.FlagOf("m_IsReadable",true) && settings.FlagOf("m_StreamingMipmaps") &&
                    settings.IntOf("m_StreamingMipmapsPriority")==5,"Mipmap settings from NDMF image meta survive rebuild");
                PlaybackTests.Bundle(again);
                File.WriteAllText(path,original);
            }

            foreach(bool packed in new[]{false,true})
            {
                // 2x2 RGB composite, planar rows in top-to-bottom order.
                var image=Path.Combine(dir.FullName,"layered.psd");
                byte[] header=[56,66,80,83,0,1, 0,0,0,0,0,0, 0,3, 0,0,0,2, 0,0,0,2, 0,8, 0,3,
                    0,0,0,0, 0,0,0,0, 0,0,0,0, 0,(byte)(packed?1:0)];
                byte[] uncompressed=[200,0,10,40, 1,2,3,4, 5,6,7,8];
                byte[] rle=[0,3,0,3,0,3,0,3,0,3,0,3, 1,200,0,1,10,40, 1,1,2,1,3,4, 1,5,6,1,7,8];
                File.WriteAllBytes(image,[..header,..(packed?rle:uncompressed)]);
                File.WriteAllText(image+".meta","guid: "+MaskId+"\n");
                var (portrait,part,_)=Model();
                portrait.Scene.AddExternalMaterial("portrait",standard,2100000);
                part.MaterialId="portrait";
                var resultScene=run(portrait.Scene,true,["--assets",dir.FullName,"--trace-and-optimize"]);
                var texture=resultScene.Textures[resultScene.Materials["portrait"].Textures.Single().Id];
                check(texture.Width==2 && texture.Height==2 && texture.Rgba32[..4].SequenceEqual((byte[])[10,3,7,255]) &&
                    texture.Rgba32[8]==200,"PSD composite to RGBA, RLE="+packed);
                PlaybackTests.Bundle(resultScene);
            }

            // Unity 6000 TextureImporter keeps RGB unchanged at partial alpha,
            // uses channel four as alpha, and ignores the extra channel.
            byte[] rgbaPsd=[56,66,80,83,0,1, 0,0,0,0,0,0, 0,5, 0,0,0,2, 0,0,0,2, 0,8, 0,3,
                0,0,0,0, 0,0,0,0, 0,0,0,0, 0,0, 200,128,255,77,140,128,0,88,128,128,255,99,128,255,0,255,90,90,90,90];
            File.WriteAllBytes(Path.Combine(dir.FullName,"layered.psd"),rgbaPsd);
            var flat=new SceneDocument();
            flat.CreateGameObject("Avatar");
            var pixels=new MofuRun.SceneBinding(flat,dir.FullName).LoadTexture(MaskId).GetPixels32();
            check(pixels[2].r==200 && pixels[2].g==140 && pixels[2].b==128 && pixels[2].a==128 &&
                pixels[0].r==255 && pixels[0].a==0,"PSD alpha and row order match Unity TextureImporter");

            const string sdkShader="affc81f3d164d734d8f13053effb1c5c";
            File.WriteAllText(path,File.ReadAllText(path)
                .Replace("46, guid: 0000000000000000f000000000000000, type: 0","4800000, guid: "+sdkShader+", type: 3")
                .Replace("_Glossiness","_OldFloat").Replace("_EmissionColor","_OldColor")
                .Replace("    - _MainTex:","    - _StaleMap: {m_Texture: {fileID: 2800000, guid: "+To+", type: 3}}\n    - _MainTex:"));
            foreach(bool sourceShader in new[]{false,true})
            {
                if(sourceShader)
                {
                    string shaderPath=Path.Combine(dir.FullName,"lit.shader");
                    File.WriteAllText(shaderPath+".meta","guid: "+sdkShader+"\n");
                    File.WriteAllText(shaderPath,"""
                        Shader "Fixture" { Properties {
                          [MainTexture] _MainTex ("Base", 2D) = "white" {}
                          _Color ("Tint", Color) = (1,1,1,1)
                        } }
                        """);
                }
                var (avatar,part,_)=Model();
                avatar.Scene.AddTexture(MaskId,"kept",1,1,[255,128,32,255]);
                avatar.Scene.AddTexture(To,"unused",1,1,[128,128,32,255]);
                avatar.Scene.AddExternalMaterial("toon",standard,2100000);
                part.MaterialId="toon";
                var captured=run(avatar.Scene,true,["--assets",dir.FullName]);
                var optimized=run(captured,true,["--trace-and-optimize"]);
                var material=optimized.Roots.Single().Snapshots["AvatarMaterial.toon"].Fields;
                check(optimized.Materials["toon"].External.Guid==standard && material.TextOf("shader")=="ShaderProperties."+sdkShader &&
                    optimized.Textures.Count==1 && optimized.Textures.ContainsKey(MaskId) &&
                    material.Rows("textureSlots").Single(row=>row.Children.TextOf("property")=="_MainTex").Children.TextOf("texture")==MaskId &&
                    material.Rows("m_Floats").Count==(sourceShader?0:1) && material.Rows("m_Colors").Count==(sourceShader?1:2),
                    "AAO SDK material saved fields, shader declarations "+sourceShader);
                run(optimized,true,[]);
            }
        }
        finally {dir.Delete(true);}
    }

    internal static void Verify(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        const string installer="7ef83cb0c23d4d7c9d41021e544a1978";
        const string item="3b29d45007c5493d926d2cd45a489529";
        foreach(bool swap in new[]{true,false})
        foreach(bool trace in new[]{true,false})
        {
            var (root,body,_)=Model();
            var menu=root.CreateChild("Clothes");
            menu.AddMonoBehaviour(installer);
            menu.AddMonoBehaviour(item,("Control",Mapping(("type",Text("103")))),("MenuSource",Text("1")));
            var group=menu.CreateChild("Group");
            group.AddMonoBehaviour("97e46a47dd8a425eb4ce9411defe313d");
            var tool=root.CreateChild("Autumn");
            var destination=tool.AddMonoBehaviour(installer);
            group.CreateChild("Target").AddMonoBehaviour("1fad1419b52a42ae89b0df52eb861e47",("installer",Reference(destination.FileId)));
            tool.AddMonoBehaviour(item,("Control",Mapping(("type",Text("102")),("parameter",Mapping(("name",Text("Outfit")))),("value",Text("1")))));
            tool.AddMonoBehaviour(Change,("Shapes",Sequence(Mapping(("Object",Ref(body)),("ShapeName",Text("Sleeve")),
                ("ChangeType",Text("1")),("Value",Text("35"))))));
            if(swap) tool.AddMonoBehaviour(Swap,("m_root",Ref(root)),("m_swaps",Sequence(Mapping(("From",Reference(2100000,From)),("To",Reference(2100000,To))))));
            else tool.AddMonoBehaviour(SetMaterial,("m_objects",Sequence(Mapping(("Object",Ref(body)),("Material",Reference(2100000,To))))));
            if(trace)root.AddMonoBehaviour("8ad67726f6714ccbbb27913837ce7b15");
            var output=run(root.Scene,true);
            for(int i=0;i<2;i++)
            {
                if(i>0)output=run(output,true);
                var avatar=output.Roots.Single();
                var assets=avatar.Snapshots;
                var top=assets[assets["AvatarDescriptor"].Fields.TextOf("expressionsMenu")].Fields.Rows("controls").Single().Children;
                var sub=assets[top.TextOf("subMenu")].Fields.Rows("controls").Single().Children;
                check(top.TextOf("name")=="Clothes" && sub.TextOf("name")=="Autumn","MA menu group and install target");
                var clips=assets.Values.Where(s=>s.TypeName=="AnimationClip").ToArray();
                var shapes=clips.SelectMany(s=>s.Fields.Rows("curves")).Where(c=>c.Children.TextOf("path")=="Body" &&
                    c.Children.TextOf("property")=="blendShape.Sleeve" && c["target"].Children.IntOf("custom")==20).ToList();
                var materials=clips.SelectMany(s=>s.Fields.Rows("materialCurves")).Where(c=>c.Children.TextOf("path")=="Body" &&
                    c["target"].Children.IntOf("custom")==21).SelectMany(c=>c.Children.Rows("frames")).Select(f=>f.Children.TextOf("material"));
                check(shapes.Count>0 && avatar.Find("Body").Deformation.Frames.Any(f=>f.Name=="Sleeve"),"MA reactive shape animation");
                check(materials.Contains(To) && output.Materials.ContainsKey(To),"MA reactive material animation");
                PlaybackTests.Bundle(output);

                var scene=new MofuRun.SceneBinding(output);
                scene.Enter();
                try
                {
                    var animator=scene.Root.GetComponent<UnityEngine.Animator>();
                    animator.runtimeAnimatorController=scene.Root.GetComponent<Descriptor>().baseAnimationLayers
                        .Single(l=>l.type==Descriptor.AnimLayerType.FX).animatorController;
                    var renderer=scene.Root.transform.Find("Body").GetComponent<UnityEngine.SkinnedMeshRenderer>();
                    var original=renderer.sharedMaterial;
                    int sleeve=renderer.sharedMesh.GetBlendShapeIndex("Sleeve");
                    foreach(bool on in new[]{false,true,false})
                    {
                        animator.SetBool("Outfit",on);
                        for(int tick=0;tick<8;tick++)animator.Update(1f/60);
                        check((on?renderer.sharedMaterial?.Id==To:renderer.sharedMaterial==original) &&
                            MathF.Abs(renderer.GetBlendShapeWeight(sleeve)-(on?35:0))<.001f,
                            $"MA material and shape playback swap={swap} trace={trace} on={on} material={renderer.sharedMaterial?.Id} shape={renderer.GetBlendShapeWeight(sleeve)}");
                    }
                }
                finally {scene.Exit();}
            }
        }
        foreach(string filter in new[]{"axis","bone","shape","uv","mask","multi","delete"})
        {
            var (root,body,limb)=Model();
            var tool=root.CreateChild("Cutter");
            if(filter=="delete")
                tool.AddMonoBehaviour(Change,("m_shapes",Sequence(Mapping(("Object",Ref(body)),("ShapeName",Text("Sleeve")),("ChangeType",Text("0"))))));
            else tool.AddMonoBehaviour(Cutter,("m_object",Ref(body)));
            if(filter is "axis" or "multi") tool.AddMonoBehaviour("660848d04d7443b5b6fcfb627e6be5ea");
            if(filter is "bone") tool.AddMonoBehaviour("f8e2c9a1b3d44c6d9a7e5f2c1b8d3e4f",("m_bone",Ref(limb)));
            if(filter is "shape" or "multi") tool.AddMonoBehaviour("da7788c69fae9ff4abae088a0dc92c5b",("m_shapes",Sequence(Text("Sleeve"))));
            if(filter is "uv") tool.AddMonoBehaviour("8c38d6a064dbe9b91f24ee30e85c3c4f",("m_useUMax",Text("1")),("m_uMax",Text(".5")));
            if(filter is "mask")
            {
                root.Scene.AddTexture(MaskId,"mask",2,1,[0,0,0,255,255,255,255,255]);
                tool.AddMonoBehaviour("96a7b00b1dae4a02b61b29bf02241063",("m_maskTexture",Reference(2800000,MaskId)));
            }
            var result=run(root.Scene,true);
            var output=result.Roots.Single().Find("Body");
            var mesh=result.Meshes[output.MeshId];
            check(mesh.Triangles.Count==3 && mesh.Triangles.All(i=>mesh.Vertices[i].X>0) &&
                mesh.Colors.Count==mesh.Vertices.Count && mesh.GetUVs(0).Count==mesh.Vertices.Count,
                "MA mesh selector "+filter);
        }
        foreach(bool swap in new[]{true,false})
        {
            var (root,body,_)=Model();
            root.AddMonoBehaviour(Toggle,("m_objects",Sequence(Mapping(("Object",Ref(body)),("Active",Text("0"))))));
            root.AddMonoBehaviour(Change,("Shapes",Sequence(Mapping(("Object",Ref(body)),("ShapeName",Text("Sleeve")),
                ("ChangeType",Text("1")),("Value",Text("35"))))));
            if(swap)
                root.AddMonoBehaviour(Swap,("m_root",Ref(root)),("m_swaps",Sequence(Mapping(("From",Reference(2100000,From)),("To",Reference(2100000,To))))));
            else
                root.AddMonoBehaviour(SetMaterial,("m_objects",Sequence(Mapping(("Object",Ref(body)),("Material",Reference(2100000,To)),("MaterialIndex",Text("0"))))));
            var result=run(root.Scene,true).Roots.Single().Find("Body");
            check(!result.Active,"MA object toggle");
            check(result.Deformation.Frames.Single().Weight==35,"MA shape change");
            check(result.MaterialId==To,"MA material "+(swap?"swap":"setter"));
        }
    }
}
