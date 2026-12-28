using System;
using System.Linq;
using System.Numerics;
using Unilacrum;
using static Unilacrum.ComponentValue;

internal static class TexTransTests
{
    const string Blender = "7b5e27557115fba48af3b6f21c474f1c";
    const string Gradation = "b399477d38fcd3e4db79d5052517d489";
    const string Configurator = "3d2ce1e40ea72ae47ae56639532e3602";
    const string Decal = "a1fe9512200d12a42ac84c26758a7a36";
    const string Canvas = "5b0549e95c4c1e14ea359df5590398ea";
    const string Solid = "05986e499f490804085c6aeb35c24ebc";
    const string ClipPostScreen = "bde76606660c13e549f0bb6a9edc4b24";
    const string ExternalTool = "e40101056a9ea1883acb9f57cf09eb2b";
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

    internal static SceneDocument Avatar(int width, int height)
    {
        var scene = new SceneDocument();
        byte[] pixels = new byte[width * height * 4];
        for (int i=0; i<pixels.Length; i+=4)
        {
            pixels[i]=128;
            pixels[i+3]=255;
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
            scene.Roots.Single().CreateChild("Blend").AddMonoBehaviour(Blender,("TargetTexture",Selector()),
                ("BlendTexture",Reference(2800000,Source,3)),("BlendTypeKey",Text("Normal")));
            var result=run(scene,true,[]);
            var image=Surface(result);
            check(image.Width==w && image.Height==h && image.Rgba32.SequenceEqual(pixels),"TTT TextureBlender "+w+"x"+h);
            check(!result.Nodes.SelectMany(n=>n.Components).Any(MofuRun.ScriptCatalog.IsBuildScript),"TTT purge");
            check(Surface(run(result,true,[])).Rgba32.SequenceEqual(pixels),"TTT rebuild");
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
        post.CreateChild("UnityOnly").AddMonoBehaviour(ExternalTool);
        post.CreateChild("Screen").AddMonoBehaviour(ClipPostScreen);
        post.CreateChild("Bottom").AddMonoBehaviour(Solid,("Opacity",Text("0.5")),("Color",Mapping(("b",Text("1")))));
        var postBuild=run(screen,true,["--trace-and-optimize"]);
        var rgba=Surface(run(postBuild,true,[])).Rgba32;
        check(Math.Abs(rgba[0]-128)<=1 && Math.Abs(rgba[1]-128)<=1 && rgba[2]==255 && Math.Abs(rgba[3]-128)<=1,
            $"TTT ClipPostScreen and empty Unity-only layer on Wgpu: {rgba[0]}, {rgba[1]}, {rgba[2]}, {rgba[3]}");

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
                ("TextureFineTuning",Sequence(Rid("2"),Rid("3"))))),
            ("references",References(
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

        var input=Avatar(128,128);
        input.Roots.Single().CreateChild("Resize").AddMonoBehaviour(Configurator,("TargetTexture",Selector()),
            ("OverrideTextureSetting",Text("1")),("TextureSize",Text("64")),("MipMap",Text("1")));
        var resized=Surface(run(input,true,[]));
        check(resized.Width==64 && resized.Height==64 && resized.MipCount==7 && resized.Rgba32[0]==128,"TTT resize");
    }
}
