// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MofuRun;
using Unilacrum;
using UnityEngine;

internal static class ImageImportTests
{
    internal static void Verify(string directory,Action<bool,string> check)
    {
        int next=0;
        string Add(string ext,byte[] data,int format=-1)
        {
            string id=(++next).ToString("x32");
            string path=Path.Combine(directory,"additional"+next+ext);
            File.WriteAllBytes(path,data);
            File.WriteAllText(path+".meta",$"guid: {id}\nTextureImporter:\n  isReadable: 1\n  textureShape: 1\n  textureFormat: {format}\n");
            return id;
        }
        // Two 2x2 GIF frames, red followed by blue.
        string gif=Add(".gif",Convert.FromBase64String(
            "R0lGODdhAgACAIEAAP8AAAAAAAAAAAAAACwAAAAAAgACAAAIBgABCAQQEAAh+QQBAAABACwAAAAAAgACAIEAAP8AAAAAAAAAAAAIBgABCAQQEAA7"));
        // QuickDraw DirectBitsRect, solid red, 8x4.
        var pict=Convert.FromBase64String(
            "AgAAAAAAAAQACAARAv8MAP/+AAAASAAAAEgAAAAAAAAABAAIAAAAAAABAAoAAAAAAAQACACaAAAA/4AgAAAAAAAEAAgAAAAEAAAAAABIAAAASAAAABAAIAADAAgAAAAAAAAAAAAAAAAAAAAAAAQACAAAAAAABAAIAEAE+f/xAAT5//EABPn/8QAE+f/xAAD/");
        string[] pictures=[Add(".pict",[..new byte[512],..pict]),Add(".pic",pict),Add(".pct",pict)];
        // Little-endian TIFF, one strip of 2x2 grayscale samples.
        string tif=Add(".tif",Convert.FromBase64String(
            "SUkqAAgAAAAKAAABBAABAAAAAgAAAAEBBAABAAAAAgAAAAIBAwABAAAAEAAAAAMBAwABAAAAAQAAAAYBAwABAAAAAQAAABEBBAABAAAAhgAAABUBAwABAAAAAQAAABYBBAABAAAAAgAAABcBBAABAAAACAAAAFMBAwABAAAAAQAAAAAAAAARAOkA/v8BgA=="));
        string tiff=Add(".tiff",Convert.FromBase64String(
            "SUkqAAgAAAAKAAABBAABAAAAAgAAAAEBBAABAAAAAgAAAAIBAwABAAAAIAAAAAMBAwABAAAAAQAAAAYBAwABAAAAAQAAABEBBAABAAAAhgAAABUBAwABAAAAAQAAABYBBAABAAAAAgAAABcBBAABAAAAEAAAAFMBAwABAAAAAwAAAAAAAAAAUMNHAABAwAEAgD8AAAA/"),20);
        // Word-aligned 1-bit ILBM with two palette entries and a ByteRun1 literal.
        string ilbm=Add(".iff",Convert.FromHexString("464F524D0000003A494C424D"+
            "424D4844000000140002000100000000010001000000010100020001"+
            "434D415000000006000000FF0000"+"424F44590000000301800000"));
        string maya=Add(".iff",Convert.FromHexString("464F52340000004843494D47"+
            "5442484400000018000000010000000100010001000000030001000100000000"+
            "464F52340000001C54424D50"+"52474241000000100000000000000000FFFF0000ABCD1234"));
        // A single HALF luminance channel, including a negative value.
        byte[] exr=Convert.FromBase64String(
            "di8xAQIAAABjaGFubmVscwBjaGxpc3QAEwAAAFkAAQAAAAAAAAABAAAAAQAAAABjb21wcmVzc2lvbgBjb21wcmVzc2lvbgABAAAA"+
            "AGRhdGFXaW5kb3cAYm94MmkAEAAAAAAAAAAAAAAAAQAAAAAAAABkaXNwbGF5V2luZG93AGJveDJpABAAAAAAAAAAAAAAAAEAAAAA"+
            "AAAAbGluZU9yZGVyAGxpbmVPcmRlcgABAAAAAHBpeGVsQXNwZWN0UmF0aW8AZmxvYXQABAAAAAAAgD9zY3JlZW5XaW5kb3dDZW50"+
            "ZXIAdjJmAAgAAAAAAAAAAAAAAHNjcmVlbldpbmRvd1dpZHRoAGZsb2F0AAQAAAAAAIA/AB0BAAAAAAAAAAAAAAQAAAAAQAC/");
        string half=Add(".exr",exr,17);
        using(var memory=new MemoryStream(exr))
        {
            var (w,h)=ExrImage.Header(memory,out var format);
            memory.Position=0;
            var samples=ExrImage.Read(memory,w,h,format);
            check(format==TextureFormat.RGBAHalf && BitConverter.ToHalf(samples,6)==(Half)1 &&
                BitConverter.ToHalf(samples,10)==(Half)(-1.75),"managed EXR grayscale and opaque alpha");
        }
        // A 64x64 FLOAT image converted with exrmaketiled -z zstd.
        // The signed data window starts at (-3,5). This codec requires OpenEXR 3.5.
        bool bundled=Directory.EnumerateFiles(AppContext.BaseDirectory,"*mofurun_openexr.*").Any();
        string tiled=bundled?Add(".exr",Convert.FromBase64String(
            "di8xAQICAABjaGFubmVscwBjaGxpc3QANwAAAEIAAgAAAAAAAAABAAAAAQAAAEcAAgAAAAAAAAABAAAAAQAAAFIAAgAAAAAAAAAB"+
            "AAAAAQAAAABjaHVua0NvdW50AGludAAEAAAAAQAAAGNvbXByZXNzaW9uAGNvbXByZXNzaW9uAAEAAAANZGF0YVdpbmRvdwBib3gy"+
            "aQAQAAAA/f///wUAAAA8AAAARAAAAGRpc3BsYXlXaW5kb3cAYm94MmkAEAAAAP3///8FAAAAPAAAAEQAAABsaW5lT3JkZXIAbGlu"+
            "ZU9yZGVyAAEAAAAAcGl4ZWxBc3BlY3RSYXRpbwBmbG9hdAAEAAAAAACAP3NjcmVlbldpbmRvd0NlbnRlcgB2MmYACAAAAAAAAAAA"+
            "AAAAc2NyZWVuV2luZG93V2lkdGgAZmxvYXQABAAAAAAAgD90aWxlcwB0aWxlZGVzYwAJAAAAQAAAAEAAAAAAdHlwZQBzdHJpbmcA"+
            "CgAAAHRpbGVkaW1hZ2UAjgEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAawAAAHpzdGQtZXhyAgAAAAEAAABTAAAAAAAAACi1L/1gCL9N"+
            "AgCoAMAAAf9QsABPAMM8gEMAR3h/CMA/EQA9b2h4AB7waR/whE/7Rpeo5w0NDwKk4NO+0SXqeUPDgwAp+LRvdIl63tDwIKejOAND")):null;
        var scene=new SceneDocument();
        scene.CreateGameObject("Avatar");
        var binding=new SceneBinding(scene,directory);
        Texture2D Load(string id)=>binding.LoadTexture(id);
        check(Load(half).format==TextureFormat.RGBAHalf && Load(half).GetPixel(1,0)==new Color(-1.75f,-1.75f,-1.75f,1),
            "HALF EXR luminance import");
        if(bundled)
        {
            var compressed=Load(tiled);
            var source=scene.Roots.Single().Snapshots["AvatarTexture."+tiled]["sourceFloat"].GetValue<ReadOnlyMemory<byte>>().Span;
            check(compressed.format==TextureFormat.BC6H && BitConverter.ToSingle(source)==float.BitIncrement(1) &&
                BitConverter.ToSingle(source[4..])==-2 && BitConverter.ToSingle(source[8..])==100000,
                "bundled Zstd EXR retains full precision before BC6H conversion");
        }
        else Console.Error.WriteLine("SKIP Zstd EXR (build-openexr.sh has not been run)");
        var red=new Color32(255,0,0,255);
        check(Load(gif).GetPixels32().All(p=>p==red),"GIF imports its first frame");
        foreach(var id in pictures)check(Load(id).GetPixels32().All(p=>p==red),"PICT file and resource extensions");
        check(Load(ilbm).GetPixels32().SequenceEqual(new[]{red,new Color32(0,0,0,255)}),"ILBM plane and palette");
        check(Load(maya).GetRawTextureData<ushort>().SequenceEqual(new ushort[]{0x1234,0xabcd,0,65535}),
            "Maya IFF 16-bit tile byte order");
        check(Load(tif).format==TextureFormat.RGBA64 && Load(tif).GetRawTextureData<ushort>()[8]==17,
            "TIFF keeps the low 16-bit sample bits after row inversion");
        var image=Load(tiff);
        check(image.format==TextureFormat.RGBAFloat && !image.isDataSRGB && image.GetPixel(0,1).g==100000 &&
            image.GetPixel(1,1).r==-3 && image.GetPixel(0,0).b==float.BitIncrement(1),"Float TIFF range");
        using var stream=new MemoryStream();
        ScenePackage.Write(stream,scene);
        stream.Position=0;
        var saved=new SceneBinding(ScenePackage.Read(stream));
        foreach(var id in new[]{tif,tiff,gif,ilbm,maya,half}.Concat(pictures))
            check(saved.LoadTexture(id).GetRawTextureData().SequenceEqual(Load(id).GetRawTextureData()),"Image round trip "+id);
        Composites(check);
    }

    static void Composites(Action<bool,string> check)
    {
        Color32 Pixel(byte mode,byte depth,byte channels,byte[] planes,byte[] table=null)
        {
            using var data=new MemoryStream();
            data.Write("8BPS"u8);
            data.Write([0,1,..new byte[6],0,channels,0,0,0,1,0,0,0,1,0,depth,0,mode,
                0,0,(byte)((table?.Length??0)/256),0,..table??[],..new byte[10],..planes]);
            var rgba=PsdComposite.Read(data,1,1);
            return new(rgba[0],rgba[1],rgba[2],rgba[3]);
        }
        check(Pixel(0,1,1,[128])==new Color32(0,0,0,255),"PSD packed bitmap");
        var palette=new byte[768];
        palette[258]=71;
        check(Pixel(2,8,1,[2],palette)==new Color32(0,71,0,255),"PSD indexed color");
        check(Pixel(4,8,5,[255,0,0,128,45])==new Color32(128,0,0,45),"PSD inverted CMYK with alpha");
        check(Pixel(9,8,3,[255,128,128])==new Color32(255,255,255,255),"PSD Lab white");

        // Two samples in one grayscale row, including the byte-plane transpose at 32 bits.
        foreach(bool psb in new[]{false,true})
        foreach(int compression in new[]{2,3})
        foreach(var (depth,raw,prediction,first) in new[]{
            (8,"7FFE","7F7F","7F"),(16,"1234ABCD","12349999","3412"),
            (32,"3F80000140000000","3F014080000001FF","0100803F")})
        {
            using var data=new MemoryStream();
            data.Write("8BPS"u8);
            data.Write([0,(byte)(psb?2:1),..new byte[6],0,1,0,0,0,1,0,0,0,2,0,(byte)depth,0,1,
                ..new byte[psb?16:12],0,(byte)compression]);
            using(var zip=new ZLibStream(data,CompressionLevel.Optimal,true))
                zip.Write(Convert.FromHexString(compression==2?raw:prediction));
            var rgba=PsdComposite.Read(data,2,1);
            check(rgba.AsSpan(0,depth/8).SequenceEqual(Convert.FromHexString(first)) &&
                rgba.AsSpan(depth/2,depth/8).SequenceEqual(Convert.FromHexString(raw).Skip(depth/8).Reverse().ToArray()),
                $"PSD ZIP {depth} bit compression {compression} PSB {psb}");
        }
    }
}
