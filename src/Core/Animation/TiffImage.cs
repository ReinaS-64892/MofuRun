// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Runtime.InteropServices;
using BitMiracle.LibTiff.Classic;
using UnityEngine;

namespace MofuRun;

// Read the first directory. LibTiff's RGBA convenience API converts samples
// to bytes, so use native-endian scanlines/tiles for RGB and grayscale.
internal static class TiffImage
{
    sealed class BorrowedStream:TiffStream
    {
        public override void Close(object clientData) { }
    }
    static Tiff Open(Stream stream)=>Tiff.ClientOpen("texture","r",stream,new BorrowedStream())
        ??throw new InvalidDataException("Invalid TIFF header");
    static int Tag(Tiff file,TiffTag tag)=>file.GetFieldDefaulted(tag)?[0].ToInt()
        ??throw new InvalidDataException($"Missing TIFF tag {tag}");

    static (int Width,int Height) Describe(Tiff file,out TextureFormat format)
    {
        int bits=Tag(file,TiffTag.BITSPERSAMPLE);
        var type=(SampleFormat)Tag(file,TiffTag.SAMPLEFORMAT);
        format=(type,bits) switch
        {
            (SampleFormat.IEEEFP,16)=>TextureFormat.RGBAHalf,
            (SampleFormat.IEEEFP,32 or 64) or (SampleFormat.INT,8 or 16 or 32) or (SampleFormat.UINT,32)=>TextureFormat.RGBAFloat,
            (SampleFormat.UINT or SampleFormat.VOID,16)=>TextureFormat.RGBA64,
            (SampleFormat.UINT or SampleFormat.VOID,1 or 2 or 4 or 8)=>TextureFormat.RGBA32,
            _=>throw new NotSupportedException($"Unsupported TIFF sample type {type}/{bits}")
        };
        int w=Tag(file,TiffTag.IMAGEWIDTH),h=Tag(file,TiffTag.IMAGELENGTH);
        return Tag(file,TiffTag.ORIENTATION)>=5?(h,w):(w,h);
    }

    internal static (int Width,int Height) Header(Stream stream,out TextureFormat format)
    {
        using var file=Open(stream);
        return Describe(file,out format);
    }

    internal static byte[] Read(Stream stream,int width,int height,TextureFormat format)
    {
        using var file=Open(stream);
        if(Describe(file,out var actual)!=(width,height) || actual!=format)
            throw new InvalidDataException("TIFF dimensions or precision changed");
        int w=Tag(file,TiffTag.IMAGEWIDTH),h=Tag(file,TiffTag.IMAGELENGTH);
        int orientation=Tag(file,TiffTag.ORIENTATION);
        int bits=Tag(file,TiffTag.BITSPERSAMPLE),bytes=bits/8;
        var photo=(Photometric)Tag(file,TiffTag.PHOTOMETRIC);
        if(bits<8 || photo is not (Photometric.RGB or Photometric.MINISBLACK or Photometric.MINISWHITE))
        {
            if(format!=TextureFormat.RGBA32 || orientation>=5)
                throw new NotSupportedException($"Unsupported TIFF layout {photo}/{bits}");
            var raster=new int[checked(w*h)];
            if(!file.ReadRGBAImageOriented(w,h,raster,Orientation.TOPLEFT,true))
                throw new InvalidDataException("Invalid TIFF raster");
            return MemoryMarshal.AsBytes(raster.AsSpan()).ToArray();
        }

        int colors=photo==Photometric.RGB?3:1,samples=Tag(file,TiffTag.SAMPLESPERPIXEL);
        if(samples<colors || samples>64 || orientation is <1 or >8)throw new InvalidDataException("Invalid TIFF layout");
        bool separate=Tag(file,TiffTag.PLANARCONFIG)==(int)PlanarConfig.SEPARATE;
        bool associated=file.GetField(TiffTag.EXTRASAMPLES)?[1].ToByteArray() is [1,..];
        bool tiled=file.IsTiled();
        int tw=tiled?Tag(file,TiffTag.TILEWIDTH):w,th=tiled?Tag(file,TiffTag.TILELENGTH):1;
        int stride=separate?bytes:checked(samples*bytes);
        if(tw<=0 || th<=0 || (long)tw*th>67108864)throw new InvalidDataException("Invalid TIFF tile size");
        int size=checked(tw*th*stride);
        if(size!=(tiled?file.TileSize():file.ScanlineSize()))throw new InvalidDataException("Unexpected TIFF row layout");
        int planes=separate?Math.Min(samples,colors+1):1;
        var buffers=new byte[planes][];
        for(int i=0;i<planes;i++)buffers[i]=new byte[size];
        int pixelSize=TexturePixels.PixelLayout(format).Bytes;
        var output=new byte[checked(w*h*pixelSize)];
        var type=(SampleFormat)Tag(file,TiffTag.SAMPLEFORMAT);
        float Sample(int offset,int channel)
        {
            var p=buffers[separate?channel:0].AsSpan(offset+(separate?0:channel*bytes),bytes);
            return (type,bits) switch
            {
                (SampleFormat.IEEEFP,16)=>(float)BitConverter.ToHalf(p),
                (SampleFormat.IEEEFP,32)=>BitConverter.ToSingle(p),
                (SampleFormat.IEEEFP,64)=>(float)BitConverter.ToDouble(p),
                (SampleFormat.INT,8)=>Math.Max(-1,(sbyte)p[0]/127f),
                (SampleFormat.INT,16)=>Math.Max(-1,BitConverter.ToInt16(p)/32767f),
                (SampleFormat.INT,32)=>Math.Max(-1,BitConverter.ToInt32(p)/2147483647f),
                (_,8)=>p[0]/255f,(_,16)=>BitConverter.ToUInt16(p)/65535f,
                _=>BitConverter.ToUInt32(p)/4294967295f
            };
        }
        for(int top=0;top<h;top+=th)
        for(int left=0;left<w;left+=tw)
        {
            for(short c=0;c<planes;c++)
                if(tiled?file.ReadTile(buffers[c],0,left,top,0,c)!=size:!file.ReadScanline(buffers[c],top,c))
                    throw new InvalidDataException("Cannot read TIFF samples");
            for(int y=top;y<Math.Min(top+th,h);y++)
            for(int x=left;x<Math.Min(left+tw,w);x++)
            {
                int offset=((y-top)*tw+x-left)*stride;
                float r=Sample(offset,0);
                if(photo==Photometric.MINISWHITE)r=1-r;
                float g=colors==3?Sample(offset,1):r,b=colors==3?Sample(offset,2):r;
                float a=samples>colors?Sample(offset,colors):1;
                if(associated && a>0){r/=a;g/=a;b/=a;}
                int u=orientation is 2 or 3 or 7 or 8?w-1-x:x;
                int v=orientation is 3 or 4 or 6 or 7?h-1-y:y;
                int index=orientation>=5?u*width+v:v*width+u;
                TexturePixels.WriteColor(new(r,g,b,a),output.AsSpan(index*pixelSize,pixelSize),format);
            }
        }
        return output;
    }
}
