using System;
using System.Buffers.Binary;
using System.IO;
using Unilacrum;
using static MofuRun.PlaybackFields;

namespace MofuRun;

// RIFF chunks are word-aligned. Convert only uncompressed PCM and IEEE
// float input to the PCM16 payload used by Unilacrum.AudioAsset.
// https://learn.microsoft.com/windows/win32/api/mmreg/ns-mmreg-waveformatex
internal static class Wave
{
    internal static ObjectSnapshot Read(string path,string key)
    {
        using var stream=File.OpenRead(path);
        using var reader=new BinaryReader(stream);
        if(stream.Length<12 || reader.ReadUInt32()!=0x46464952)throw Invalid();
        long end=8L+reader.ReadUInt32();
        if(reader.ReadUInt32()!=0x45564157 || end>stream.Length)throw Invalid();
        int encoding=0,channels=0,rate=0,bits=0,stride=0;
        long samples=0,size=0;
        while(stream.Position<end)
        {
            if(stream.Position+8>end)throw Invalid();
            uint chunk=reader.ReadUInt32();
            long count=reader.ReadUInt32();
            long next=stream.Position+count+(count&1);
            if(next>end)throw Invalid();
            switch(chunk)
            {
                case 0x20746d66: // fmt
                    if(count<16 || encoding!=0)throw Invalid();
                    encoding=reader.ReadUInt16();
                    channels=reader.ReadUInt16();
                    rate=reader.ReadInt32();
                    int bytesPerSecond=reader.ReadInt32();
                    stride=reader.ReadUInt16();
                    bits=reader.ReadUInt16();
                    if(channels is not (1 or 2) || rate is <4000 or >192000 ||
                        !(encoding==1 && bits is 8 or 16 or 24 or 32 || encoding==3 && bits==32))
                        throw new NotSupportedException($"Expected mono or stereo PCM or float WAV at 4–192 kHz in {path}");
                    if(stride!=channels*bits/8 || bytesPerSecond!=rate*stride)throw Invalid();
                    break;
                case 0x61746164: // data
                    if(samples!=0)throw Invalid();
                    samples=stream.Position;
                    size=count;
                    break;
            }
            stream.Position=next;
        }
        if(encoding==0 || size==0 || size%stride!=0 || size/stride*channels*2>ScenePackage.AvatarSceneLimit)
            throw Invalid();
        stream.Position=samples;
        byte[] result=new byte[size/stride*channels*2];
        if(bits==16)stream.ReadExactly(result);
        else for(int index=0;index<result.Length;index+=2)
        {
            short sample;
            if(encoding==3)
            {
                float f=reader.ReadSingle();
                if(!float.IsFinite(f))throw Invalid();
                sample=(short)Math.Clamp(MathF.Round(f*32768),short.MinValue,short.MaxValue);
            }
            else if(bits==8)sample=(short)((reader.ReadByte()-128)<<8);
            else
            {
                // The most significant 16 bits include the sign.
                if(bits==32)reader.ReadByte();
                reader.ReadByte();
                sample=reader.ReadInt16();
            }
            BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(index),sample);
        }
        return new(key,"AudioClip",[S("name",Path.GetFileNameWithoutExtension(path)),I("channels",channels),
            I("frequency",rate),SnapshotField.Scalar("pcm16","bytes",result)]);

        InvalidDataException Invalid()=>new($"Invalid PCM WAV in {path}");
    }
}
