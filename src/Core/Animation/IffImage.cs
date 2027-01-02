// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using UnityEngine;
using static System.Buffers.Binary.BinaryPrimitives;

namespace MofuRun;

// The .iff extension covers two distinct families. Amiga FORM chunks
// align to words, while Maya FOR4 groups align to four bytes.
internal static class IffImage
{
    static byte[] Take(Stream input,int size)
    {
        if(size<0 || size>input.Length-input.Position)throw new InvalidDataException("Truncated IFF data");
        var data=new byte[size];
        input.ReadExactly(data);
        return data;
    }

    static (int Tag,long End) Chunk(Stream input,long limit)
    {
        Span<byte> header=stackalloc byte[8];
        input.ReadExactly(header);
        long end=input.Position+ReadUInt32BigEndian(header[4..]);
        if(end>limit)throw new InvalidDataException("Truncated IFF chunk");
        return (ReadInt32BigEndian(header),end);
    }

    static int U16(byte[] bytes,int i)=>ReadUInt16BigEndian(bytes.AsSpan(i));
    static int I32(byte[] bytes,int i)=>ReadInt32BigEndian(bytes.AsSpan(i));

    internal static (int Width,int Height) Header(Stream input,out TextureFormat format)=>
        Parse(input,false,out format,out _);

    internal static byte[] Read(Stream input,int w,int h,TextureFormat format)
    {
        if(Parse(input,true,out var actual,out var pixels)!=(w,h) || format!=actual || pixels==null)
            throw new InvalidDataException("Missing IFF pixels or inconsistent header");
        return pixels;
    }

    static (int,int) Parse(Stream input,bool decode,out TextureFormat format,out byte[] pixels)
    {
        var (group,end)=Chunk(input,input.Length);
        if(end<12)throw new InvalidDataException("Invalid IFF group");
        var kind=Take(input,4).AsSpan();
        bool maya=group==0x464f5234 && kind.SequenceEqual("CIMG"u8);
        bool packed=kind.SequenceEqual("PBM "u8);
        if(!maya && (group!=0x464f524d || !(packed || kind.SequenceEqual("ILBM"u8))))
            throw new NotSupportedException("Unsupported IFF group");
        int w=0,h=0,align=maya?4:2,mode=0;
        byte[] header=null,palette=null;
        pixels=null;
        format=TextureFormat.RGBA32;
        while(input.Position<end)
        {
            var (tag,next)=Chunk(input,end);
            int size=checked((int)(next-input.Position));
            if(!maya && tag==0x424d4844 && size==20) // BMHD
            {
                header=Take(input,size);
                w=U16(header,0);h=U16(header,2);
            }
            else if(maya && tag==0x54424844 && size is 24 or 32) // TBHD
            {
                header=Take(input,size);
                w=I32(header,0);h=I32(header,4);
                if(U16(header,16)==1)format=TextureFormat.RGBA64;
            }
            else if(!maya && tag==0x434d4150 && size<=768)palette=Take(input,size); // CMAP
            else if(!maya && tag==0x43414d47 && size==4)mode=I32(Take(input,size),0); // CAMG
            else if(header!=null && !maya && tag==0x424f4459) // BODY
            {
                pixels=Bitmap(input,next,w,h,header,palette,packed,mode);
                break;
            }
            else if(header!=null && maya && tag==0x464f5234 && size>=4 && Take(input,4).AsSpan().SequenceEqual("TBMP"u8))
            {
                pixels=Tiles(input,next,w,h,header);
                break;
            }
            if(header!=null)
            {
                if(w<=0 || h<=0 || (long)w*h>67108864)throw new InvalidDataException("Invalid IFF dimensions");
                if(!decode)break;
            }
            input.Position=(next+align-1)&-align;
        }
        return (w,h);
    }

    // ByteRun1 is PackBits. Maya RLE instead uses the low seven bits
    // plus one as the count in both literal and repeated runs.
    static void Row(Stream input,long end,Span<byte> dest,bool compressed,bool maya=false)
    {
        if(!compressed)
        {
            if(input.Position+dest.Length>end)throw new InvalidDataException("Short IFF row");
            input.ReadExactly(dest);
            return;
        }
        while(!dest.IsEmpty)
        {
            if(input.Position>=end)throw new InvalidDataException("Short IFF run");
            int n=input.ReadByte();
            if(!maya && n==128)continue;
            int count=n<128?n+1:maya?n-127:257-n;
            if(count>dest.Length || input.Position+(n<128?count:1)>end)throw new InvalidDataException("Invalid IFF run");
            if(n<128)input.ReadExactly(dest[..count]);
            else dest[..count].Fill((byte)input.ReadByte());
            dest=dest[count..];
        }
    }

    static byte[] Bitmap(Stream input,long end,int w,int h,byte[] header,byte[] palette,bool packed,int mode)
    {
        int planes=header[8],mask=header[9],compression=header[10];
        if(planes is not (>=1 and <=8 or 24 or 32) || mask>2 || compression>1 ||
            (packed && (planes!=8 || mask==1)) || (mode&0x800)!=0)
            throw new NotSupportedException("Unsupported IFF bitplanes, mask or HAM mode");
        var rgba=new byte[w*h*4];
        int stride=packed?(w+1)&~1:2*((w+15)/16);
        int rows=packed?1:planes+(mask==1?1:0);
        var data=new byte[stride*rows];
        for(int y=0;y<h;y++)
        {
            for(int p=0;p<rows;p++)Row(input,end,data.AsSpan(p*stride,stride),compression==1);
            for(int x=0;x<w;x++)
            {
                int i=4*(y*w+x),value=0;
                bool Bit(int p)=>(data[p*stride+x/8]&(128>>(x%8)))!=0;
                if(packed)value=data[x];
                else for(int p=0;p<planes;p++)if(Bit(p))value|=1<<p;
                if(planes>=24)WriteInt32LittleEndian(rgba.AsSpan(i),value);
                else
                {
                    bool dim=(mode&0x80)!=0 && value>=32;
                    int index=dim?value-32:value;
                    for(int c=0;c<3;c++)
                        rgba[i+c]=(byte)((palette==null ? index*255/((1<<planes)-1) :
                            3*index+c<palette.Length?palette[3*index+c]:throw new InvalidDataException("Short IFF palette"))>>(dim?1:0));
                }
                if(planes!=32)rgba[i+3]=255;
                if(mask==1 && !Bit(planes) || mask==2 && value==U16(header,12))rgba[i+3]=0;
            }
        }
        return rgba;
    }

    static byte[] Tiles(Stream input,long end,int w,int h,byte[] header)
    {
        int flags=I32(header,12),bytes=1+U16(header,16),channels=(flags&2)!=0?4:3;
        if((flags&1)==0 || bytes>2 || I32(header,20) is not (0 or 1))
            throw new NotSupportedException("Unsupported Maya IFF channels or compression");
        var output=new byte[checked(w*h*4*bytes)];
        int tiles=0,remaining=w*h;
        while(input.Position<end)
        {
            var (tag,next)=Chunk(input,end);
            if(tag==0x52474241) // RGBA
            {
                if(next-input.Position<8)throw new InvalidDataException("Short Maya tile");
                var bounds=Take(input,8);
                int x=U16(bounds,0),y=U16(bounds,2),tw=U16(bounds,4)-x+1,th=U16(bounds,6)-y+1;
                if(tw<=0 || th<=0 || x+tw>w || y+th>h || (remaining-=tw*th)<0)
                    throw new InvalidDataException("Invalid Maya tile bounds");
                int count=tw*th,stride=bytes*channels;
                bool rle=next-input.Position<count*stride;
                var data=new byte[rle?count:count*stride];
                if(!rle)Row(input,next,data,false);
                for(int n=0;n<stride;n++)
                {
                    if(rle)Row(input,next,data,true,true);
                    // ABGR, high bytes before low bytes for planar RLE.
                    int component=rle?(channels-1-n%channels)*bytes+bytes-1-n/channels:stride-1-n;
                    for(int i=0;i<count;i++)
                    {
                        int offset=((h-1-y-i/tw)*w+x+i%tw)*4*bytes;
                        output[offset+component]=data[rle?i:i*stride+n];
                        if(channels==3 && n==0)output.AsSpan(offset+3*bytes,bytes).Fill(255);
                    }
                }
                tiles++;
            }
            input.Position=(next+3)&~3L;
        }
        if(tiles!=U16(header,18) || remaining!=0)throw new InvalidDataException("Incomplete Maya IFF image");
        return output;
    }
}
