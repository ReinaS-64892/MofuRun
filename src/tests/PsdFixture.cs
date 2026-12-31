// SPDX-License-Identifier: AGPL-3.0-or-later
using System;
using System.IO;
using System.Linq;

internal static class PsdFixture
{
    internal const string Source="a08433958d434d3a8c0e5b7ab7ead686";
    internal const string CanvasMeta="guid: "+Source+"\nScriptedImporter:\n  script: {fileID: 11500000, guid: c8ff8c08909365c428b76b2e5a47e7b6, type: 3}\n";
    internal const long Canvas=8802416989729333600;
    internal const long Transform=-381648685241522585;

    // Two identically named RGB layers with opaque or absent alpha. The flattened
    // image is black to catch accidental use of the PSD composite.
    internal static byte[] Layers(bool packed,bool mask=false,bool psb=false,bool gradient=false,bool omitAlpha=false)
    {
        using var stream=new MemoryStream();
        void U16(int value)
        {
            stream.WriteByte((byte)(value>>8));
            stream.WriteByte((byte)value);
        }
        void U32(int value) { U16(value>>16); U16(value); }
        void Block(Action contents,bool wide=false)
        {
            if(wide)U32(0);
            long start=stream.Position;
            U32(0);
            contents();
            long end=stream.Position;
            stream.Position=start;
            U32(checked((int)(end-start-4)));
            stream.Position=end;
        }
        const int size=64;
        stream.Write("8BPS"u8);
        U16(psb?2:1); stream.Write(new byte[6]); U16(3); U32(size); U32(size); U16(8); U16(3);
        U32(0);
        Block(()=>
        {
            stream.Write("8BIM"u8); U16(1005); U16(0); U32(16);
            for(int axis=0;axis<2;axis++){ U32(72<<16); U16(1); U16(1); }
        });
        Block(()=>
        {
            int[] Channels(int layer)=>omitAlpha?[0,1,2]:mask && layer==1?[0,1,2,-1,-2]:[0,1,2,-1];
            Block(()=>
            {
                U16(2);
                for(int layer=0;layer<2;layer++)
                {
                    U32(0); U32(0); U32(size); U32(size); U16(Channels(layer).Length);
                    foreach(int channel in Channels(layer))
                    {
                        U16(channel);
                        if(psb)U32(0);
                        U32(2+(packed?size*((psb?4:2)+(channel==-2?4:2)):size*size));
                    }
                    stream.Write("8BIMnorm"u8);
                    stream.Write([255,0,0,0]);
                    Block(()=>
                    {
                        if(mask && layer==1)
                        {
                            U32(20); U32(0); U32(0); U32(size); U32(size); U32(0);
                        }
                        else U32(0);
                        U32(0); stream.WriteByte(3); stream.Write("Ink"u8);
                        if(gradient && layer==1)
                        {
                            // A readable gradient with an unexpected version.
                            stream.Write("8BIMgrdm"u8);
                            Block(()=>
                            {
                                U16(4); U16(0); stream.Write("Gcls"u8); U32(0); U16(2);
                                foreach(int v in new[]{0,4096})
                                {
                                    U32(v); U32(50); U16(0);
                                    U16(v); U16(v); U16(v); U32(0);
                                }
                                U16(2);
                                foreach(int v in new[]{0,4096}) { U32(v); U32(50); U16(255); }
                                U16(0); U16(4096);
                            });
                        }
                    });
                }
                foreach(int color in new[]{2,1})
                    foreach(int channel in Channels(2-color))
                    {
                        byte value=(byte)(channel==color || channel==-1?255:0);
                        U16(packed?1:0);
                        if(packed)
                        {
                            for(int y=0;y<size;y++)
                            {
                                if(psb)U16(0);
                                U16(channel==-2?4:2);
                            }
                            for(int y=0;y<size;y++)
                                if(channel==-2)stream.Write([(byte)(257-size/2),0,(byte)(257-size/2),255]);
                                else stream.Write([(byte)(257-size),value]);
                        }
                        else if(channel==-2)stream.Write(Enumerable.Range(0,size*size)
                            .Select(i=>(byte)(i%size<size/2?0:255)).ToArray());
                        else stream.Write(Enumerable.Repeat(value,size*size).ToArray());
                    }
            },psb);
            U32(0);
        },psb);
        U16(0);
        stream.Write(new byte[size*size*3]);
        return stream.ToArray();
    }
}
