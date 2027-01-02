using System;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static MofuRun.PlaybackFields;
using Format=UnityEngine.TextureFormat;
using Quality=net.rs64.TexTransTool.FormatQuality;
using static Unilacrum.ComponentValue;

internal static class TexTransTests
{
    const string Blender = "7b5e27557115fba48af3b6f21c474f1c";
    const string Gradation = "b399477d38fcd3e4db79d5052517d489";
    const string Configurator = "3d2ce1e40ea72ae47ae56639532e3602";
    const string Decal = "a1fe9512200d12a42ac84c26758a7a36";
    const string Canvas = "5b0549e95c4c1e14ea359df5590398ea";
    const string Solid = "05986e499f490804085c6aeb35c24ebc";
    const string Raster = "b6d8f8a13627ebc4b99f56a31d3c4482";
    const string ClipPostScreen = "bde76606660c13e549f0bb6a9edc4b24";
    const string ExternalTool = "e40101056a9ea1883acb9f57cf09eb2b";
    const string PhotoshopGradationMap = "2a88ff5eda7f47dcebeb5f5445a3a812";
    const string TileAtlasBreaker = "e476fa3ec824f1d3da8b7c9bf4b3e564";
    const string ModificationOnly = "c7c5a0279849358cbab51e912b809968";
    const string Atlas = "aae1d1b9de0f6d54f94e6d13f5b17274";
    const string Cloth = "a1c7e45e86cc43be91c0c7839c072797";
    const string MoveTo = "4e6bb6a99e499d2489ccf296662fa3cd";
    internal const string Target = "735ce60a5bd8447aa71fd0a377c7d91c";
    const string Source = "d57b86bec60547a7b7a32398ef1d351a";
    static ComponentValue Selector() => Mapping(("SelectTexture", Reference(2800000, Target, 3)));
    static ComponentValue Rid(string id)=>Mapping(("rid",Text(id)));
    static ComponentValue Setting(string id,string ns,string name,params (string,ComponentValue)[] fields)=>
        Mapping(("rid",Text(id)),("type",Mapping(("class",Text(name)),("ns",Text("net.rs64.TexTransTool."+ns)),
            ("asm",Text("net.rs64.tex-trans-tool.runtime")))),("data",Mapping(fields)));
    static ComponentValue References(params ComponentValue[] entries)=>
        Mapping(("version",Text("2")),("RefIds",Sequence(entries)));

    internal static SceneDocument Avatar(int width, int height, byte alpha=255)
    {
        var scene = new SceneDocument();
        byte[] pixels = new byte[width * height * 4];
        for (int i=0; i<pixels.Length; i+=4)
        {
            pixels[i]=128;
            pixels[i+3]=alpha;
        }
        scene.AddTexture(Target, "Base", width, height, pixels);
        scene.AddMaterial(Cloth, Vector3.One, [new(Target, "DiffuseColor", "", "", Matrix3x2.Identity, embedded:true)]);
        scene.AddMesh("triangle", [Vector3.Zero,Vector3.UnitX,Vector3.UnitY], [0,1,2], null,null,null,
            [Vector2.Zero,Vector2.UnitX,Vector2.UnitY], [3], null);
        var obj=scene.CreateGameObject("Avatar").CreateChild("Surface");
        obj.MeshId="triangle";
        obj.SetMaterials([Cloth]);
        return scene;
    }

    static SceneDocument Skinned()
    {
        var scene=Avatar(64,64);
        var root=scene.Roots.Single();
        var bone=root.CreateChild("Joint");
        root.Find("Surface").SetDeformation([new(bone.Id,Matrix4x4.Identity)],
            [new(0,0,1),new(1,0,1),new(2,0,1)],[],root.Id);
        return scene;
    }

    internal static SceneTexture Surface(SceneDocument scene)
    {
        var material=scene.Roots.Single().Find("Surface").MaterialIds.Single();
        return scene.Textures[scene.Materials[material].Textures.Single().Id];
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run, Action<bool,string> check)
    {
        var selectors=Avatar(64,64);
        var modifier=selectors.Roots.Single().CreateChild("Material");
        modifier.AddMonoBehaviour("108295c20eedc34458bf9cda9b8d4412",("TargetMaterial",Reference(2100000,Source,2)));
        modifier.Active=false;
        check(Surface(run(selectors,true,[])).Rgba32.SequenceEqual(Surface(selectors).Rgba32),
            "inactive material selector without a material asset");
        NdmfExecutionTests.VerifyPasses(check, nadena.dev.ndmf.platform.GenericPlatform.Instance, true);
        modifier.Active=true;
        run(selectors,false,[]);

        foreach (var (w,h) in new[] { (64,64), (7,3), (95,66) })
        {
            var scene=Avatar(w,h);
            var pixels=new byte[w*h*4];
            for (int i=0; i<pixels.Length; i+=4)
            {
                pixels[i+1]=(byte)(i/4);
                pixels[i+2]=90;
                pixels[i+3]=255;
            }
            scene.AddTexture(Source,"Overlay",w,h,pixels);
            if(w==64)
            {
                var raw=pixels.SelectMany(channel=>BitConverter.GetBytes(channel/255f)).ToArray();
                scene.Roots.Single().AddSnapshot(new("AvatarTexture."+Source,"Texture2D",[
                    SnapshotField.Scalar("m_TextureFormat","int",(int)Format.RGBAFloat),
                    SnapshotField.Scalar("rawTextureData","bytes",raw)]));
            }
            scene.Roots.Single().CreateChild("Blend").AddMonoBehaviour(Blender,("TargetTexture",Selector()),
                ("BlendTexture",Reference(2800000,Source,3)),("BlendTypeKey",Text("Normal")));
            var result=run(scene,true,[]);
            var image=Surface(result);
            check(image.Width==w && image.Height==h && image.Rgba32.SequenceEqual(pixels),"TTT TextureBlender "+w+"x"+h);
            check(!result.Nodes.SelectMany(n=>n.Components).Any(MofuRun.ScriptCatalog.IsBuildScript),"TTT purge");
            check(Surface(run(result,true,[])).Rgba32.SequenceEqual(pixels),"TTT rebuild");
        }
        foreach(var (mode,alpha,expected) in new (string,byte,byte[])[]
        {
            ("LinearLightShine",255,[0,255,0,255]), ("ColorOverride",255,[0,255,0,128]),
            ("AlphaSubtract",64,[128,0,0,64]), ("MaskAlphaOverride",64,[128,0,0,191])
        })
        {
            var scene=Avatar(8,8,128);
            byte[] pixels=new byte[8*8*4];
            for(int i=0;i<pixels.Length;i+=4){pixels[i+1]=255;pixels[i+3]=alpha;}
            scene.AddTexture(Source,"Overlay",8,8,pixels);
            scene.Roots.Single().CreateChild("Blend").AddMonoBehaviour(Blender,("TargetTexture",Selector()),
                ("BlendTexture",Reference(2800000,Source,3)),("BlendTypeKey",Text("RenaSAdditionalBlending/"+mode)));
            var image=Surface(run(scene,true,[]));
            check(image.Rgba32[..4].SequenceEqual(expected),"TTT additional blend "+mode);
        }
        var gradient=Mapping(("m_NumColorKeys",Text("2")),("m_NumAlphaKeys",Text("2")),
            ("key0",Mapping(("g",Text("1")),("a",Text("1")))),
            ("key1",Mapping(("b",Text("1")),("a",Text("1")))),
            ("ctime0",Text("0")),("ctime1",Text("65535")),("atime0",Text("0")),("atime1",Text("65535")));
        foreach (int mode in new[]{0,1,2})
        {
            var values=Mapping(("m_Mode",Text(mode.ToString())),("m_NumColorKeys",Text("2")),("m_NumAlphaKeys",Text("2")),
                ("key0",Mapping(("a",Text("0")))),("key1",Mapping(("r",Text("1")),("g",Text("1")),("b",Text("1")),("a",Text("1")))),
                ("ctime1",Text("65535")),("atime1",Text("32768")));
            var ramp=MofuRun.SceneBinding.ReadGradient(values);
            check(Math.Abs(ramp.Evaluate(.5f).r-new[]{.5f,1f,.389f}[mode])<.002f &&
                Math.Abs(ramp.Evaluate(.25f).a-(mode==1 ? 1 : .5f))<.001f,"TTT gradient keys mode "+mode);
        }
        foreach(bool skin in new[]{false,true})
        {
            var decal=skin ? Skinned() : Avatar(64,64);
            decal.Roots.Single().CreateChild("Tint").AddMonoBehaviour(Gradation,("Gradient",gradient),
                ("RendererSelector",Mapping(("UseMaterialFilteringForAutoSelect",Text("0")))));
            var tinted=Surface(run(decal,true,["--trace-and-optimize"]));
            foreach (int y in new[]{0,1,8,16,32,50,60,63})
            {
                var pixel=tinted.Rgba32.Slice((y*64+3)*4,4);
                check(pixel[0]==0 && Math.Abs(pixel[1]-(254-y*4))<=1 && Math.Abs(pixel[2]-(2+y*4))<=1 && pixel[3]==255,
                    $"TTT gradient decal y={y} skin={skin}");
            }
        }

        var paint=Skinned();
        var avatar=paint.Roots.Single();
        var stamp=avatar.CreateChild("Stamp");
        stamp.LocalPosition=new Vector3(.5f,.5f,-.5f);
        stamp.AddMonoBehaviour(Decal,("BackCulling",Text("0")),("Color",Mapping(("g",Text("1")))));
        var destination=avatar.CreateChild("Mount");
        destination.LocalPosition=new(1,2,3);
        destination.AddBoxCollider(Vector3.One);
        var marker=avatar.CreateChild("Marker");
        marker.AddBoxCollider(Vector3.One);
        marker.AddMonoBehaviour(MoveTo,("target",Mapping(("targetObject",destination.GameObjectReference))));
        var painted=run(paint,true,["--trace-and-optimize"]);
        check(Surface(painted).Rgba32.Slice((64*16+16)*4,4).SequenceEqual(new byte[]{0,255,0,255}) &&
            painted.Roots.Single().Find("Marker")?.LocalPosition==new Vector3(1,2,3),"TTT SimpleDecal with MA and AAO");

        var layers=Avatar(64,64);
        var canvas=layers.Roots.Single().CreateChild("Canvas");
        canvas.AddMonoBehaviour(Canvas,("TargetTexture",Selector()));
        canvas.CreateChild("Top").AddMonoBehaviour(Solid,("Opacity",Text("0.5")),("Color",Mapping(("g",Text("1")))));
        canvas.CreateChild("Bottom").AddMonoBehaviour(Solid,("Color",Mapping(("b",Text("1")))));
        var composite=Surface(run(layers,true,[]));
        check(composite.Rgba32[0]==0 && Math.Abs(composite.Rgba32[1]-128)<=1 &&
            Math.Abs(composite.Rgba32[2]-128)<=1 && composite.Rgba32[3]==255,"TTT canvas layer order and opacity");

        var screen=Avatar(64,64);
        var post=screen.Roots.Single().CreateChild("Canvas");
        post.AddMonoBehaviour(Canvas,("TargetTexture",Selector()));
        post.CreateChild("MissingProvider").AddMonoBehaviour(ExternalTool);
        post.CreateChild("Screen").AddMonoBehaviour(ClipPostScreen);
        post.CreateChild("Bottom").AddMonoBehaviour(Solid,("Opacity",Text("0.5")),("Color",Mapping(("b",Text("1")))));
        var postBuild=run(screen,true,["--trace-and-optimize"]);
        var rgba=Surface(run(postBuild,true,[])).Rgba32;
        check(Math.Abs(rgba[0]-128)<=1 && Math.Abs(rgba[1]-128)<=1 && rgba[2]==255 && Math.Abs(rgba[3]-128)<=1,
            $"TTT ClipPostScreen and empty layer without a provider: {rgba[0]}, {rgba[1]}, {rgba[2]}, {rgba[3]}");
        check(!postBuild.Nodes.SelectMany(n=>n.Components).Any(c=>c.ScriptReference?["guid"].Scalar==ExternalTool),
            "TTT consumed the external layer tag");

        var graded=Avatar(64,64);
        var map=graded.Roots.Single().CreateChild("Canvas");
        map.AddMonoBehaviour(Canvas,("TargetTexture",Selector()));
        map.CreateChild("Map").AddMonoBehaviour(PhotoshopGradationMap,
            ("ColorKeys",Sequence(Mapping(("Color",Mapping(("r",Text("1")),("g",Text("1"))))))),
            ("TransparencyKeys",Sequence(Mapping(("Transparency",Text("1"))))));
        map.CreateChild("Bottom").AddMonoBehaviour(Solid,("Color",Mapping(("b",Text("1")))));
        var color=Surface(run(graded,true,[])).Rgba32;
        check(color[..4].SequenceEqual(new byte[]{255,255,0,255}),"TTT Photoshop gradient remaps a solid blue layer to yellow");
        VerifyTileAtlasBreaker(run,check);
        VerifyAdditionalMaterials(run,check);

        var masked=Avatar(64,64);
        var mask=new byte[64*64*4];
        for(int i=0;i<64*64;i++)if(i%64>=32)mask.AsSpan(i*4,4).Fill(255);
        masked.AddTexture(Source,"Mask",64,64,mask);
        var stack=masked.Roots.Single().CreateChild("Canvas");
        stack.AddMonoBehaviour(Canvas,("TargetTexture",Selector()));
        stack.CreateChild("Top").AddMonoBehaviour(Solid,("Color",Mapping(("g",Text("1")))),("LayerMask",Rid("1")),
            ("references",References(Setting("1","MultiLayerImage","LayerMask",("MaskTexture",Reference(2800000,Source,3))))));
        stack.CreateChild("Bottom").AddMonoBehaviour(Solid,("Color",Mapping(("b",Text("1")))),("LayerMask",Rid("-2")));
        var split=Surface(run(masked,true,[]));
        check(split.Rgba32.Slice(8*4,4).SequenceEqual(new byte[]{0,0,255,255}) &&
            split.Rgba32.Slice(56*4,4).SequenceEqual(new byte[]{0,255,0,255}),"TTT serialized alpha mask");

        foreach(bool disabled in new[]{false,true})
        {
            const string paintId="ac1d00ffac1d00ffac1d00ffac1d00ff";
            var inline=Avatar(64,64);
            inline.AddTexture(Source,"Mask",64,64,mask);
            var greenPixels=new byte[64*64*4];
            for(int i=0;i<greenPixels.Length;i+=4)greenPixels[i+1]=greenPixels[i+3]=255;
            inline.AddTexture(paintId,"Paint",64,64,greenPixels);
            var rasterStack=inline.Roots.Single().CreateChild("Canvas");
            rasterStack.AddMonoBehaviour(Canvas,("TargetTexture",Selector()));
            rasterStack.CreateChild("Top").AddMonoBehaviour(Raster,("RasterTexture",Reference(2800000,paintId,3)),
                ("LayerMask",Mapping(("LayerMaskDisabled",Text(disabled?"1":"0")),("MaskTexture",Reference(2800000,Source,3)))));
            rasterStack.CreateChild("Bottom").AddMonoBehaviour(Solid,("Color",Mapping(("b",Text("1")))),("LayerMask",Rid("-2")));
            var result=Surface(run(inline,true,[]));
            check(result.Rgba32.SequenceEqual(disabled?greenPixels:split.Rgba32),"TTT inline raster mask, disabled="+disabled);
        }

        var invalid=Avatar(64,64);
        invalid.Roots.Single().CreateChild("Layer").AddMonoBehaviour(Solid,("LayerMask",Rid("1")),
            ("references",References(Setting("1","TextureAtlas.FineTuning","Resize"))));
        run(invalid,false,[]);

        var atlas=Skinned();
        const string lining="5be4c66d81e14af1a3c8b320ee6f00a6";
        var green=new byte[64*64*4];
        for(int i=0;i<green.Length;i+=4)green[i+1]=green[i+3]=255;
        atlas.AddTexture(Source,"Green",64,64,green);
        atlas.AddMaterial(lining,Vector3.One,[new(Source,"DiffuseColor","","",Matrix3x2.Identity,embedded:true)]);
        var second=atlas.Roots.Single().CreateChild("Second");
        second.MeshId="triangle";
        second.MaterialId=lining;
        var materialRef=Reference(2100000,Cloth,2);
        atlas.Roots.Single().CreateChild("Atlas").AddMonoBehaviour(Atlas,
            ("AtlasTargetMaterials",Sequence(materialRef,Reference(2100000,lining,2))),
            ("IslandSizePriorityTuner",Sequence(Rid("1"))),
            ("AtlasSetting",Mapping(("AtlasTextureSize",Text("128")),("AtlasIslandRelocator",Rid("-2")),
                ("IslandFineTuners",Sequence(Rid("4"))),
                ("TextureFineTuning",Sequence(Rid("2"),Rid("3"))))),
            ("references",References(
                Setting("4","TextureAtlas.IslandFineTuner","SizePriority",("PriorityValue",Text("0.5")),("IslandSelector",Reference(0))),
                Setting("1","TextureAtlas.IslandSizePriorityTuner","SetFromMaterial",("Materials",Sequence(materialRef))),
                Setting("2","TextureAtlas.FineTuning","Resize",("Size",Text("32")),("Select",Text("0"))),
                Setting("3","TextureAtlas.FineTuning","MipMap",("UseMipMap",Text("0"))))));
        var resultAtlas=run(atlas,true,[]);
        var sheet=Surface(resultAtlas);
        check(sheet.Width==32 && sheet.MipCount==1,"TTT atlas and serialized texture tuning");
        foreach(string name in new[]{"Surface","Second"})
        {
            var node=resultAtlas.Roots.Single().Find(name);
            check(resultAtlas.Materials[node.MaterialIds.Single()].Textures.Single().Id==sheet.Id &&
                (name=="Second" || node.Deformation.Bones.Count==1),"TTT shared atlas and skinned mesh");
            var mesh=resultAtlas.Meshes[node.MeshId];
            var uv=mesh.GetUVs(0);
            var center=mesh.Triangles.Aggregate(Vector2.Zero,(total,i)=>total+uv[i])/3;
            var pixel=sheet.Rgba32.Slice(((int)(center.Y*sheet.Height)*sheet.Width+(int)(center.X*sheet.Width))*4,4);
            check(pixel.SequenceEqual(name=="Surface"?new byte[]{128,0,0,255}:new byte[]{0,255,0,255}),
                $"TTT atlas UV on {name}, center {center}, sample {Convert.ToHexString(pixel)}");
        }

        void CheckCompression(string target,Quality quality,Format expected,byte alpha=255,Format? requested=null)
        {
            var scene=Avatar(64,64,alpha);
            scene.Roots.Single().CreateChild("Compress").AddMonoBehaviour(Configurator,("TargetTexture",Selector()),
                ("OverrideCompression",Text("1")),("CompressionSetting",Mapping(
                    ("FormatQualityValue",Text(((int)quality).ToString())),
                    ("UseOverride",Text(requested.HasValue?"1":"0")),
                    ("OverrideTextureFormat",Text(((int)(requested??Format.BC7)).ToString())))));
            var output=run(scene,true,["--build-target",target]);
            var settings=output.Roots.Single().Snapshots["AvatarTexture."+Surface(output).Id];
            check(settings.Fields.IntOf("m_TextureFormat")==(int)expected,$"TTT {target} quality {quality} expected {expected}");
        }
        CheckCompression("pc",Quality.Normal,Format.DXT1);
        CheckCompression("android",Quality.Low,Format.ASTC_8x8);
        CheckCompression("ios",Quality.Normal,Format.ASTC_6x6);
        CheckCompression("android",Quality.High,Format.ASTC_4x4);
        CheckCompression("android",Quality.Normal,Format.ASTC_10x10,requested:Format.ASTC_10x10);
        CheckCompression("pc",Quality.Normal,Format.DXT5,alpha:128);
        CheckCompression("pc",Quality.High,Format.BC7);

        var input=Avatar(128,128);
        input.Roots.Single().CreateChild("Resize").AddMonoBehaviour(Configurator,("TargetTexture",Selector()),
            ("OverrideTextureSetting",Text("1")),("TextureSize",Text("64")),("MipMap",Text("1")));
        var resized=Surface(run(input,true,[]));
        check(resized.Width==64 && resized.Height==64 && resized.MipCount==7 && resized.Rgba32[0]==128,"TTT resize");
    }

    static void VerifyAdditionalMaterials(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        const string replacement="62ef3e9daa834bb0bb55877522835103";
        const string setter="0adf335711644e34b6c635e94ae61fa7", swapper="b259b73280ead4e4fbbdafc5e29175d1";
        foreach(bool swap in new[]{false,true})
        {
            var scene=Avatar(64,64);
            var root=scene.Roots.Single();
            // The replacement material is only referenced by a Modular Avatar component.
            scene.AddTexture(Source,"Alternate",64,64,new byte[64*64*4]);
            scene.AddMaterial(replacement,Vector3.One,[new(Source,"DiffuseColor","","",Matrix3x2.Identity,embedded:true)]);
            var material=Reference(2100000,replacement,2);
            if(swap)
                root.AddMonoBehaviour(swapper,("m_root",Mapping(("targetObject",root.GameObjectReference))),
                    ("m_swaps",Sequence(Mapping(("From",Reference(2100000,Cloth,2)),("To",material)))));
            else
                root.AddMonoBehaviour(setter,("m_objects",Sequence(Mapping(("Material",material),
                    ("Object",Mapping(("targetObject",root.Find("Surface").GameObjectReference)))))));
            root.CreateChild("Tint").AddMonoBehaviour(Blender,
                ("TargetTexture",Mapping(("SelectTexture",Reference(2800000,Source,3)))),
                ("Color",Mapping(("g",Text("1")),("a",Text("1")))),("BlendTypeKey",Text("Normal")));
            var output=run(scene,true,["--trace-and-optimize"]);
            var rgba=Surface(run(output,true,[])).Rgba32;
            check(rgba[..4].SequenceEqual(new byte[]{0,255,0,255}),$"TTT with MA additional material (swap={swap})");
        }
    }

    static void VerifyTileAtlasBreaker(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check)
    {
        var scene=Avatar(64,64);
        var root=scene.Roots.Single();
        var helper=root.CreateChild("Temporary");
        helper.AddBoxCollider(Vector3.One);
        helper.AddMonoBehaviour(ModificationOnly);
        // Use a different order for triangles and tiles to check the submesh remap.
        int[] order=[2,0,3,1];
        Vector2[] local=[new(.125f,.125f),new(.875f,.125f),new(.125f,.875f)];
        var uv=order.SelectMany(i=>local.Select(p=>(p+new Vector2(i%2,i/2))*.5f)).ToArray();
        scene.AddMesh("tiles",uv.Select(p=>new Vector3(p,0)),Enumerable.Range(0,12),null,null,null,uv,[12],null);
        root.Find("Surface").MeshId="tiles";
        var ids=Enumerable.Range(1,4).Select(i=>i.ToString("x32")).ToArray();
        foreach(var id in ids)scene.AddMaterial(id,Vector3.One);
        root.CreateChild("Split").AddMonoBehaviour(TileAtlasBreaker,("TargetMaterial",Reference(2100000,Cloth,2)),
            ("OriginalMaterials",Sequence(ids.Select(id=>Reference(2100000,id,2)).ToArray())));
        var built=run(scene,true,[]);
        var surface=built.Roots.Single().Find("Surface");
        var mesh=built.Meshes[surface.MeshId];
        check(built.Roots.Single().Find("Temporary")==null,"TTT ModificationOnlyTag removes the helper GameObject");
        check(surface.MaterialIds.SequenceEqual(ids) && mesh.SubMeshIndexCounts.SequenceEqual(new[]{3,3,3,3}),
            "TTT TileAtlasBreaker assigned a material and submesh to each tile");
        for(int i=0;i<4;i++)
        {
            var indices=mesh.Triangles.Skip(i*3).Take(3);
            check(indices.All(v=>order[v/3]==i) && indices.Select(v=>mesh.UV0[v]).SequenceEqual(local),
                $"TTT TileAtlasBreaker restored tile {i} triangle and UVs");
        }
    }
}
