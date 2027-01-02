using System;
using TextureFormat=UnityEngine.TextureFormat;
using System.IO;
using System.Numerics;
using System.Linq;
using System.Reflection;
using Unilacrum;
using Unilacrum.AssetBundle;
using static System.Buffers.Binary.BinaryPrimitives;
using static Unilacrum.ComponentValue;

internal static class SerializedAssetTests
{
    // Wrap objects created by the OSS Unilacrum writer in a standalone
    // SerializedFile. No SDK or engine-produced fixture is required.
    static byte[] Asset(bool common,params (int Class,long Id,Action<BinaryWriter> Write)[] records)
    {
        using var file=new MemoryStream();
        using var writer=new BinaryWriter(file);
        writer.Write(new byte[48]);
        writer.Write("2022.3.22f1\0"u8);
        writer.Write(-2);
        writer.Write(true);
        writer.Write(records.Length);
        foreach(var (id,_,_) in records)
        {
            writer.Write(id);
            writer.Write(false);
            writer.Write((short)-1);
            if(id is 74 or 206)
            {
                MotionLayout(writer,id);
                continue;
            }
            var tree=TypeTree.Create(id,commonStrings:common);
            writer.Write(tree.TypeHash);
            tree.Write(writer);
        }
        using var body=new MemoryStream();
        using var payload=new BinaryWriter(body);
        writer.Write(records.Length);
        for(int i=0;i<records.Length;i++)
        {
            while(body.Length%8!=0)payload.Write((byte)0);
            long position=body.Length;
            records[i].Write(payload);
            while(file.Length%4!=0)writer.Write((byte)0);
            writer.Write(records[i].Id);
            writer.Write(position);
            writer.Write(checked((int)(body.Length-position)));
            writer.Write(i);
        }
        writer.Write(0);
        if(records.Any(r=>r.Class==21))
        {
            writer.Write(2);
            writer.Write((byte)0);
            writer.Write(new byte[16]);
            writer.Write(0);
            writer.Write("Resources/unity_builtin_extra\0"u8);
            writer.Write((byte)0);
            writer.Write(Convert.FromHexString("0a700a700a700a700a700a700a700a70"));
            writer.Write(2);
            writer.Write("Assets/texture.asset\0"u8);
        }
        else writer.Write(0);
        writer.Write(0);
        writer.Write((byte)0);
        int metadata=(int)file.Length-48;
        while(file.Length%16!=0)writer.Write((byte)0);
        long start=file.Length;
        body.WriteTo(file);
        var bytes=file.ToArray();
        WriteInt32BigEndian(bytes.AsSpan(8),22);
        WriteInt32BigEndian(bytes.AsSpan(20),metadata);
        WriteInt64BigEndian(bytes.AsSpan(24),bytes.Length);
        WriteInt64BigEndian(bytes.AsSpan(32),start);
        return bytes;
    }

    // Minimal editor layouts. The player writer uses different, baked clip fields.
    static void MotionLayout(BinaryWriter writer,int id)
    {
        (int Depth,string Type,string Name,int Size)[] rows=id==206?
        [
            (0,"BlendTree","Base",-1),(1,"vector","m_Childs",-1),(2,"Array","Array",-1),
            (3,"int","size",4),(3,"ChildMotion","data",20),(4,"PPtr<Motion>","m_Motion",12),
            (5,"int","m_FileID",4),(5,"SInt64","m_PathID",8),(4,"Vector2f","m_Position",8),
            (5,"float","x",4),(5,"float","y",4)
        ]:
        [
            (0,"AnimationClip","Base",-1),(1,"string","m_Name",-1),(1,"float","m_SampleRate",4),
            (1,"int","m_WrapMode",4),(1,"AnimationClipSettings","m_AnimationClipSettings",4),
            (2,"float","m_StopTime",4),(1,"AABB","m_Bounds",8),(2,"Vector3f","m_Center",4),
            (3,"float","x",4),(2,"Vector3f","m_Extent",4),(3,"float","x",4)
        ];
        writer.Write(new byte[16]);
        writer.Write(rows.Length);
        writer.Write(rows.Sum(r=>r.Type.Length+r.Name.Length+2));
        int offset=0,index=0;
        foreach(var row in rows)
        {
            writer.Write((ushort)1);writer.Write((byte)row.Depth);writer.Write((byte)0);
            writer.Write(offset);offset+=row.Type.Length+1;
            writer.Write(offset);offset+=row.Name.Length+1;
            writer.Write(row.Size);writer.Write(index++);writer.Write(0);writer.Write(0L);
        }
        foreach(var row in rows)writer.Write(System.Text.Encoding.UTF8.GetBytes(row.Type+"\0"+row.Name+"\0"));
        writer.Write(0);
    }

    static void Motions(Action<bool,string> check,string directory)
    {
        const string guid="abcdabcdabcdabcdabcdabcdabcdabcd";
        string path=Path.Combine(directory,"Motions.asset");
        var files=new System.Collections.Generic.Dictionary<string,string>{{guid,path}};
        ObjectSnapshot[] Load(long child)
        {
            File.WriteAllBytes(path,Asset(false,(206,11,w=>
            {
                w.Write(1);w.Write(0);w.Write(child);w.Write(.5f);w.Write(0f);
            }),(74,-12,w=>
            {
                w.Write(4);w.Write("Test"u8);w.Write(30f);w.Write(0);w.Write(1f);w.Write(0f);w.Write(0f);
            })));
            var loader=new Unilacrum.Prefabs.AvatarPlayback(directory,files,id=>files[id],_=>"",_=>"");
            return loader.ImportBuildAssets([Reference(11,guid,2)]).ToArray();
        }
        var assets=Load(-12);
        var clip=assets.Single(a=>a.TypeName=="AnimationClip");
        var tree=assets.Single(a=>a.TypeName=="BlendTree");
        check(clip["name"].GetValue<string>()=="Test" && tree["motions"].Children.Last()["clip"].GetValue<string>()==clip.Key,
            "Binary editor BlendTree resolves an embedded AnimationClip by signed file ID");
        try {Load(-13);throw new Exception("Missing motion subasset accepted");}
        catch(InvalidDataException e) when(e.Message.Contains("Missing or incompatible")) {}
    }

    internal static void Verify(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        Motions(check,directory);
        PixelFormats(check);
        Textures(run,check,directory);
        string path=Path.Combine(directory,"geometry.asset");
        File.WriteAllText(path+".meta","guid: "+WeightTests.Guid+"\n");
        var fixture=new SceneDocument();
        var root=fixture.CreateGameObject("Character");
        var bones=Enumerable.Range(0,5).Select(i=>new SceneBone(root.CreateChild("Bone"+i).Id,Matrix4x4.Identity)).ToArray();
        var body=root.CreateChild("Body");
        root.GenericAvatar=new SceneGenericAvatar("Binary Rig");
        HumanoidRigBuilder.UpdateGeneric(fixture,true);
        var rig=root.Snapshots["Animator.avatar"];
        var vertices=new[]{Vector3.Zero,Vector3.UnitX,Vector3.UnitY};
        fixture.AddMesh("face",vertices,[0,1,2],null,null,null,[Vector2.Zero,Vector2.UnitX,Vector2.UnitY],[3],null);
        body.MeshId="face";
        var shape=new SceneBlendFrame("顎",100,[Vector3.Zero,Vector3.UnitZ,Vector3.Zero],
            [Vector3.Zero,Vector3.UnitY,Vector3.Zero],[Vector3.Zero,Vector3.UnitX,Vector3.Zero]);
        body.SetDeformation(bones,[..Enumerable.Range(0,5).Select(i=>new SceneInfluence(0,i,(5-i)/15f)),
            new(1,0,1),new(2,1,1)],[shape],root.Id);
        var write=typeof(PrefabBundleWriter).GetMethod("Mesh",BindingFlags.NonPublic|BindingFlags.Static);
        byte[] Build(bool common)=>Asset(common,(90,9000000,w=>TypeTree.WriteRig(w,rig,null)),
            (43,4300000,w=>write.Invoke(null,[w,fixture.Meshes["face"],body.Deformation,null,false,0])));
        foreach(bool common in new[]{false,true})
        {
            var bytes=Build(common);
            File.WriteAllBytes(path,bytes);
            if(common)ParticleMeshes(run,check,directory);
            var source=WeightTests.Model();
            var avatar=source.Roots.Single();
            avatar.Components.Single().SetField("optimizeBlendShape",Text("0"));
            avatar.AddComponent(95,"Animator",("m_Avatar",Reference(9000000,WeightTests.Guid,2)));
            var result=run(source,true,["--assets",directory]);
            foreach(var scene in new[]{result,run(result,true,[])})
            {
                var output=scene.Roots.Single();
                var renderer=output.Find("Body");
                var mesh=scene.Meshes[renderer.MeshId];
                check(mesh.Vertices.SequenceEqual(vertices)&&mesh.Triangles.SequenceEqual([0,1,2]),"binary vertex and index buffers");
                var skin=renderer.Deformation;
                check(skin.Influences.Count==7&&skin.Influences.Count(i=>i.Vertex==0)==5,"binary variable weights");
                var frame=skin.Frames.Single();
                check(frame.Name==shape.Name&&frame.DeltaVertices.SequenceEqual(shape.DeltaVertices)&&
                    frame.DeltaNormals.SequenceEqual(shape.DeltaNormals)&&frame.DeltaTangents.SequenceEqual(shape.DeltaTangents),
                    "binary blend shape deltas");
                check(output.GenericAvatar!=null&&output.Snapshots.ContainsKey("Animator.avatar"),"binary Avatar rig");
            }
            void Reject(byte[] data,long id)
            {
                try {SerializedAsset.Read(new MemoryStream(data),id,43);}
                catch(InvalidDataException){return;}
                throw new Exception("Incomplete or wrong-class binary mesh accepted");
            }
            Reject(bytes,9000000);
            Reject(bytes[..^1],4300000);
            WriteInt32BigEndian(bytes.AsSpan(20),4);
            Reject(bytes,4300000);
        }
    }
    static void ParticleMeshes(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        var source=UpstreamTests.Read(Path.Combine(UpstreamTests.Source,"ndmf/UnitTests~/MipStreamingChecks/BuiltinResourceTest.prefab"));
        source.AddMaterial("particle",Vector3.One);
        var components=source.Nodes.SelectMany(n=>n.Components).ToArray();
        var emitter=components.Single(c=>c.ClassId==198);
        var renderer=components.Single(c=>c.ClassId==199);
        renderer.SetField("m_Materials",Sequence(Mapping(("$snapshot",Text("particle")))));
        renderer.SetField("m_RenderMode",Text("4"));
        var reference=Reference(4300000,WeightTests.Guid,2);
        renderer.SetField("m_Mesh",reference);
        renderer.SetField("m_Mesh2",reference);
        emitter.SetField("ShapeModule",Mapping(emitter.Properties["ShapeModule"].Entries
            .Select(p=>(p.Key.Scalar,p.Key.Scalar=="m_Mesh"?reference:p.Value)).ToArray()));
        var unresolved=new MofuRun.SceneBinding(source).Root;
        var counts=new VRC.SDKBase.Validation.Performance.Stats.AvatarPerformanceStats(false);
        VRC.SDKBase.Validation.Performance.AvatarPerformance.CalculatePerformanceStats("Test",unresolved,counts,false);
        check(counts.particleMaxMeshPolyCount==null,"Unresolved particle meshes have unknown triangle counts");
        var raw=run(source,true,["--assets",directory,"--trace-and-optimize"]);
        var projected=run(raw,true,["--project-components"]);
        foreach(var scene in new[]{raw,projected,run(projected,true,["--trace-and-optimize"])})
        {
            var go=new MofuRun.SceneBinding(scene).Root;
            var ps=go.GetComponentInChildren<UnityEngine.ParticleSystem>(true);
            var drawing=ps.GetComponent<UnityEngine.ParticleSystemRenderer>();
            var slots=new UnityEngine.Mesh[4];
            check(scene.Meshes.Count==1 && drawing.meshCount==2 && drawing.GetMeshes(slots)==2 &&
                slots[0]==slots[1] && ps.shape.mesh==slots[0] && slots[0].vertexCount==3,
                "Mesh particle and shape resources survive AAO, projection and a rebuild without --assets");
            var stats=new VRC.SDKBase.Validation.Performance.Stats.AvatarPerformanceStats(false);
            VRC.SDKBase.Validation.Performance.AvatarPerformance.CalculatePerformanceStats("Test",go,stats,false);
            check(stats.particleMaxMeshPolyCount==1000 && stats.polyCount==0,"Mesh particle upper bound");
            if(scene!=raw)PlaybackTests.Bundle(scene);
        }
    }
    // Fixture for the Material layout described by Unilacrum RenderingTree.
    static void Material(BinaryWriter writer,int textureFile)
    {
        void Text(string value)
        {
            writer.Write(value.Length);
            writer.Write(System.Text.Encoding.ASCII.GetBytes(value));
            while(writer.BaseStream.Position%4!=0)writer.Write((byte)0);
        }
        Text("Dress");
        writer.Write(1);
        writer.Write(46L);
        writer.Write(0);
        writer.Write(0);
        writer.Write(4);
        writer.Write(0);
        writer.Write(-1);
        writer.Write(1); Text("RenderType"); Text("Opaque");
        writer.Write(0);
        writer.Write(1); Text("_MainTex");
        writer.Write(textureFile);
        writer.Write(-7911244053L);
        writer.Write(1f);writer.Write(1f);
        writer.Write(0f);writer.Write(0f);
        writer.Write(0);
        writer.Write(1); Text("_Glossiness");writer.Write(.25f);
        writer.Write(1); Text("_Color");
        writer.Write(.5f);writer.Write(.25f);writer.Write(1f);writer.Write(1f);
        writer.Write(0);
    }
    static void Textures(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        const string guid="a007a007a007a007a007a007a007a007",mat="11113333222266663333444488887777";
        string path=Path.Combine(directory,"texture.asset");
        File.WriteAllText(path+".meta","guid: "+guid+"\n");
        var fixture=new SceneDocument();
        byte[] rgba=[5,10,15,20,25,30,35,40,45,50,55,60,65,70,75,80,90,100,110,120];
        var image=fixture.AddTexture("map","Tartan",2,2,rgba,2,true,TextureWrap.Clamp,TextureWrap.Mirror,TextureFilter.Trilinear,5,-.25f);
        var mask=fixture.AddTexture("mask","Cut",1,2,[255,255,255,255,0,0,0,255]);
        var file=Asset(true,(28,2800000,w=>PrefabBundleWriter.Texture(w,mask,null,default)),(28,-7911244053,w=>PrefabBundleWriter.Texture(w,image,null,default)));
        File.WriteAllBytes(path,file);
        var material=Path.Combine(directory,"dress.mat");
        File.WriteAllText(material+".meta","guid: "+mat+"\n");
        File.WriteAllText(material,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!21 &2100000
            Material:
              m_Shader: {fileID: 46, guid: 0000000000000000f000000000000000, type: 0}
              m_SavedProperties:
                m_TexEnvs:
                - _MainTex:
                    m_Texture: {fileID: -7911244053, guid: {{guid}}, type: 2}
            """);
        SceneDocument Model(bool local=false)
        {
            var scene=new SceneDocument();
            var avatar=scene.CreateGameObject("Avatar");
            var skin=avatar.CreateChild("Dress");
            scene.AddMesh("mesh", [new(0,0,0),new(1,0,0),new(0,1,0),new(2,0,0),new(3,0,0),new(2,1,0)],
                [0,1,2,3,4,5],null,null,null,
                [new(.1f,.1f),new(.2f,.1f),new(.1f,.2f),new(.1f,.7f),new(.1f,.8f),new(.2f,.8f)],[6],null);
            scene.AddExternalMaterial("dress",local?guid:mat,2100000);
            skin.MeshId="mesh";
            skin.MaterialId="dress";
            skin.SetDeformation([new(avatar.Id,Matrix4x4.Identity)],Enumerable.Range(0,6).Select(i=>new SceneInfluence(i,0,1)),[],avatar.Id);
            skin.AddMonoBehaviour("92c51c31bb4e473d896f4f0e824d35b2",("materials",Sequence(Mapping(("enabled",Text("1")),
                ("mode",Text("1")),("mask",Reference(2800000,guid,2))))));
            return scene;
        }
        void VerifyBuild(bool local=false,bool binaryMaterial=false)
        {
            var result=run(Model(local),true,["--assets",directory,"--trace-and-optimize"]);
            foreach(var scene in new[]{result,run(result,true,[])})
            {
                var mesh=scene.Meshes[scene.Roots.Single().Find("Dress").MeshId];
                check(mesh.Vertices.Count==3&&mesh.Vertices.Min(v=>v.X)==2,"AAO removes bottom half from serialized mask");
                var output=scene.Materials[scene.Roots.Single().Find("Dress").MaterialId];
                if(binaryMaterial)check(output.BaseColor==new Vector3(.5f,.25f,1)&&output.Smoothness==.25f,
                    "binary material colors and floats");
                var map=scene.Textures[guid+":-7911244053"];
                check(map.Rgba32.SequenceEqual(rgba)&&map.MipCount==2&&map.Linear&&map.MipBias==-.25f&&
                    map.WrapV==TextureWrap.Mirror&&map.WrapU==TextureWrap.Clamp&&map.Filter==TextureFilter.Trilinear&&map.Aniso==5,
                    "serialized texture mip levels and sampler on a second subasset");
                check(!scene.Textures.ContainsKey(guid+":2800000"),"build-only texture discarded");
            }
        }
        VerifyBuild();
        File.WriteAllBytes(material,Asset(true,(21,2100000,w=>Material(w,2))));
        VerifyBuild(binaryMaterial:true);
        File.WriteAllBytes(path,Asset(false,(28,2800000,w=>PrefabBundleWriter.Texture(w,mask,null,default)),
            (28,-7911244053,w=>PrefabBundleWriter.Texture(w,image,null,default)),(21,2100000,w=>Material(w,0))));
        VerifyBuild(true,true);
        File.WriteAllBytes(path+".resS",[1,2,3,..rgba]);
        File.WriteAllText(path,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!28 &2800000
            Texture2D:
              m_Name: Cut
              m_Width: 1
              m_Height: 2
              m_TextureFormat: 3
              image data: 6
              _typelessdata: ffffff000000
            --- !u!28 &-7911244053
            Texture2D:
              m_Name: Tartan
              m_Width: 2
              m_Height: 2
              m_ColorSpace: 0
              m_TextureFormat: 4
              m_MipCount: 2
              m_TextureSettings: {m_WrapU: 1, m_WrapV: 2, m_FilterMode: 2, m_Aniso: 5, m_MipBias: -0.25}
              image data: 0
              _typelessdata:
              m_StreamData: {offset: 3, size: 20, path: texture.asset.resS}
            --- !u!21 &2100000
            Material:
              m_Shader: {fileID: 46, guid: 0000000000000000f000000000000000, type: 0}
              m_SavedProperties:
                m_TexEnvs:
                - _MainTex:
                    m_Texture: {fileID: -7911244053}
            """);
        VerifyBuild(binaryMaterial:true);
        VerifyBuild(true);
        // Two ASTC void-extent blocks. The first four rows are white, the
        // remaining four black, with the same clipping result as RGB24.
        File.WriteAllText(path,File.ReadAllText(path).ReplaceLineEndings("\n")
            .Replace("m_Width: 1","m_Width: 4").Replace("m_Height: 2\n  m_TextureFormat: 3",
                "m_Height: 8\n  m_TextureFormat: 48")
            .Replace("image data: 6","image data: 32")
            .Replace("ffffff000000",Convert.ToHexString([..Block(255,255,255,255),..Block(0,0,0,255)])));
        VerifyBuild(true);
        File.WriteAllBytes(path+".resS",rgba);
        run(Model(),false,["--assets",directory]);

        var assetYaml=File.ReadAllText(path);
        var floats=Enumerable.Range(0,20).Select(i=>i/3f-1).SelectMany(BitConverter.GetBytes).ToArray();
        File.WriteAllBytes(path+".resS",floats);
        File.WriteAllText(path,assetYaml.Replace("m_TextureFormat: 4\n","m_TextureFormat: 20\n")
            .Replace("offset: 3, size: 20","offset: 0, size: 80"));
        var high=run(Model(),true,["--assets",directory]);
        foreach(var saved in new[]{high,run(high,true,["--trace-and-optimize"])})
        {
            var floatImage=new MofuRun.SceneBinding(saved).LoadTexture(guid+":-7911244053");
            check(floatImage.format==TextureFormat.RGBAFloat && floatImage.GetRawTextureData().SequenceEqual(floats),
                "All float channels and authored mips survive a build and reload without source assets");
        }
        File.WriteAllText(path,assetYaml);

        // Feed a non-readable ASTC texture to the real AAO passes. A second
        // run has only the scene package produced by the first build.
        foreach(var resize in new[]{false,true})
        {
            byte[] grid=Enumerable.Range(0,64*64).SelectMany(i=>Block((byte)(4*(i%64)),(byte)(4*(i/64)),51,255)).ToArray();
            byte[] levels=resize?[..grid,..Enumerable.Range(0,32*32).SelectMany(i=>Block(0,42,0,255)),
                ..Enumerable.Range(0,16*16).SelectMany(i=>Block(0,73,0,255))]:grid;
            File.WriteAllBytes(path+".resS",levels);
            string yaml=File.ReadAllText(path);
            int start=yaml.IndexOf("  m_Name: Tartan",StringComparison.Ordinal);
            var header=yaml[..start];
            File.WriteAllText(path,header+$$"""
                  m_Name: Tartan
                  m_Width: 256
                  m_Height: 256
                  m_TextureFormat: 48
                  m_MipCount: {{(resize?3:1)}}
                  m_IsReadable: 0
                  image data: 0
                  _typelessdata:
                  m_StreamData: {offset: 0, size: {{levels.Length}}, path: texture.asset.resS}
                """);
            var scene=Model();
            if(resize)scene.Roots.Single().AddMonoBehaviour("acf2b2f991ee840d2a8ef37261ff8291",("maxTextureSize",Text("64")));
            var stdout=Console.Out;
            using var dump=new StringWriter();
            SceneDocument result;
            try
            {
                Console.SetOut(dump);
                result=run(scene,true,resize?["--assets",directory,"--dump-aao"]:
                    ["--assets",directory,"--trace-and-optimize","--dump-aao"]);
            }
            finally {Console.SetOut(stdout);}
            using var json=System.Text.Json.JsonDocument.Parse(dump.ToString());
            var metrics=json.RootElement.GetProperty("metrics").GetProperty("TextureMegabytes");
            var usage=json.RootElement.GetProperty("textures");
            var before=usage.GetProperty("before")[0];
            check(before.GetProperty("bytes").GetInt32()==levels.Length &&
                before.GetProperty("uses")[0].GetProperty("property").GetString()=="_MainTex" &&
                usage.GetProperty("after")[0].GetProperty("bytes").GetInt32()<levels.Length,
                "Compressed atlas byte counts before rounding to MiB");
            float encoded=levels.Length/(1024f*1024f);
            check(metrics.GetProperty("before").GetString()==$"{encoded:F2} MiB" &&
                metrics.GetProperty("before").GetString()!=metrics.GetProperty("after").GetString(),
                "AAO computes usage from ASTC blocks and mips");
            foreach(var built in new[]{result,run(result,true,[])})
            {
                var dress=built.Roots.Single().Find("Dress");
                var map=built.Textures[built.Materials[dress.MaterialId].Textures.Single().Id];
                var raw=new MofuRun.SceneBinding(built).LoadTexture(map.Id);
                check(raw.format==TextureFormat.ASTC_4x4 && raw.GetRawTextureData().Length==map.Width*map.Height,
                    "AAO output keeps its native ASTC layout");
                if(resize)
                {
                    check(raw.GetRawTextureData().SequenceEqual(levels.TakeLast(4096)),"AAO retains the exact last mip");
                    check(map.Width==64 && map.Height==64 && map.MipCount==1 && map.Rgba32[1]==73,
                        "AAO skips complete compressed mip levels");
                    continue;
                }
                check(map.Width*map.Height<256*256 && map.MipCount==1,"AAO copies ASTC blocks into an atlas");
                var uv=built.Meshes[dress.MeshId].GetUVs(0);
                for(int i=0;i<3;i++)
                {
                    var original=scene.Meshes["mesh"].GetUVs(0)[i+3];
                    int offset=4*((int)(uv[i].X*map.Width)+(int)(uv[i].Y*map.Height)*map.Width);
                    check(map.Rgba32[offset]==4*(int)(original.X*64) && map.Rgba32[offset+1]==4*(int)(original.Y*64)
                        && map.Rgba32[offset+2]==51 && map.Rgba32[offset+3]==255,"AAO copied exact ASTC pixels");
                }
            }
        }
    }
    static byte[] Block(byte r,byte g,byte b,byte a) =>
        [0xfc,0xfd,255,255,255,255,255,255,r,r,g,g,b,b,a,a];

    static void PixelFormats(Action<bool,string> check)
    {
        void Pixel(TextureFormat format,byte[] bytes,params byte[] rgba)
        {
            check(MofuRun.TexturePixels.Decode(1,1,1,format,bytes).SequenceEqual(rgba),"pixel format "+format);
            var image=new UnityEngine.Texture2D(1,1,format,false);
            image.LoadRawTextureData(bytes);
            image.Apply(false);
            check(image.format==format && image.GetPixelData<byte>(0).SequenceEqual(bytes) &&
                image.GetRawTextureData().SequenceEqual(bytes),"native pixel layout "+format);
        }
        Pixel(TextureFormat.RGB565,[0,248],255,0,0,255);
        Pixel(TextureFormat.ARGB4444,[0x23,0x41],17,34,51,68);
        Pixel(TextureFormat.RGBA4444,[0x34,0x12],17,34,51,68);
        Pixel(TextureFormat.R16,[0,128],128,0,0,255);
        Pixel(TextureFormat.RGBAHalf,[0,60,0,56,0,0,0,60],255,128,0,255);
        Pixel(TextureFormat.BGRA32,[3,2,1,4],1,2,3,4);
        Pixel(TextureFormat.ARGB32,[4,1,2,3],1,2,3,4);
        Pixel(TextureFormat.Alpha8,[17],255,255,255,17);
        Pixel(TextureFormat.DXT1,[0,248,0,0,0,0,0,0],255,0,0,255);
        Pixel(TextureFormat.DXT5,[21,0,0,0,0,0,0,0,0,248,0,0,0,0,0,0],255,0,0,21);
        Pixel(TextureFormat.BC4,[223,0,0,0,0,0,0,0],223,0,0,255);
        Pixel(TextureFormat.BC5,[223,0,0,0,0,0,0,0,125,0,0,0,0,0,0,0],223,125,0,255);
        Pixel(TextureFormat.DXT1,[0,0,0,0,255,255,255,255],0,0,0,0);
        Pixel(TextureFormat.DXT3,[2,0,0,0,0,0,0,0,0,248,0,0,0,0,0,0],255,0,0,34);
        Pixel(TextureFormat.ETC_RGB4,new byte[8],2,2,2,255);
        Pixel(TextureFormat.ETC2_RGB,new byte[8],2,2,2,255);
        Pixel(TextureFormat.ETC2_RGBA8,[23,..new byte[15]],2,2,2,23);
        Pixel(TextureFormat.EAC_R,[192,..new byte[7]],192,0,0,255);
        Pixel(TextureFormat.EAC_RG,[192,..new byte[7],75,..new byte[7]],192,75,0,255);
        Pixel(TextureFormat.PVRTC_RGB4,new byte[32],0,0,0,255);
        Pixel(TextureFormat.PVRTC_RGBA2,new byte[32],0,0,0,0);
        Pixel(TextureFormat.RGB9e5Float,[0,1,1,0x80],255,128,0,255);
        Pixel(TextureFormat.ASTC_HDR_4x4,[252,255,255,255,255,255,255,255,0,64,0,56,0,184,0,52],255,128,0,64);
        Pixel(TextureFormat.BC6H,new byte[16],0,0,0,255);
        var gradient=Enumerable.Range(0,256).Select(i=>new UnityEngine.Color32((byte)i,(byte)(i/2),
            (byte)(i/3),(byte)(255-i))).ToArray();
        foreach(var (format,channels) in new[]{
            (TextureFormat.RHalf,1),(TextureFormat.RGHalf,2),(TextureFormat.RGBAHalf,4),
            (TextureFormat.RFloat,1),(TextureFormat.RGFloat,2),(TextureFormat.RGBAFloat,4),
            (TextureFormat.RG32,2),(TextureFormat.RGB48,3),(TextureFormat.RGBA64,4),
            (TextureFormat.RGB9e5Float,3)})
        {
            var encoded=MofuRun.TexturePixels.Encode(16,16,1,format,gradient);
            var output=MofuRun.TexturePixels.Decode(16,16,1,format,encoded);
            for(int i=0;i<gradient.Length;i++)
            {
                var value=gradient[i];
                check(output[i*4]==value.r && output[i*4+1]==(channels>=2?value.g:0) &&
                    output[i*4+2]==(channels>=3?value.b:0) && output[i*4+3]==(channels==4?value.a:255),
                    "Converted channels "+format);
            }
        }
        var source=new UnityEngine.Texture2D(4,4,TextureFormat.ASTC_4x4,false);
        var destination=new UnityEngine.Texture2D(4,4,TextureFormat.ASTC_4x4,false);
        var red=Block(255,0,0,255);
        source.LoadRawTextureData(red);
        UnityEngine.Graphics.CopyTexture(source,destination);
        source.SetPixelData(Block(0,0,255,255),0);
        check(destination.GetRawTextureData<byte>().SequenceEqual(red) &&
            destination.GetPixels32()[0].r==255 && source.GetPixels32()[0].b==255,"compressed copy isolation");
        destination.SetPixel(0,0,new(0,0,0,1));
        check(destination.format==TextureFormat.RGBA32 && destination.GetRawTextureData<byte>()[0]==0,
            "pixel edits invalidate encoded blocks");
        var raw=destination.GetRawTextureData<byte>();
        var view=raw.GetSubArray(4,8).Reinterpret<UnityEngine.Color32>(1);
        view[1]=new(1,2,3,4);
        check(raw[10]==3 && destination.GetPixels32()[2].a==4,"native readback updates the texture through a slice");
        raw[4]=37;
        check(view[0].r==37,"native slice observes shared texture storage");
        foreach(var format in new[]{TextureFormat.DXT1,TextureFormat.DXT5,TextureFormat.BC7,
            TextureFormat.ASTC_4x4,TextureFormat.ASTC_5x5,TextureFormat.ASTC_6x6,TextureFormat.ASTC_8x8,
            TextureFormat.ASTC_10x10,TextureFormat.ASTC_12x12,TextureFormat.ASTC_RGBA_6x6,TextureFormat.BC6H,
            TextureFormat.ASTC_HDR_4x4,TextureFormat.ASTC_HDR_5x5,TextureFormat.ASTC_HDR_6x6,
            TextureFormat.ASTC_HDR_8x8,TextureFormat.ASTC_HDR_10x10,TextureFormat.ASTC_HDR_12x12})
        {
            var tex=new UnityEngine.Texture2D(11,9,TextureFormat.RGBA32,2,false);
            tex.SetPixels32(Enumerable.Repeat(new UnityEngine.Color32(255,0,0,255),99).ToArray());
            tex.SetPixels32(Enumerable.Repeat(new UnityEngine.Color32(0,0,255,255),20).ToArray(),1);
            tex.Apply(false);
            UnityEditor.EditorUtility.CompressTexture(tex,format,UnityEditor.TextureCompressionQuality.Normal);
            var packed=tex.GetRawTextureData<byte>();
            var decoded=MofuRun.TexturePixels.Decode(11,9,2,format,packed.ToArray());
            check(tex.format==format && decoded[0]>=248 && decoded[1]<=7 && decoded[2]<=7 &&
                decoded[^2]>=248 && decoded[^4]<=7 && decoded[^1]>=248,"Encode authored mips "+format);
        }
        // Cross-check the bundle encoder using independent BC/ASTC decoders.
        var plain=Enumerable.Repeat(new UnityEngine.Color32(48,136,80,73),35).ToArray();
        foreach(var format in new[]{TextureFormat.DXT3,TextureFormat.DXT5,TextureFormat.BC4,TextureFormat.BC5,
                TextureFormat.BC7,TextureFormat.ASTC_5x5,TextureFormat.ASTC_10x10})
        {
            var bytes=MofuRun.TexturePixels.Encode(7,5,1,format,plain,true);
            var values=MofuRun.TexturePixels.Decode(7,5,1,format,bytes);
            int channels=format==TextureFormat.BC4 ? 1 : format==TextureFormat.BC5 ? 2 : 4;
            byte[] expected=[48,136,80,73];
            for(int i=0;i<35;i++)for(int c=0;c<channels;c++)
                check(Math.Abs(values[4*i+c]-expected[c])<=10,"block and edge channels "+format);
        }
        var yuv=MofuRun.TexturePixels.Decode(2,1,1,TextureFormat.YUY2,[16,128,235,128]);
        check(yuv.SequenceEqual(new byte[]{0,0,0,255,255,255,255,255}),"YUY2 pairs");
        foreach(var i in Enumerable.Range(48,12))
        {
            int blockSize=new[]{4,5,6,8,10,12}[i%6];
            byte[] data=[..Block(55,33,0,255),..Block(0,10,0,0),..Block(40,10,221,13)];
            int width=blockSize+1;
            var pixels=MofuRun.TexturePixels.Decode(width,3,2,(TextureFormat)i,data);
            check(pixels.Length==(width*3+width/2)*4 && pixels[0]==55 && pixels[1]==33 &&
                pixels[4*width-1]==0 && pixels[4*width]==55 && pixels[^2]==221 && pixels[^1]==13,
                "ASTC partial blocks and mips "+i);
            try
            {
                MofuRun.TexturePixels.Decode(width,3,2,(TextureFormat)i,data[..^1]);
                check(false,"accepted truncated ASTC mip");
            }
            catch(InvalidDataException){}
        }
        var mips=MofuRun.TexturePixels.Decode(2,2,2,TextureFormat.DXT1,[0,248,0,0,0,0,0,0,31,0,0,0,0,0,0,0]);
        check(mips.Length==20 && mips[0]==255&&mips[18]==255,"independent compressed mip blocks");
    }
}
