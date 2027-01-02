using System;
using System.Linq;
using System.Numerics;
using Unilacrum;
using Anatawa12.AvatarOptimizer.API;
using static Unilacrum.ComponentValue;
using static MofuRun.PlaybackFields;
using F=Unilacrum.SnapshotField;
using Format=UnityEngine.TextureFormat;

static class MeshTests
{
    const string Trace="8ad67726f6714ccbbb27913837ce7b15";
    const string Freeze="0556b75ec8ef4868ab20ce8404c1edae";
    const string Merge="d95379eb5690423ebd102a3902be341b";
    const string Mask="92c51c31bb4e473d896f4f0e824d35b2";
    const string MaskId="f00dcafeab17f00dcafeab17f00dcafe";
    const string Rename="71ba6c5e4332471bb8048f7890eaab73";
    const string ByShape="61169fc9b8aa6df4291a9fe95d961ec2";
    const string ByTile="9c28afa2e4d445a5b6c8beffa8daa0e2";
    const string Box="a9fd0617dd174314b0a375fb2188510c";

    static SceneNode Model(bool split=false)
    {
        var scene=new SceneDocument();
        scene.AddMaterial("base",Vector3.One);
        scene.AddMesh("two",
            [new(0,0,0),new(1,0,0),new(0,1,0),new(2,0,0),new(3,0,0),new(2,1,0)],
            [0,1,2,3,4,5],null,null,null,
            [new(.1f,.1f),new(.2f,.2f),new(.1f,.2f),new(1.7f,.2f),new(1.7f,.1f),new(1.8f,.2f)],
            split ? [3,3]:[6],null);
        return scene.CreateGameObject("Avatar");
    }
    static SceneNode Skin(SceneNode root,string name,params SceneBlendFrame[] frames)
    {
        var skin=root.CreateChild(name);
        skin.MeshId="two";
        skin.SetMaterials(Enumerable.Repeat("base",root.Scene.Meshes["two"].SubMeshIndexCounts.Count));
        skin.SetDeformation([new(root.Id,Matrix4x4.Identity)], Enumerable.Range(0,6).Select(i=>new SceneInfluence(i,0,1)),frames,root.Id);
        return skin;
    }
    static SceneBlendFrame Frame(string name,float delta,float weight=0,float frame=100) =>
        new(name,frame,Enumerable.Range(0,6).Select(i=>i<3 ? Vector3.UnitZ*delta : Vector3.Zero),weight:weight);
    static ComponentValue Set(params ComponentValue[] items) => Mapping(("mainSet",Sequence(items)));
    static void CheckRemoval(SceneDocument scene,string op,Action<bool,string> check)
    {
        var binding=new MofuRun.SceneBinding(scene);
        try
        {
            binding.Enter();
            var renderer=binding.Root.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();
            bool needsUV=op==Mask || op==ByTile;
            check(UVUsageCompabilityAPI.IsTexCoordUsed(renderer,0)==needsUV && !UVUsageCompabilityAPI.IsTexCoordUsed(renderer,7),
                "AAO reports UV channels "+op);
            if(needsUV)
            {
                var mesh=renderer.sharedMesh;
                mesh.uv8=mesh.uv;
                mesh.uv=[];
                UVUsageCompabilityAPI.RegisterTexCoordEvacuation(renderer,0,7);
                check(!UVUsageCompabilityAPI.IsTexCoordUsed(renderer,0) && UVUsageCompabilityAPI.IsTexCoordUsed(renderer,7),
                    "AAO tracks UV evacuation "+op);
            }
            using var info=MeshRemovalProvider.GetForRenderer(renderer);
            if(op==ByTile)check(info==null,"Upstream mesh removal provider excludes UV tile filtering");
            else check(info!=null && info.WillRemovePrimitive(UnityEngine.MeshTopology.Triangles,0,[0,1,2]) &&
                !info.WillRemovePrimitive(UnityEngine.MeshTopology.Triangles,0,[3,4,5]),"AAO primitive removal provider "+op);
        }
        finally {binding.Exit();}
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> runOptions,Action<bool,string> check)
    {
        SceneDocument run(SceneDocument scene,bool success)=>runOptions(scene,success,[]);
        {
            var mesh=new UnityEngine.Mesh{vertices=[UnityEngine.Vector3.zero,UnityEngine.Vector3.one]};
            mesh.SetUVs(6,new UnityEngine.Vector4[]{new(1,2,3,4),new(5,6,7,8)});
            mesh.Counts=[5,1];
            mesh.Weights=Enumerable.Range(0,6).Select(i=>new UnityEngine.BoneWeight1{boneIndex=i,weight=i==5?1:.2f}).ToArray();
            var copy=new UnityEngine.Mesh();
            nadena.dev.modular_avatar.core.editor.MeshVertexCopyUtil.TransferVertexData(copy,mesh,[1,0,1]);
            var uv=new System.Collections.Generic.List<UnityEngine.Vector4>();
            copy.GetUVs(6,uv);
            check(copy.Counts.SequenceEqual(new byte[]{1,5,1}) &&
                copy.Weights.Select(w=>w.boneIndex).SequenceEqual(new[]{5,0,1,2,3,4,5}) &&
                copy.Weights.Sum(w=>w.weight) is >2.999f and <3.001f &&
                uv.Select(v=>v.w).SequenceEqual(new float[]{8,4,8}),"MA duplicates vertices with all UV and skin components");
        }
        DuplicateChannels(run,check);
        {
            var root=Model();
            var skin=Skin(root,"Unused");
            skin.Active=false;
            skin.AddComponent(137,"SkinnedMeshRenderer");
            var editable=run(root.Scene,true);
            check(editable.Roots.Single().Find("Unused").Snapshots.ContainsKey("Renderer.settings"),
                "renderer settings are present before optimization");
            editable.Roots.Single().AddMonoBehaviour(Trace);
            var built=run(editable,true);
            check(built.Roots.Single().Find("Unused")==null,"stored settings do not pin a disabled, unreferenced skin");
        }
        foreach(bool auto in new[]{true,false})
        {
            var root=Model();
            var face=Skin(root,"Face",Frame("A",1,75,50),Frame("A",3,75),Frame("Blink",1));
            root.Scene.AddAnimation(new SceneAnimation("blink",0,1,1,[],[new(face.Id,"Blink",[0,100])]));
            if(auto) root.AddMonoBehaviour(Trace);
            else face.AddMonoBehaviour(Freeze,("shapeKeysSet",Set(Text("A"))));
            var result=run(root.Scene,true);
            var output=result.Roots.Single().Find("Face");
            check(output.Deformation.Frames.Single().Name=="Blink" && result.Animations.Single().BlendShapes.Single().ShapeName=="Blink",
                "keep animated shape");
            var mesh=result.Meshes[output.MeshId];
            check(Math.Abs(mesh.Vertices[0].Z-2)<1e-5 && mesh.Vertices[4].Z==0,"freeze multi-frame shape");
        }
        {
            var root=Model();
            var face=Skin(root,"Face",Frame("Blink",1));
            root.Scene.AddAnimation(new SceneAnimation("blink",0,1,1,[],[new(face.Id,"Blink",[0,100])]));
            face.AddMonoBehaviour(Rename,("nameMap",Set(Mapping(("key",Text("Blink")),("value",Text("Close"))))));
            var result=run(root.Scene,true);
            check(result.Animations.Single().BlendShapes.Single().ShapeName=="Close" &&
                result.Roots.Single().Find("Face").Deformation.Frames.Single().Name=="Close","rename curve");
        }
        {
            var root=Model();
            var face=Skin(root,"Face",Frame("Blink",1),Frame("Smile",1),Frame("Frown",1));
            ComponentValue Entry(string key,string value)=>Mapping(("key",Text(key)),("value",Text(value)));
            face.AddMonoBehaviour(Rename,("nameMap",Mapping(
                ("mainSet",Sequence(Entry("Blink","Old"),Entry("Smile","Removed"))),
                ("prefabLayers",Sequence(Mapping(("removes",Sequence(Text("Smile"))),
                    ("additions",Sequence(Entry("Blink","Close")))))),
                ("usingOnSceneLayer",Text("1")),
                ("onSceneLayer",Mapping(("additions",Sequence(Entry("Frown","Sad"))))))));
            var result=run(root.Scene,true);
            check(result.Roots.Single().Find("Face").Deformation.Frames.Select(f=>f.Name)
                .SequenceEqual(["Close","Smile","Sad"]),"AAO layered prefab and scene map overrides");
        }
        {
            var root=Model();
            var face=Skin(root,"Face",Frame("Blink",1));
            var other=Skin(root,"Hair");
            root.Scene.AddAnimation(new SceneAnimation("blink",0,1,1,[],[new(face.Id,"Blink",[0,100])]));
            var source=face.AddComponent(137,"SkinnedMeshRenderer");
            var reference=other.AddComponent(137,"SkinnedMeshRenderer").Reference;
            root.AddMonoBehaviour("000000000000000000000000000000ab",("renderer",source.Reference));
            var merged=root.CreateChild("Merged");
            merged.AddMonoBehaviour(Merge,("renderersSet",Set(source.Reference,reference)),("blendShapeMode",Text("1")));
            var result=run(root.Scene,true);
            var output=result.Roots.Single().Find("Merged");
            var track=result.Animations.Single().BlendShapes.Single();
            check(track.NodeId==merged.Id && track.ShapeName==output.Deformation.Frames.Single().Name &&
                  track.Samples.SequenceEqual(new float[]{0,100}) && track.ShapeName!="Blink","map merged shape animation");
            check(result.Roots.Single().Components.Single().Properties["renderer"]["fileID"].Scalar==output.Data.MeshRendererFileId.ToString()
                && output.Data.MeshRendererFileId!=0,"remap renderer pointer");
        }
        foreach(bool compatible in new[]{true,false})
        {
            var root=Model();
            var face=Skin(root,"Body",Frame("あ",1),Frame("Unused",1));
            root.AddMonoBehaviour("67cc4cb7839cd3741b63733d5adf0442",542108242);
            root.AddMonoBehaviour(Trace,("mmdWorldCompatibility",Text(compatible?"1":"0")));
            var frames=run(root.Scene,true).Roots.Single().Find("Body").Deformation.Frames;
            check(compatible ? frames.Single().Name=="あ" : frames.Count==0,"MMD world compatibility");
        }
        foreach (var op in new[]{ByTile,ByShape,Box,Mask})
        {
            var root=Model();
            var skin=Skin(root,"Jacket",Frame("Cut",1));
            switch(op)
            {
                case ByShape: skin.AddMonoBehaviour(op,("shapeKeysSet",Set(Text("Cut"))));break;
                case ByTile: skin.AddMonoBehaviour(op,("materials",Sequence(Mapping(("removeTile0",Text("1"))))));break;
                case Box:
                    skin.AddMonoBehaviour(op,("boxes",Sequence(Mapping(
                        ("size",Mapping(("x",Text("3")),("y",Text("3")),("z",Text("3")))),
                        ("rotation",Mapping(("w",Text("1"))))))));
                    break;
                case Mask:
                    root.Scene.AddTexture(MaskId,"mask",2,1,[255,255,255,255,0,0,0,255]);
                    skin.AddMonoBehaviour(op,("materials",Sequence(Mapping(("enabled",Text("1")),("mode",Text("1")),("mask",Reference(2800000,MaskId,3))))));
                    break;
            }
            var result=run(root.Scene,true);
            var node=result.Roots.Single().Find("Jacket");
            var mesh=result.Meshes[node.MeshId];
            check(mesh.Vertices.Count==3 && mesh.Triangles.Count==3 && mesh.Vertices.Min(p=>p.X)==2 &&
                node.Deformation.Influences.Count==3,"remove mesh "+op);
            CheckRemoval(root.Scene,op,check);
        }
        {
            var root=Model(true);
            Skin(root,"Face");
            root.AddMonoBehaviour(Trace);
            var result=run(root.Scene,true);
            var face=result.Roots.Single().Find("Face");
            check(face.MaterialIds.Count==1 && result.Meshes[face.MeshId].SubMeshIndexCounts.Single()==6,"merge material slots");
        }
        foreach(bool general in new[]{true,false})
        foreach(var (target,requested,expected) in new[]{
            ("android",0,Format.ASTC_6x6),("ios",0,Format.ASTC_6x6),
            ("android",(int)Format.ASTC_8x8,Format.ASTC_8x8),("pc",0,Format.DXT5)})
        {
            var root=Model(true);
            var skin=Skin(root,"Clothes");
            int i=0;
            foreach(var key in new[]{"red","blue"})
            {
                root.Scene.AddTexture(key,key,1,1,i++==0 ? [255,0,0,255] : [0,0,255,255]);
                root.Scene.AddMaterial(key,Vector3.One,[new SceneTextureBinding(key,"DiffuseColor","","",Matrix3x2.Identity,embedded:true)]);
            }
            skin.SetMaterials(["red","blue"]);
            ComponentValue Half(int index,string x) => Mapping(general
                ? ("material",Mapping(("$snapshot",Text(index==0?"red":"blue"))))
                : ("materialIndex",Text(index.ToString())),
                ("targetRect",Mapping(("x",Text(x)),("y",Text("0")),("width",Text("0.5")),("height",Text("1")))));
            int width=target=="pc" ? 1024 : 4, height=width/2;
            var atlas=Mapping(("source",Sequence(Half(0,"0"),Half(1,"0.5"))),("textureConfigOverrides",Sequence()),
                ("mergedFormat",Text(requested.ToString())),
                ("textureSize",Mapping(("x",Text(width.ToString())),("y",Text(height.ToString())))));
            skin.AddMonoBehaviour(general?"9c47a2477e3743d48a58cab026e1416d":"885785ecaa724d6d8bb45dd0d62241f7",("merges",Sequence(atlas)));
            var result=runOptions(root.Scene,true,["--build-target",target]);
            var clothes=result.Roots.Single().Find("Clothes");
            var texture=result.Textures[result.Materials[clothes.MaterialIds.Single()].Textures.Single().Id];
            check(texture.Width==width && texture.Height==height &&
                texture.Rgba32[0]==255 && texture.Rgba32[(width/2-1)*4]==255 &&
                texture.Rgba32[(width/2)*4+2]==255 && texture.Rgba32[width*height*4-2]==255 &&
                result.Meshes[clothes.MeshId].SubMeshIndexCounts.Single()==6,"texture atlas, MergeMaterial="+general);
            var format=result.Roots.Single().Snapshots["AvatarTexture."+texture.Id].Fields.IntOf("m_TextureFormat");
            check(format==(int)expected,$"AAO atlas format on {target}, MergeMaterial={general}, expected {expected}");
            if(target=="pc")PlaybackTests.Bundle(result);
        }
        {
            var root=Model();
            var source=new byte[4*(128*128+64*64)];
            Array.Fill(source,(byte)42,0,4*128*128);
            Array.Fill(source,(byte)82,4*128*128,4*64*64);
            root.Scene.AddTexture("mips","base",128,128,source,2,true,TextureWrap.Mirror,TextureWrap.Clamp,TextureFilter.Point,2,.125f);
            root.AddSnapshot(new("AvatarTexture.mips","Texture2D",[
                B("m_StreamingMipmaps",true),I("m_StreamingMipmapsPriority",-3)]));
            root.Scene.AddMaterial("textured",Vector3.One,[new SceneTextureBinding("mips","DiffuseColor","","",Matrix3x2.Identity,embedded:true)]);
            Skin(root,"Clothes").MaterialId="textured";
            root.AddMonoBehaviour("acf2b2f991ee840d2a8ef37261ff8291",("maxTextureSize",Text("64")));
            var result=run(root.Scene,true);
            var output=result.Textures[result.Materials["textured"].Textures.Single().Id];
            check(result.Textures.Count==1 && output.Width==64 && output.Height==64 && output.MipCount==1 && output.Linear &&
                output.Rgba32[4]==82 && output.WrapU==TextureWrap.Mirror && output.MipBias==.125f,"mip extraction");
            var settings=result.Roots.Single().Snapshots;
            var stream=settings["AvatarTexture."+output.Id].Fields;
            check(!settings.ContainsKey("AvatarTexture.mips") && stream.FlagOf("m_StreamingMipmaps") &&
                stream.IntOf("m_StreamingMipmapsPriority")==-3,"AAO max texture size preserves streaming settings");
            PlaybackTests.Bundle(result);
            PlaybackTests.Bundle(run(result,true));
        }
        {
            var root=Model();
            root.Scene.AddTexture("constant","constant",128,128,Enumerable.Repeat((byte)127,4*128*128).ToArray());
            root.Scene.AddMaterial("uniform",Vector3.One,[new SceneTextureBinding("constant","DiffuseColor","","",Matrix3x2.Identity,embedded:true)]);
            Skin(root,"Clothes").MaterialId="uniform";
            root.AddMonoBehaviour(Trace);
            var result=run(root.Scene,true);
            var image=result.Textures[result.Materials["uniform"].Textures.Single().Id];
            check(result.Textures.Count==1 && image.Width==1 && image.Height==1 && image.Rgba32[0]==127,"T&O constant texture");
        }
        foreach(bool optimize in new[]{true,false})
        {
            var root=Model();
            var pixels=new byte[4*256*256];
            for(int y=0;y<256;y++)
            for(int x=0;x<256;x++)
            {
                int index=(y*256+x)*4;
                pixels[index]=(byte)x;
                pixels[index+1]=(byte)y;
                pixels[index+3]=255;
            }
            root.Scene.AddTexture("grid","grid",256,256,pixels);
            root.Scene.AddMaterial("gridded",Vector3.One,[new SceneTextureBinding("grid","DiffuseColor","","",Matrix3x2.Identity,embedded:true)]);
            Skin(root,"Clothes").MaterialId="gridded";
            root.AddMonoBehaviour(Trace,("optimizeTexture",Text(optimize?"1":"0")));
            var result=run(root.Scene,true);
            var node=result.Nodes.Single(n=>n.MeshId!="");
            var mesh=result.Meshes[node.MeshId];
            var image=result.Textures[result.Materials[node.MaterialIds[0]].Textures.Single().Id];
            check((image.Width*image.Height<256*256)==optimize,"T&O image repack switch");
            var oldUvs=root.Scene.Meshes["two"].GetUVs(0);
            var uvs=mesh.GetUVs(0);
            if(!optimize) check(uvs.SequenceEqual(oldUvs),"T&O texture bypass keeps UVs");
            for(int i=0;i<6;i++)
            {
                int x=(int)(uvs[i].X*image.Width)%image.Width;
                int y=(int)(uvs[i].Y*image.Height)%image.Height;
                int offset=4*(y*image.Width+x);
                check(Math.Abs(image.Rgba32[offset]-(int)(oldUvs[i].X*256)%256)<=1 &&
                    Math.Abs(image.Rgba32[offset+1]-(int)(oldUvs[i].Y*256)%256)<=1,
                    "T&O texture samples after UV remap");
            }
            PlaybackTests.Bundle(result);
        }
        foreach(bool recognized in new[]{true,false})
        {
            var root=Model();
            var scene=root.Scene;
            scene.AddTexture("mobile","mobile",256,256,Enumerable.Repeat((byte)127,256*256*4).ToArray());
            scene.AddExternalMaterial("coat","41335209fabe40c68811dacc115de881",2100000);
            Skin(root,"Body").MaterialId="coat";
            var guid=recognized?"affc81f3d164d734d8f13053effb1c5c":"f8c1bb3aee7040bfabcaaf4e1bd70bc4";
            root.AddSnapshot(new("AvatarMaterial.coat","Material",[
                Link("shader","Shader","ShaderProperties."+guid),
                Vec("textureSlots","TextureSlot",[Row("TextureSlot",S("property","_MainTex"),Link("texture","Texture2D","mobile"))])]));
            root.AddSnapshot(new("ShaderProperties."+guid,"Shader",[
                S("guid",guid),S("name","VRChat/Mobile/Toon Lit"),
                F.Group("m_PropInfo","SerializedProperties",[
                    Vec("m_Props","SerializedProperty",[Row("SerializedProperty",S("m_Name","_MainTex"),I("m_Type",4))])])]));
            root.AddMonoBehaviour(Trace);
            var result=run(scene,true);
            var saved=result.Roots.Single().Snapshots["AvatarMaterial.coat"];
            string texture=saved.Fields.Rows("textureSlots").Single().Children.TextOf("texture");
            check(result.Textures.Count==1 && result.Textures[texture].Width==(recognized?1:256) &&
                result.Textures[texture].Rgba32[0]==127 && result.Materials["coat"].External!=null,
                "AAO shader GUID recognition "+recognized+" "+result.Textures[texture].Width);
            run(result,true);
        }
        foreach(var (editor,version,shadow) in new[]{
            (true,45,0),(true,45,1),(false,45,0),(true,46,0)})
        {
            var root=Model();
            var scene=root.Scene;
            scene.AddTexture("mask","mask",1,1,[255,10,126,128]);
            scene.AddMaterial("lil",Vector3.One,[new("mask","_ShadowColorTex","","",Matrix3x2.Identity,embedded:true)]);
            Skin(root,"Body").MaterialId="lil";
            root.AddSnapshot(new("AvatarMaterial.lil","Material",[
                F.Reference("shader","Shader","AvatarShader.0"),
                Vec("textureSlots","TextureSlot",[Row("TextureSlot",S("property","_ShadowColorTex"))])]));
            F Prop(string name,int type,int defaultValue)=>Row("SerializedProperty",S("m_Name",name),
                I("m_Type",type),N("m_DefValue[0]",defaultValue),N("m_DefValue[1]",0),N("m_DefValue[2]",0),N("m_DefValue[3]",0));
            root.AddSnapshot(new("AvatarShader.0","Shader",[
                S("name","lilToon"),S("m_CustomEditorName",editor?"lilToon.lilToonInspector":"Custom"),
                F.Group("m_PropInfo","SerializedProperties",[
                    Vec("m_Props","SerializedProperty",[Prop("_ShadowColorTex",4,0),Prop("_UseShadow",2,shadow),
                        Prop("_lilToonVersion",2,version)])])]));
            root.AddMonoBehaviour(Trace);
            var result=run(scene,true);
            bool expected=!editor || version>45 || shadow!=0;
            check(result.Textures.ContainsKey("mask")==expected && result.Materials["lil"].Textures.Any()==expected,
                "T&O reads Unilacrum AvatarShader defaults "+(editor,version,shadow));
            run(result,true);
        }
        foreach(var mode in new[]{"declared","opaque","skip"})
        {
            var root=Model();
            var scene=root.Scene;
            foreach(var name in new[]{"custom","leftover"})
                scene.AddTexture(name,name,1,1,[255,255,255,255]);
            scene.AddMaterial("outfit",Vector3.One,[
                new("custom","_ActiveTexture","","",Matrix3x2.Identity,embedded:true),
                new("leftover","_UnusedTexture","","",Matrix3x2.Identity,embedded:true)]);
            Skin(root,"Clothes").MaterialId="outfit";
            root.AddSnapshot(new("AvatarMaterial.outfit","Material",[
                F.Reference("shader","Shader","AvatarShader.0"),
                Vec("textureSlots","TextureSlot",[
                    Row("TextureSlot",S("property","_ActiveTexture")),
                    Row("TextureSlot",S("property","_UnusedTexture"))]),
                Vec("m_Floats","pair",[
                    Row("pair",S("first","_UnusedScalar"),N("second",14)),
                    Row("pair",S("first","_ActiveScalar"),N("second",5))])]));
            root.AddSnapshot(new("AvatarShader.0","Shader",mode=="opaque"?[]:[
                F.Group("m_PropInfo","SerializedProperties",[
                    Vec("m_Props","SerializedProperty",[
                        Row("SerializedProperty",S("m_Name","_ActiveTexture"),I("m_Type",4)),
                        Row("SerializedProperty",S("m_Name","_ActiveScalar"),I("m_Type",2))])])]));
            root.AddMonoBehaviour(Trace,("debugOptions",Mapping(("skipRemoveMaterialUnusedProperties",Text(mode=="skip"?"1":"0")))));
            var result=run(scene,true);
            int count=mode=="declared"?1:2;
            var snapshot=result.Roots.Single().Snapshots["AvatarMaterial.outfit"].Fields;
            check(result.Textures.Count==count && result.Textures.ContainsKey("custom") &&
                result.Materials["outfit"].Textures.Count==count && snapshot.Rows("textureSlots").Count==count &&
                snapshot.Rows("m_Floats").Count==count && snapshot.Rows("m_Floats").Last().Children.FloatOf("second")==5,
                $"T&O captured shader {mode} textures={result.Textures.Count} floats={snapshot.Rows("m_Floats").Count}");
        }
        foreach (bool auto in new[]{true,false})
        {
            var root=Model();
            var a=Skin(root,"A");
            var b=Skin(root,"B");
            if(auto)
            {
                root.AddMonoBehaviour(Trace);
                // With light probes enabled AAO requires a common, explicit anchor.
                var unanchored=run(root.Scene,true);
                check(unanchored.Nodes.Count(n=>n.MeshId!="")==2,"T&O keeps unanchored probe centers distinct");
                root.AddMonoBehaviour("560fdafd46c74b2db6422fdf0e7f2363",("InheritProbeAnchor",Text("1")),
                    ("ProbeAnchor",Mapping(("targetObject",root.GameObjectReference))));
            }
            else
            {
                var refs=new[]{a,b}.Select(n=>n.AddComponent(137,"SkinnedMeshRenderer").Reference).ToArray();
                root.CreateChild("Merged").AddMonoBehaviour(Merge,("renderersSet",Set(refs)));
            }
            var result=run(root.Scene,true);
            var node=result.Nodes.Single(n=>n.MeshId!="");
            check(result.Meshes[node.MeshId].Triangles.Count==12 && node.Deformation.Influences.Count==12,"merge skinned meshes");
            if(auto)check(node.Snapshots["Renderer.settings"]["m_ProbeAnchor"].GetValue<string>()==root.Id,"Preserve merged probe anchor");
            PlaybackTests.Bundle(result);
        }
    }

    static void DuplicateChannels(Func<SceneDocument,bool,SceneDocument> run,Action<bool,string> check)
    {
        static SceneBlendFrame Channel(int index,int count) =>
            new("頬",index,100,Enumerable.Range(0,6).Select(i=>i==index?Vector3.UnitZ*count:Vector3.Zero));
        foreach(var mode in new[]{"plain","trace","trace-one","merge","freeze","collision"})
        {
            var root=Model();
            var face=Skin(root,"Face",Channel(0,1),Channel(1,2));
            BlendShapeTrack[] tracks=mode is "freeze" or "trace-one"?[new(face.Id,"頬",1,[20,70])]:
                [new(face.Id,"頬",1,[20,70]),new(face.Id,"頬",0,[0,50])];
            root.Scene.AddAnimation(new SceneAnimation("cheeks",0,1,1,[],tracks));
            if(mode is "trace" or "trace-one")root.AddMonoBehaviour(Trace);
            if(mode=="collision")Skin(root,"Authored",Frame("頬__MofuRunChannel_1",1));
            if(mode=="freeze")face.AddMonoBehaviour(Freeze,("shapeKeysSet",Set(Text("頬"))));
            if(mode=="merge")
            {
                var other=Skin(root,"Hair");
                var source=face.AddComponent(137,"SkinnedMeshRenderer");
                var reference=other.AddComponent(137,"SkinnedMeshRenderer").Reference;
                root.CreateChild("Merged").AddMonoBehaviour(Merge,("renderersSet",Set(source.Reference,reference)),
                    ("blendShapeMode",Text("1")));
            }
            var output=run(root.Scene,true);
            foreach(var built in new[]{output,run(output,true)})
            {
                var clip=built.Animations.Single();
                var renderer=built.Roots.Single().Find(mode=="merge"?"Merged":"Face");
                if(mode=="collision")
                    check(built.Roots.Single().Find("Authored").Deformation.Frames.Single().Name=="頬__MofuRunChannel_1",
                        "An authored name takes precedence over a generated channel suffix");
                var frames=renderer.Deformation.Frames;
                var shape=frames.First().Name;
                check(frames.Count==tracks.Length && frames.All(f=>f.Name==shape) &&
                    frames.Select(f=>f.NameOccurrence).SequenceEqual(Enumerable.Range(0,tracks.Length)) &&
                    (mode=="merge"?shape.EndsWith("頬") && shape!="頬":shape=="頬"),"Duplicate channel identities "+mode);
                check(clip.BlendShapes.Count==tracks.Length && clip.BlendShapes.All(t=>t.ShapeName==shape && t.NodeId==renderer.Id) &&
                    clip.EffectiveBlendShapes.Single().Samples.SequenceEqual(new float[]{20,70}) &&
                    frames[clip.EffectiveBlendShapes.Single().NameOccurrence].DeltaVertices.Any(v=>v.Z==2),
                    "Duplicate channel tracks "+mode);
            }
        }
    }
}
