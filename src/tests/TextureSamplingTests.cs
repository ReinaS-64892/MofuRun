using System;
using System.Linq;
using System.IO;
using Unilacrum;
using N=System.Numerics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

internal static class TextureSamplingTests
{
    internal static void Verify(Action<bool,string> check)
    {
        Color32 clear=new(0,0,0,0),white=new(255,255,255,255);
        var imported=new Texture2D(2,1,TextureFormat.RGBA32,2,false,defer:true);
        imported.AdoptPixels([1,2,3,4,5,6,7,8,9,10,11,12]);
        var snapshot=imported.SnapshotPixels();
        var sceneImage=new SceneDocument().AddFrozenTexture("sample","sample",2,1,snapshot,2);
        check(imported.isReadable && imported.GetPixels32(1).Single().r==9 &&
            ReferenceEquals(snapshot,imported.SnapshotPixels()),"read-only mip access preserves shared storage");
        var borrowed=imported.GetRawTextureData<byte>();
        borrowed[0]=42;
        imported.SetPixels32([white],1);
        check(imported.GetPixels32()[0].r==42 && sceneImage.Rgba32[0]==1 && sceneImage.Rgba32[8]==9,
            "mutable native access detaches all imported mips");
        foreach(bool linear in new[]{true,false})
        {
            var image=new Texture2D(2,2,TextureFormat.RGBA32,true,linear);
            image.SetPixels32([clear,white,white,clear]);
            image.Apply();
            byte midpoint=linear ? (byte)128 : (byte)188;
            var expected=new Color32(midpoint,midpoint,midpoint,128);
            check(image.GetPixels32(1).Single()==expected,"mip filtering in linear light");
            var target=new RenderTexture(1,1,0,image.graphicsFormat);
            Graphics.Blit(image,target);
            check(target.pixels.Single()==expected,"bilinear interpolation in linear light");
            var raw=new RenderTexture(1,1,0,GraphicsFormat.R8G8B8A8_UNorm);
            Graphics.Blit(image,raw);
            check(raw.pixels.Single()==new Color32(128,128,128,128),"linear target encoding");
            image.SetPixelData([1,2,3,4],1);
            image.Apply(false);
            check(image.GetPixels32(1).Single()==new Color32(1,2,3,4) && image.GetPixels32()[1]==white,
                "update one mip without regeneration");
        }

        VerifyPrecision(check);
        QuestToolsBakingTests.Verify(check);
        VerifyMenuIcon(check);
        foreach(var (width,height) in new[]{(1,5),(5,1),(3,3),(7,5)})
        {
            var odd=new Texture2D(width,height,TextureFormat.RGBA32,true,true);
            odd.SetPixel(width-1,height-1,Color.white);
            odd.Apply();
            byte last=odd.GetPixels32(odd.mipmapCount-1).Single().a;
            check(Math.Abs(last-255f/(width*height))<=1,"preserve fractional edge coverage "+width+"x"+height);
            if(width*height==5)
                check(odd.GetPixels32(1).Select(p=>p.r).SequenceEqual(new byte[]{0,102}),"fractional mip footprint");
        }
    }

    static void VerifyPrecision(Action<bool,string> check)
    {
        foreach(var format in new[]{TextureFormat.RGBA64,TextureFormat.RGBAHalf,TextureFormat.RGBAFloat})
        {
            var texture=new Texture2D(1,1,format,false,true);
            // Just above TTT's threshold. Quantizing to 8 bits would drop below it.
            texture.SetPixel(0,0,new(0,0,0,.9901f));
            check(!net.rs64.TexTransTool.TextureCompressionData.HasAlphaChannel(texture).GetResult(),
                "TTT reads native alpha above its threshold "+format);
            texture.SetPixel(0,0,new(0,0,0,.98f));
            check(net.rs64.TexTransTool.TextureCompressionData.HasAlphaChannel(texture).GetResult(),
                "TTT reads native alpha below its threshold "+format);
        }
        var image=new Texture2D(2,1,TextureFormat.RGBAFloat,true,true);
        image.SetPixelData(new float[]{99,-2,.1234567f,8,1,6,0,4,1},0,1);
        var raw=image.GetRawTextureData<float>();
        var mip=image.GetPixelData<Color>(1);
        mip[0]=new(9,8,7,6);
        image.Apply(false);
        check(raw.Length==12 && raw[8]==9 && image.GetPixel(0,0).g==.1234567f &&
            image.GetPixelBilinear(.5f,.5f).b==6,"typed mip views preserve float samples");
        var bits=image.GetRawTextureData<uint>();
        bits[6]=0x7fc01234;
        image.SetPixel(0,0,new(-2,.1234567f,8,1));
        image.Apply(false);
        check(bits[6]==0x7fc01234 && BitConverter.ToUInt32(image.GetRawTextureData(),24)==bits[6],
            "editing one float pixel leaves other raw bit patterns intact");
        raw[6]=4;
        var previous=RenderTexture.active;
        try
        {
            var target=RenderTexture.active=new RenderTexture(2,1,0,image.graphicsFormat);
            Graphics.Blit(image,target);
            var readback=new Texture2D(2,1,TextureFormat.RGBAFloat,false,true);
            readback.ReadPixels(new Rect(0,0,2,1),0,0);
            check(readback.GetRawTextureData<float>().SequenceEqual(raw.Take(8)),"float atlas blit and readback");
        }
        finally { RenderTexture.active=previous; }
        raw[0]=-4;
        image.Apply();
        check(mip[0].r==1 && mip[0].b==6 && image.GetPixels32()[0].r==0,"unclipped mip generation");
        var copy=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
        Graphics.CopyTexture(image,0,1,copy,0,0);
        raw[8]=2;
        check(copy.GetPixel(0,0).r==1 && image.GetPixels(1)[0].r==2,"float mip copy isolation");
        foreach(var format in new[]{TextureFormat.R16,TextureFormat.RG32,TextureFormat.RGB48,TextureFormat.RGBA64,
            TextureFormat.RHalf,TextureFormat.RGHalf,TextureFormat.RGBAHalf,TextureFormat.RFloat,TextureFormat.RGFloat})
        {
            var t=new Texture2D(1,1,format,false,true);
            t.SetPixel(0,0,new(.1234567f,2,-1,1));
            var bytes=t.GetRawTextureData();
            var clone=new Texture2D(1,1,format,false,true);
            clone.LoadRawTextureData(t.GetRawTextureData<byte>());
            check(clone.format==format && Math.Abs(clone.GetPixel(0,0).r-.1234567f)<.00005f &&
                clone.GetPixelData<byte>(0).SequenceEqual(bytes),"native color write "+format);
        }
    }

    static void VerifyMenuIcon(Action<bool,string> check)
    {
        var source=new Texture2D(331,275);
        var random=new System.Random(91);
        random.NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(source.pixels.AsSpan()));
        var target=new RenderTexture(256,192,0,RenderTextureFormat.ARGB32);
        var icon=new Texture2D(256,192);
        var reference=new Texture2D(256,192);
        string workers=Environment.GetEnvironmentVariable("MFR_IMPORT_WORKERS");
        var active=RenderTexture.active;
        try
        {
            RenderTexture.active=target;
            Environment.SetEnvironmentVariable("MFR_IMPORT_WORKERS","1");
            Graphics.Blit(source,target);
            reference.SetPixels32(target.pixels);
            reference.Apply();
            Array.Clear(target.pixels);
            Environment.SetEnvironmentVariable("MFR_IMPORT_WORKERS","4");
            Graphics.Blit(source,target);
            var bounds=new Rect(0,0,256,192);
            icon.ReadPixels(bounds,0,0);
            check(icon.ReadPixelsSpan.SequenceEqual(reference.ReadPixelsSpan),"parallel menu icon and mip chain");
            icon.Apply();
            check(icon.ReadPixelsSpan.SequenceEqual(reference.ReadPixelsSpan),"repeated menu icon Apply");
            using(var work=new MofuRun.TextureWork())
            {
                var tmp=RenderTexture.GetTemporary(256,192,0,RenderTextureFormat.ARGB32);
                var result=new Texture2D(256,192);
                Graphics.Blit(source,tmp);
                Array.Clear(source.pixels);
                source.filterMode=FilterMode.Point;
                RenderTexture.active=tmp;
                result.ReadPixels(bounds,0,0);
                result.Apply();
                RenderTexture.active=target;
                RenderTexture.ReleaseTemporary(tmp);
                check(result.pendingPixels!=null,"icon readback stays queued through Apply and release");
                check(result.ReadPixelsSpan.SequenceEqual(reference.ReadPixelsSpan) && result.pendingPixels==null,
                    "deferred icon observes blit-time pixels and sampler state");
            }
            Array.Clear(target.pixels);
            icon.ReadPixels(bounds,0,0,false);
            icon.Apply();
            check(icon.GetPixels32(icon.mipmapCount-1).Single()==default,"deferred mip update after readback");
            var raw=icon.GetRawTextureData<Color32>();
            icon.ReadPixels(bounds,0,0);
            raw[0]=new Color32(255,255,255,255);
            icon.Apply();
            check(icon.GetPixels32(1)[0].a==64,"borrowed array edits survive repeated readback");
        }
        finally
        {
            RenderTexture.active=active;
            Environment.SetEnvironmentVariable("MFR_IMPORT_WORKERS",workers);
        }
    }

    internal static void WriteHdr(string path,string guid)
    {
        File.WriteAllText(path+".meta","guid: "+guid+"\nTextureImporter:\n  textureShape: 2\n  generateCubemap: 6\n  mipmaps: {enableMipMap: 1, sRGBTexture: 1}\n");
        using(var file=File.Create(path))
        {
            // Radiance RLE, odd width, bright red upper hemisphere and dim lower hemisphere.
            file.Write("#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 4 +X 9\n"u8);
            for(int row=0;row<4;row++)file.Write([2,2,0,9,137,128,137,0,137,0,137,(byte)(row<2?131:128)]);
        }
    }

    // One scanline of uncompressed OpenEXR under both native and legacy extensions.
    static void Exr(string directory,Action<bool,string> check,string extension)
    {
        string guid=extension==".hdr"?"45454545454545454545454545454545":"56565656565656565656565656565656";
        string path=Path.Combine(directory,"bright"+extension);
        File.WriteAllText(path+".meta","guid: "+guid+"\nTextureImporter:\n  textureShape: 2\n  generateCubemap: 6\n  cubemapConvolution: 0\n  sRGBTexture: 1\n");
        using(var w=new BinaryWriter(File.Create(path)))
        {
            w.Write(20000630);w.Write(2);
            w.Write("channels\0chlist\0"u8);w.Write(55);
            foreach(char channel in "BGR")
            {
                w.Write(channel);w.Write((byte)0);w.Write(2);w.Write(0);w.Write(1);w.Write(1);
            }
            w.Write((byte)0);
            w.Write("compression\0compression\0"u8);w.Write(1);w.Write((byte)0);
            w.Write("dataWindow\0box2i\0"u8);w.Write(16);w.Write(0);w.Write(0);w.Write(1);w.Write(0);
            w.Write("displayWindow\0box2i\0"u8);w.Write(16);w.Write(0);w.Write(0);w.Write(1);w.Write(0);
            w.Write("lineOrder\0lineOrder\0"u8);w.Write(1);w.Write((byte)0);
            w.Write("pixelAspectRatio\0float\0"u8);w.Write(4);w.Write(1f);
            w.Write("screenWindowCenter\0v2f\0"u8);w.Write(8);w.Write(0L);
            w.Write("screenWindowWidth\0float\0"u8);w.Write(4);w.Write(1f);w.Write((byte)0);
            w.Write(w.BaseStream.Position+8);w.Write(0);w.Write(24);
            w.Write(0f);w.Write(0f);w.Write(0f);w.Write(0f);w.Write(3f);w.Write(100000f);
        }
        var scene=new SceneDocument();
        scene.CreateGameObject("Avatar");
        var binding=new MofuRun.SceneBinding(scene,directory);
        var texture=binding.LoadTexture(guid,8900000);
        var data=binding.Scene.Roots.Single().Snapshots["AvatarTexture."+guid+":8900000"]["rgbaHalf"].GetValue<ReadOnlyMemory<byte>>().Span;
        check(!texture.isDataSRGB && texture.format==TextureFormat.RGBAFloat &&
            texture.GetPixel(1,0).r==100000 && BitConverter.ToHalf(data)==(Half)3 && BitConverter.ToHalf(data[8..])==Half.MaxValue,
            "OpenEXR keeps float highlights and a separate half-precision bundle preview");
    }

    static void PrecisionImport(string directory,Action<bool,string> check)
    {
        const string png="cc13456789abcdef0123456789abcde0",psd="cc13456789abcdef0123456789abcde1";
        var path=Path.Combine(directory,"precise.png");
        File.WriteAllBytes(path,Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABEAYAAABPhRjKAAAAEUlEQVR4nGMQMll9loHx/38ADQgDvjXNIhgAAAAASUVORK5CYII="));
        File.WriteAllText(path+".meta",$"guid: {png}\nTextureImporter:\n  isReadable: 1\n");
        path=Path.Combine(directory,"precise.psd");
        File.WriteAllBytes(path,Convert.FromHexString("3842505300010000000000000003000000010000000100200003"+
            "0000000000000000000000000000"+"3F800001C000000040800000"));
        File.WriteAllText(path+".meta",$"guid: {psd}\nTextureImporter:\n  textureFormat: 20\n  isReadable: 1\n");
        var scene=new SceneDocument();
        scene.CreateGameObject("Avatar");
        var binding=new MofuRun.SceneBinding(scene,directory);
        var image=binding.LoadTexture(png);
        check(image.format==TextureFormat.RGBA64 && image.GetRawTextureData<ushort>().SequenceEqual(
            new ushort[]{0x1234,0xabcd,1,65535}),"16-bit PNG keeps the low bytes");
        var composite=binding.LoadTexture(psd);
        var values=composite.GetPixelData<float>(0);
        check(composite.format==TextureFormat.RGBAFloat && values.SequenceEqual(new[]{float.BitIncrement(1),-2,4,1}),
            "32-bit PSD composite keeps float channels");
        values[1]=.5f;
        binding.CommitTexturePixels();
        using var stream=new MemoryStream();
        ScenePackage.Write(stream,binding.Scene);
        stream.Position=0;
        var saved=ScenePackage.Read(stream);
        var restored=new MofuRun.SceneBinding(saved).LoadTexture(psd);
        check(restored.GetRawTextureData().SequenceEqual(composite.GetRawTextureData()) &&
            saved.Textures[psd].Rgba32[1]==128,"native view edit updates both the saved data and preview");
    }

    static void CubeLayouts(string directory,Action<bool,string> check)
    {
        const string guid="89123456789abcdef0123456789abcde";
        var path=Path.Combine(directory,"layout.tga");
        void Input(int width,int height)
        {
            File.WriteAllBytes(path,[0,0,2,0,0,0,0,0,0,0,0,0,(byte)width,0,(byte)height,0,32,8,
                ..Enumerable.Repeat((byte)255,width*height*4)]);
        }
        void Meta(int shape,int mode,int limit=128)=>File.WriteAllText(path+".meta",
            $"guid: {guid}\nTextureImporter:\n  textureShape: {shape}\n  generateCubemap: {mode}\n  maxTextureSize: {limit}\n  textureCompression: 0\n");
        MofuRun.SceneBinding Bind()
        {
            var scene=new SceneDocument();
            scene.CreateGameObject("Avatar");
            return new MofuRun.SceneBinding(scene,directory);
        }
        void Reject(MofuRun.SceneBinding binding)
        {
            try { binding.LoadTexture(guid,8900000); }
            catch(InvalidDataException e) when(e.Message.Contains("Unsupported cubemap")) { return; }
            throw new Exception("Unexpected cubemap import");
        }
        foreach(var (w,h) in new[]{(32,24),(24,32),(48,8),(8,48),(16,8),(16,16)})
        {
            Input(w,h);
            Meta(1,6);
            var flat=Bind();
            check(flat.LoadTexture(guid).width==w,"Non-cube texture retains its original layout");
            Reject(flat);
            Meta(2,6);
            var auto=Bind();
            var cube=auto.LoadTexture(guid,8900000);
            check(cube.width==w && cube.height==h,"Automatic cubemap layout "+w+"x"+h);
            using var stream=new MemoryStream();
            ScenePackage.Write(stream,auto.Scene);
            stream.Position=0;
            var saved=ScenePackage.Read(stream);
            var settings=saved.Roots.Single().Snapshots["AvatarTexture."+cube.Id];
            var packed=Unilacrum.AssetBundle.PrefabBundleWriter.PackTexture(saved.Textures[cube.Id],settings,null);
            check(packed.Data.Length==6*8*8*4,"Six 8x8 faces after .ulac round trip");
            Meta(1,6);
            Reject(auto);
            Meta(2,5);
            if(w==16)Reject(Bind());
            else check(Bind().LoadTexture(guid,8900000).width==w,"Explicit six-face layout");
        }
        Input(32,32);
        Meta(2,2);
        check(Bind().LoadTexture(guid,8900000).height==16,"Explicit latitude-longitude overrides square auto mapping");
        Input(32,16);
        Meta(2,1);
        check(Bind().LoadTexture(guid,8900000).height==32,"Explicit sphere overrides panorama aspect ratio");
        Input(80,60);
        Meta(2,5,16);
        var cross=Bind().LoadTexture(guid,8900000);
        check(cross.width==64 && cross.height==48,"Limit the face size without distorting a cross");
        Meta(2,0);
        Reject(Bind());
    }

    static void HdrFormats(string directory,Action<bool,string> check)
    {
        const string guid="34343434343434343434343434343434";
        string path=Path.Combine(directory,"radiance.hdr");
        using(var file=File.Create(path))
        {
            file.Write("#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 16 +X 16\n"u8);
            for(int y=0;y<16;y++)file.Write([2,2,0,16,144,128,144,16,144,64,144,131]);
        }
        MofuRun.SceneBinding Import(int compression,int format=-1)
        {
            File.WriteAllText(path+".meta",$$"""
                guid: {{guid}}
                TextureImporter:
                  textureFormat: 1
                  mipmaps: {enableMipMap: 1, sRGBTexture: 0}
                  platformSettings:
                  - {buildTarget: DefaultTexturePlatform, textureFormat: -1, textureCompression: {{compression}}}
                  - {buildTarget: Standalone, overridden: {{(format<0?0:1)}}, textureFormat: {{format}}}
                """);
            var scene=new SceneDocument();
            scene.CreateGameObject("Avatar");
            return new MofuRun.SceneBinding(scene,directory);
        }
        var binding=Import(1);
        var image=binding.LoadTexture(guid);
        var raw=image.GetRawTextureData();
        check(image.format==TextureFormat.BC6H && image.graphicsFormat==GraphicsFormat.RGB_BC6H_UFloat &&
            raw.Length==368 && image.GetPixelData<byte>(4).Length==16 &&
            Math.Abs(image.GetPixel(0,0).r-4)<.1f && Math.Abs(image.GetPixels(4).Single().r-4)<.1f,
            "Standalone HDR auto compression keeps HDR in all BC6H mips");
        using var stream=new MemoryStream();
        ScenePackage.Write(stream,binding.Scene);
        stream.Position=0;
        var scene=ScenePackage.Read(stream);
        var restored=new MofuRun.SceneBinding(scene).LoadTexture(guid);
        check(restored.format==TextureFormat.BC6H && restored.GetRawTextureData().SequenceEqual(raw) &&
            BitConverter.ToSingle(scene.Roots.Single().Snapshots["AvatarTexture."+guid]["sourceFloat"].GetValue<ReadOnlyMemory<byte>>().Span)==4,
            "BC6H blocks and the full precision source survive .ulac");
        check(Import(0,24).LoadTexture(guid).GetRawTextureData().SequenceEqual(raw) &&
            Import(0).LoadTexture(guid).format==TextureFormat.RGBAHalf &&
            Import(1,17).LoadTexture(guid).format==TextureFormat.RGBAHalf &&
            Import(1,20).LoadTexture(guid).format==TextureFormat.RGBAFloat,"Standalone HDR format overrides");
        var previous=UnityEditor.EditorUserBuildSettings.activeBuildTarget;
        try
        {
            foreach(var mobile in new[]{UnityEditor.BuildTarget.Android,UnityEditor.BuildTarget.iOS})
            {
                UnityEditor.EditorUserBuildSettings.activeBuildTarget=mobile;
                check(Import(1,24).LoadTexture(guid).format==TextureFormat.RGBAFloat,
                    "Standalone BC6H override does not affect "+mobile);
            }
        }
        finally { UnityEditor.EditorUserBuildSettings.activeBuildTarget=previous; }
    }

    static void HdrDimensions(string directory,Action<bool,string> check)
    {
        const string guid="35353535353535353535353535353535";
        string path=Path.Combine(directory,"dimensions.hdr");
        Texture2D Load(int w,bool mips,int format=-1,string platform="Standalone",int npot=0)
        {
            using(var file=File.Create(path))
            {
                file.Write(System.Text.Encoding.ASCII.GetBytes($"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 8 +X {w}\n"));
                byte run=(byte)(128+w);
                for(int y=0;y<8;y++)file.Write([2,2,0,(byte)w,run,128,run,16,run,64,run,131]);
            }
            File.WriteAllText(path+".meta",$$"""
                guid: {{guid}}
                TextureImporter:
                  nPOTScale: {{npot}}
                  mipmaps: {enableMipMap: {{(mips?1:0)}} }
                  platformSettings:
                  - {buildTarget: {{platform}}, overridden: 1, textureFormat: {{format}} }
                """);
            var scene=new SceneDocument();
            scene.CreateGameObject("Avatar");
            var binding=new MofuRun.SceneBinding(scene,directory);
            var texture=binding.LoadTexture(guid);
            using var stream=new MemoryStream();
            ScenePackage.Write(stream,scene);
            stream.Position=0;
            var saved=ScenePackage.Read(stream);
            var restored=new MofuRun.SceneBinding(saved).LoadTexture(guid);
            check(restored.format==texture.format && restored.GetRawTextureData().SequenceEqual(texture.GetRawTextureData()),
                "HDR format and bytes survive scene round trip "+texture.format);
            return restored;
        }
        var rgb=Load(12,true);
        check(rgb.format==TextureFormat.RGB24 && rgb.GetRawTextureData().Length==381 &&
            rgb.GetPixel(0,0)==(Color)new Color32(255,128,255,255) && Load(12,true,24).format==TextureFormat.RGB24 &&
            Load(12,false).format==TextureFormat.BC6H && Load(13,false).format==TextureFormat.RGB24 &&
            Load(13,true,npot:1).format==TextureFormat.BC6H,"BC6H checks dimensions after NPOT scaling and mip selection");
        var previous=UnityEditor.EditorUserBuildSettings.activeBuildTarget;
        try
        {
            foreach(var mobile in new[]{UnityEditor.BuildTarget.Android,UnityEditor.BuildTarget.iOS})
            {
                UnityEditor.EditorUserBuildSettings.activeBuildTarget=mobile;
                string platform=mobile.ToString();
                check(Load(12,true,68,platform).format==TextureFormat.RGBA32,"ASTC HDR mip fallback "+mobile);
                if(!Unilacrum.AssetBundle.TextureBlockEncoder.NativeHdrAvailable)continue;
                var image=Load(16,true,68,platform);
                check(image.format==TextureFormat.ASTC_HDR_6x6 && image.GetRawTextureData().Length==176 &&
                    image.GetPixel(0,0).r==4 && image.GetPixels(4).Single().b==2 &&
                    Load(13,false,68,platform).GetRawTextureData().Length==96,"ASTC HDR mip chain and partial blocks "+mobile);
            }
        }
        finally { UnityEditor.EditorUserBuildSettings.activeBuildTarget=previous; }
    }

    static void Hdr(string directory,Action<bool,string> check)
    {
        const string guid="33333333333333333333333333333333";
        WriteHdr(Path.Combine(directory,"sky.hdr"),guid);
        var scene=new SceneDocument();
        scene.CreateGameObject("Avatar");
        var binding=new MofuRun.SceneBinding(scene,directory);
        var image=binding.LoadTexture(guid,8900000);
        var id=guid+":8900000";
        var settings=binding.Scene.Roots.Single().Snapshots["AvatarTexture."+id];
        var half=settings["rgbaHalf"].GetValue<ReadOnlyMemory<byte>>().Span;
        check(settings.TypeName=="Cubemap" && image.width==8 && image.height==4 && !image.isDataSRGB &&
            BitConverter.ToHalf(half)==(Half).5f && BitConverter.ToHalf(half[(8*3*8)..])==(Half)4 &&
            BitConverter.ToHalf(half[^8..])==(Half)2.25f && binding.LoadTexture(guid,8900000)==image,
            "HDR panorama keeps radiance, flips rows and filters mips in linear space");
        var flat=binding.LoadTexture(guid);
        check(flat!=image && !flat.isDataSRGB && flat.width==9,"A two-dimensional HDR view stays separate");
    }

    internal static void VerifyImport(Func<SceneDocument,bool,string[],SceneDocument> run,Action<bool,string> check,string directory)
    {
        using(var metadata=new MemoryStream("fileFormatVersion: 2\nguid: 1234567890abcdef1234567890abcdef\n  TextureImporter:\n  maxTextureSize: 512\n"u8.ToArray()))
            check(MofuRun.SceneBinding.ImporterMetadata(metadata).Documents.Single().RootNode["TextureImporter"]["maxTextureSize"].ToString()=="512",
                "Repair only a misplaced TextureImporter header");
        ImageImportTests.Verify(directory,check);
        PrecisionImport(directory,check);
        CubeLayouts(directory,check);
        Hdr(directory,check);
        HdrFormats(directory,check);
        HdrDimensions(directory,check);
        Exr(directory,check,".hdr");
        Exr(directory,check,".exr");
        const string texture="78147814781478147814781478147814";
        const string material="43524352435243524352435243524352";
        var image=Path.Combine(directory,"jacket.tga");
        var mat=Path.Combine(directory,"jacket.mat");
        byte[] header=[0,0,2,0,0,0,0,0,0,0,0,0, 130,0,70,0,32,8];
        byte[] pixel=[30,20,10,40];
        File.WriteAllBytes(image,[..header,..Enumerable.Repeat(pixel,130*70).SelectMany(p=>p)]);
        File.WriteAllText(mat+".meta","guid: "+material+"\n");
        File.WriteAllText(mat,$$"""
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!21 &2100000
            Material:
              m_Shader: {fileID: 46, guid: 0000000000000000f000000000000000, type: 0}
              m_SavedProperties:
                m_TexEnvs:
                - _MainTex:
                    m_Texture: {fileID: 2800000, guid: {{texture}}, type: 3}
                    m_Scale: {x: 1, y: 1}
                    m_Offset: {x: 0, y: 0}
            """);
        var input=new SceneDocument();
        var body=input.CreateGameObject("Root").CreateChild("Body");
        input.AddMesh("mesh",[N.Vector3.Zero,N.Vector3.UnitX,N.Vector3.UnitY],[0,1,2]);
        input.AddExternalMaterial("coat",material,2100000);
        body.MeshId="mesh";
        body.MaterialId="coat";

        void Meta(int npot,int alpha,int swizzle)=>File.WriteAllText(image+".meta",$$"""
            guid: {{texture}}
            TextureImporter:
              maxTextureSize: 2048
              mipmaps: {sRGBTexture: 1, enableMipMap: 1}
              textureType: 1
              bumpmap: {flipGreenChannel: 1}
              nPOTScale: {{npot}}
              alphaUsage: {{alpha}}
              swizzle: {{swizzle}}
              platformSettings:
              - {buildTarget: iPhone, maxTextureSize: 32, overridden: 1}
              - {buildTarget: DefaultTexturePlatform, maxTextureSize: 128, overridden: 0}
              - {buildTarget: Android, maxTextureSize: 64, overridden: 1}
              - {buildTarget: Standalone, maxTextureSize: 32, overridden: 0}
            """);
        Meta(1,2,0x03000502);
        {
            var empty=new SceneDocument();
            empty.CreateGameObject("Root");
            var binding=new MofuRun.SceneBinding(empty,directory);
            var before=binding.LoadTexture(texture);
            binding.PruneReplacedResources();
            check(!binding.Scene.Textures.ContainsKey(texture),"Discard unused image before shader compilation");
            var after=binding.LoadTexture(texture);
            check(after.width==before.width && binding.Scene.Textures.Count==1 &&
                binding.Scene.Roots.Single().Snapshots.ContainsKey("AvatarTexture."+texture) &&
                binding.LoadTexture(texture)==after,"Reimport pruned image once for a late shader reference");
        }
        foreach(var (target,expected) in new[]{("pc",128),("android",64),("ios",32)})
        {
            var result=run(input,true,["--assets",directory,"--build-target",target]);
            var decoded=run(result,true,[]).Textures[texture];
            check(decoded.Width==expected && decoded.Height==expected/2 && decoded.Linear &&
                decoded.Rgba32[..4].SequenceEqual(new byte[]{30,20,10,20}),"target texture override, normal flip and swizzle "+target);
        }
        Meta(0,0,0x03020100);
        var unchanged=run(input,true,["--assets",directory]).Textures[texture];
        check(unchanged.Width==128 && unchanged.Height==69 && unchanged.Rgba32[..4].SequenceEqual(new byte[]{10,235,30,255}),
            "preserve aspect ratio when limiting an NPOT texture");
        const string second="13271327132713271327132713271327";
        string other=Path.Combine(directory,"other.tga");
        File.WriteAllText(other+".meta",File.ReadAllText(image+".meta").Replace(texture,second));
        File.Copy(image,other);
        File.WriteAllText(mat,File.ReadAllText(mat)+$$"""

                - _EmissionMap:
                    m_Texture: {fileID: 2800000, guid: {{second}}, type: 3}
            """);
        var pair=run(input,true,["--assets",directory]);
        check(pair.Textures[second].Rgba32.SequenceEqual(unchanged.Rgba32),"same pixels under distinct texture GUIDs");
        File.WriteAllBytes(other,[..header,..Enumerable.Repeat(new byte[]{20,30,40,50},130*70).SelectMany(p=>p)]);
        var changed=run(input,true,["--assets",directory]);
        check(changed.Textures[second].Rgba32[..4].SequenceEqual(new byte[]{40,225,20,255}) &&
            changed.Textures[texture].Rgba32.SequenceEqual(unchanged.Rgba32),"only changed image reimported");
        Meta(2,1,0x09080808);
        var larger=run(input,true,["--assets",directory]).Textures[texture];
        check(larger.Rgba32[..4].SequenceEqual(new byte[]{0,0,0,255}),"constant swizzle channels");
    }
}
